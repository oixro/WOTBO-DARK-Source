using System;

namespace WOTBO.Services.Logging
{
    /// <summary>Строка списка журнала: запись или разделитель даты.</summary>
    public sealed class LogRow
    {
        private LogRow(bool isHeader, DateTime date, LogEntry entry)
        {
            IsHeader = isHeader;
            Date = date;
            Entry = entry;
        }

        public bool IsHeader { get; private set; }
        public DateTime Date { get; private set; }
        public LogEntry Entry { get; private set; }

        public static LogRow Header(DateTime date)
        {
            return new LogRow(true, date.Date, null);
        }

        public static LogRow ForEntry(LogEntry entry)
        {
            if (entry == null) throw new ArgumentNullException(nameof(entry));
            return new LogRow(false, DateTime.MinValue, entry);
        }
    }
}
