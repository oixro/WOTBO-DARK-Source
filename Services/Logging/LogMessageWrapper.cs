using System;
using System.Collections.Generic;
using System.Text;

namespace WOTBO.Services.Logging
{
    /// <summary>
    /// Перенос текста записи по символам для моноширинного списка.
    /// Длинные пути и токены без пробелов режутся жёстко, отступ
    /// многострочного стека сохраняется на продолжениях.
    /// </summary>
    public static class LogMessageWrapper
    {
        public static string[] Wrap(string message, int maxChars)
        {
            int width = Math.Max(1, maxChars);
            string normalized = (message ?? string.Empty)
                .Replace("\r\n", "\n")
                .Replace('\r', '\n')
                .Replace("\t", "    ");

            string[] physical = normalized.Split('\n');
            var result = new List<string>();

            for (int i = 0; i < physical.Length; i++)
            {
                WrapPhysicalLine(physical[i], width, result);
            }

            return result.ToArray();
        }

        private static void WrapPhysicalLine(string line, int width, List<string> result)
        {
            if (line.Length == 0)
            {
                result.Add(string.Empty);
                return;
            }

            if (line.Length <= width)
            {
                result.Add(line);
                return;
            }

            int indentLength = 0;
            while (indentLength < line.Length && line[indentLength] == ' ')
            {
                indentLength++;
            }

            // Слишком большой отступ на продолжениях съел бы всю ширину.
            indentLength = Math.Min(indentLength, Math.Max(0, width / 2));
            string indent = new string(' ', indentLength);
            string remaining = line;
            bool first = true;

            while (remaining.Length > 0)
            {
                string prefix = first ? string.Empty : indent;
                int room = Math.Max(1, width - prefix.Length);

                if (remaining.Length <= room)
                {
                    result.Add(prefix + remaining);
                    break;
                }

                int breakAt = FindBreak(remaining, room);
                string chunk = remaining.Substring(0, breakAt).TrimEnd();
                result.Add(prefix + chunk);

                remaining = remaining.Substring(breakAt).TrimStart(' ');
                first = false;
            }
        }

        private static int FindBreak(string text, int room)
        {
            // Ищем пробел во второй половине строки, чтобы не рвать
            // короткие слова; если его нет — режем по границе ширины.
            int minBreak = Math.Max(1, room / 2);
            for (int i = Math.Min(room, text.Length - 1); i >= minBreak; i--)
            {
                if (char.IsWhiteSpace(text[i]))
                {
                    return i;
                }
            }

            int hard = Math.Min(room, text.Length);
            if (hard < text.Length && char.IsHighSurrogate(text[hard - 1]) && char.IsLowSurrogate(text[hard]))
            {
                hard = Math.Max(1, hard - 1);
            }

            return hard;
        }
    }
}
