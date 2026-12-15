using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace WOTBO.App.Logging
{
    /// <summary>
    /// Пишет лог в один файл, построчно, с блокировкой.
    ///
    /// Файл остаётся открытым с <c>FileShare.ReadWrite | FileShare.Delete</c>:
    /// так работают окно журнала по F12, <c>Get-Content -Wait</c>, чтение лога
    /// после падения и копирование файла при закрытии, но не тратится время
    /// на открытие и закрытие файла для каждой строки. <c>AutoFlush</c> сохраняет каждую
    /// запись сразу, поэтому при крахе приложения строки не теряются.
    ///
    /// Формат простой записи (<see cref="Write(string)"/>) — как в старом
    /// <c>writelog()</c>:
    /// <code>2026-11-11 20:24:51.4461 - текст</code>
    /// </summary>
    public sealed class AppLogger : IAppLogger
    {
        private readonly object _sync = new object();
        private readonly object _timestampSync = new object();
        private long _lastTimestampTicks;
        private readonly string _filePath;
        private StreamWriter _writer;
        private LogLevel _minimumLevel;

        private const long MaxLogBytes = 5L * 1024L * 1024L;

        public AppLogger(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                throw new ArgumentException("Путь к файлу лога пуст.", nameof(filePath));
            }

            _filePath = filePath;
            RotateIfNeeded(filePath);

            // DEBUG включён всегда: приложение диагностируется по логу,
            // поэтому отдельный переключатель не нужен.
            _minimumLevel = LogLevel.Debug;
        }

        /// <summary>
        /// Не даём логу расти бесконечно, но не теряем историю: старый файл
        /// переносится в архив с уникальным именем, а текущий начинается
        /// заново. Если файл занят (F12), пропускаем.
        /// </summary>
        private static void RotateIfNeeded(string filePath)
        {
            try
            {
                var info = new FileInfo(filePath);
                if (!info.Exists || info.Length < MaxLogBytes)
                {
                    return;
                }

                string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
                string archive = filePath + "." + stamp + ".old";
                int suffix = 1;
                while (File.Exists(archive))
                {
                    archive = filePath + "." + stamp + "-" + suffix + ".old";
                    suffix++;
                }

                File.Move(filePath, archive);
            }
            catch
            {
                // ротация не должна мешать запуску
            }
        }

        public string FilePath
        {
            get { return _filePath; }
        }

        public LogLevel MinimumLevel
        {
            get { return _minimumLevel; }
            set { _minimumLevel = value; }
        }

        public void Write(string message)
        {
            Append(FormatPlain(message));
        }

        public void Write(LogLevel level, string category, string message)
        {
            if (level < _minimumLevel)
            {
                return;
            }

            Append(FormatLeveled(level, category, message, null));
        }

        public void Trace(string category, string message)
        {
            Write(LogLevel.Trace, category, message);
        }

        public void Debug(string category, string message)
        {
            Write(LogLevel.Debug, category, message);
        }

        public void Info(string category, string message)
        {
            Write(LogLevel.Info, category, message);
        }

        public void Warn(string category, string message)
        {
            Write(LogLevel.Warn, category, message);
        }

        public void Error(string category, string message, Exception exception = null)
        {
            if (LogLevel.Error < _minimumLevel)
            {
                return;
            }

            Append(FormatLeveled(LogLevel.Error, category, message, exception));
        }

        private string FormatPlain(string message)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0} - {1}", NextTimestamp(), message);
        }

        private string FormatLeveled(LogLevel level, string category, string message, Exception exception)
        {
            string prefix = string.Format(
                CultureInfo.InvariantCulture,
                "{0} - [{1}] [{2}] ",
                NextTimestamp(),
                LevelName(level),
                string.IsNullOrEmpty(category) ? "App" : category);

            // Каждая строка многострочного сообщения получает свой префикс:
            // так grep по категории не теряет хвост (например, вывод WMI).
            var builder = new StringBuilder();
            AppendLines(builder, prefix, message);

            if (exception != null)
            {
                AppendLines(builder, prefix, exception.ToString());
            }

            return builder.ToString().TrimEnd('\r', '\n');
        }

        private static void AppendLines(StringBuilder builder, string prefix, string text)
        {
            string normalized = (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n');
            foreach (string line in normalized.Split('\n'))
            {
                builder.Append(prefix).Append(line).Append(Environment.NewLine);
            }
        }

        /// <summary>
        /// Уникальная метка времени для каждой записи. DateTime.Now имеет
        /// разрешение около миллисекунды, а формат хранит 0,1 мс, поэтому
        /// быстрые вызовы из одной категории могли получить одинаковый
        /// префикс и склеиться при разборе. Сдвигаем метку на один шаг
        /// формата (0,1 мс), если время ещё не продвинулось.
        /// </summary>
        private string NextTimestamp()
        {
            lock (_timestampSync)
            {
                long nowTicks = DateTime.Now.Ticks;
                long minimumTicks = _lastTimestampTicks == 0
                    ? 0
                    : _lastTimestampTicks + TimeSpan.TicksPerMillisecond / 10L;
                if (nowTicks < minimumTicks)
                {
                    nowTicks = minimumTicks;
                }

                _lastTimestampTicks = nowTicks;

                // Формат сохранён прежним, включая четыре знака после точки.
                return new DateTime(nowTicks).ToString(
                    "yyyy-MM-dd HH:mm:ss.ffff",
                    CultureInfo.InvariantCulture);
            }
        }

        private static string LevelName(LogLevel level)
        {
            switch (level)
            {
                case LogLevel.Trace: return "TRACE";
                case LogLevel.Debug: return "DEBUG";
                case LogLevel.Info: return "INFO ";
                case LogLevel.Warn: return "WARN ";
                case LogLevel.Error: return "ERROR";
                default: return "INFO ";
            }
        }

        /// <summary>
        /// Уровень по умолчанию — <c>Debug</c>: подробности (команды, чтение
        /// реестра, нажатия UI) пишутся всегда. Свойство оставлено, чтобы
        /// при необходимости поднять порог из кода.
        /// </summary>
        private void Append(string line)
        {
            lock (_sync)
            {
                try
                {
                    // Держим файл открытым: открытие/закрытие на каждую строку
                    // заметно тормозило detect-цикл на старте. FileShare.ReadWrite
                    // и FileShare.Delete оставляют доступными окно журнала F12,
                    // Get-Content -Wait, копирование и чтение во время работы.
                    // AutoFlush сохраняет каждую
                    // строку сразу, как и раньше.
                    if (_writer != null && !File.Exists(_filePath))
                    {
                        CloseWriter();
                    }

                    if (_writer == null)
                    {
                        var stream = new FileStream(
                            _filePath,
                            FileMode.Append,
                            FileAccess.Write,
                            FileShare.ReadWrite | FileShare.Delete);
                        _writer = new StreamWriter(stream, Encoding.UTF8) { AutoFlush = true };
                    }

                    _writer.WriteLine(line);
                }
                catch (IOException)
                {
                    // Лог не должен ронять приложение: файл мог быть занят или
                    // удалён очисткой temp — закрываем и попробуем открыть заново
                    // на следующей строке.
                    CloseWriter();
                }
                catch (UnauthorizedAccessException)
                {
                    CloseWriter();
                }
                catch (ObjectDisposedException)
                {
                    CloseWriter();
                }
            }
        }

        private void CloseWriter()
        {
            try
            {
                if (_writer != null)
                {
                    _writer.Dispose();
                }
            }
            catch
            {
            }

            _writer = null;
        }
    }
}
