using System;

namespace WOTBO.App.Logging
{
    /// <summary>
    /// Логгер-заглушка для процесса журнала: он только читает <c>wotbo.log</c>
    /// и не должен становиться вторым писателем в тот же файл.
    /// </summary>
    public sealed class NullAppLogger : IAppLogger
    {
        public string FilePath
        {
            get { return string.Empty; }
        }

        public LogLevel MinimumLevel { get; set; }

        public void Write(string message) { }

        public void Write(LogLevel level, string category, string message) { }

        public void Trace(string category, string message) { }

        public void Debug(string category, string message) { }

        public void Info(string category, string message) { }

        public void Warn(string category, string message) { }

        public void Error(string category, string message, Exception exception = null) { }
    }
}
