using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace WOTBO.Services.Registry
{
    public sealed class RegFileParseException : Exception
    {
        public RegFileParseException(string sourceName, int lineNumber, string message)
            : base((string.IsNullOrEmpty(sourceName) ? string.Empty : sourceName + ": ")
                + "строка " + lineNumber.ToString(CultureInfo.InvariantCulture) + ": " + message)
        {
            SourceName = sourceName;
            LineNumber = lineNumber;
        }

        public string SourceName { get; }

        public int LineNumber { get; }
    }

    public sealed class RegValueOperation
    {
        public RegValueOperation(string name, bool delete, uint type, byte[] data)
        {
            Name = name ?? string.Empty;
            Delete = delete;
            Type = type;
            Data = data ?? new byte[0];
        }

        public string Name { get; }

        public bool Delete { get; }

        public uint Type { get; }

        public byte[] Data { get; }
    }

    public sealed class RegSection
    {
        public RegSection(string keyPath, bool delete)
        {
            KeyPath = keyPath ?? string.Empty;
            Delete = delete;
            Values = new List<RegValueOperation>();
        }

        public string KeyPath { get; }

        public bool Delete { get; }

        public List<RegValueOperation> Values { get; }
    }

    public sealed class RegFileDocument
    {
        public RegFileDocument()
        {
            Sections = new List<RegSection>();
        }

        public List<RegSection> Sections { get; }
    }

    /// <summary>
    /// Разбор .reg-файлов (Version 5.00 / REGEDIT4) в памяти. Файл
    /// разбирается целиком до применения: синтаксическая ошибка не оставляет
    /// частично изменённый реестр.
    /// </summary>
    public static class RegFileParser
    {
        private const string Header5 = "Windows Registry Editor Version 5.00";
        private const string Header4 = "REGEDIT4";

        public static RegFileDocument ParseFile(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                throw new ArgumentException("путь к .reg-файлу пуст", nameof(path));
            }

            return Parse(File.ReadAllBytes(path), path);
        }

        public static RegFileDocument Parse(byte[] bytes, string sourceName = null)
        {
            return Parse(Decode(bytes), sourceName);
        }

        public static RegFileDocument Parse(string text, string sourceName = null)
        {
            var document = new RegFileDocument();
            if (text == null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            List<LogicalLine> lines = FoldContinuations(text, sourceName);
            bool headerSeen = false;
            RegSection current = null;

            foreach (LogicalLine logical in lines)
            {
                string line = logical.Text.Trim();
                if (line.Length == 0 || line.StartsWith(";", StringComparison.Ordinal))
                {
                    continue;
                }

                if (!headerSeen)
                {
                    if (string.Equals(line, Header5, StringComparison.Ordinal)
                        || string.Equals(line, Header4, StringComparison.Ordinal))
                    {
                        headerSeen = true;
                        continue;
                    }

                    throw new RegFileParseException(
                        sourceName, logical.LineNumber, "ожидался заголовок .reg-файла");
                }

                if (line.StartsWith("[", StringComparison.Ordinal))
                {
                    if (!line.EndsWith("]", StringComparison.Ordinal))
                    {
                        throw new RegFileParseException(
                            sourceName, logical.LineNumber, "не закрыта секция ключа");
                    }

                    string content = line.Substring(1, line.Length - 2).Trim();
                    bool delete = content.StartsWith("-", StringComparison.Ordinal);
                    if (delete)
                    {
                        content = content.Substring(1).TrimStart();
                    }

                    if (content.Length == 0)
                    {
                        throw new RegFileParseException(
                            sourceName, logical.LineNumber, "пустой путь ключа");
                    }

                    current = new RegSection(NormalizeRoot(content), delete);
                    document.Sections.Add(current);
                    continue;
                }

                if (current == null)
                {
                    throw new RegFileParseException(
                        sourceName, logical.LineNumber, "значение вне секции");
                }

                current.Values.Add(ParseValue(line, logical.LineNumber, sourceName));
            }

            if (!headerSeen)
            {
                throw new RegFileParseException(sourceName, 1, "ожидался заголовок .reg-файла");
            }

            return document;
        }

        public static string NormalizeRoot(string keyPath)
        {
            string path = (keyPath ?? string.Empty).Trim();
            int slash = path.IndexOf('\\');
            string root = slash < 0 ? path : path.Substring(0, slash);
            string rest = slash < 0 ? string.Empty : path.Substring(slash);

            switch (root.ToUpperInvariant())
            {
                case "HKLM":
                case "HKEY_LOCAL_MACHINE":
                    return "HKEY_LOCAL_MACHINE" + rest;
                case "HKCU":
                case "HKEY_CURRENT_USER":
                    return "HKEY_CURRENT_USER" + rest;
                case "HKCR":
                case "HKEY_CLASSES_ROOT":
                    return "HKEY_CLASSES_ROOT" + rest;
                case "HKU":
                case "HKEY_USERS":
                    return "HKEY_USERS" + rest;
                case "HKCC":
                case "HKEY_CURRENT_CONFIG":
                    return "HKEY_CURRENT_CONFIG" + rest;
                default:
                    return path;
            }
        }

        public static bool IsCurrentUserKey(string keyPath)
        {
            return string.Equals(GetRoot(keyPath), "HKEY_CURRENT_USER", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsMachineKey(string keyPath)
        {
            string root = GetRoot(keyPath);
            return string.Equals(root, "HKEY_LOCAL_MACHINE", StringComparison.OrdinalIgnoreCase)
                || string.Equals(root, "HKEY_CLASSES_ROOT", StringComparison.OrdinalIgnoreCase)
                || string.Equals(root, "HKEY_USERS", StringComparison.OrdinalIgnoreCase)
                || string.Equals(root, "HKEY_CURRENT_CONFIG", StringComparison.OrdinalIgnoreCase);
        }

        private static string GetRoot(string keyPath)
        {
            string normalized = NormalizeRoot(keyPath);
            int slash = normalized.IndexOf('\\');
            return slash < 0 ? normalized : normalized.Substring(0, slash);
        }

        private static RegValueOperation ParseValue(string line, int lineNumber, string sourceName)
        {
            int index = 0;
            string name;
            if (line[0] == '@')
            {
                name = string.Empty;
                index = 1;
            }
            else if (line[0] == '"')
            {
                int next;
                string error;
                if (!ParseQuoted(line, 0, out name, out next, out error))
                {
                    throw new RegFileParseException(sourceName, lineNumber, error);
                }

                index = next;
            }
            else
            {
                throw new RegFileParseException(sourceName, lineNumber, "не удалось разобрать имя значения");
            }

            while (index < line.Length && char.IsWhiteSpace(line[index]))
            {
                index++;
            }

            if (index >= line.Length || line[index] != '=')
            {
                throw new RegFileParseException(sourceName, lineNumber, "ожидался знак '='");
            }

            string data = line.Substring(index + 1).Trim();
            if (data.Length == 0)
            {
                throw new RegFileParseException(sourceName, lineNumber, "пустые данные значения");
            }

            if (data == "-")
            {
                return new RegValueOperation(name, true, 0, new byte[0]);
            }

            if (data[0] == '"')
            {
                string value;
                int next;
                string error;
                if (!ParseQuoted(data, 0, out value, out next, out error))
                {
                    throw new RegFileParseException(sourceName, lineNumber, error);
                }

                if (data.Substring(next).Trim().Length != 0)
                {
                    throw new RegFileParseException(sourceName, lineNumber, "лишние символы после строки");
                }

                return new RegValueOperation(
                    name,
                    false,
                    RegistryValueCodec.RegSz,
                    RegistryValueCodec.EncodeString(value));
            }

            if (data.StartsWith("dword:", StringComparison.OrdinalIgnoreCase))
            {
                string hex = data.Substring(6).Trim();
                uint dword;
                if (hex.Length == 0
                    || !uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out dword))
                {
                    throw new RegFileParseException(sourceName, lineNumber, "некорректный dword");
                }

                return new RegValueOperation(
                    name,
                    false,
                    RegistryValueCodec.RegDword,
                    new byte[]
                    {
                        (byte)(dword & 0xff),
                        (byte)((dword >> 8) & 0xff),
                        (byte)((dword >> 16) & 0xff),
                        (byte)((dword >> 24) & 0xff),
                    });
            }

            if (data.StartsWith("hex:", StringComparison.OrdinalIgnoreCase))
            {
                return new RegValueOperation(
                    name,
                    false,
                    RegistryValueCodec.RegBinary,
                    ParseHexBytes(data.Substring(4), lineNumber, sourceName));
            }

            if (data.StartsWith("hex(", StringComparison.OrdinalIgnoreCase))
            {
                int close = data.IndexOf(')');
                if (close < 0 || close + 1 >= data.Length || data[close + 1] != ':')
                {
                    throw new RegFileParseException(sourceName, lineNumber, "некорректный hex-тип");
                }

                string typeText = data.Substring(4, close - 4).Trim();
                uint type;
                if (typeText.Length == 0
                    || !uint.TryParse(typeText, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out type))
                {
                    throw new RegFileParseException(sourceName, lineNumber, "некорректный hex-тип");
                }

                return new RegValueOperation(
                    name,
                    false,
                    type,
                    ParseHexBytes(data.Substring(close + 2), lineNumber, sourceName));
            }

            throw new RegFileParseException(sourceName, lineNumber, "неизвестный формат данных значения");
        }

        private static bool ParseQuoted(
            string text,
            int start,
            out string value,
            out int nextIndex,
            out string error)
        {
            value = string.Empty;
            nextIndex = start;
            error = string.Empty;

            if (start >= text.Length || text[start] != '"')
            {
                error = "ожидалась строка в кавычках";
                return false;
            }

            var valueBuilder = new StringBuilder();
            for (int i = start + 1; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '\\' && i + 1 < text.Length)
                {
                    i++;
                    valueBuilder.Append(text[i]);
                    continue;
                }

                if (c == '"')
                {
                    value = valueBuilder.ToString();
                    nextIndex = i + 1;
                    return true;
                }

                valueBuilder.Append(c);
            }

            error = "не закрыта строка в кавычках";
            return false;
        }

        private static byte[] ParseHexBytes(string text, int lineNumber, string sourceName)
        {
            string trimmed = text.Trim();
            if (trimmed.Length == 0)
            {
                return new byte[0];
            }

            string[] parts = trimmed.Split(',');
            var bytes = new byte[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i].Trim();
                byte value;
                if (part.Length == 0
                    || part.Length > 2
                    || !byte.TryParse(part, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value))
                {
                    throw new RegFileParseException(sourceName, lineNumber, "некорректный hex-байт: " + part);
                }

                bytes[i] = value;
            }

            return bytes;
        }

        private sealed class LogicalLine
        {
            public LogicalLine(int lineNumber, string text)
            {
                LineNumber = lineNumber;
                Text = text;
            }

            public int LineNumber { get; }

            public string Text { get; }
        }

        private static List<LogicalLine> FoldContinuations(string text, string sourceName)
        {
            var result = new List<LogicalLine>();
            int lineNumber = 0;
            var builder = new StringBuilder();
            int startLine = 0;
            bool continuing = false;

            foreach (string raw in SplitLines(text))
            {
                lineNumber++;
                string line;
                if (continuing)
                {
                    // Пробелы в начале следующей строки после '\' regedit игнорирует.
                    line = raw.TrimStart();
                    continuing = false;
                }
                else
                {
                    startLine = lineNumber;
                    line = raw;
                }

                bool continuation = EndsWithContinuation(line);
                if (continuation)
                {
                    line = line.Substring(0, line.Length - 1);
                    continuing = true;
                }

                builder.Append(line);
                if (continuation)
                {
                    continue;
                }

                result.Add(new LogicalLine(startLine, builder.ToString()));
                builder.Length = 0;
            }

            if (builder.Length > 0 || continuing)
            {
                result.Add(new LogicalLine(startLine, builder.ToString()));
            }

            return result;
        }

        private static bool EndsWithContinuation(string line)
        {
            if (line.Length == 0 || line[line.Length - 1] != '\\')
            {
                return false;
            }

            bool inQuote = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (inQuote && c == '\\' && i + 1 < line.Length)
                {
                    i++;
                    continue;
                }

                if (c == '"')
                {
                    inQuote = !inQuote;
                }
            }

            return !inQuote;
        }

        private static IEnumerable<string> SplitLines(string text)
        {
            var lines = new List<string>();
            var builder = new StringBuilder();
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '\r' || c == '\n')
                {
                    lines.Add(builder.ToString());
                    builder.Length = 0;
                    if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                    {
                        i++;
                    }
                }
                else
                {
                    builder.Append(c);
                }
            }

            lines.Add(builder.ToString());
            return lines;
        }

        private static string Decode(byte[] bytes)
        {
            if (bytes == null)
            {
                throw new ArgumentNullException(nameof(bytes));
            }

            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            {
                return new UnicodeEncoding(false, false).GetString(bytes, 2, bytes.Length - 2);
            }

            if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            {
                return new UnicodeEncoding(true, false).GetString(bytes, 2, bytes.Length - 2);
            }

            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            {
                return new UTF8Encoding(false).GetString(bytes, 3, bytes.Length - 3);
            }

            try
            {
                return new UTF8Encoding(false, true).GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                return Encoding.Default.GetString(bytes);
            }
        }
    }
}
