using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using WOTBO.App;
using WOTBO.App.Logging;
using WOTBO.Services.Processes;

using System.ServiceProcess;

namespace WOTBO.Services.Defender
{
    /// <summary>
    /// Сервис-помощник для безопасного режима.
    ///
    /// Планировщик задач в safe mode задачи не запускает, поэтому движок
    /// отключателя должен стартовать как служба: сервисы из
    /// <c>SafeBoot\Minimal</c> в safe mode запускает сам SCM, под SYSTEM.
    /// Только SYSTEM может писать защищённые ключи служб Defender.
    ///
    /// Сервис одноразовый: выполняет движок и удаляет себя.
    /// </summary>
    internal sealed class DefenderServiceHost : System.ServiceProcess.ServiceBase
    {
        public const string ServiceId = "WotboDefender";
        public const string ServiceArgument = "--defender-service";

        public DefenderServiceHost()
        {
            ServiceName = ServiceId;
            CanStop = true;
            CanShutdown = false;
            AutoLog = false;
        }

        /// <summary>Точка входа, когда exe запущен как служба.</summary>
        public static void RunAsService()
        {
            System.ServiceProcess.ServiceBase.Run(new DefenderServiceHost());
        }

        protected override void OnStart(string[] args)
        {
            Task.Run(new Action(Execute));
        }

