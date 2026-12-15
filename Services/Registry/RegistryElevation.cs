using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Microsoft.Win32;
using WOTBO.App;
using WOTBO.App.Logging;
using WOTBO.Services.Processes;

namespace WOTBO.Services.Registry
{
    /// <summary>
    /// Операции с ветками, которые принадлежат TrustedInstaller.
    ///
    /// Администратору такие ключи доступны только на чтение: например,
    /// <c>HKCR\CLSID\...</c>, <c>BackgroundAudioPolicy</c> и часть
    /// <c>.NETFramework</c>. Поэтому после обычной ошибки доступа значение
    /// пишется небольшим .reg-файлом через <c>su.exe /wrs</c> (TrustedInstaller).
    ///
    /// Пользовательский улей HKCU так не трогаем: у TrustedInstaller он свой.
    /// </summary>
    internal static class RegistryElevation
    {
        private const string Category = "Registry";
        private static readonly Encoding RegEncoding = new UnicodeEncoding(false, true);

        public static bool CanElevate(RegistryHive hive)
        {
            return hive != RegistryHive.CurrentUser;
        }

        public static bool TryWriteValue(
            IAppLogger log,
            RegistryHive hive,
            string keyPath,
            string name,
            object value,
            RegistryValueKind kind)
        {
            if (!CanElevate(hive))
            {
                return false;
            }

            string file = null;
            try
            {
                file = TempFile();
                File.WriteAllText(
                    file,
                    BuildValueFile(hive, keyPath, name, value, kind, false),
                    RegEncoding);

                return Import(log, file, Format("запись", hive, keyPath, name));
            }
            catch (Exception exception)
            {
                log.Error(Category, "не удалось записать защищённое значение через su.exe: "
                    + Format(null, hive, keyPath, name), exception);
                return false;
            }
            finally
            {
                TryDelete(file);
            }
        }

        public static bool TryDeleteValue(
            IAppLogger log,
            RegistryHive hive,
            string keyPath,
            string name)
        {
            if (!CanElevate(hive))
            {
                return false;
            }

            string file = null;
            try
            {
                file = TempFile();
                File.WriteAllText(
                    file,
                    BuildValueFile(hive, keyPath, name, null, RegistryValueKind.String, true),
                    RegEncoding);

                return Import(log, file, Format("удаление значения", hive, keyPath, name));
            }
            catch (Exception exception)
            {
                log.Error(Category, "не удалось удалить защищённое значение через su.exe: "
                    + Format(null, hive, keyPath, name), exception);
                return false;
            }
            finally
            {
                TryDelete(file);
            }
        }

        public static bool TryDeleteKey(IAppLogger log, RegistryHive hive, string keyPath)
        {
            if (!CanElevate(hive))
            {
                return false;
            }

            string file = null;
            try
            {
                var text = new StringBuilder();
                text.Append("Windows Registry Editor Version 5.00\r\n\r\n");
                text.Append("[-").Append(HiveName(hive)).Append('\\').Append(Normalize(keyPath)).Append("]\r\n");

                file = TempFile();
                File.WriteAllText(file, text.ToString(), RegEncoding);

                return Import(log, file, Format("удаление ключа", hive, keyPath, null));
            }
            catch (Exception exception)
            {
                log.Error(Category, "не удалось удалить защищённый ключ через su.exe: "
                    + Format(null, hive, keyPath, null), exception);
                return false;
            }
            finally
            {
                TryDelete(file);
            }
        }

        /// <summary>
        /// Импортировать готовый .reg через TrustedInstaller. Файл сначала
        /// копируется в C:\Windows\Temp: служебная учётная запись не всегда
        /// может читать профиль пользователя.
        /// </summary>
        public static bool TryImportFile(IAppLogger log, string sourceFile, string description)
        {
            if (string.IsNullOrEmpty(sourceFile) || !File.Exists(sourceFile))
            {
                log.Error(Category, "файл .reg для su.exe не найден: " + (sourceFile ?? "<null>"), null);
                return false;
            }

            string copy = null;
            try
            {
                copy = TempFile();
                File.Copy(sourceFile, copy, true);
                return Import(log, copy, description);
            }
            catch (Exception exception)
            {
                log.Error(Category, "не удалось импортировать .reg через su.exe: " + description, exception);
                return false;
            }
            finally
            {
                TryDelete(copy);
            }
        }

