using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using Microsoft.Win32;
using WOTBO.App;
using WOTBO.App.Logging;
using WOTBO.Services.Privileges;

namespace WOTBO.Services.Registry
{
    /// <summary>
    /// Нативный импорт .reg-файлов через Win32 API. Секции HKCU всегда
    /// применяются от текущего пользователя; машинные секции сначала
    /// пробуются обычным путём и только при отказе доступа повторяются под
    /// токеном TrustedInstaller.
    /// </summary>
    public static class RegFileImporter
    {
        private const string Category = "Registry";

        private sealed class OperationError
        {
            public OperationError(string target, string operation, int errorCode, string message)
            {
                Target = target;
                Operation = operation;
                ErrorCode = errorCode;
                Message = message;
            }

            public string Target { get; }

            public string Operation { get; }

            public int ErrorCode { get; }

            public string Message { get; }
        }

        public static void Import(IAppLogger log, string category, string path)
        {
            ImportInternal(log, category, path, false);
        }

        public static void ImportElevated(IAppLogger log, string category, string path)
        {
            ImportInternal(log, category, path, true);
        }

        private static void ImportInternal(IAppLogger log, string category, string path, bool forceElevated)
        {
            IAppLogger logger = log ?? new NullAppLogger();
            string cat = string.IsNullOrEmpty(category) ? Category : category;

            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                string missing = "файл .reg не найден: " + (path ?? "<null>");
                logger.Error(cat, missing, null);
                throw new FileNotFoundException(missing, path);
            }

            RegFileDocument document;
            try
            {
                document = RegFileParser.ParseFile(path);
            }
            catch (RegFileParseException exception)
            {
                logger.Error(cat, "не удалось разобрать .reg: " + exception.Message, exception);
                throw;
            }

            var watch = Stopwatch.StartNew();
            var failures = new List<string>();
            int successfulSections = 0;

            foreach (RegSection section in document.Sections)
            {
                RegistryHive hive;
                string subKey;
                if (!NativeRegistry.TryParseFullPath(section.KeyPath, out hive, out subKey))
                {
                    string message = "неизвестный корень ключа: " + section.KeyPath;
                    failures.Add(message);
                    logger.Error(cat, message, null);
                    continue;
                }

                bool machine = RegFileParser.IsMachineKey(section.KeyPath);
                string failure;
                bool ok = ApplySection(
                    section,
                    hive,
                    subKey,
                    logger,
                    cat,
                    machine && forceElevated,
                    machine,
                    out failure);
                if (ok)
                {
                    successfulSections++;
                }
                else
                {
                    failures.Add(failure);
                }
            }

            int elapsed = (int)watch.ElapsedMilliseconds;
            logger.Info(
                cat,
                "импорт .reg " + path + ": секций " + document.Sections.Count
                + ", успешно " + successfulSections + ", ошибок " + failures.Count
                + ", за " + elapsed + " мс");

            if (failures.Count > 0)
            {
                string message = "Не удалось импортировать .reg " + path + ": ошибок "
                    + failures.Count + ". " + string.Join("; ", failures.ToArray());
                logger.Error(cat, message, null);
                throw new InvalidOperationException(message);
            }
        }

        private static bool ApplySection(
            RegSection section,
            RegistryHive hive,
            string subKey,
            IAppLogger log,
            string category,
            bool forceElevated,
            bool machine,
            out string failure)
        {
            failure = string.Empty;
            List<OperationError> errors;
            bool elevatedUsed = forceElevated;

            if (forceElevated)
            {
                try
                {
                    using (TrustedInstaller.Enter(log, category, "импорт секции " + section.KeyPath))
                    {
                        errors = ApplyCore(section, hive, subKey, log, category, true);
                    }
                }
                catch (Exception exception)
                {
                    failure = "[TI] " + section.KeyPath + ": ошибка TrustedInstaller: "
                        + Win32ErrorText.Describe(exception);
                    log.Error(category, "[TI] не удалось импортировать секцию " + section.KeyPath
                        + " через TrustedInstaller: " + Win32ErrorText.Describe(exception), exception);
                    return false;
                }
            }
            else
            {
                errors = ApplyCore(section, hive, subKey, log, category, false);
                if (errors.Count > 0 && machine && HasAccessDenied(errors))
                {
                    log.Warn(
                        category,
                        "секция " + section.KeyPath + " не применилась обычным путём (доступ запрещён),"
                        + " повторяю через TrustedInstaller");
                    try
                    {
                        using (TrustedInstaller.Enter(log, category, "импорт секции " + section.KeyPath))
                        {
                            errors = ApplyCore(section, hive, subKey, log, category, true);
                        }

                        elevatedUsed = true;
                    }
                    catch (Exception exception)
                    {
                        failure = "[TI] " + section.KeyPath + ": ошибка TrustedInstaller: "
                            + Win32ErrorText.Describe(exception);
                        log.Error(category, "[TI] не удалось импортировать секцию " + section.KeyPath
                            + " через TrustedInstaller: " + Win32ErrorText.Describe(exception), exception);
                        return false;
                    }
                }
            }

            if (errors.Count == 0)
            {
                if (elevatedUsed)
                {
                    log.Info(category, "секция " + section.KeyPath + " импортирована через TrustedInstaller");
                }
                else
                {
                    log.Debug(category, "секция " + section.KeyPath + " применена");
                }

                return true;
            }

            string errorPrefix = elevatedUsed ? "[TI] " : string.Empty;
            var parts = new List<string>();
            foreach (OperationError error in errors)
            {
                string message = errorPrefix + Win32ErrorText.Format(
                    "не удалось выполнить " + error.Operation,
                    error.Target,
                    error.ErrorCode,
                    error.Message);
                log.Error(category, message, null);
                parts.Add(message);
            }

            failure = section.KeyPath + ": " + string.Join("; ", parts.ToArray());
            return false;
        }