        private void Execute()
        {
            IAppLogger log = null;

            try
            {
                log = new AppLogger(Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                    "Temp",
                    "wotbo-defender-service.log"));

                log.Info("DefenderService", "служба запущена");

                string phase = DefenderServiceControl.ReadPhase();
                bool safeMode = DefenderStatus.IsSafeModeBoot();
                if (!safeMode
                    && !string.Equals(phase, DefenderEngine.PhaseRestore, StringComparison.OrdinalIgnoreCase))
                {
                    log.Warn("DefenderService", "обычная загрузка — служба удаляется без действий");
                    DefenderServiceControl.Remove(log);
                    Stop();
                    return;
                }

                log.Info("DefenderService", "фаза: " + phase + " safeMode=" + safeMode);

                var processes = new ProcessService(log);
                DefenderRunResult result = DefenderEngine.Run(
                    processes, log, phase, safeMode, 30 * 60 * 1000);

                log.Info(
                    "DefenderService",
                    result == null
                        ? "движок не вернул результат"
                        : ("stage=" + result.Stage + " result=" + result.Result + " " + result.Message));
            }
            catch (Exception exception)
            {
                if (log != null)
                {
                    log.Error("DefenderService", "сбой службы", exception);
                }
            }
            finally
            {
                try
                {
                    DefenderServiceControl.Remove(null);
                }
                catch
                {
                }

                try
                {
                    Stop();
                }
                catch
                {
                }
            }
        }
    }

    /// <summary>Регистрация одноразовой службы безопасного режима.</summary>
    internal static class DefenderServiceControl
    {
        private const string LogCategory = "DefenderService";
        private const string SafeBootRoot = @"SYSTEM\CurrentControlSet\Control\SafeBoot";

        public static bool Install(IAppLogger log, string phase)
        {
            return InstallCore(log, phase, true, "auto");
        }

        /// <summary>
        /// Временная служба SYSTEM для восстановления в обычном режиме:
        /// не добавляется в SafeBoot и не стартует сама при загрузке.
        /// </summary>
        public static bool InstallRestoreHelper(IAppLogger log)
        {
            return InstallCore(log, DefenderEngine.PhaseRestore, false, "demand");
        }

        private static bool InstallCore(IAppLogger log, string phase, bool safeBootEntries, string startMode)
        {
            try
            {
                Directory.CreateDirectory(DefenderPaths.Root);

                // Берём сборку WOTBO, а не EntryAssembly: твик может
                // вызываться из внешнего процесса (диагностика), и служба
                // должна запускать именно WOTBO.exe.
                string source = typeof(DefenderServiceControl).Assembly.Location;
                if (string.IsNullOrEmpty(source))
                {
                    source = Application_ExecutablePath();
                }

                if (ServiceExists())
                {
                    Run(log, "sc.exe", "stop " + DefenderServiceHost.ServiceId, false);
                    Run(log, "sc.exe", "delete " + DefenderServiceHost.ServiceId, false);
                    for (int i = 0; i < 25 && ServiceExists(); i++)
                    {
                        System.Threading.Thread.Sleep(200);
                    }
                }

                if (string.Equals(source, DefenderPaths.ServiceExe, StringComparison.OrdinalIgnoreCase))
                {
                    // Same path: keep the current file.
                }
                else
                {
                    File.Copy(source, DefenderPaths.ServiceExe, true);
                }

                File.WriteAllText(DefenderPaths.ServicePhaseFile, phase + Environment.NewLine, Encoding.ASCII);
                File.WriteAllText(DefenderPaths.AppPathFile, source, Encoding.Default);

                if (!Run(
                    log,
                    "sc.exe",
                    "create " + DefenderServiceHost.ServiceId
                    + " binPath= \"\\\"" + DefenderPaths.ServiceExe + "\\\" "
                    + DefenderServiceHost.ServiceArgument + "\""
                    + " type= own start= " + startMode + " obj= LocalSystem"
                    + " DisplayName= \"WOTBO Defender helper\""))
                {
                    log.Error(LogCategory, "sc create службы безопасного режима завершился ошибкой", null);
                    return false;
                }

                if (safeBootEntries)
                {
                    AddSafeBootEntry("Minimal");
                    AddSafeBootEntry("Network");
                }

                log.Info(LogCategory, "SYSTEM-служба установлена, фаза " + phase);
                return true;
            }
            catch (Exception exception)
            {
                log.Error(LogCategory, "не удалось установить службу", exception);
                return false;
            }
        }

        public static bool StartService(IAppLogger log)
        {
            return Run(log, "sc.exe", "start " + DefenderServiceHost.ServiceId);
        }

        public static bool ServiceExists()
        {
            try
            {
                using (var controller = new ServiceController(DefenderServiceHost.ServiceId))
                {
                    ServiceControllerStatus status = controller.Status;
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        public static void Remove(IAppLogger log)
        {
            if (ServiceExists())
            {
                Run(log, "sc.exe", "stop " + DefenderServiceHost.ServiceId, false);
                Run(log, "sc.exe", "delete " + DefenderServiceHost.ServiceId, false);
            }

            RemoveSafeBootEntry("Minimal");
            RemoveSafeBootEntry("Network");

            try
            {
                if (File.Exists(DefenderPaths.ServicePhaseFile))
                {
                    File.Delete(DefenderPaths.ServicePhaseFile);
                }
            }
            catch
            {
            }

            try
            {
                if (File.Exists(DefenderPaths.ServiceExe))
                {
                    File.Delete(DefenderPaths.ServiceExe);
                }
            }
            catch
            {
            }

            try
            {
                if (File.Exists(DefenderPaths.AppPathFile))
                {
                    File.Delete(DefenderPaths.AppPathFile);
                }
            }
            catch
            {
            }
        }

        public static string ReadPhase()
        {
            try
            {
                if (File.Exists(DefenderPaths.ServicePhaseFile))
                {
                    string phase = File.ReadAllText(DefenderPaths.ServicePhaseFile).Trim();
                    if (phase.Length > 0)
                    {
                        return phase;
                    }
                }
            }
            catch
            {
            }

            return DefenderEngine.PhaseApply;
        }

        private static void AddSafeBootEntry(string group)
        {
            string path = SafeBootRoot + "\\" + group + "\\" + DefenderServiceHost.ServiceId;
            using (Microsoft.Win32.RegistryKey key = Microsoft.Win32.Registry.LocalMachine.CreateSubKey(path))
            {
                if (key != null)
                {
                    key.SetValue(string.Empty, DefenderServiceHost.ServiceId);
                }
            }
        }

        private static void RemoveSafeBootEntry(string group)
        {
            try
            {
                Microsoft.Win32.Registry.LocalMachine.DeleteSubKeyTree(
                    SafeBootRoot + "\\" + group + "\\" + DefenderServiceHost.ServiceId,
                    false);
            }
            catch
            {
            }
        }

        private static string Application_ExecutablePath()
        {
            return Process.GetCurrentProcess().MainModule.FileName;
        }

        private static bool Run(IAppLogger log, string fileName, string arguments, bool logFailure = true)
        {
            try
            {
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
                    Task<string> outputTask = process.StandardOutput.ReadToEndAsync();
                    Task<string> errorTask = process.StandardError.ReadToEndAsync();
                    bool exited = process.WaitForExit(30000);
                    if (!exited)
                    {
                        try { process.Kill(); } catch { }
                    }

                    string output = outputTask.IsCompleted ? outputTask.Result : string.Empty;
                    string error = errorTask.IsCompleted ? errorTask.Result : string.Empty;

                    if (log != null)
                    {
                        log.Debug(LogCategory, "[cmd] " + fileName + " " + arguments);
                        if (!string.IsNullOrWhiteSpace(output))
                        {
                            log.Debug(LogCategory, "[out] " + output.Trim());
                        }
                        if (!string.IsNullOrWhiteSpace(error))
                        {
                            log.Warn(LogCategory, "[err] " + error.Trim());
                        }
                    }

                    if (!exited)
                    {
                        return false;
                    }

                    int code = process.ExitCode;
                    if (code != 0 && logFailure && log != null)
                    {
                        log.Warn(LogCategory, "команда завершилась с кодом " + code + ": " + fileName + " " + arguments);
                    }

                    return code == 0;
                }
            }
            catch (Exception exception)
            {
                if (logFailure && log != null)
                {
                    log.Warn(LogCategory, "команда не выполнена: " + fileName + " :: " + exception.Message);
                }

                return false;
            }
        }
    }
}