        /// <summary>
        /// Повторить импорт .reg по секциям, когда обычный reg.exe вернул
        /// ошибку. Машинные секции при отказе доступа повторяются через
        /// TrustedInstaller, пользовательские — только обычным путём.
        /// </summary>
        public static bool TryImportSections(IAppLogger log, string sourceFile)
        {
            if (string.IsNullOrEmpty(sourceFile) || !File.Exists(sourceFile))
            {
                return false;
            }

            string text;
            try
            {
                text = File.ReadAllText(sourceFile);
            }
            catch (Exception exception)
            {
                log.Error(Category, "не удалось прочитать .reg для повторного импорта: " + sourceFile, exception);
                return false;
            }

            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            var sections = new List<KeyValuePair<string, bool>>();
            var current = new StringBuilder();
            bool currentIsSystem = false;
            bool hasCurrent = false;

            foreach (string line in lines)
            {
                string trimmed = line.Trim();
                bool isHeader = trimmed.StartsWith("[", StringComparison.Ordinal)
                    && trimmed.EndsWith("]", StringComparison.Ordinal);

                if (isHeader)
                {
                    if (hasCurrent && current.Length > 0)
                    {
                        sections.Add(new KeyValuePair<string, bool>(current.ToString(), currentIsSystem));
                    }

                    current.Length = 0;
                    current.Append(trimmed).Append("\r\n");
                    currentIsSystem = IsSystemSection(trimmed);
                    hasCurrent = true;
                }
                else if (hasCurrent)
                {
                    current.Append(line).Append("\r\n");
                }
            }

            if (hasCurrent && current.Length > 0)
            {
                sections.Add(new KeyValuePair<string, bool>(current.ToString(), currentIsSystem));
            }

            if (sections.Count == 0)
            {
                return false;
            }

            bool allDone = true;

            foreach (KeyValuePair<string, bool> item in sections)
            {
                string file = null;
                try
                {
                    file = TempFile();
                    File.WriteAllText(
                        file,
                        "Windows Registry Editor Version 5.00\r\n\r\n" + item.Key,
                        RegEncoding);

                    ProcessOutput normal = AppServices.Processes.RunAsync(
                        "reg.exe",
                        "import \"" + file + "\"",
                        120000,
                        null).GetAwaiter().GetResult();

                    if (normal.ExitCode == 0)
                    {
                        continue;
                    }

                    if (!item.Value)
                    {
                        allDone = false;
                        log.Error(
                            Category,
                            "пользовательская секция .reg не импортировалась: "
                            + FirstLine(item.Key) + " (" + normal.Text.Trim() + ")",
                            null);
                        continue;
                    }

                    log.Warn(
                        Category,
                        "секция .reg не импортировалась обычным путём, повторяю через su.exe: "
                        + FirstLine(item.Key) + " (" + normal.Text.Trim() + ")");

                    if (!Import(log, file, "защищённая секция " + FirstLine(item.Key)))
                    {
                        allDone = false;
                    }
                }
                catch (Exception exception)
                {
                    allDone = false;
                    log.Error(Category, "не удалось импортировать секцию .reg: " + sourceFile, exception);
                }
                finally
                {
                    TryDelete(file);
                }
            }

            return allDone;
        }

        private static string FirstLine(string section)
        {
            int index = section.IndexOf('\n');
            return (index < 0 ? section : section.Substring(0, index)).Trim();
        }

        private static bool Import(IAppLogger log, string file, string description)
        {
            string su = AppServices.Workspace.SuExecutable;
            if (!File.Exists(su))
            {
                log.Error(Category, "su.exe не найден для защищённой операции: " + su, null);
                return false;
            }

            ProcessOutput result = AppServices.Processes.RunSuperResult(
                "reg.exe import \"" + file + "\"",
                su);

            if (result.ExitCode == 0)
            {
                log.Info(Category, "su.exe: " + description + " выполнено");
                return true;
            }

            log.Error(
                Category,
                "su.exe: " + description + " завершилось с кодом " + result.ExitCode
                + (string.IsNullOrWhiteSpace(result.Text) ? string.Empty : ": " + result.Text.Trim()),
                null);
            return false;
        }

        private static string BuildValueFile(
            RegistryHive hive,
            string keyPath,
            string name,
            object value,
            RegistryValueKind kind,
            bool delete)
        {
            var text = new StringBuilder();
            text.Append("Windows Registry Editor Version 5.00\r\n\r\n");
            text.Append('[').Append(HiveName(hive)).Append('\\').Append(Normalize(keyPath)).Append("]\r\n");
            text.Append(FormatValue(name, value, kind, delete)).Append("\r\n");
            return text.ToString();
        }

