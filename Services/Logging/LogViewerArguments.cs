using System;

namespace WOTBO.Services.Logging
{
    /// <summary>
    /// Аргументы режима отдельного процесса журнала:
    /// <c>WOTBO.exe --log-viewer "&lt;путь к wotbo.log&gt;"</c>.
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

            return false;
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

            return fallback;
        }

        public static string BuildArguments(string logFilePath)
        {
            string path = (logFilePath ?? string.Empty).Replace("\"", string.Empty);
            return Switch + " \"" + path + "\"";
        }
    }
}
