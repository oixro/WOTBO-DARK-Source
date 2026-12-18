using System;

namespace WOTBO.Services.Logging
{
    /// <summary>
    /// Аргументы режима отдельного процесса журнала:
    /// <c>WOTBO.exe --log-viewer "&lt;путь к wotbo.log&gt;"</c>.
    /// Также поддерживается перетаскивание файла журнала на WOTBO.exe:
    /// Windows передаёт путь к файлу первым аргументом.
    /// </summary>
    public static class LogViewerArguments
    {
        public const string Switch = "--log-viewer";

        public const string WindowTitle = "Журнал WOTBO";

        public static bool IsViewer(string[] args)
        {
            if (args == null)
            {
                return false;
            }

            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], Switch, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            string dropped;
            return TryGetDroppedLogFile(args, out dropped);
        }

        public static string GetLogFilePath(string[] args, string fallback)
        {
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    if (!string.Equals(args[i], Switch, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (i + 1 < args.Length && !string.IsNullOrWhiteSpace(args[i + 1])
                        && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    {
                        return args[i + 1];
                    }

                    return fallback;
                }
            }

            string dropped;
            if (TryGetDroppedLogFile(args, out dropped))
            {
                return dropped;
            }

            return fallback;
        }

        /// <summary>
        /// Путь к .log-файлу, перетащенному на WOTBO.exe. Аргумент 0 — сам
        /// исполняемый файл, его пропускаем; переключатели и прочие файлы
        /// игнорируем.
        /// </summary>
        public static bool TryGetDroppedLogFile(string[] args, out string path)
        {
            path = null;
            if (args == null || args.Length < 2)
            {
                return false;
            }

            for (int i = 1; i < args.Length; i++)
            {
                string arg = args[i];
                if (string.IsNullOrWhiteSpace(arg))
                {
                    continue;
                }

                arg = arg.Trim().Trim('"');
                if (arg.Length == 0
                    || arg.StartsWith("-", StringComparison.Ordinal)
                    || arg.StartsWith("/", StringComparison.Ordinal))
                {
                    continue;
                }

                if (!HasLogExtension(arg))
                {
                    continue;
                }

                path = arg;
                return true;
            }

            return false;
        }

        private static bool HasLogExtension(string path)
        {
            int slash = path.LastIndexOfAny(new[] { '\\', '/' });
            int dot = path.LastIndexOf('.');
            return dot > slash
                && dot == path.Length - 4
                && string.Equals(path.Substring(dot), ".log", StringComparison.OrdinalIgnoreCase);
        }

        public static string BuildArguments(string logFilePath)
        {
            string path = (logFilePath ?? string.Empty).Replace("\"", string.Empty);
            return Switch + " \"" + path + "\"";
        }
    }
}
