using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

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
        private static readonly ConcurrentDictionary<string, object> ProcessLocks =
            new ConcurrentDictionary<string, object>(StringComparer.OrdinalIgnoreCase);

        private readonly object _sync = new object();
        private readonly object _processLock;
        private readonly Mutex _fileMutex;
        private readonly object _timestampSync = new object();
        private long _lastTimestampTicks;
        private readonly string _filePath;
        private StreamWriter _writer;
        private LogLevel _minimumLevel;
        private long _maxFileBytes;

        public const long DefaultMaxFileBytes = 5L * 1024L * 1024L;
        private const long MinFileBytes = 1024L;

        public AppLogger(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                throw new ArgumentException("Путь к файлу лога пуст.", nameof(filePath));
            }

            _filePath = filePath;
            _maxFileBytes = DefaultMaxFileBytes;

            string fullPath;
            try
            {
                fullPath = Path.GetFullPath(filePath).ToLowerInvariant();
            }
            catch
            {
                fullPath = filePath.ToLowerInvariant();
            }

            _processLock = ProcessLocks.GetOrAdd(fullPath, _ => new object());
            if (Environment.OSVersion.Platform == PlatformID.Win32NT)
            {
                try
                {
                    _fileMutex = new Mutex(false, "Global\\WOTBO_Log_" + HashName(fullPath));
                }
                catch
                {
                    _fileMutex = null;
                }
            }

            // DEBUG включён всегда: приложение диагностируется по логу,
            // поэтому отдельный переключатель не нужен.
            _minimumLevel = LogLevel.Debug;
        }

        public AppLogger(string filePath, long maxFileBytes)
            : this(filePath)
        {
            _maxFileBytes = Math.Max(MinFileBytes, maxFileBytes);
            WithFileLock(delegate
            {
                lock (_sync)
                {
                    TrimIfNeededLocked();
                }
            });
        }

        /// <summary>
        /// Максимальный размер файла в байтах. При превышении старые записи
        /// удаляются с начала файла (файл сжимается до ~75 % лимита, чтобы
        /// не переписывать его при каждой новой строке).
        /// </summary>
        public long MaxFileBytes
        {
            get
            {
                lock (_sync)
                {
                    return _maxFileBytes;
                }
            }
            set
            {
                WithFileLock(delegate
                {
                    lock (_sync)
                    {
                        _maxFileBytes = Math.Max(MinFileBytes, value);
                        TrimIfNeededLocked();
                    }
                });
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
            WithFileLock(delegate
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

                        // Другой процесс мог дописать файл, пока этот writer
                        // был открыт: перед записью всегда встаём в конец.
                        _writer.Flush();
                        if (_writer.BaseStream.CanSeek)
                        {
                            _writer.BaseStream.Seek(0, SeekOrigin.End);
                        }

                        _writer.WriteLine(line);

                        if (_maxFileBytes > 0 && _writer.BaseStream.Length > _maxFileBytes)
                        {
                            CloseWriter();
                            TrimIfNeededLocked();
                        }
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
            });
        }

        /// <summary>
        /// Межпроцессная блокировка записи в один лог (и внутрипроцессная для
        /// платформ без именованных мьютексов).
        /// </summary>
        private void WithFileLock(Action action)
        {
            lock (_processLock)
            {
                bool taken = false;
                try
                {
                    if (_fileMutex != null)
                    {
                        try
                        {
                            taken = _fileMutex.WaitOne(2000);
                        }
                        catch (AbandonedMutexException)
                        {
                            taken = true;
                        }
                    }

                    action();
                }
                finally
                {
                    if (taken && _fileMutex != null)
                    {
                        try
                        {
                            _fileMutex.ReleaseMutex();
                        }
                        catch
                        {
                        }
                    }
                }
            }
        }

        private static string HashName(string value)
        {
            using (var sha = SHA256.Create())
            {
                byte[] bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(value));
                var builder = new StringBuilder(bytes.Length * 2);
                for (int i = 0; i < bytes.Length; i++)
                {
                    builder.Append(bytes[i].ToString("x2", CultureInfo.InvariantCulture));
                }

                return builder.ToString();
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

        /// <summary>
        /// Обрезает файл с начала до целой записи так, чтобы остаток был
        /// не больше ~75 % лимита. Вызывается под _sync.
        /// </summary>
        private void TrimIfNeededLocked()
        {
            long max = _maxFileBytes;
            if (max <= 0)
            {
                return;
            }

            string temp = _filePath + ".trim";
            try
            {
                var info = new FileInfo(_filePath);
                if (!info.Exists || info.Length <= max)
                {
                    return;
                }

                CloseWriter();
                long length = info.Length;
                long target = Math.Max(1L, (max * 3L) / 4L);
                long cut = FindCutOffset(_filePath, length, target);
                if (cut <= 0 || cut >= length)
                {
                    return;
                }

                using (var source = new FileStream(
                    _filePath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete))
                using (var destination = new FileStream(
                    temp,
                    FileMode.Create,
                    FileAccess.Write,
                    FileShare.Read))
                {
                    source.Position = cut;
                    source.CopyTo(destination);
                }

                try
                {
                    File.Replace(temp, _filePath, null);
                }
                catch
                {
                    try
                    {
                        if (File.Exists(_filePath)) File.Delete(_filePath);
                    }
                    catch
                    {
                    }

                    File.Move(temp, _filePath);
                }
            }
            catch
            {
                // Обрезка не должна мешать записи лога.
                try
                {
                    if (File.Exists(temp)) File.Delete(temp);
                }
                catch
                {
                }
            }
        }

        /// <summary>
        /// Позиция начала строки-записи (с меткой времени), после которой
        /// остаётся не больше target байт.
        /// </summary>
        private static long FindCutOffset(string path, long length, long target)
        {
            long approx = length - target;
            if (approx < 1) approx = 1;

            using (var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete,
                8192,
                FileOptions.SequentialScan))
            {
                long pos = LineStartAtOrAfter(stream, approx, length);
                while (pos < length)
                {
                    if (LineStartsWithTimestamp(stream, pos, length))
                    {
                        return pos;
                    }

                    long next = AdvanceLine(stream, pos, length);
                    if (next <= pos)
                    {
                        break;
                    }

                    pos = next;
                }

                // В хвосте нет строк с меткой (например, только продолжения
                // стека) — оставляем хотя бы последнюю запись целиком.
                return FindLastTimestampLine(stream, length);
            }
        }

        private static long LineStartAtOrAfter(FileStream stream, long offset, long length)
        {
            if (offset <= 0) return 0;
            if (offset >= length) return length;

            stream.Position = offset - 1;
            if (stream.ReadByte() == '\n')
            {
                return offset;
            }

            return AdvanceLine(stream, offset, length);
        }

        private static long AdvanceLine(FileStream stream, long offset, long length)
        {
            if (offset >= length) return length;

            stream.Position = offset;
            int b;
            while ((b = stream.ReadByte()) >= 0)
            {
                long current = stream.Position;
                if (b == '\n')
                {
                    return current;
                }
            }

            return length;
        }

        private static bool LineStartsWithTimestamp(FileStream stream, long offset, long length)
        {
            if (length - offset < 19) return false;
            byte[] head = new byte[19];
            stream.Position = offset;
            int read = 0;
            while (read < head.Length)
            {
                int n = stream.Read(head, read, head.Length - read);
                if (n <= 0) return false;
                read += n;
            }

            return IsDigit(head[0]) && IsDigit(head[1]) && IsDigit(head[2]) && IsDigit(head[3])
                && head[4] == '-'
                && IsDigit(head[5]) && IsDigit(head[6])
                && head[7] == '-'
                && IsDigit(head[8]) && IsDigit(head[9])
                && head[10] == ' '
                && IsDigit(head[11]) && IsDigit(head[12])
                && head[13] == ':'
                && IsDigit(head[14]) && IsDigit(head[15])
                && head[16] == ':'
                && IsDigit(head[17]) && IsDigit(head[18]);
        }

        private static bool IsDigit(byte value)
        {
            return value >= (byte)'0' && value <= (byte)'9';
        }

        private static long FindLastTimestampLine(FileStream stream, long length)
        {
            long pos = 0;
            long last = 0;
            while (pos < length)
            {
                if (LineStartsWithTimestamp(stream, pos, length))
                {
                    last = pos;
                }

                long next = AdvanceLine(stream, pos, length);
                if (next <= pos) break;
                pos = next;
            }

            return last;
        }
    }
}
