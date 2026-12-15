using System;
using WOTBO.App.Logging;

namespace WOTBO.Services.Logging
{
    /// <summary>
    /// Одна запись журнала WOTBO. Многострочные сообщения и стек ошибки
    /// склеиваются в одну запись: так их удобно читать и копировать целиком.
    /// </summary>
    public sealed class LogEntry
    {
        public LogEntry(
            long sequence,
            DateTime? timestamp,
            LogLevel? level,
            string category,
            string message,
            string rawText)
        {
            Sequence = sequence;
            Timestamp = timestamp;
            Level = level;
            Category = category ?? string.Empty;
            Message = message ?? string.Empty;
            RawText = rawText ?? string.Empty;
        }

        public long Sequence { get; private set; }
        public DateTime? Timestamp { get; private set; }
        public LogLevel? Level { get; private set; }
        public string Category { get; private set; }
        public string Message { get; private set; }

        /// <summary>Исходные строки файла без изменений — для копирования.</summary>
        public string RawText { get; private set; }

        /// <summary>Старые строки без уровня считаются информационными.</summary>
        public LogLevel EffectiveLevel
        {
            get { return Level ?? LogLevel.Info; }
        }

        public LogEntry AppendContinuation(string rawLine, string messageLine)
        {
            return new LogEntry(
                Sequence,
                Timestamp,
                Level,
                Category,
                Message + "\n" + (messageLine ?? string.Empty),
                RawText + "\n" + (rawLine ?? string.Empty));
        }
    }
}
