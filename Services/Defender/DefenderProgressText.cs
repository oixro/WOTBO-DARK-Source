using System;

namespace WOTBO.Services.Defender
{
    /// <summary>
    /// Понятные русские подписи для окна прогресса в безопасном режиме:
    /// заголовки, этапы и перевод строк журнала движка.
    /// </summary>
    internal static class DefenderProgressText
    {
        private static bool IsRestore(string phase)
        {
            return string.Equals(phase, "restore", StringComparison.OrdinalIgnoreCase);
        }

        public static string WindowTitle(string phase)
        {
            return IsRestore(phase)
                ? "Восстановление Windows Defender"
                : "Отключение Windows Defender";
        }

        public static string Heading(string phase)
        {
            return IsRestore(phase)
                ? "Безопасный режим: восстанавливаем Windows Defender"
                : "Безопасный режим: отключаем Windows Defender";
        }

        public static string Waiting(string phase)
        {
            return "Ожидание запуска службы WOTBO…";
        }

        public static string Running(string phase)
        {
            return IsRestore(phase)
                ? "Выполняется восстановление Windows Defender…"
                : "Выполняется отключение Windows Defender…";
        }

        public static string Completed(string phase)
        {
            return IsRestore(phase)
                ? "Восстановление завершено. Перезагрузка…"
                : "Отключение завершено. Перезагрузка…";
        }

        public static string Failed(string phase)
        {
            return IsRestore(phase)
                ? "Восстановление не завершено. Возврат в обычный режим…"
                : "Отключение не завершено. Возврат в обычный режим…";
        }

        /// <summary>
        /// Перевести строку журнала движка в короткий понятный этап.
        /// Технический вывод команд и неизвестные строки возвращаются как null.
        /// </summary>
        public static string TranslateLine(string rawLine, string phase)
        {
            if (string.IsNullOrWhiteSpace(rawLine))
            {
                return null;
            }

            string message = rawLine.TrimEnd('\r', '\n');
            if (message.StartsWith("[", StringComparison.Ordinal))
            {
                int close = message.IndexOf(']');
                if (close > 0 && close <= 12)
                {
                    int position = close + 1;
                    if (position < message.Length && message[position] == ' ')
                    {
                        position++;
                    }

                    message = message.Substring(position);
                }
            }

            if (string.IsNullOrWhiteSpace(message) || message.StartsWith("  ", StringComparison.Ordinal))
            {
                return null;
            }

            string line = message.Trim();
            string lower = line.ToLowerInvariant();

            if (IsRestore(phase))
            {
                return TranslateRestore(lower);
            }

            return TranslateApply(lower);
        }

        private static string TranslateApply(string lower)
        {
            if (lower.StartsWith("phase=apply", StringComparison.Ordinal)
                || lower.StartsWith("apply stage=", StringComparison.Ordinal))
            {
                return "Запуск отключения в безопасном режиме…";
            }

            if (lower.StartsWith("exclusion ", StringComparison.Ordinal))
            {
                return "Добавляем исключение для системного диска…";
            }

            if (lower.StartsWith("stopped:", StringComparison.Ordinal)
                || lower.StartsWith("stop failed:", StringComparison.Ordinal))
            {
                return "Останавливаем службы защитника…";
            }

            if (lower.StartsWith("taking ownership:", StringComparison.Ordinal))
            {
                return "Готовим файлы защитника к изменению…";
            }

            if (lower.StartsWith("renamed:", StringComparison.Ordinal)
                || lower.StartsWith("rename failed:", StringComparison.Ordinal)
                || lower.StartsWith("rename refused", StringComparison.Ordinal))
            {
                return "Переименовываем файлы защитника…";
            }

            if (lower.StartsWith("disabled service:", StringComparison.Ordinal)
                || lower.StartsWith("service still enabled:", StringComparison.Ordinal))
            {
                return "Отключаем службы и драйверы защитника…";
            }

            if (lower.StartsWith("task disabled:", StringComparison.Ordinal)
                || lower.StartsWith("task enable failed:", StringComparison.Ordinal)
                || lower.StartsWith("exec: schtasks.exe", StringComparison.Ordinal))
            {
                return "Отключаем задачи защитника…";
            }

            if (lower.StartsWith("policy:", StringComparison.Ordinal)
                || lower.StartsWith("policy failed:", StringComparison.Ordinal))
            {
                return "Применяем политики реестра…";
            }

            if (lower.StartsWith("firewall profiles disabled", StringComparison.Ordinal)
                || lower.StartsWith("firewall ", StringComparison.Ordinal)
                || lower.StartsWith("exec: netsh.exe advfirewall", StringComparison.Ordinal))
            {
                return "Отключаем брандмауэр Windows…";
            }

            if (lower.StartsWith("remove-epp", StringComparison.Ordinal)
                || lower.StartsWith("epp handler removed:", StringComparison.Ordinal))
            {
                return "Отключаем обработчики Безопасности Windows…";
            }

            if (lower.StartsWith("engine present:", StringComparison.Ordinal))
            {
                return "Проверяем файлы защитника…";
            }

            if (lower.StartsWith("defender preferences", StringComparison.Ordinal)
                || lower.StartsWith("preference restore failed:", StringComparison.Ordinal))
            {
                return "Применяем настройки защиты…";
            }

            if (lower.StartsWith("apply complete", StringComparison.Ordinal))
            {
                return "Отключение завершено. Перезагрузка…";
            }

            return null;
        }

