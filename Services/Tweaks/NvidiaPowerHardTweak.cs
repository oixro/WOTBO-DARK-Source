using Microsoft.Win32;

namespace WOTBO.Services.Tweaks
{
    /// <summary>NVIDIA: непроверенные параметры питания драйвера (ASPM, GC6, RTD3, ELPG, PLL).</summary>
    public sealed class NvidiaPowerHardTweak : NvidiaValueListTweak
    {
        private static readonly TweakValue[] Items =
        {
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RmDisableACPI", 0x3FF),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RMDisableGpuASPMFlags", 3),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RMPowerFeature", 0x54455555),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RMPowerFeature2", 0x05555555),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RMOPSB", 0x2AA2),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RmClkPowerOffDramPllWhenUnused", 0),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RmMIONoPowerOff", 1),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RMClkSlowDown", 0x05400000),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RM2779240", 5),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RmOverrideIdleSlowdownSettings", 0),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RmPmgrPwrPolicyOverride", 0xF),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RmRcWatchdog", 0),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RmThermPolicySwSlowdownOverride", 1),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RmThermPolicyOverride", 1),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RmOptp2LowerMclk", 0),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "VarBusLinkWidth", 2),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RMDisableOptimalPowerForPadlinkPll", 1),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RMGC6Feature", 0x0AA800),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RMGC6Parameters", 0x3F),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RMForceRtd3D3Hot", 2),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RMElpgStateOnInit", 3),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RmPgCtrlParameters", 0x15555155),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RmDwbMscg", 1),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RmDisableVblankMscg", 1),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RmLpwrCtrlMsLtcParameters", 5),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RmLpwrCtrlMsDifrSwAsrParameters", 0x1555),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RmLpwrCtrlMsDifrCgParameters", 0x555),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RmPgCtrlDiParameters", 0x15),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RmPgCtrlGrParameters", 0x55555554),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RmLpwrCtrlGrRgParameters", 0x05455555),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RMPcieLtrOverride", 0x8005),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RmFbhubRelaxedOrderingOverride", 0x4D5),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RmEnableRmTaskWatchcat", 0),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RmGlobalPoisonOverride", 2),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RmDisableGlobalCeUtils", 1),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RMDiWakeupTimer", unchecked((int)0x80000000)),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RMOnDemandVBlank", 1),
            new TweakValue(RegistryHive.LocalMachine, NvidiaRegistry.AdapterTemplate, "RM572548", 1),
        };

        public override string Id
        {
            get { return "gpu.nvpowerhard"; }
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
