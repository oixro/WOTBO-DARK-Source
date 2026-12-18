using System;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;
using WOTBO.App.Logging;
using WOTBO.Services.Privileges;

namespace WOTBO.Services.Registry
{
    /// <summary>
    /// Операции с ветками, которые принадлежат TrustedInstaller.
    ///
    /// Администратору такие ключи доступны только на чтение: например,
    /// <c>HKCR\CLSID\...</c>, <c>BackgroundAudioPolicy</c> и часть
    /// <c>.NETFramework</c>. После отказа доступа те же операции
    /// выполняются напрямую через Win32 под потоковым токеном
    /// TrustedInstaller (TrustedInstallerScope), без временных .reg-файлов и
    /// внешних процессов.
    ///
    /// Пользовательский улей HKCU так не трогаем: у TrustedInstaller он свой.
    /// </summary>
    internal static class RegistryElevation
    {
        private const string Category = "Registry";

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

            string path = Normalize(keyPath);
            string target = Format(null, hive, path, name);
            string operation = "запись " + target + " (" + kind + ")";
            return RunElevated(log, operation, delegate
            {
                NativeRegistry.SetValue(hive, path, name, value, kind);
            });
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

            string path = Normalize(keyPath);
            string target = Format(null, hive, path, name);
            return RunElevated(log, "удаление значения " + target, delegate
            {
                NativeRegistry.DeleteValue(hive, path, name);
            });
        }

        public static bool TryDeleteKey(IAppLogger log, RegistryHive hive, string keyPath)
        {
            if (!CanElevate(hive))
            {
                return false;
            }

            string path = Normalize(keyPath);
            string target = Format(null, hive, path, null);
            return RunElevated(log, "удаление ключа " + target, delegate
            {
                NativeRegistry.DeleteKeyTree(hive, path);
            });
        }

        public static bool TryImportFile(IAppLogger log, string sourceFile, string description)
        {
            if (string.IsNullOrEmpty(sourceFile) || !File.Exists(sourceFile))
            {
                log.Error(Category, "файл .reg для TrustedInstaller не найден: " + (sourceFile ?? "<null>"), null);
                return false;
            }

            try
            {
                RegFileImporter.ImportElevated(log, Category, sourceFile);
                log.Info(Category, "[TI] импорт .reg выполнен: " + description);
                return true;
            }
            catch (Exception exception)
            {
                log.Error(Category, "не удалось импортировать .reg через TrustedInstaller: " + description, exception);
                return false;
            }
        }

        public static bool TryImportSections(IAppLogger log, string sourceFile)
        {
            if (string.IsNullOrEmpty(sourceFile) || !File.Exists(sourceFile))
            {
                return false;
            }

            try
            {
                RegFileImporter.Import(log, Category, sourceFile);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool RunElevated(IAppLogger log, string operation, Action action)
        {
            var watch = Stopwatch.StartNew();
            try
            {
                using (TrustedInstaller.Enter(log, Category, operation))
                {
                    action();
                }

                log.Info(Category, "[TI] " + operation + ": выполнено за " + watch.ElapsedMilliseconds + " мс");
                return true;
            }
            catch (Exception exception)
            {
                log.Error(
                    Category,
                    "[TI] " + operation + ": ошибка за " + watch.ElapsedMilliseconds + " мс: "
                    + Win32ErrorText.Describe(exception),
                    exception);
                return false;
            }
        }

        private static string Normalize(string keyPath)
        {
            return (keyPath ?? string.Empty).Trim('\\');
        }

        private static string Format(string operation, RegistryHive hive, string keyPath, string valueName)
        {
            string target = string.IsNullOrEmpty(valueName)
                ? hive + "\\" + keyPath
                : hive + "\\" + keyPath + "\\" + valueName;
            return string.IsNullOrEmpty(operation) ? target : operation + " " + target;
        }
    }
}
