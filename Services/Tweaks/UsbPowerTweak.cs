using System;
using System.IO;
using System.Text;
using Microsoft.Win32;
using WOTBO.Services.Registry;

namespace WOTBO.Services.Tweaks
{
    /// <summary>
    /// USB power saving. .cmd-часть запускается через cmd.exe (не regedit!),
    /// а статические значения пишутся через RegistryService и попадают в бэкап.
    /// </summary>
    public sealed class UsbPowerTweak : TweakBase
    {
        public override string Id
        {
            get { return "main.usb"; }
        }

        public override string Category
        {
            get { return "Main"; }
        }

        public override TweakState Detect(TweakContext context)
        {
            return context.Registry.ValueExists(
                    RegistryHive.LocalMachine,
                    RegistryPaths.UsbHubHubg,
                    "DisableOnSoftRemove")
                ? TweakState.Applied
                : TweakState.NotApplied;
        }

        public override void Apply(TweakContext context)
        {
            string cmd = Path.Combine(context.Workspace.Root, "usbpowersaving.cmd");
            File.WriteAllText(cmd, WOTBO.Properties.Resources.usbpowersaving, Encoding.Default);

            var result = context.Processes
                .RunAsync("cmd.exe", "/c \"" + cmd + "\"", 120000, null)
                .GetAwaiter()
                .GetResult();
            if (result.ExitCode != 0)
            {
                throw new TweakApplyException(
                    "Скрипт USB power saving завершился с кодом " + result.ExitCode + ": " + result.Text);
            }

            context.Registry.WriteValue(RegistryHive.LocalMachine, RegistryPaths.UsbHubHubg, "DisableOnSoftRemove", 1, RegistryValueKind.DWord);
            context.Registry.WriteValue(RegistryHive.LocalMachine, RegistryPaths.Xusb22Parameters, "IoQueueWorkItem", 0x0a, RegistryValueKind.DWord);
            context.Registry.WriteValue(RegistryHive.LocalMachine, RegistryPaths.UsbXhciParameters, "IoQueueWorkItem", 0x0a, RegistryValueKind.DWord);
            context.Registry.WriteValue(RegistryHive.LocalMachine, RegistryPaths.UsbHubParameters, "IoQueueWorkItem", 0x0a, RegistryValueKind.DWord);
            context.Registry.WriteValue(RegistryHive.LocalMachine, RegistryPaths.EnumUsb, "AllowIdleIrpInD3", 1, RegistryValueKind.DWord);
            context.Registry.WriteValue(RegistryHive.LocalMachine, RegistryPaths.EnumUsb, "EnhancedPowerManagementEnabled", 0, RegistryValueKind.DWord);
            context.Registry.WriteValue(RegistryHive.LocalMachine, RegistryPaths.UsbXhciWdf, "NoExtraBufferRoom", 0, RegistryValueKind.DWord);
            context.Registry.WriteValue(RegistryHive.LocalMachine, RegistryPaths.UsbFlags, "fid_D1Latency", 1, RegistryValueKind.DWord);
            context.Registry.WriteValue(RegistryHive.LocalMachine, RegistryPaths.UsbFlags, "fid_D2Latency", 1, RegistryValueKind.DWord);
            context.Registry.WriteValue(RegistryHive.LocalMachine, RegistryPaths.UsbFlags, "fid_D3Latency", 1, RegistryValueKind.DWord);
            context.Registry.WriteValue(RegistryHive.LocalMachine, RegistryPaths.EnhancedStorageDevices, "TCGSecurityActivationDisabled", 1, RegistryValueKind.DWord);
        }

        public override void Rollback(TweakContext context)
        {
            // Точные прежние значения вернёт TweakScope.Restore. Здесь —
            // только откат для старых установок без бэкапа.
            if (context.Store.HasBackup(Id))
            {
                return;
            }

            context.Registry.DeleteValue(RegistryHive.LocalMachine, RegistryPaths.UsbHubHubg, "DisableOnSoftRemove");
            context.Registry.DeleteValue(RegistryHive.LocalMachine, RegistryPaths.Xusb22Parameters, "IoQueueWorkItem");
            context.Registry.DeleteValue(RegistryHive.LocalMachine, RegistryPaths.UsbXhciParameters, "IoQueueWorkItem");
            context.Registry.DeleteValue(RegistryHive.LocalMachine, RegistryPaths.UsbHubParameters, "IoQueueWorkItem");
            context.Registry.DeleteValue(RegistryHive.LocalMachine, RegistryPaths.EnumUsb, "AllowIdleIrpInD3");
            context.Registry.DeleteValue(RegistryHive.LocalMachine, RegistryPaths.EnumUsb, "EnhancedPowerManagementEnabled");
            context.Registry.DeleteValue(RegistryHive.LocalMachine, RegistryPaths.UsbXhciWdf, "NoExtraBufferRoom");
            context.Registry.DeleteValue(RegistryHive.LocalMachine, RegistryPaths.UsbFlags, "fid_D1Latency");
            context.Registry.DeleteValue(RegistryHive.LocalMachine, RegistryPaths.UsbFlags, "fid_D2Latency");
            context.Registry.DeleteValue(RegistryHive.LocalMachine, RegistryPaths.UsbFlags, "fid_D3Latency");
            context.Registry.WriteValue(RegistryHive.LocalMachine, RegistryPaths.EnhancedStorageDevices, "TCGSecurityActivationDisabled", 0, RegistryValueKind.DWord);
        }
    }
}
