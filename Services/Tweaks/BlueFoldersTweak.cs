using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using WOTBO.App;
using WOTBO.Services.Privileges;
using WOTBO.UI;

namespace WOTBO.Services.Tweaks
{
    /// <summary>
    /// Синие папки проводника (imageres).
    ///
    /// Раньше установка шла через .bat: cmd с `chcp 65001` ломал кириллицу в
    /// путях профиля, ошибки терялись, а твик всё равно считался применённым.
    /// Теперь всё делается нативно: остановка проводника, привилегированная
    /// замена файла через токен TrustedInstaller, ярлыки и иконки папок, очистка кэшей.
    /// Результат проверяется по SHA-256, признак «применён» — хеш установленного
    /// файла, а не файл `_bak`.
    /// </summary>
    public sealed class BlueFoldersTweak : TweakBase
    {
        private const string LogName = "Tweak:ui.bluefolders";

        private static readonly string MunPath = Path.Combine(AppPaths.Windows, "SystemResources", "imageres.dll.mun");
        private static readonly string DllPath = Path.Combine(AppPaths.System32, "imageres.dll");
        private const string CompressedIconKey = @"SOFTWARE\Classes\CompressedFolder\DefaultIcon";

        private const string HashValue = "bluefolders.hash";
        private const string SizeValue = "bluefolders.size";
        private const string PrefixValue = "bluefolders.prefix";

        private const string Win11Url =
            "https://raw.githubusercontent.com/oixro/WOTBO/main/resources/BlueIcon_Minimal.zip";
        private const string Win10Url =
            "https://raw.githubusercontent.com/oixro/WOTBO/main/resources/imageres.zip";

        private const int PrefixBytes = 64 * 1024;

        /// <summary>Папка в архиве → куда копировать иконки и desktop.ini.</summary>
        private sealed class FolderIcon
        {
            public FolderIcon(string source, string target)
            {
                Source = source;
                Target = target;
            }

            public string Source { get; private set; }

            public string Target { get; private set; }
        }

        public override string Id
        {
            get { return "ui.bluefolders"; }
        }

        public override string Category
        {
            get { return "UI"; }
        }

        public override TweakState Detect(TweakContext context)
        {
            string path = ResolveTargetPath(context);

            if (!File.Exists(path))
            {
                if (BlueFoldersRecovery.HasRecoverableBackup(path, File.Exists))
                {
                    context.Log.Info(LogName, "обнаружен _bak без целевого файла — откат восстановит оригинал");
                    return TweakState.Applied;
                }

                return TweakState.NotApplied;
            }

            // Маркеры в HKCU появились в новой версии. Если иконки ставила
            // старая версия (или маркеры потерялись), остаётся _bak — по нему
            // и определяем, что файл уже подменён.
            bool legacyBackup = HasOriginalBackup(path);

            string root = WOTBO.Services.Registry.RegistryPaths.AppRoot;
            object prefix = context.Registry.GetValue(RegistryHive.CurrentUser, root, PrefixValue);
            object size = context.Registry.GetValue(RegistryHive.CurrentUser, root, SizeValue);

            if (prefix == null || size == null)
            {
                return legacyBackup ? TweakState.Applied : TweakState.NotApplied;
            }

            try
            {
                if (new FileInfo(path).Length != Convert.ToInt64(size))
                {
                    return legacyBackup ? TweakState.Applied : TweakState.NotApplied;
                }

                return string.Equals(PrefixHash(path), Convert.ToString(prefix), StringComparison.OrdinalIgnoreCase)
                    ? TweakState.Applied
                    : (legacyBackup ? TweakState.Applied : TweakState.NotApplied);
            }
            catch
            {
                return legacyBackup ? TweakState.Applied : TweakState.NotApplied;
            }
        }

