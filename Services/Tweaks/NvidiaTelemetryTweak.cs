using Microsoft.Win32;

namespace WOTBO.Services.Tweaks
{
    /// <summary>NVIDIA: отключает телеметрию и подробные логи драйвера.</summary>
    public sealed class NvidiaTelemetryTweak : NvidiaValueListTweak
    {
        private static readonly TweakValue[] Items =
        {
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RMNvTelemetryCollection", 0),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RMNvTelemetryTest", 0),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RMNvLog", 0),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RMIntrDetailedLogs", 0),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "MaxPerfWithPerfMon", 0),
        };

        public override string Id
        {
            get { return "gpu.nvtelemetry"; }
        }

        public override string Category
        {
            get { return "GPU"; }
        }

        protected override TweakValue[] Values
        {
            get { return Items; }
        }
    }
}
