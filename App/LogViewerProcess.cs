using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using WOTBO.App.Logging;
using WOTBO.Services.Logging;
using WOTBO.UI;

namespace WOTBO.App
{
    /// <summary>
    /// Отдельный процесс окна журнала (вариант того же WOTBO.exe с ключом
    /// <c>--log-viewer</c>). Журнал живёт независимо от главного окна:
    /// WOTBO можно закрыть и открыть снова, окно останется на месте.
    /// </summary>
    public static class LogViewerProcess
    {
        private const string MutexName = @"Global\WOTBO_LogViewer_SingleInstance";
        private const string ActivateEventName = @"Global\WOTBO_LogViewer_Activate";
        private const string ThemeEventName = @"Global\WOTBO_ThemeChanged";

        /// <summary>Открыть журнал из основного WOTBO: поднять существующий или запустить новый процесс.</summary>
        public static void Launch(string logFilePath)
        {
            string path = string.IsNullOrEmpty(logFilePath) ? AppPaths.LogFilePath : logFilePath;

            if (TrySignalExisting(path))
            {
                Log.Debug("UI", "окно журнала уже открыто — активирую");
                return;
            }

            try
            {
                string exePath = Application.ExecutablePath;
                Log.Debug("UI", "запуск отдельного процесса журнала");
                Process process = Process.Start(new ProcessStartInfo
                {
                    FileName = exePath,
                    Arguments = LogViewerArguments.BuildArguments(path),
                    UseShellExecute = false,
                    WorkingDirectory = AppContext.BaseDirectory,
                });

                if (process != null)
                {
                    try
                    {
                        NativeMethods.AllowSetForegroundWindow(process.Id);
                    }
                    catch
                    {
                    }
                }
            }
            catch (Exception exception)
            {
                Log.Error("UI", "не удалось открыть окно журнала", exception);
            }
        }

        /// <summary>Точка входа режима <c>--log-viewer</c>.</summary>
        public static void Run(string logFilePath)
        {
            string path = string.IsNullOrEmpty(logFilePath) ? AppPaths.LogFilePath : logFilePath;
            Log.Initialize(new NullAppLogger());

            Mutex mutex = null;
            bool owned;
            try
            {
                mutex = new Mutex(false, MutexName);
                try
                {
                    owned = mutex.WaitOne(0, false);
                }
                catch (AbandonedMutexException)
                {
                    owned = true;
                }
            }
            catch (Exception)
            {
                // Не удалось создать глобальный мьютекс — всё равно показываем окно.
                owned = true;
            }

            if (!owned)
            {
                SignalOpenRequest(path);
                if (mutex != null)
                {
                    mutex.Dispose();
                }

                return;
            }

            EventWaitHandle activateEvent = null;
            EventWaitHandle themeEvent = null;
            try
            {
                activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
                themeEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ThemeEventName);
            }
            catch
            {
            }

            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                using (var form = new LogViewerForm(path))
                {
                    if (activateEvent == null || themeEvent == null)
                    {
                        Application.Run(form);
                    }
                    else
                    {
                        using (var stop = new ManualResetEvent(false))
                        {
                            var watcher = new Thread(delegate()
                            {
                                WaitHandle[] handles = { activateEvent, themeEvent, stop };
                                while (true)
                                {
                                    int index = WaitHandle.WaitAny(handles);
                                    if (index == 2)
                                    {
                                        return;
                                    }

                                    try
                                    {
                                        if (form.IsDisposed || !form.IsHandleCreated)
                                        {
                                            continue;
                                        }

                                        if (index == 0)
                                        {
                                            string requestedPath = TakeOpenRequestPath();
                                            form.BeginInvoke((Action)delegate
                                            {
                                                form.OpenFromSignal(requestedPath);
                                            });
                                        }
                                        else if (index == 1)
                                        {
                                            form.BeginInvoke((Action)form.ApplyThemeAnimated);
                                        }
                                    }
                                    catch
                                    {
                                    }
                                }
                            });
                            watcher.IsBackground = true;
                            watcher.Start();

                            try
                            {
                                Application.Run(form);
                            }
                            finally
                            {
                                stop.Set();
                            }
                        }
                    }
                }
            }
            finally
            {
                if (activateEvent != null)
                {
                    activateEvent.Dispose();
                }

                if (mutex != null)
                {
                    if (owned)
                    {
                        try
                        {
                            mutex.ReleaseMutex();
                        }
                        catch
                        {
                        }
                    }

                    mutex.Dispose();
                }
            }
        }

        private static bool TrySignalExisting(string logFilePath)
        {
            int pid = FindViewerProcessId();
            if (pid <= 0)
            {
                return false;
            }

            WriteOpenRequest(logFilePath);

            try
            {
                using (EventWaitHandle activate = EventWaitHandle.OpenExisting(ActivateEventName))
                {
                    try
                    {
                        NativeMethods.AllowSetForegroundWindow(pid);
                    }
                    catch
                    {
                    }

                    activate.Set();
                    return true;
                }
            }
            catch
            {
                DeleteOpenRequest();
                return false;
            }
        }

        private static void SignalOpenRequest(string logFilePath)
        {
            WriteOpenRequest(logFilePath);
            try
            {
                using (EventWaitHandle activate = EventWaitHandle.OpenExisting(ActivateEventName))
                {
                    activate.Set();
                }
            }
            catch
            {
                DeleteOpenRequest();
            }
        }

        private static string OpenRequestPath
        {
            get { return Path.Combine(AppPaths.Temp, "wotbo-log-viewer-open.txt"); }
        }

        /// <summary>
        /// Путь для уже открытого окна журнала: событие активации не умеет
        /// передавать строки, поэтому кладём путь в temp-файл до сигнала.
        /// </summary>
        private static void WriteOpenRequest(string logFilePath)
        {
            try
            {
                File.WriteAllText(OpenRequestPath, logFilePath ?? string.Empty);
            }
            catch
            {
            }
        }

        private static void DeleteOpenRequest()
        {
            try
            {
                if (File.Exists(OpenRequestPath))
                {
                    File.Delete(OpenRequestPath);
                }
            }
            catch
            {
            }
        }

        private static string TakeOpenRequestPath()
        {
            try
            {
                string file = OpenRequestPath;
                if (!File.Exists(file))
                {
                    return null;
                }

                string path = File.ReadAllText(file).Trim();
                File.Delete(file);
                return string.IsNullOrEmpty(path) ? null : path;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>Сообщить уже открытому окну журнала, что тема изменилась.</summary>
        public static void NotifyThemeChanged()
        {
            try
            {
                using (EventWaitHandle theme = EventWaitHandle.OpenExisting(ThemeEventName))
                {
                    theme.Set();
                }
            }
            catch
            {
            }
        }

        /// <summary>PID уже открытого окна журнала (по заголовку среди процессов WOTBO.exe).</summary>
        public static int FindViewerProcessId()
        {
            try
            {
                string processName = Path.GetFileNameWithoutExtension(Application.ExecutablePath);
                foreach (Process process in Process.GetProcessesByName(processName))
                {
                    try
                    {
                        if (string.Equals(
                            process.MainWindowTitle,
                            LogViewerArguments.WindowTitle,
                            StringComparison.Ordinal))
                        {
                            return process.Id;
                        }
                    }
                    catch
                    {
                    }
                    finally
                    {
                        process.Dispose();
                    }
                }
            }
            catch
            {
            }

            return -1;
        }
    }
}
