using System;
using System.Collections.Generic;
using System.Diagnostics;
using WOTBO.Services.Logging;

namespace WOTBO.App
{
    /// <summary>Снимок процесса для фильтрации экземпляров WOTBO.</summary>
    public sealed class ProcessSnapshot
    {
        public int Id;
        public string ProcessName;
        public string MainWindowTitle;
        public string CommandLine;
    }

    /// <summary>
    /// Запуск единственного главного экземпляра WOTBO без <c>taskkill /im</c>:
    /// чужие главные процессы закрываются по PID, окно журнала не трогается.
    /// </summary>
    public static class SingleInstanceCoordinator
    {
        private const string ProcessName = "WOTBO";

        /// <summary>
        /// PID процессов WOTBO, которые нужно завершить: имя процесса
        /// совпадает, PID не текущий, процесс не является окном журнала.
        /// </summary>
        public static int[] OtherInstancePids(int currentPid, IEnumerable<ProcessSnapshot> processes)
        {
            var result = new List<int>();
            if (processes == null)
            {
                return result.ToArray();
            }

            foreach (ProcessSnapshot process in processes)
            {
                if (process == null || process.Id == currentPid)
                {
                    continue;
                }

                if (!string.Equals(process.ProcessName, ProcessName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (IsLogViewer(process))
                {
                    continue;
                }

                result.Add(process.Id);
            }

            return result.ToArray();
        }

        /// <summary>
        /// Закрывает/завершает чужие главные экземпляры, ждёт выхода и
        /// пытается захватить мьютекс; возвращает true, если текущий процесс
        /// может стартовать.
        /// </summary>
        public static bool AcquireOrTakeOver()
        {
            // Если мьютекс свободен, сразу становимся единственным главным
            // экземпляром: при одновременном старте двух процессов это не
            // даёт им взаимно завершить друг друга.
            if (InstanceGuard.TryAcquire())
            {
                return true;
            }

            int currentPid;
            try
            {
                currentPid = Process.GetCurrentProcess().Id;
            }
            catch
            {
                currentPid = -1;
            }

            var snapshots = new List<ProcessSnapshot>();
            try
            {
                foreach (Process process in Process.GetProcessesByName(ProcessName))
                {
                    try
                    {
                        snapshots.Add(new ProcessSnapshot
                        {
                            Id = process.Id,
                            ProcessName = process.ProcessName,
                            MainWindowTitle = process.MainWindowTitle,
                            CommandLine = string.Empty,
                        });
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

            int[] others = OtherInstancePids(currentPid, snapshots);
            foreach (int pid in others)
            {
                try
                {
                    using (Process process = Process.GetProcessById(pid))
                    {
                        try
                        {
                            process.CloseMainWindow();
                        }
                        catch
                        {
                        }

                        if (!process.WaitForExit(2000))
                        {
                            try
                            {
                                process.Kill();
                            }
                            catch
                            {
                            }

                            process.WaitForExit(2000);
                        }
                    }
                }
                catch
                {
                }
            }

            for (int attempt = 0; attempt < 50; attempt++)
            {
                if (InstanceGuard.TryAcquire())
                {
                    return true;
                }

                System.Threading.Thread.Sleep(100);
            }

            return InstanceGuard.TryAcquire();
        }

        private static bool IsLogViewer(ProcessSnapshot process)
        {
            if (string.Equals(
                (process.MainWindowTitle ?? string.Empty).Trim(),
                LogViewerArguments.WindowTitle,
                StringComparison.Ordinal))
            {
                return true;
            }

            if (!string.IsNullOrEmpty(process.CommandLine)
                && process.CommandLine.IndexOf("--log-viewer", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            return false;
        }
    }
}
