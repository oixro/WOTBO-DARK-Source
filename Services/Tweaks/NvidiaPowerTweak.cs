using Microsoft.Win32;

namespace WOTBO.Services.Tweaks
{
    /// <summary>NVIDIA: PowerMizer на максимум, динамические p-state отключены.</summary>
    public sealed class NvidiaPowerTweak : NvidiaValueListTweak
    {
        private static readonly TweakValue[] Items =
        {
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "DisableDynamicPstate", 1),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "PowerMizerEnable", 1),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "PowerMizerLevel", 1),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "PowerMizerLevelAC", 1),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "PowerMizerHardLevel", 1),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "PowerMizerHardLevelAC", 1),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "PowerMizerDefault", 1),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "PowerMizerDefaultAC", 1),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "DisableAsyncPstates", 1),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RmPerfCfOverride", 1),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RmPerfCfPolicyOverrides", 3),
        };

        public override string Id
        {
            get { return "gpu.nvpower"; }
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
