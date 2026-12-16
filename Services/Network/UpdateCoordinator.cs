using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using WOTBO.App.Logging;
using WOTBO.Services.Network;

namespace WOTBO.Services.Network
{
    /// <summary>Проверка и установка обновления WOTBO.</summary>
    public sealed class UpdateCoordinator
    {
        private const string Category = "Update";

        private const string UpdateUrl = "https://raw.githubusercontent.com/oixro/WOTBO/main/WOTBO.exe";

        /// <summary>SHA-256 скачанного exe. Публикуется вместе с релизом.</summary>
        private const string HashUrl = "https://raw.githubusercontent.com/oixro/WOTBO/main/WOTBO.exe.sha256";

        /// <summary>Страница, с которой можно скачать новую версию руками.</summary>
        public const string ManualDownloadUrl = "https://github.com/oixro/WOTBO";

        private readonly IGitHubUpdateService _updates;
        private readonly INetworkService _network;
        private readonly IAppLogger _log;

        public UpdateCoordinator(
            IGitHubUpdateService updates,
            INetworkService network,
            IAppLogger log)
        {
            _updates = updates ?? throw new ArgumentNullException(nameof(updates));
            _network = network ?? throw new ArgumentNullException(nameof(network));
            _log = log ?? throw new ArgumentNullException(nameof(log));
        }

        public Task<UpdateInfo> CheckAsync(string localVersion)
        {
            return _updates.CheckAsync(localVersion);
        }

        /// <summary>
        /// Скачать и запустить установку. Загрузка идёт в фоне; перед
        /// установкой проверяется SHA-256 скачанного exe по опубликованному
        /// хешу. Без проверки обновление не запускается.
        /// </summary>
        public async Task InstallAsync(UpdateInfo update, string exename, string exepath, string contexpath)
        {
            if (update == null) throw new ArgumentNullException(nameof(update));

            string updateDir = Path.Combine(
                Path.GetTempPath(),
                "wotbo-update-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(updateDir);
            string newPath = Path.Combine(updateDir, "new.exe");

            try
            {
                string expectedHash = await Task.Run(() => DownloadExpectedHash());
                await Task.Run(() => DownloadNewVersion(newPath, expectedHash));

                await InstallPreparedAsync(
                    newPath,
                    update.ChangeLog ?? string.Empty,
                    exename,
                    exepath,
                    contexpath);
            }
            catch
            {
                TryDeleteDirectory(updateDir);
                throw;
            }
        }

        /// <summary>
        /// Заменить текущий exe уже подготовленным файлом (публичное или
        /// beta-обновление) и перезапустить WOTBO. Установка идёт из
        /// уникальной папки в %TEMP% отдельным PowerShell-скриптом:
        /// он ждёт выхода родителя, закрывает оставшиеся процессы WOTBO,
        /// копирует exe, проверяет SHA-256 и при ошибке возвращает .bak.
        /// </summary>
        public Task InstallPreparedAsync(
            string newExePath,
            string changeLog,
            string exename,
            string exepath,
            string contexpath)
        {
            if (string.IsNullOrWhiteSpace(newExePath))
            {
                throw new ArgumentException("Путь к подготовленному exe пуст.", nameof(newExePath));
            }

            string preparedPath = Path.GetFullPath(newExePath);
            if (!File.Exists(preparedPath))
            {
                throw new FileNotFoundException("Нет подготовленного exe для установки.", preparedPath);
            }

            string tempRoot = Path.GetFullPath(Path.GetTempPath());
            string preparedDirectory = Path.GetDirectoryName(preparedPath) ?? tempRoot;
            string fullPreparedDirectory = Path.GetFullPath(preparedDirectory);
            bool inUpdateDirectory = UpdateInstallScript.IsUpdateTempDirectory(fullPreparedDirectory, tempRoot);

            string updateDir = inUpdateDirectory
                ? fullPreparedDirectory
                : Path.Combine(tempRoot, "wotbo-update-" + Guid.NewGuid().ToString("N"));
            string stagedPath = preparedPath;
            bool createdStaging = !inUpdateDirectory;

            try
            {
                if (createdStaging)
                {
                    Directory.CreateDirectory(updateDir);
                    stagedPath = Path.Combine(updateDir, "new.exe");
                    File.Copy(preparedPath, stagedPath, true);
                }

                string targetPath = Path.GetFullPath(exepath);
                string expectedHash = ComputeSha256(stagedPath).ToLowerInvariant();
                string scriptPath = Path.Combine(updateDir, "update.ps1");
                string errorPath = Path.Combine(updateDir, "error.txt");
                string changePath = Path.Combine(updateDir, "change.txt");
                bool hasChangeLog = changeLog != null;

                if (hasChangeLog)
                {
                    File.WriteAllText(changePath, changeLog, new UTF8Encoding(false));
                }

                int parentPid = Process.GetCurrentProcess().Id;
                string script = UpdateInstallScript.Build(new UpdateInstallScriptOptions
                {
                    TargetPath = targetPath,
                    NewPath = stagedPath,
                    ExpectedHash = expectedHash,
                    ErrorPath = errorPath,
                    UpdateDir = updateDir,
                    ChangePath = changePath,
                    HasChangeLog = hasChangeLog,
                    ContextPath = contexpath,
                    ParentPid = parentPid,
                });

                UpdateInstallScript.WriteScript(scriptPath, script);

                Process.Start(new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \""
                        + scriptPath + "\"",
                    WorkingDirectory = updateDir,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                });
            }
            catch (Exception exception)
            {
                _log.Error(Category, "не удалось запустить обновление", exception);
                TryDeleteDirectory(updateDir);
                throw new InvalidOperationException(
                    "Не удалось запустить установку обновления.",
                    exception);
            }

            return Task.CompletedTask;
        }

