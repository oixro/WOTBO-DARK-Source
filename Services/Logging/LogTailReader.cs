using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace WOTBO.Services.Logging
{
    public sealed class LogPollResult
    {
        public LogPollResult()
        {
            Added = new List<LogEntry>();
        }

        /// <summary>Файл truncated/пересоздан — журнал нужно перестроить целиком.</summary>
        public bool Reset { get; internal set; }

        /// <summary>Изменилась последняя запись (приклеилось продолжение).</summary>
        public bool LastEntryChanged { get; internal set; }

        public bool FileMissing { get; internal set; }

        public string ErrorMessage { get; internal set; }

        public IReadOnlyList<LogEntry> Added { get; internal set; }
    }

    /// <summary>
    /// Инкрементальное чтение wotbo.log: хранит байтовое смещение,
    /// декодер UTF-8 и недописанную строку. Переживает дописывание файла
    /// во время работы, обрезание и пересоздание.
    /// </summary>
    public sealed class LogTailReader
    {
        private readonly string _path;
        private readonly LogStore _store = new LogStore();
        private readonly StringBuilder _pending = new StringBuilder();
        private Decoder _decoder = CreateDecoder();
        private long _offset;
        private bool _needsReset = true;

        public LogTailReader(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException("Путь к журналу пуст.", nameof(path));
            }

            _path = path;
        }

        public IReadOnlyList<LogEntry> Entries
        {
            get { return _store.Entries; }
        }

        public LogPollResult Poll()
        {
            var result = new LogPollResult();

            if (!File.Exists(_path))
            {
                if (_offset > 0 || _store.Entries.Count > 0)
                {
                    _needsReset = true;
                }

                result.FileMissing = true;
                return result;
            }

            try
            {
                using (var stream = new FileStream(
                    _path,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete,
                    8192,
                    FileOptions.SequentialScan))
                {
                    long length = stream.Length;

                    if (_needsReset || length < _offset)
                    {
                        ResetState();
                        _needsReset = false;
                        result.Reset = true;
                    }

                    if (length == _offset)
                    {
                        return result;
                    }

                    var added = new List<LogEntry>();
                    bool lastChanged = false;
                    byte[] buffer = new byte[8192];
                    char[] chars = new char[Encoding.UTF8.GetMaxCharCount(buffer.Length)];

                    stream.Position = _offset;
                    int read;
                    while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        int start = 0;
                        if (_offset == 0 && read >= 3
                            && buffer[0] == 0xEF && buffer[1] == 0xBB && buffer[2] == 0xBF)
                        {
                            start = 3;
                        }

                        if (read > start)
                        {
                            int charCount = _decoder.GetChars(buffer, start, read - start, chars, 0, false);
                            _pending.Append(chars, 0, charCount);
                        }

                        _offset += read;
                        ProcessPending(added, ref lastChanged);
                    }

                    result.Added = added;
                    result.LastEntryChanged = lastChanged;
                    return result;
                }
            }
            catch (FileNotFoundException)
            {
                if (_offset > 0 || _store.Entries.Count > 0)
                {
                    _needsReset = true;
                }

                result.FileMissing = true;
                return result;
            }
            catch (DirectoryNotFoundException)
            {
                result.FileMissing = true;
                return result;
            }
            catch (Exception exception)
            {
                result.ErrorMessage = exception.Message;
                return result;
            }
        }

        private void ResetState()
        {
            _store.Clear();
            _pending.Length = 0;
            _offset = 0;
            _decoder = CreateDecoder();
        }

        private void ProcessPending(List<LogEntry> added, ref bool lastChanged)
        {
            int lineStart = 0;
            for (int i = 0; i < _pending.Length; i++)
            {
                if (_pending[i] != '\n')
                {
                    continue;
                }

                int length = i - lineStart;
                if (length > 0 && _pending[i - 1] == '\r')
                {
                    length--;
                }

                string line = _pending.ToString(lineStart, length);
                _store.AppendLine(line, added, ref lastChanged);
                lineStart = i + 1;
            }

            if (lineStart > 0)
            {
                _pending.Remove(0, lineStart);
            }
        }

        private static Decoder CreateDecoder()
        {
            return new UTF8Encoding(false, false).GetDecoder();
        }
    }
}
