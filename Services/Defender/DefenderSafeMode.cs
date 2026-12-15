using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using WOTBO.App;
using WOTBO.App.Logging;

namespace WOTBO.Services.Defender
{
    /// <summary>
    /// Автоматический безопасный режим: задача SYSTEM на старте, метка
    /// <c>safeboot</c> в BCD и сторож, который снимает метку, если стадия
    /// не завершилась. Нужен там, где Tamper Protection не даёт остановить
    /// <c>WinDefend</c> из обычного режима.
    /// </summary>
    internal static class DefenderSafeMode
    {
        private const string LogCategory = "Defender";
        private const string StageTask = @"\WOTBO\DefenderStage";
        private const string WatchdogTask = @"\WOTBO\DefenderWatchdog";
        private const string FinalizeTask = @"\WOTBO\DefenderFinalize";

        public static bool Prepare(IAppLogger log)
        {
            return Prepare(log, DefenderEngine.PhaseApply);
        }

        public static bool Prepare(IAppLogger log, string phase)
        {
            if (!DefenderEngine.EnsurePayload(log))
            {
                return false;
            }

            // Основной триггер в safe mode: одноразовая служба из SafeBoot\Minimal.
            if (!DefenderServiceControl.Install(log, phase))
            {
                log.Error(LogCategory, "служба безопасного режима не установлена — подготовка отменена");
                Abort(log);
                return false;
            }

            bool created = CreateTask(log, StageTask, DefenderPaths.StageRunner, null)
                && CreateTask(log, WatchdogTask, DefenderPaths.WatchdogRunner, "0005:00");

            if (!created)
            {
                Abort(log);
                return false;
            }

            if (!WriteUndoBat(log))
            {
                log.Error(LogCategory, "аварийный WOTBO-UNDO-SAFE-MODE.bat не записан — подготовка отменена");
                Abort(log);
                return false;
            }

            if (!WriteDesktopHelpers(log, phase))
            {
                log.Error(LogCategory, "помощники рабочего стола не записаны — подготовка отменена");
                Abort(log);
                return false;
            }

            if (!SetUserinitHook(log))
            {
                log.Error(LogCategory, "резервный хук Userinit не установлен — подготовка отменена");
                Abort(log);
                return false;
            }

            SetRunOnce(log);

            if (!Run(log, "bcdedit.exe", "/set {current} safeboot minimal"))
            {
                log.Error(LogCategory, "не удалось включить безопасный режим (bcdedit)");
                Abort(log);
                return false;
            }

            log.Info(LogCategory, "безопасный режим подготовлен, задачи WOTBO\\DefenderStage созданы");
            return true;
        }

        /// <summary>Отменить подготовку безопасного режима без перезагрузки.</summary>
        public static void Abort(IAppLogger log)
        {
            DeleteTask(log, StageTask);
            DeleteTask(log, WatchdogTask);
            DeleteTask(log, FinalizeTask);
            DefenderServiceControl.Remove(log);
            RestoreUserinitHook(log);
            RemoveDesktopHelpers(log);
            RemoveRunOnce(log);
            Run(log, "bcdedit.exe", "/deletevalue {current} safeboot");
            WriteState("aborted", "ok", "safe mode cancelled");
            log.Info(LogCategory, "безопасный режим отменён");
        }

        public static void RebootNow(IAppLogger log, int seconds)
        {
            Run(
                log,
                "shutdown.exe",
                string.Format(
                    CultureInfo.InvariantCulture,
                    "/r /t {0} /f /c \"WOTBO: {1}\"",
                    seconds,
                    "restarting to continue Defender changes"));
        }

        public static bool IsArmed
        {
            get
            {
                return DefenderEngine.IsArmedPending()
                    && File.Exists(DefenderPaths.StageRunner);
            }
        }

        private static bool CreateTask(
            IAppLogger log, string name, string runner, string delay)
        {
            string arguments = string.Format(
                CultureInfo.InvariantCulture,
                "/create /tn \"{0}\" /tr \"{1}\" /sc onstart /ru SYSTEM /f",
                name,
                runner);

            if (!string.IsNullOrEmpty(delay))
            {
                arguments += " /delay " + delay;
            }

            if (!Run(log, "schtasks.exe", arguments))
            {
                log.Error(LogCategory, "не удалось создать задачу " + name);
                return false;
            }

            return true;
        }

