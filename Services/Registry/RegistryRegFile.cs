using System;
using System.IO;
using WOTBO.App.Logging;
using WOTBO.Services.Processes;

namespace WOTBO.Services.Registry
{
    /// <summary>
    /// Импорт .reg-файла с проверкой результата.
    ///
    /// <c>regedit /s</c> всегда возвращает 0, даже если часть ключей защищена.
    /// Поэтому сначала используется <c>reg.exe import</c> (он сообщает об
    /// ошибке кодом возврата), а защищённые машинные секции повторяются через
    /// <c>su.exe</c> (TrustedInstaller). Пользовательские секции HKCU через
    /// TrustedInstaller не импортируются — у него свой улей.
    /// </summary>
    internal static class RegistryRegFile
    {
        public static void Import(
            IProcessService processes,
            IAppLogger log,
            string category,
            string path)
        {
            if (!File.Exists(path))
            {
                throw new FileNotFoundException("Не найден .reg-файл: " + path, path);
            }

            ProcessOutput result = processes
                .RunAsync("reg.exe", "import \"" + path + "\"", 120000, null)
                .GetAwaiter()
                .GetResult();

            if (result.ExitCode == 0)
            {
                return;
            }

            log.Warn(
                category,
                "reg.exe import завершился с кодом " + result.ExitCode
                + (string.IsNullOrWhiteSpace(result.Text) ? string.Empty : ": " + result.Text.Trim())
                + "; повторяю защищённые секции через su.exe: " + path);

            if (RegistryElevation.TryImportSections(log, path))
            {
                return;
            }

            throw new InvalidOperationException(
                "reg.exe import завершился с кодом " + result.ExitCode + " для " + path
                + (string.IsNullOrWhiteSpace(result.Text) ? string.Empty : ": " + result.Text.Trim()));
        }
    }
}
