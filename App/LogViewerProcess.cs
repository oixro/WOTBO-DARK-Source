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

            if (TrySignalExisting())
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
                SignalActivate();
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
                                            form.BeginInvoke((Action)form.ActivateFromSignal);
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

        private static bool TrySignalExisting()
        {
            int pid = FindViewerProcessId();
            if (pid <= 0)
            {
                return false;
            }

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
                return false;
            }
        }

        private static void SignalActivate()
        {
            try
            {
                using (EventWaitHandle activate = EventWaitHandle.OpenExisting(ActivateEventName))
                {
                    activate.Set();
                }
            }
            catch
            {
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
