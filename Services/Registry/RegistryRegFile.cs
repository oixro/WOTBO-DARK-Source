using System;
using WOTBO.App.Logging;

namespace WOTBO.Services.Registry
{
    /// <summary>
    /// Импорт .reg-файла с проверкой результата. Разбор и применение идут
    /// нативно через Win32 API; машинные секции при отказе доступа
    /// повторяются под токеном TrustedInstaller.
    /// </summary>
    internal static class RegistryRegFile
    {
        public static void Import(IAppLogger log, string category, string path)
        {
            RegFileImporter.Import(log, category, path);
        }
    }
}