        private static string FormatValue(
            string name,
            object value,
            RegistryValueKind kind,
            bool delete)
        {
            string prefix = string.IsNullOrEmpty(name) ? "@" : Quote(name);
            if (delete)
            {
                return prefix + "=-";
            }

            switch (kind)
            {
                case RegistryValueKind.String:
                    return prefix + "=" + Quote(Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty);

                case RegistryValueKind.ExpandString:
                    return prefix + "=hex(2):" + ToHex(UnicodeZ(Convert.ToString(value, CultureInfo.InvariantCulture)));

                case RegistryValueKind.MultiString:
                    string[] lines = value as string[] ?? new string[0];
                    var multi = new List<byte>();
                    foreach (string line in lines)
                    {
                        multi.AddRange(UnicodeZ(line));
                    }
                    multi.Add(0);
                    multi.Add(0);
                    return prefix + "=hex(7):" + ToHex(multi.ToArray());

                case RegistryValueKind.DWord:
                    uint dword = unchecked((uint)Convert.ToInt32(value, CultureInfo.InvariantCulture));
                    return prefix + "=dword:" + dword.ToString("x8", CultureInfo.InvariantCulture);

                case RegistryValueKind.QWord:
                    long qword = Convert.ToInt64(value, CultureInfo.InvariantCulture);
                    byte[] qbytes = BitConverter.GetBytes(qword);
                    return prefix + "=hex(b):" + ToHex(qbytes);

                case RegistryValueKind.Unknown:
                    return prefix + "=hex(0):" + ToHex(value as byte[] ?? new byte[0]);

                default:
                    return prefix + "=hex:" + ToHex(value as byte[] ?? new byte[0]);
            }
        }

        private static byte[] UnicodeZ(string value)
        {
            byte[] bytes = Encoding.Unicode.GetBytes(value ?? string.Empty);
            var result = new byte[bytes.Length + 2];
            Buffer.BlockCopy(bytes, 0, result, 0, bytes.Length);
            return result;
        }

        private static string ToHex(byte[] bytes)
        {
            var text = new StringBuilder();
            for (int i = 0; i < bytes.Length; i++)
            {
                if (i > 0)
                {
                    text.Append(',');
                    if (i % 25 == 0)
                    {
                        text.Append("\\\r\n  ");
                    }
                }

                text.Append(bytes[i].ToString("x2", CultureInfo.InvariantCulture));
            }

            return text.ToString();
        }

        private static string Quote(string value)
        {
            return "\"" + (value ?? string.Empty)
                .Replace("\\", "\\\\")
                .Replace("\"", "\\\"") + "\"";
        }

        private static bool IsSystemSection(string header)
        {
            string value = header.Trim();
            if (value.StartsWith("[-", StringComparison.Ordinal))
            {
                value = value.Substring(2);
            }
            else if (value.StartsWith("[", StringComparison.Ordinal))
            {
                value = value.Substring(1);
            }

            int slash = value.IndexOf('\\');
            string root = slash < 0 ? value : value.Substring(0, slash);
            root = root.TrimEnd(']');

            return string.Equals(root, "HKEY_LOCAL_MACHINE", StringComparison.OrdinalIgnoreCase)
                || string.Equals(root, "HKLM", StringComparison.OrdinalIgnoreCase)
                || string.Equals(root, "HKEY_CLASSES_ROOT", StringComparison.OrdinalIgnoreCase)
                || string.Equals(root, "HKCR", StringComparison.OrdinalIgnoreCase)
                || string.Equals(root, "HKEY_USERS", StringComparison.OrdinalIgnoreCase)
                || string.Equals(root, "HKU", StringComparison.OrdinalIgnoreCase)
                || string.Equals(root, "HKEY_CURRENT_CONFIG", StringComparison.OrdinalIgnoreCase)
                || string.Equals(root, "HKCC", StringComparison.OrdinalIgnoreCase);
        }

        private static string TempFile()
        {
            string directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                "Temp");
            Directory.CreateDirectory(directory);
            return Path.Combine(directory, "wotbo-" + Guid.NewGuid().ToString("N") + ".reg");
        }

        private static void TryDelete(string file)
        {
            if (string.IsNullOrEmpty(file))
            {
                return;
            }

            try
            {
                if (File.Exists(file))
                {
                    File.Delete(file);
                }
            }
            catch
            {
            }
        }

        private static string HiveName(RegistryHive hive)
        {
            switch (hive)
            {
                case RegistryHive.CurrentUser: return "HKEY_CURRENT_USER";
                case RegistryHive.ClassesRoot: return "HKEY_CLASSES_ROOT";
                case RegistryHive.Users: return "HKEY_USERS";
                case RegistryHive.CurrentConfig: return "HKEY_CURRENT_CONFIG";
                default: return "HKEY_LOCAL_MACHINE";
            }
        }

        private static string Normalize(string keyPath)
        {
            return (keyPath ?? string.Empty).Trim('\\');
        }

        private static string Format(string operation, RegistryHive hive, string keyPath, string valueName)
        {
            string target = string.IsNullOrEmpty(valueName)
                ? string.Format(CultureInfo.InvariantCulture, "{0}\\{1}", hive, Normalize(keyPath))
                : string.Format(CultureInfo.InvariantCulture, "{0}\\{1}\\{2}", hive, Normalize(keyPath), valueName);

            return string.IsNullOrEmpty(operation) ? target : operation + " " + target;
        }
    }
}
