using Microsoft.Win32;

namespace WOTBO.Services.Tweaks
{
    /// <summary>NVIDIA: отключает ECC, коррекцию ошибок и фоновые скрабберы памяти.</summary>
    public sealed class NvidiaEccTweak : NvidiaValueListTweak
    {
        private static readonly TweakValue[] Items =
        {
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RMAERRForceDisable", 1),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RMNoECCFuseCheck", 1),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RMDisableRCOnDBE", 1),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RM1441072", 1),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RMAERRHandling", 0),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RMChkSuppl200405980Driv", 0x13deed31),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RMNoECCFBScrub", 1),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RMDisableScrubOnFree", 1),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RMDisableAsyncMemScrub", 1),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RMDisableFastScrubber", 1),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RMUcodeEncryption", 0x15555),
        };

        public override string Id
        {
            get { return "gpu.nvecc"; }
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