        private string DownloadExpectedHash()
        {
            string text;
            try
            {
                text = _network.DownloadString(HashUrl);
            }
            catch (Exception exception)
            {
                _log.Error(Category, "не удалось получить SHA-256 обновления", exception);
                throw new InvalidDataException(
                    "Не удалось получить SHA-256 обновления. Автообновление остановлено.",
                    exception);
            }

            string[] parts = (text ?? string.Empty).Trim().TrimStart('\uFEFF').Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            string hash = parts.Length > 0 ? parts[0].Trim() : string.Empty;
            if (hash.Length != 64 || !IsHex(hash))
            {
                throw new InvalidDataException("Опубликованный SHA-256 обновления имеет неверный формат.");
            }

            return hash;
        }

        /// <summary>
        /// Скачивает новый exe в уникальную временную папку и сверяет SHA-256.
        /// Без хеша файл не принимается: иначе вместо exe мог оказаться HTML
        /// от прокси или captive portal.
        /// </summary>
        private void DownloadNewVersion(string destinationPath, string expectedHash)
        {
            _log.Info(Category, "скачиваем новую: " + UpdateUrl);
            _network.DownloadFile(UpdateUrl, destinationPath);

            if (!LooksLikeExecutable(destinationPath))
            {
                TryDelete(destinationPath);
                throw new InvalidDataException("скачанный файл не похож на WOTBO.exe");
            }

            string actualHash = ComputeSha256(destinationPath);
            if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
            {
                TryDelete(destinationPath);
                _log.Error(
                    Category,
                    "SHA-256 не совпал: ожидался " + expectedHash + ", получен " + actualHash,
                    null);
                throw new InvalidDataException("SHA-256 скачанного обновления не совпал с опубликованным.");
            }

            _log.Info(Category, "SHA-256 обновления подтверждён: " + actualHash);
        }

        private static string ComputeSha256(string path)
        {
            using (var sha = SHA256.Create())
            using (FileStream stream = File.OpenRead(path))
            {
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", string.Empty);
            }
        }

        private static bool IsHex(string text)
        {
            foreach (char c in text)
            {
                bool hex = (c >= '0' && c <= '9')
                    || (c >= 'a' && c <= 'f')
                    || (c >= 'A' && c <= 'F');
                if (!hex)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>PE-файл начинается с «MZ»; плюс отсекаем заведомо короткие ответы.</summary>
        private static bool LooksLikeExecutable(string path)
        {
            try
            {
                var file = new FileInfo(path);
                if (!file.Exists || file.Length < 100 * 1024) return false;

                using (FileStream stream = File.OpenRead(path))
                {
                    return stream.ReadByte() == 'M' && stream.ReadByte() == 'Z';
                }
            }
            catch
            {
                return false;
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch
            {
                // мусорный файл не должен мешать сообщить об ошибке
            }
        }

        private static void TryDeleteDirectory(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && Directory.Exists(path))
                {
                    Directory.Delete(path, true);
                }
            }
            catch
            {
            }
        }
    }
}
