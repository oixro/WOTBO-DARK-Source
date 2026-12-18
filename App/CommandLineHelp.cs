using System;
using System.Text;

namespace WOTBO.App
{
    /// <summary>
    /// Справка по параметрам командной строки WOTBO (<c>WOTBO.exe -?</c>).
    /// Список статический: при добавлении нового параметра в <see cref="Program"/>
    /// его нужно дописать и сюда.
    /// </summary>
    internal static class CommandLineHelp
    {
        public const string Switch = "-?";

        public static bool IsHelpRequested(string[] args)
        {
            if (args == null)
            {
                return false;
            }

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                if (string.Equals(arg, Switch, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(arg, "/?", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(arg, "-h", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(arg, "--help", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        public static string GetText()
        {
            var text = new StringBuilder();
            text.AppendLine("WOTBO — параметры командной строки");
            text.AppendLine();
            text.AppendLine("Использование:");
            text.AppendLine("  WOTBO.exe -?");
            text.AppendLine("  WOTBO.exe <параметр> [значения]");
            text.AppendLine();
            text.AppendLine("Основные параметры:");
            text.AppendLine("  -?                            показать этот список (также /?, -h и --help)");
            text.AppendLine("  --log-viewer [путь]           открыть окно «Журнал WOTBO»");
            text.AppendLine("                                (по умолчанию %TEMP%\\wotbo.log)");
            text.AppendLine("  --export-screenshots <папка> [масштаб]");
            text.AppendLine("                                сохранить PNG всех разделов, например 1.0");
            text.AppendLine("  --fix-explorer                аварийно восстановить проводник");
            text.AppendLine("  --reset-all                   аварийно откатить все применённые твики");
            text.AppendLine("  --defender-result apply|restore");
            text.AppendLine("                                окно результата Defender после перезагрузки");
            text.AppendLine();
            text.AppendLine("Служебные параметры (отладка и автоматизация):");
            text.AppendLine("  --defender-safe-progress [apply|restore]");
            text.AppendLine("                                окно прогресса Defender в безопасном режиме");
            text.AppendLine("  --defender-service            служба WOTBO Defender");
            text.AppendLine("  --tweak-test <id>             проверить твик: detect → apply → rollback");
            text.AppendLine("                                результат: %TEMP%\\wotbo-tweak-test.txt");
            text.AppendLine("  --program-test <key>          проверить ссылку на программу");
            text.AppendLine("                                результат: %TEMP%\\wotbo-program-test.txt");
            text.AppendLine();
            text.AppendLine("Без параметров открывается основное окно WOTBO.");
            return text.ToString();
        }
    }
}