        private static List<OperationError> ApplyCore(
            RegSection section,
            RegistryHive hive,
            string subKey,
            IAppLogger log,
            string category,
            bool elevated)
        {
            var errors = new List<OperationError>();
            string prefix = elevated ? "[TI] " : string.Empty;

            if (section.Delete)
            {
                string target = HiveName(hive) + "\\" + subKey;
                var watch = Stopwatch.StartNew();
                try
                {
                    NativeRegistry.DeleteKeyTree(hive, subKey);
                    LogSuccess(
                        log,
                        category,
                        elevated,
                        prefix + "удаление ключа " + target + " (" + watch.ElapsedMilliseconds + " мс)");
                }
                catch (Win32Exception exception)
                {
                    errors.Add(new OperationError(target, "удаление ключа", exception.NativeErrorCode, exception.Message));
                }

                return errors;
            }

            string keyTarget = HiveName(hive) + "\\" + subKey;
            var keyWatch = Stopwatch.StartNew();
            try
            {
                NativeRegistry.CreateKey(hive, subKey);
                LogSuccess(
                    log,
                    category,
                    elevated,
                    prefix + "создание ключа " + keyTarget + " (" + keyWatch.ElapsedMilliseconds + " мс)");
            }
            catch (Win32Exception exception)
            {
                errors.Add(new OperationError(keyTarget, "создание ключа", exception.NativeErrorCode, exception.Message));
            }

            foreach (RegValueOperation operation in section.Values)
            {
                string valueTarget = keyTarget + "\\" + (operation.Name.Length == 0 ? "@" : operation.Name);
                var watch = Stopwatch.StartNew();
                try
                {
                    if (operation.Delete)
                    {
                        NativeRegistry.DeleteValue(hive, subKey, operation.Name);
                        LogSuccess(
                            log,
                            category,
                            elevated,
                            prefix + "удаление значения " + valueTarget + " (" + watch.ElapsedMilliseconds + " мс)");
                    }
                    else
                    {
                        NativeRegistry.SetRawValue(hive, subKey, operation.Name, operation.Type, operation.Data);
                        LogSuccess(
                            log,
                            category,
                            elevated,
                            prefix + "запись " + valueTarget + " (" + KindName(operation.Type)
                            + ", " + SizeText.Format(operation.Data.Length) + ", "
                            + watch.ElapsedMilliseconds + " мс)");
                    }
                }
                catch (Win32Exception exception)
                {
                    string operationName = operation.Delete ? "удаление значения" : "запись";
                    errors.Add(new OperationError(valueTarget, operationName, exception.NativeErrorCode, exception.Message));
                }
            }

            return errors;
        }

        private static void LogSuccess(IAppLogger log, string category, bool elevated, string message)
        {
            if (elevated)
            {
                log.Info(category, message);
            }
            else
            {
                log.Debug(category, message);
            }
        }

        private static bool HasAccessDenied(List<OperationError> errors)
        {
            foreach (OperationError error in errors)
            {
                if (error.ErrorCode == NativeRegistry.ErrorAccessDenied)
                {
                    return true;
                }
            }

            return false;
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

        private static string KindName(uint type)
        {
            switch (type)
            {
                case RegistryValueCodec.RegNone: return "REG_NONE";
                case RegistryValueCodec.RegSz: return "REG_SZ";
                case RegistryValueCodec.RegExpandSz: return "REG_EXPAND_SZ";
                case RegistryValueCodec.RegBinary: return "REG_BINARY";
                case RegistryValueCodec.RegDword: return "REG_DWORD";
                case RegistryValueCodec.RegDwordBigEndian: return "REG_DWORD_BIG_ENDIAN";
                case RegistryValueCodec.RegLink: return "REG_LINK";
                case RegistryValueCodec.RegMultiSz: return "REG_MULTI_SZ";
                case RegistryValueCodec.RegQword: return "REG_QWORD";
                default: return "тип 0x" + type.ToString("x", CultureInfo.InvariantCulture);
            }
        }
    }
}
