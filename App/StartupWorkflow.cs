using System;
using Microsoft.Win32;
using WOTBO.App.Logging;
using WOTBO.Services.Registry;
using WOTBO.Services.State;

namespace WOTBO.App
{
    /// <summary>Шаги старта, которые не связаны с контролами формы.</summary>
    public sealed class StartupWorkflow
    {
        private readonly IRegistryService _registry;
        private readonly TweakStateStore _store;
        private readonly IAppLogger _log;

        public StartupWorkflow(
            IRegistryService registry,
            TweakStateStore store,
            IAppLogger log)
        {
            _registry = registry ?? throw new ArgumentNullException(nameof(registry));
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _log = log ?? throw new ArgumentNullException(nameof(log));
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