        private static bool HasOriginalBackup(string path)
        {
            string backup = path + "_bak";
            try
            {
                if (!File.Exists(backup))
                {
                    return false;
                }

                if (!File.Exists(path))
                {
                    return true;
                }

                var current = new FileInfo(path);
                var original = new FileInfo(backup);
                if (current.Length != original.Length)
                {
                    return true;
                }

                return !string.Equals(
                    PrefixHash(path),
                    PrefixHash(backup),
                    StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        public override void Apply(TweakContext context)
        {
            bool win10 = context.WindowsVersion.Detect().IsWindows10;
            string path = ResolveTargetPath(context);
            bool munTarget = string.Equals(path, MunPath, StringComparison.OrdinalIgnoreCase);
            string source = PrepareSource(context, win10, munTarget);

            // Иконки папок качаем до остановки проводника, иначе рабочий стол
            // и панель задач пропадают на всё время загрузки.
            string icons = PrepareIcons(context);

            if (!TrustedInstaller.EnsureAvailable(context.Log))
            {
                throw new TweakApplyException(
                    "TrustedInstaller недоступен — «Синие папки» не применены.\n\n" +
                    "Проверьте права администратора и службу TrustedInstaller и повторите.");
            }

            if (!File.Exists(source))
            {
                throw new TweakApplyException("Не найден подготовленный файл иконок: " + source);
            }

            try
            {
                HashOf(source);
            }
            catch (Exception exception)
            {
                throw new TweakApplyException(
                    "Не удалось прочитать подготовленный файл иконок: " + exception.Message,
                    exception);
            }

            if (!Directory.Exists(icons))
            {
                throw new TweakApplyException("Не найдена папка с иконками для ярлыков: " + icons);
            }

            StopExplorer();

            try
            {
                if (munTarget)
                {
                    // Старая версия на Windows 10 1903+ подменяла заглушку в
                    // System32. Возвращаем оригинал, иначе он останется
                    // чужим навсегда.
                    RestoreLegacySystemDll(context);
                }

                if (!ReplacePrivileged(context, source, path))
                {
                    throw new TweakApplyException(
                        "Не удалось заменить " + Path.GetFileName(path) + ".\n\n" +
                        "Файл защищён системой — возможно, его держит антивирус или другая программа.\n" +
                        "Перезагрузите компьютер и попробуйте снова.");
                }

                if (!VerifyCopy(source, path))
                {
                    throw new TweakApplyException(
                        "Файл иконок скопировался некорректно (проверка хеша не прошла).\n\n" +
                        "Изменения отменяются, иконки остаются прежними.");
                }

                // На Win10 раньше менялась только imageres.dll, поэтому
                // оставались жёлтыми иконки Program Files, Windows, Users и
                // «Сжатой папки». Теперь ярлыки и desktop.ini применяются
                // на обеих системах.
                ApplyShortcuts(context, icons);
                ApplyFolderIcons(context, icons);
                SetCompressedFolderIcon(context);

                ClearIconCaches(context);
                SaveMarker(context, path);

                context.Log.Info(LogName, "иконки заменены и проверены");
            }
            catch (Exception applyError)
            {
                Exception restoreError = null;
                try
                {
                    RestoreOriginal(context, path);
                }
                catch (Exception exception)
                {
                    restoreError = exception;
                    context.Log.Error(LogName, "не удалось вернуть оригинал: " + exception.Message, exception);
                }

                context.Log.Error(LogName, "применение не удалось: " + applyError.Message, applyError);

                if (restoreError != null)
                {
                    throw new TweakApplyException(
                        "Не удалось применить «Синие папки» и не удалось вернуть оригинал imageres.\n\n" +
                        "Оригинал может остаться в _bak. Ошибка применения: " + applyError.Message +
                        "\nОшибка восстановления: " + restoreError.Message,
                        new AggregateException(applyError, restoreError));
                }

                throw;
            }
            finally
            {
                StartExplorer(context);
            }
        }

        public override void Rollback(TweakContext context)
        {
            try
            {
                if (!TrustedInstaller.EnsureAvailable(context.Log))
                {
                    throw new TweakApplyException(
                        "TrustedInstaller недоступен — не удалось откатить «Синие папки».\n\n" +
                        "Оригинал остался в _bak, Explorer не перезапускался.");
                }

                StopExplorer();

                string target = ResolveTargetPath(context);
                RestoreOriginal(context, target);

                // Если старый бэкап остался в System32 (версия до исправления
                // пути), возвращаем и его.
                RestoreOriginal(context, DllPath);

                ClearIconCaches(context);
                ClearFolderReadOnly(context);

                // Ярлыки, иконки папок и значение реестра вернёт бэкап TweakScope.
            }
            finally
            {
                try
                {
                    if (Process.GetProcessesByName("explorer").Length == 0)
                    {
                        StartExplorer(context);
                    }
                }
                catch (Exception exception)
                {
                    context.Log.Error(LogName, "не удалось запустить explorer после отката", exception);
                }
            }
        }

        /// <summary>
        /// Аварийное восстановление imageres для <c>--fix-explorer</c> и
        /// <c>--reset-all</c>: возвращает оригинал из _bak, даже если твик
        /// не помечен применённым.
        /// </summary>
        public static void RestoreImageresForRecovery(TweakContext context)
        {
            string target = ResolveTargetPath(context);
            RestoreOriginal(context, target);
        }

        #region подготовка архива
        /// <summary>
        /// С Windows 10 1903 оболочка читает иконки из
        /// <c>SystemResources\imageres.dll.mun</c>, а файл в System32 стал
        /// заглушкой. При пропавшем .mun нельзя переключаться на System32:
        /// сначала ищем .mun или его _bak, затем legacy-бэкап dll, а для
        /// современных систем всегда выбираем .mun.
        /// </summary>
        private static string ResolveTargetPath(TweakContext context)
        {
            var version = context.WindowsVersion.Detect();
            bool isWindows10 = version != null && version.IsWindows10;
            int build = 0;
            if (version == null || !int.TryParse(version.Build, out build))
            {
                build = 0;
                if (isWindows10)
                {
                    isWindows10 = false;
                }
            }

            BlueFoldersTarget target = BlueFoldersRecovery.ResolveTarget(
                MunPath,
                DllPath,
                isWindows10,
                build,
                File.Exists);

            return target == BlueFoldersTarget.SystemDll ? DllPath : MunPath;
        }

        /// <summary>Скачивает и распаковывает набор иконок, возвращает путь к файлу.</summary>
        private static string PrepareSource(TweakContext context, bool win10, bool munTarget)
        {
            string root = context.Workspace.Root;
            Directory.CreateDirectory(root);

            if (win10)
            {
                string dll = Path.Combine(root, "imageres.dll");
                if (!File.Exists(dll))
                {
                    string zip = Path.Combine(root, "imageres.zip");
                    ResourceDownload.Ensure(context, Win10Url, zip, "imageres.zip (синие папки)");
                    Extract(zip, root);
                }

                if (!File.Exists(dll))
                {
                    throw new TweakApplyException("В архиве не нашёлся imageres.dll. Скачайте заново.");
                }

                if (!munTarget)
                {
                    return dll;
                }

                // На 1903+ тот же набор ресурсов копируется в .mun. Формат
                // файла один и тот же, отличается только имя.
                string munSource = Path.Combine(root, "imageres.dll.mun");
                if (!File.Exists(munSource) ||
                    new FileInfo(munSource).Length != new FileInfo(dll).Length)
                {
                    File.Copy(dll, munSource, true);
                }

                return munSource;
            }

            string folder = Path.Combine(root, "BlueIcon Minimal");
            string mun = Path.Combine(folder, "imageres.dll.mun");

            if (!File.Exists(mun))
            {
                string zip = Path.Combine(root, "BlueIcon_Minimal.zip");
                ResourceDownload.Ensure(context, Win11Url, zip, "BlueIcon_Minimal.zip (синие папки)");
                Extract(zip, folder);
            }

            if (!File.Exists(mun))
            {
                throw new TweakApplyException("В архиве не нашёлся imageres.dll.mun. Скачайте заново.");
            }

            return mun;
        }

        /// <summary>
        /// Папка с ярлыком проводника и desktop.ini для Program Files,
        /// Windows и Users. Нужна и на Win10 — оттуда берутся значки папок.
        /// </summary>
        private static string PrepareIcons(TweakContext context)
        {
            string root = context.Workspace.Root;
            string folder = Path.Combine(root, "BlueIcon Minimal");

            if (!File.Exists(Path.Combine(folder, "users", "users.ico")))
            {
                string zip = Path.Combine(root, "BlueIcon_Minimal.zip");
                ResourceDownload.Ensure(context, Win11Url, zip, "BlueIcon_Minimal.zip (синие папки)");
                Extract(zip, folder);
            }

            return folder;
        }

        private static void Extract(string zip, string destination)
        {
            try
            {
                Directory.CreateDirectory(destination);

                // 30 МБ иконок распаковываются пару секунд — в фоне, чтобы
                // окно не подвисало.
                if (Application.MessageLoop)
                {
                    using (var busy = new BusyForm("Синие папки", "Распаковываем иконки…"))
                    {
                        busy.Run(delegate { ZipFile.ExtractToDirectory(zip, destination); });

                        if (busy.Error != null)
                        {
                            throw busy.Error;
                        }
                    }
                }
                else
                {
                    ZipFile.ExtractToDirectory(zip, destination);
                }
            }
            catch (Exception exception)
            {
                throw new TweakApplyException(
                    "Архив с иконками повреждён: " + exception.Message + "\nУдалите временную папку и попробуйте снова.",
                    exception);
            }
        }
        #endregion

        #region замена системного файла
        /// <summary>
        /// Сначала готовим новый файл рядом с целевым (.wotbo_new) и проверяем
        /// его хеш, только затем переименовываем оригинал в _bak и подменяем
        /// цель. При любом сбое после переименования оригинал возвращается.
        /// Всё через TrustedInstaller: ветка SystemResources ему принадлежит.
        /// </summary>
        private static bool ReplacePrivileged(TweakContext context, string source, string target)
        {
            string backup = BlueFoldersRecovery.BackupPath(target);
            string staged = target + ".wotbo_new";
            bool swapAttempted = false;

            try
            {
                DeleteStaged(context, staged);

                RunPrivilegedFile(
                    context,
                    "копирование " + source + " -> " + staged,
                    delegate { NativeFile.CopyWithAttributes(source, staged, false, false); });

                if (!File.Exists(staged) || !VerifyCopy(source, staged))
                {
                    throw new TweakApplyException(
                        "Не удалось подготовить новый imageres во временном файле.\n\n" +
                        "Оригинал не тронут. Проверьте свободное место и доступ к " +
                        Path.GetDirectoryName(target) + ".");
                }

                // Старый _bak — это и есть оригинал; не перезаписываем его.
                bool hadBackup = File.Exists(backup);
                swapAttempted = true;
                var swapWatch = Stopwatch.StartNew();
                try
                {
                    using (TrustedInstaller.Enter(context.Log, LogName, "замена " + Path.GetFileName(target)))
                    {
                        if (!hadBackup)
                        {
                            var renameWatch = Stopwatch.StartNew();
                            NativeFile.MoveNoReplace(target, backup);
                            context.Log.Info(
                                LogName,
                                "[TI] переименование " + target + " -> " + backup
                                + " — выполнено за " + renameWatch.ElapsedMilliseconds + " мс");
                        }
                        else
                        {
                            context.Log.Debug(LogName, "старый _bak уже существует, оригинал не перезаписываю");
                        }

                        var moveWatch = Stopwatch.StartNew();
                        NativeFile.MoveReplace(staged, target);
                        context.Log.Info(
                            LogName,
                            "[TI] перенос " + staged + " -> " + target
                            + " — выполнено за " + moveWatch.ElapsedMilliseconds + " мс");
                    }
                }
                catch (Exception exception)
                {
                    context.Log.Error(
                        LogName,
                        "[TI] замена " + Path.GetFileName(target) + " — ошибка за "
                        + swapWatch.ElapsedMilliseconds + " мс: " + Win32ErrorText.Describe(exception),
                        exception);
                    throw;
                }

                if (!hadBackup && !File.Exists(backup))
                {
                    throw new TweakApplyException(
                        "Не удалось сохранить оригинал " + Path.GetFileName(target) + " в _bak.\n\n" +
                        "Оригинал не изменён.");
                }

                if (!File.Exists(target) || !VerifyCopy(source, target))
                {
                    throw new TweakApplyException(
                        "Файл иконок скопировался некорректно (проверка хеша не прошла).\n\n" +
                        "Оригинал возвращается из _bak.");
                }

                return true;
            }
            catch
            {
                if (swapAttempted && File.Exists(backup))
                {
                    try
                    {
                        RestoreOriginal(context, target);
                    }
                    catch (Exception restoreError)
                    {
                        context.Log.Error(
                            LogName,
                            "не удалось вернуть оригинал после ошибки замены: " + restoreError.Message,
                            restoreError);
                    }
                }

                throw;
            }
            finally
            {
                DeleteStaged(context, staged);
            }
        }

        private static void RunPrivilegedFile(TweakContext context, string operation, Action action)
        {
            var watch = Stopwatch.StartNew();
            try
            {
                using (TrustedInstaller.Enter(context.Log, LogName, operation))
                {
                    action();
                }

                context.Log.Info(
                    LogName,
                    "[TI] " + operation + " — выполнено за " + watch.ElapsedMilliseconds + " мс");
            }
            catch (Exception exception)
            {
                context.Log.Error(
                    LogName,
                    "[TI] " + operation + " — ошибка за " + watch.ElapsedMilliseconds + " мс: "
                    + Win32ErrorText.Describe(exception),
                    exception);
                throw;
            }
        }

        private static void DeleteStaged(TweakContext context, string staged)
        {
            if (string.IsNullOrEmpty(staged))
            {
                return;
            }

            try
            {
                if (File.Exists(staged))
                {
                    File.Delete(staged);
                }
            }
            catch
            {
            }

            if (!File.Exists(staged))
            {
                return;
            }

            try
            {
                RunPrivilegedFile(
                    context,
                    "удаление временного файла " + staged,
                    delegate { NativeFile.DeleteForce(staged); });
            }
            catch (Exception exception)
            {
                context.Log.Warn(LogName, "не удалось удалить временный файл " + staged + ": "
                    + Win32ErrorText.Describe(exception));
            }
        }

        private static void RestoreOriginal(TweakContext context, string target)
        {
            string backup = BlueFoldersRecovery.BackupPath(target);
            if (!File.Exists(backup))
            {
                if (File.Exists(target))
                {
                    return;
                }

                throw new TweakApplyException(
                    "Оригинал " + Path.GetFileName(target) + " не найден: нет ни целевого файла, ни _bak (" + backup + ").");
            }

            var watch = Stopwatch.StartNew();
            try
            {
                using (TrustedInstaller.Enter(context.Log, LogName, "восстановление " + Path.GetFileName(target)))
                {
                    if (File.Exists(target))
                    {
                        var deleteWatch = Stopwatch.StartNew();
                        NativeFile.DeleteForce(target);
                        context.Log.Info(
                            LogName,
                            "[TI] удаление подменённого " + target + " — выполнено за "
                            + deleteWatch.ElapsedMilliseconds + " мс");
                    }

                    var moveWatch = Stopwatch.StartNew();
                    NativeFile.MoveNoReplace(backup, target);
                    context.Log.Info(
                        LogName,
                        "[TI] возврат " + backup + " -> " + target + " — выполнено за "
                        + moveWatch.ElapsedMilliseconds + " мс");
                }
            }
            catch (Exception exception)
            {
                context.Log.Error(
                    LogName,
                    "[TI] восстановление " + Path.GetFileName(target) + " — ошибка за "
                    + watch.ElapsedMilliseconds + " мс: " + Win32ErrorText.Describe(exception),
                    exception);
                throw new TweakApplyException(
                    "Оригинал остался в _bak: " + backup + ". Не удалось вернуть " + Path.GetFileName(target) +
                    ": " + Win32ErrorText.Describe(exception),
                    exception);
            }

            if (File.Exists(target) && File.Exists(backup))
            {
                context.Log.Error(
                    LogName,
                    "не удалось удалить подменённый файл " + target + "; оригинал остался в " + backup,
                    null);
                throw new TweakApplyException(
                    "Не удалось удалить подменённый " + Path.GetFileName(target) + ".\n\n" +
                    "Оригинал остался в _bak: " + backup);
            }

            if (!File.Exists(target) || File.Exists(backup))
            {
                throw new TweakApplyException(
                    "Оригинал остался в _bak: " + backup + ". Не удалось вернуть " + Path.GetFileName(target) + ".");
            }

            context.Log.Info(LogName, Path.GetFileName(target) + " восстановлен из _bak");
        }

        /// <summary>
        /// Восстановить System32\imageres.dll, если его подменила версия,
        /// которая на 1903+ ещё писала в System32. Ошибка не отменяет
        /// установку: рабочие иконки берутся из .mun.
        /// </summary>
        private static void RestoreLegacySystemDll(TweakContext context)
        {
            string backup = DllPath + "_bak";
            if (!File.Exists(backup))
            {
                return;
            }

            RestoreOriginal(context, DllPath);

            if (File.Exists(backup))
            {
                context.Log.Warn(
                    LogName,
                    "старый imageres.dll в System32 не восстановлен, остался " + backup);
            }
        }

        private static bool VerifyCopy(string source, string target)
        {
            try
            {
                return string.Equals(HashOf(source), HashOf(target), StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private static void ClearFolderReadOnly(TweakContext context)
        {
            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string users = Path.Combine(Path.GetPathRoot(windows) ?? @"C:\", "Users");
            var targets = new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                users,
                windows,
            };

            foreach (string target in targets)
            {
                if (string.IsNullOrEmpty(target) || !Directory.Exists(target))
                {
                    continue;
                }

                try
                {
                    var info = new DirectoryInfo(target);
                    if ((info.Attributes & FileAttributes.ReadOnly) != 0)
                    {
                        info.Attributes &= ~FileAttributes.ReadOnly;
                    }
                }
                catch (Exception exception)
                {
                    context.Log.Warn(LogName, "не удалось снять ReadOnly с " + target + ": " + exception.Message);
                }
            }
        }

        private static void StopExplorer()
        {
            foreach (Process process in Process.GetProcessesByName("explorer"))
            {
                try
                {
                    process.Kill();
                    process.WaitForExit(5000);
                }
                catch
                {
                }
            }

            Thread.Sleep(500);
        }

        private static void StartExplorer(TweakContext context)
        {
            context.Processes.StartCaptured("explorer.exe");
        }
        #endregion

        #region ярлыки и иконки папок
        private static void ApplyShortcuts(TweakContext context, string folder)
        {
            string link = Path.Combine(folder, "File Explorer.lnk");
            if (!File.Exists(link))
            {
                return;
            }

            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string[] targets =
            {
                Path.Combine(appData, @"Microsoft\Windows\Start Menu\Programs\System Tools\File Explorer.lnk"),
                Path.Combine(appData, @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar\File Explorer.lnk"),
            };

            foreach (string target in targets)
            {
                try
                {
                    string directory = Path.GetDirectoryName(target);
                    if (!string.IsNullOrEmpty(directory))
                    {
                        Directory.CreateDirectory(directory);
                    }

                    context.BackupFile(target);
                    File.Copy(link, target, true);
                }
                catch (Exception exception)
                {
                    context.Log.Debug(LogName, "ярлык " + target + ": " + exception.Message);
                }
            }
        }

        private static void ApplyFolderIcons(TweakContext context, string folder)
        {
            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string users = Path.Combine(Path.GetPathRoot(windows) ?? @"C:\", "Users");

            var icons = new[]
            {
                new FolderIcon("x64", Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)),
                new FolderIcon("x86", Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)),
                new FolderIcon("users", users),
                new FolderIcon("windows", windows),
            };

            foreach (FolderIcon icon in icons)
            {
                string source = Path.Combine(folder, icon.Source);
                if (string.IsNullOrEmpty(icon.Target) || !Directory.Exists(source))
                {
                    continue;
                }

                foreach (string file in Directory.GetFiles(source))
                {
                    string name = Path.GetFileName(file);
                    string target = Path.Combine(icon.Target, name);
                    try
                    {
                        context.BackupFile(target);

                        // desktop.ini в Program Files, Users и Windows уже
                        // существует с атрибутами System+Hidden: снимаем
                        // атрибуты, копируем и выставляем Hidden (+System).
                        // Сначала пробуем от администратора, при отказе
                        // доступа — через TrustedInstaller.
                        PrivilegedFile.CopyWithAttributes(
                            context.Log,
                            LogName,
                            file,
                            target,
                            string.Equals(name, "desktop.ini", StringComparison.OrdinalIgnoreCase),
                            true);

                        if (!File.Exists(target) ||
                            new FileInfo(target).Length != new FileInfo(file).Length)
                        {
                            context.Log.Warn(LogName, "не удалось обновить " + target);
                        }
                    }
                    catch (Exception exception)
                    {
                        context.Log.Debug(LogName, "иконка " + target + ": " + Win32ErrorText.Describe(exception));
                    }
                }

                try
                {
                    // Чтобы Windows не вернула стандартные иконки папок.
                    var info = new DirectoryInfo(icon.Target);
                    info.Attributes |= FileAttributes.ReadOnly;
                }
                catch (Exception exception)
                {
                    context.Log.Debug(LogName, "атрибут папки " + icon.Target + ": " + exception.Message);
                }
            }
        }

        private static void SetCompressedFolderIcon(TweakContext context)
        {
            context.BackupRegistryKey(RegistryHive.LocalMachine, CompressedIconKey);
            context.Registry.WriteValue(
                RegistryHive.LocalMachine,
                CompressedIconKey,
                string.Empty,
                @"%windir%\system32\imageres.dll,165",
                RegistryValueKind.ExpandString);
        }

        private static void ClearIconCaches(TweakContext context)
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string[] directories =
            {
                local,
                Path.Combine(local, @"Microsoft\Windows\Explorer"),
            };

            foreach (string directory in directories)
            {
                foreach (string pattern in new[] { "iconcache*", "thumbcache*" })
                {
                    try
                    {
                        foreach (string file in Directory.GetFiles(directory, pattern))
                        {
                            try
                            {
                                File.Delete(file);
                            }
                            catch
                            {
                            }
                        }
                    }
                    catch
                    {
                    }
                }
            }

            context.Log.Debug(LogName, "кэш иконок очищен");
        }
        #endregion

        #region хеши
        private static void SaveMarker(TweakContext context, string path)
        {
            string root = WOTBO.Services.Registry.RegistryPaths.AppRoot;

            context.Registry.WriteValue(RegistryHive.CurrentUser, root, HashValue, HashOf(path), RegistryValueKind.String);
            context.Registry.WriteValue(RegistryHive.CurrentUser, root, SizeValue, (int)new FileInfo(path).Length, RegistryValueKind.DWord);
            context.Registry.WriteValue(RegistryHive.CurrentUser, root, PrefixValue, PrefixHash(path), RegistryValueKind.String);
        }

        private static string HashOf(string path)
        {
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(path))
            {
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", string.Empty);
            }
        }

        private static string PrefixHash(string path)
        {
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(path))
            {
                int size = (int)Math.Min(stream.Length, PrefixBytes);
                var buffer = new byte[size];
                stream.Read(buffer, 0, size);
                return BitConverter.ToString(sha.ComputeHash(buffer)).Replace("-", string.Empty);
            }
        }
        #endregion
    }
}