        private static string TranslateRestore(string lower)
        {
            if (lower.StartsWith("phase=restore", StringComparison.Ordinal)
                || lower.StartsWith("restore stage=", StringComparison.Ordinal))
            {
                return "Запуск восстановления в безопасном режиме…";
            }

            if (lower.StartsWith("restored path:", StringComparison.Ordinal)
                || lower.StartsWith("already restored path:", StringComparison.Ordinal)
                || lower.StartsWith("restore path failed:", StringComparison.Ordinal)
                || lower.StartsWith("restore failed, backup missing:", StringComparison.Ordinal)
                || lower.StartsWith("conflict dir kept:", StringComparison.Ordinal))
            {
                return "Возвращаем файлы защитника на место…";
            }

            if (lower.StartsWith("acl ", StringComparison.Ordinal))
            {
                return "Восстанавливаем права доступа к файлам…";
            }

            if (lower.StartsWith("registry ", StringComparison.Ordinal)
                || lower.StartsWith("legacy ", StringComparison.Ordinal)
                || lower.StartsWith("export missing:", StringComparison.Ordinal)
                || lower.StartsWith("dynamic service", StringComparison.Ordinal)
                || lower.StartsWith("exec: reg.exe import", StringComparison.Ordinal)
                || lower.StartsWith("exec: reg.exe delete", StringComparison.Ordinal))
            {
                return "Восстанавливаем реестр…";
            }

            if (lower.StartsWith("task ", StringComparison.Ordinal)
                || lower.StartsWith("exec: schtasks.exe", StringComparison.Ordinal))
            {
                return "Включаем задачи защитника…";
            }

            if (lower.StartsWith("firewall ", StringComparison.Ordinal)
                || lower.StartsWith("exec: netsh.exe advfirewall", StringComparison.Ordinal))
            {
                return "Восстанавливаем брандмауэр Windows…";
            }

            if (lower.StartsWith("started:", StringComparison.Ordinal)
                || lower.StartsWith("start failed:", StringComparison.Ordinal)
                || lower.StartsWith("service start type", StringComparison.Ordinal)
                || lower.StartsWith("service did not start:", StringComparison.Ordinal))
            {
                return "Запускаем службы защитника…";
            }

            if (lower.StartsWith("exclusion ", StringComparison.Ordinal))
            {
                return "Убираем исключения защитника…";
            }

            if (lower.StartsWith("defender preferences", StringComparison.Ordinal)
                || lower.StartsWith("preference restore failed:", StringComparison.Ordinal))
            {
                return "Включаем защиту в реальном времени…";
            }

            if (lower.StartsWith("restore complete:", StringComparison.Ordinal)
                || lower.StartsWith("finalize task scheduled", StringComparison.Ordinal))
            {
                return "Восстановление завершено. Нужна перезагрузка…";
            }

            if (lower.StartsWith("finalize", StringComparison.Ordinal))
            {
                return "Завершаем настройку защиты…";
            }

            if (lower.StartsWith("engine present:", StringComparison.Ordinal))
            {
                return "Проверяем файлы защитника…";
            }

            if (lower.StartsWith("verify:", StringComparison.Ordinal))
            {
                return "Проверяем состояние защиты…";
            }

            return null;
        }
    }
}