        private static void DeleteTask(IAppLogger log, string name)
        {
            Run(log, "schtasks.exe", "/delete /tn \"" + name + "\" /f");
        }

        private const string WinlogonKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon";
        private const string UserinitValue = "Userinit";
        private const string RunOnceKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\RunOnce";
        private const string RunOnceValue = "WotboDefenderStage";

        private static void SetRunOnce(IAppLogger log)
        {
            try
            {
                using (Microsoft.Win32.RegistryKey key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                    RunOnceKey, true))
                {
                    if (key == null)
                    {
                        log.Warn(LogCategory, "ветка RunOnce недоступна");
                        return;
                    }

                    key.SetValue(
                        RunOnceValue,
                        "cmd.exe /c \"" + DefenderPaths.ProgressScript + "\"",
                        Microsoft.Win32.RegistryValueKind.String);
                }

                log.Info(LogCategory, "RunOnce-помощник добавлен");
            }
            catch (Exception exception)
            {
                log.Warn(LogCategory, "не удалось добавить RunOnce: " + exception.Message);
            }
        }

        /// <summary>
        /// Резервный запуск в safe mode: Winlogon\Userinit выполняется при
        /// любом входе, даже если планировщик или служба не сработали.
        /// </summary>
        private static bool SetUserinitHook(IAppLogger log)
        {
            try
            {
                string runner = DefenderPaths.LoginRunner;
                if (!File.Exists(runner))
                {
                    log.Error(LogCategory, "раннер Userinit не найден: " + runner);
                    return false;
                }

                using (Microsoft.Win32.RegistryKey key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                    WinlogonKey, true))
                {
                    if (key == null)
                    {
                        log.Error(LogCategory, "ветка Winlogon недоступна");
                        return false;
                    }

                    string current = Convert.ToString(key.GetValue(UserinitValue));
                    if (string.IsNullOrWhiteSpace(current))
                    {
                        log.Error(LogCategory, "значение Userinit пустое");
                        return false;
                    }

                    if (current.IndexOf(runner, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return true;
                    }

                    string originalFile = Path.Combine(DefenderPaths.Root, "userinit-original.txt");
                    File.WriteAllText(originalFile, current, Encoding.Default);

                    string updated = current.TrimEnd();
                    if (!updated.EndsWith(",", StringComparison.Ordinal))
                    {
                        updated += ",";
                    }

                    updated += runner;
                    key.SetValue(UserinitValue, updated, Microsoft.Win32.RegistryValueKind.String);
                }

                log.Info(LogCategory, "хук Winlogon\\Userinit установлен");
                return true;
            }
            catch (Exception exception)
            {
                log.Error(LogCategory, "не удалось установить хук Userinit", exception);
                return false;
            }
        }

        private static void RestoreUserinitHook(IAppLogger log)
        {
            try
            {
                using (Microsoft.Win32.RegistryKey key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                    WinlogonKey, true))
                {
                    if (key == null)
                    {
                        return;
                    }

                    string originalFile = Path.Combine(DefenderPaths.Root, "userinit-original.txt");
                    if (File.Exists(originalFile))
                    {
                        string original = File.ReadAllText(originalFile);
                        if (!string.IsNullOrWhiteSpace(original))
                        {
                            key.SetValue(UserinitValue, original.Trim(), Microsoft.Win32.RegistryValueKind.String);
                        }

                        File.Delete(originalFile);
                        log.Info(LogCategory, "хук Userinit восстановлен из резервной копии");
                        return;
                    }

                    string current = Convert.ToString(key.GetValue(UserinitValue));
                    string runner = DefenderPaths.LoginRunner;
                    if (!string.IsNullOrEmpty(current) && current.IndexOf(runner, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        string cleaned = current.Replace("," + runner, string.Empty).Replace(runner, string.Empty);
                        key.SetValue(UserinitValue, cleaned, Microsoft.Win32.RegistryValueKind.String);
                        log.Info(LogCategory, "хук Userinit удалён");
                    }
                }
            }
            catch (Exception exception)
            {
                log.Warn(LogCategory, "не удалось восстановить Userinit: " + exception.Message);
            }
        }

