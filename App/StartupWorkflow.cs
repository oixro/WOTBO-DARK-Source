using System;
using Microsoft.Win32;
using WOTBO.App.Logging;
using WOTBO.Services.Processes;
using WOTBO.Services.Registry;
using WOTBO.Services.State;

namespace WOTBO.App
{
    /// <summary>Шаги старта, которые не связаны с контролами формы.</summary>
    public sealed class StartupWorkflow
    {
        private readonly IRegistryService _registry;
        private readonly IProcessService _processes;
        private readonly TweakStateStore _store;
        private readonly IAppLogger _log;

        public StartupWorkflow(
            IRegistryService registry,
            IProcessService processes,
            TweakStateStore store,
            IAppLogger log)
        {
            _registry = registry ?? throw new ArgumentNullException(nameof(registry));
            _processes = processes ?? throw new ArgumentNullException(nameof(processes));
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _log = log ?? throw new ArgumentNullException(nameof(log));
        }

        /// <summary>Завершает предыдущий экземпляр, если он уже запущен.</summary>
        public void EnsureSingleInstance(string exename, string exepath)
        {
            if (InstanceGuard.TryAcquire())
            {
                return;
            }

            _log.Warn("App", "InstanceExists, relaunch");
            try
            {
                // Убиваем только процессы с тем же именем и запускаем новый
                // экземпляр. Ошибка запуска должна быть видна в логе.
                var result = _processes
                    .RunAsync(
                        "cmd.exe",
                        "/c taskkill /f /im \"" + exename + "\" & \"" + exepath + "\"",
                        15000,
                        null)
                    .GetAwaiter()
                    .GetResult();
                _log.Info("App", "перезапуск: код " + result.ExitCode);
            }
            catch (Exception exception)
            {
                _log.Error("App", "не удалось перезапустить экземпляр", exception);
            }
        }

        public bool IsEulaAccepted()
        {
            return _registry.GetValue(RegistryHive.CurrentUser, RegistryPaths.AppRoot, "eula") != null;
        }

        public void AcceptEula()
        {
            _registry.WriteValue(RegistryHive.CurrentUser, RegistryPaths.AppRoot, "eula", 1);
        }

        public void MigrateState()
        {
            _store.MigrateLegacyFlags();
        }
    }
}
