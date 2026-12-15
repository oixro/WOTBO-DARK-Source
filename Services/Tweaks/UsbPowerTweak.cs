using System;
using System.Collections.Generic;
using Microsoft.Win32;
using WOTBO.Services.Registry;

namespace WOTBO.Services.Tweaks
{
    /// <summary>
    /// USB power saving. Динамические ключи устройств (StorPort и USB)
    /// перебираются нативно и пишутся через RegistryService, поэтому каждое
    /// старое значение попадает в бэкап и точно возвращается при откате.
    /// Раньше это делал .cmd через wmic/reg add — без бэкапа и с потерей
    /// значений при откате.
    /// </summary>
    public sealed class UsbPowerTweak : TweakBase
    {
        private const string EnumRoot = @"SYSTEM\CurrentControlSet\Enum";
        private const string UsbRoot = EnumRoot + @"\USB";

        private static readonly string[] UsbDeviceValues =
        {
            "EnhancedPowerManagementEnabled",
            "AllowIdleIrpInD3",
            "EnableSelectiveSuspend",
            "DeviceSelectiveSuspended",
            "SelectiveSuspendEnabled",
            "SelectiveSuspendOn",
            "D3ColdSupported",
        };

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
            // Сначала динамические устройства, затем статические ветки.
            string[] storPortKeys = FindStorPortKeys(context);
            foreach (string key in storPortKeys)
            {
                context.Registry.WriteValue(
                    RegistryHive.LocalMachine,
                    key,
                    "EnableIdlePowerManagement",
                    0,
                    RegistryValueKind.DWord);
            }

            string[] usbParameterKeys = FindUsbDeviceParameterKeys(context);
            foreach (string key in usbParameterKeys)
            {
                // Если подветки Device Parameters ещё не было, экспорт
                // зафиксирует это — откат удалит созданную пустую ветку.
                if (!context.Registry.KeyExists(RegistryHive.LocalMachine, key))
                {
                    context.BackupRegistryKey(RegistryHive.LocalMachine, key);
                }

                foreach (string valueName in UsbDeviceValues)
                {
                    context.Registry.WriteValue(
                        RegistryHive.LocalMachine,
                        key,
                        valueName,
                        0,
                        RegistryValueKind.DWord);
                }
            }

            context.Log.Info(
                "Tweak:main.usb",
                "USB: StorPort-устройств " + storPortKeys.Length
                + ", USB-устройств " + usbParameterKeys.Length);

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
            // Точные прежние значения вернёт TweakScope.Restore.
            // Здесь — откат только для старых установок без бэкапа.
            if (context.Store.HasBackup(Id))
            {
                return;
            }

            foreach (string key in FindStorPortKeys(context))
            {
                context.Registry.DeleteValue(RegistryHive.LocalMachine, key, "EnableIdlePowerManagement");
            }

            foreach (string key in FindUsbDeviceParameterKeys(context))
            {
                foreach (string valueName in UsbDeviceValues)
                {
                    context.Registry.DeleteValue(RegistryHive.LocalMachine, key, valueName);
                }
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

        private static string[] FindStorPortKeys(TweakContext context)
        {
            var result = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                WalkStorPort(context, EnumRoot, 0, result, seen);
            }
            catch (Exception exception)
            {
                context.Log.Warn("Tweak:main.usb", "поиск StorPort-устройств: " + exception.Message);
            }

            return result.ToArray();
        }

        private static void WalkStorPort(
            TweakContext context,
            string path,
            int depth,
            List<string> result,
            HashSet<string> seen)
        {
            if (depth > 6)
            {
                return;
            }

            object service = context.Registry.GetValue(RegistryHive.LocalMachine, path, "Service");
            string serviceName = Convert.ToString(service) ?? string.Empty;
            bool match = serviceName.IndexOf("StorPort", StringComparison.OrdinalIgnoreCase) >= 0
                || path.IndexOf("StorPort", StringComparison.OrdinalIgnoreCase) >= 0;

            if (match && seen.Add(path))
            {
                result.Add(path);
            }

            IReadOnlyList<string> subKeys = context.Registry.GetSubKeyNames(RegistryHive.LocalMachine, path);
            foreach (string sub in subKeys)
            {
                if (string.Equals(sub, "Device Parameters", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(sub, "Properties", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                WalkStorPort(context, path + "\\" + sub, depth + 1, result, seen);
            }
        }

        private static string[] FindUsbDeviceParameterKeys(TweakContext context)
        {
            var result = new List<string>();
            try
            {
                foreach (string hardwareId in context.Registry.GetSubKeyNames(RegistryHive.LocalMachine, UsbRoot))
                {
                    if (hardwareId.IndexOf("VID_", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        continue;
                    }

                    string hardwareKey = UsbRoot + "\\" + hardwareId;
                    foreach (string instance in context.Registry.GetSubKeyNames(RegistryHive.LocalMachine, hardwareKey))
                    {
                        string deviceKey = hardwareKey + "\\" + instance;
                        string parameters = deviceKey + "\\Device Parameters";
                        if (!result.Contains(parameters))
                        {
                            result.Add(parameters);
                        }
                    }
                }
            }
            catch (Exception exception)
            {
                context.Log.Warn("Tweak:main.usb", "поиск USB-устройств: " + exception.Message);
            }

            return result.ToArray();
        }
    }
}