        private static void RemoveRunOnce(IAppLogger log)
        {
            try
            {
                using (Microsoft.Win32.RegistryKey key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                    RunOnceKey, true))
                {
                    if (key != null)
                    {
                        key.DeleteValue(RunOnceValue, false);
                    }
                }
            }
            catch (Exception exception)
            {
                log.Warn(LogCategory, "не удалось убрать RunOnce: " + exception.Message);
            }
        }

        private static bool WriteDesktopHelpers(IAppLogger log, string phase)
        {
            try
            {
                WriteDesktopScript(
                    DefenderPaths.DesktopApplyScript,
                    DefenderPaths.StageVisibleRunner,
                    "WOTBO: disabling Windows Defender");
                WriteDesktopScript(
                    DefenderPaths.DesktopRestoreScript,
                    DefenderPaths.RestoreVisibleRunner,
                    "WOTBO: restoring Windows Defender");

                var undo = new StringBuilder();
                undo.AppendLine("@echo off");
                undo.AppendLine("title WOTBO: undo safe mode");
                undo.AppendLine("bcdedit /deletevalue {current} safeboot");
                undo.AppendLine("shutdown /r /t 5 /f");
                File.WriteAllText(DefenderPaths.DesktopUndoSafeMode, undo.ToString(), Encoding.Default);

                File.WriteAllText(
                    DefenderPaths.ProgressScript,
                    BuildProgressScript(phase),
                    Encoding.GetEncoding(866));

                log.Info(LogCategory, "ярлыки безопасного режима созданы на рабочем столе");
                return true;
            }
            catch (Exception exception)
            {
                log.Error(LogCategory, "не удалось создать ярлыки: " + exception.Message, exception);
                return false;
            }
        }

        /// <summary>
        /// Окно прогресса для безопасного режима: показывает хвост лога стадии
        /// и закрывается, когда движок запишет результат в state.ini.
        /// </summary>
        private static string BuildProgressScript(string phase)
        {
            bool restore = string.Equals(phase, DefenderEngine.PhaseRestore, StringComparison.OrdinalIgnoreCase);
            string action = restore
                ? "восстанавливаем Windows Defender в безопасном режиме"
                : "отключаем Windows Defender в безопасном режиме";

            var text = new StringBuilder();
            text.AppendLine("@echo off");
            // Консоль переводим в 866: файл записан в этой кодировке,
            // иначе на нерусской Windows кириллица рассыпается.
            text.AppendLine("chcp 866 >nul");
            text.AppendLine("setlocal enabledelayedexpansion");
            text.AppendLine("title WOTBO: Windows Defender (safe mode)");
            text.AppendLine("mode con: cols=96 lines=26");
            text.AppendLine("color 0F");
            text.AppendLine("set \"LOG=%WINDIR%\\Temp\\wotbo-defender-stage.log\"");
            text.AppendLine("set \"STATE=" + DefenderPaths.StateFile + "\"");
            text.AppendLine("set /a ticks=0");
            text.AppendLine(":loop");
            text.AppendLine("set /a ticks+=1");
            text.AppendLine("if !ticks! gtr 400 goto timeout");
            text.AppendLine("cls");
            text.AppendLine("echo.");
            text.AppendLine("echo   WOTBO: " + action);
            text.AppendLine("echo   Не выключайте компьютер.");
            text.AppendLine("echo   Лог: %LOG%");
            text.AppendLine("echo   ------------------------------------------------------------");
            text.AppendLine("powershell -NoProfile -ExecutionPolicy Bypass -Command \"$p='%LOG%'; if (Test-Path -LiteralPath $p) { Get-Content -LiteralPath $p -Tail 10 } else { 'Лог ещё не создан, ждём...' }\"");
            text.AppendLine("echo   ------------------------------------------------------------");
            text.AppendLine("echo.");
            text.AppendLine("if not exist \"%STATE%\" goto wait");
            text.AppendLine("findstr /c:\"result=\" \"%STATE%\" >nul || goto wait");
            text.AppendLine("echo   Готово. Нажмите любую клавишу, чтобы закрыть окно.");
            text.AppendLine("pause >nul");
            text.AppendLine("exit /b 0");
            text.AppendLine(":wait");
            text.AppendLine("timeout /t 3 /nobreak >nul");
            text.AppendLine("goto loop");
            text.AppendLine(":timeout");
            text.AppendLine("echo   Время ожидания истекло. Нажмите любую клавишу.");
            text.AppendLine("pause >nul");
            return text.ToString();
        }

        private static void WriteDesktopScript(string path, string runner, string title)
        {
            var text = new StringBuilder();
            text.AppendLine("@echo off");
            text.AppendLine("title " + title);
            text.AppendLine("echo " + title);
            text.AppendLine("call \"" + runner + "\"");
            text.AppendLine("echo.");
            text.AppendLine("echo Log: %WINDIR%\\Temp\\wotbo-defender.log");
            text.AppendLine("pause");
            File.WriteAllText(path, text.ToString(), Encoding.Default);
        }

        private static void RemoveDesktopHelpers(IAppLogger log)
        {
            foreach (string path in new[]
            {
                DefenderPaths.DesktopApplyScript,
                DefenderPaths.DesktopRestoreScript,
                DefenderPaths.DesktopUndoSafeMode,
                DefenderPaths.UndoBat,
            })
            {
                try
                {
                    if (File.Exists(path))
                    {
                        File.Delete(path);
                    }
                }
                catch (Exception exception)
                {
                    log.Warn(LogCategory, "не удалось удалить " + path + ": " + exception.Message);
                }
            }
        }

        /// <summary>
        /// Удалить аварийный bat, если безопасный режим не взведён.
        /// Вызывается при старте и перед подготовкой движка.
        /// </summary>
        public static void CleanupStaleUndoBat(IAppLogger log)
        {
            if (IsArmed)
            {
                return;
            }

            try
            {
                if (File.Exists(DefenderPaths.UndoBat))
                {
                    File.Delete(DefenderPaths.UndoBat);
                    log.Info(LogCategory, "старый WOTBO-UNDO-SAFE-MODE.bat удалён");
                }
            }
            catch (Exception exception)
            {
                log.Warn(LogCategory, "не удалось удалить старый undo bat: " + exception.Message);
            }
        }

        private static bool WriteUndoBat(IAppLogger log)
        {
            try
            {
                var text = new StringBuilder();
                text.AppendLine("@echo off");
                text.AppendLine("bcdedit /deletevalue {current} safeboot");
                text.AppendLine("shutdown /r /t 5 /f");
                File.WriteAllText(DefenderPaths.UndoBat, text.ToString(), Encoding.Default);
                return true;
            }
            catch (Exception exception)
            {
                log.Error(LogCategory, "не удалось записать аварийный bat: " + exception.Message, exception);
                return false;
            }
        }

        private static void WriteState(string stage, string result, string message)
        {
            try
            {
                string[] lines =
                {
                    "stage=" + stage,
                    "result=" + result,
                    "message=" + message,
                    "mode=safemode",
                    "phase=abort",
                    "updated=" + DateTime.Now.ToString("o", CultureInfo.InvariantCulture),
                };
                File.WriteAllLines(DefenderPaths.StateFile, lines, Encoding.ASCII);
            }
            catch
            {
            }
        }

        private static bool Run(IAppLogger log, string fileName, string arguments)
        {
            try
            {
                log.Debug(LogCategory, "[cmd] " + fileName + " " + arguments);

                var startInfo = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = arguments,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                };

                using (var process = new Process { StartInfo = startInfo })
                {
                    process.Start();
                    System.Threading.Tasks.Task<string> outTask = process.StandardOutput.ReadToEndAsync();
                    System.Threading.Tasks.Task<string> errTask = process.StandardError.ReadToEndAsync();
                    bool exited = process.WaitForExit(30000);
                    if (!exited)
                    {
                        log.Warn(LogCategory, "команда не ответила за 30 с, завершаем: " + fileName);
                        try
                        {
                            process.Kill();
                        }
                        catch
                        {
                        }
                    }

                    string output = outTask.IsCompleted ? outTask.Result : string.Empty;
                    string error = errTask.IsCompleted ? errTask.Result : string.Empty;

                    if (!string.IsNullOrWhiteSpace(output))
                    {
                        log.Debug(LogCategory, "[out] " + output.Trim());
                    }

                    if (!string.IsNullOrWhiteSpace(error))
                    {
                        log.Warn(LogCategory, "[err] " + error.Trim());
                    }

                    return exited && process.ExitCode == 0;
                }
            }
            catch (Exception exception)
            {
                log.Error(LogCategory, "команда не выполнена: " + fileName, exception);
                return false;
            }
        }
    }
}
