using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using WOTBO.App;
using WOTBO.Services.Registry;
using WOTBO.Services.Tweaks;

namespace WOTBO.Services.Windows
{
    /// <summary>
    /// Одноразовая уборка твиков, которые убрали из WOTBO. Нужна, чтобы у
    /// пользователей, применявших их раньше, не оставался мусор в системе.
    /// </summary>
    public static class LegacyCleanup
    {
        private const string AlwaysOnTopId = "pro.alwaysontop";
        private const string NdisId = "extra.ndis";
        private const string NvidiaPowerId = "gpu.nvpower";

        private static readonly string[] NvidiaPowerValues =
        {
            "DisableDynamicPstate",
            "PowerMizerEnable",
            "PowerMizerLevel",
            "PowerMizerLevelAC",
            "PowerMizerHardLevel",
            "PowerMizerHardLevelAC",
            "PowerMizerDefault",
            "PowerMizerDefaultAC",
            "DisableAsyncPstates",
            "RmPerfCfOverride",
            "RmPerfCfPolicyOverrides",
        };
        private const string NdisParameters = @"SYSTEM\CurrentControlSet\Services\NDIS\Parameters";
        private static readonly string AlwaysOnTopExe = Path.Combine(AppPaths.Windows, "AlwaysOnTop.exe");
        private const uint MoveFileDelayUntilReboot = 0x00000004;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool MoveFileEx(string existing, string replacement, uint flags);

        public static void RemoveAlwaysOnTop(TweakContext context)
        {
            if (context == null)
            {
                return;
            }

            bool applied = context.Store.IsApplied(AlwaysOnTopId) || File.Exists(AlwaysOnTopExe);
            if (!applied)
            {
                return;
            }

            foreach (Process process in Process.GetProcessesByName("AlwaysOnTop"))
            {
                try
                {
                    process.Kill();
                    process.WaitForExit(3000);
                }
                catch
                {
                }
                finally
                {
                    process.Dispose();
                }
            }

            context.Registry.DeleteValue(
                RegistryHive.LocalMachine,
                RegistryPaths.RunKey,
                "AlwaysOnTop");

            bool deleted = false;
            if (File.Exists(AlwaysOnTopExe))
            {
                try
                {
                    File.Delete(AlwaysOnTopExe);
                    deleted = !File.Exists(AlwaysOnTopExe);
                }
                catch (Exception exception)
                {
                    context.Log.Warn("Cleanup", "AlwaysOnTop.exe не удалён: " + exception.Message);
                }
            }
            else
            {
                deleted = true;
            }

            if (!deleted)
            {
                // Файл мог остаться запущенным: удалим при следующей перезагрузке.
                MoveFileEx(AlwaysOnTopExe, null, MoveFileDelayUntilReboot);
            }

            context.Store.Remove(AlwaysOnTopId);
            context.Log.Info("Cleanup", "твик pro.alwaysontop удалён из системы");
        }

        /// <summary>
        /// Твик «Отключить watchdog'и NDIS» убран. Если он был применён через
        /// WOTBO — восстанавливаем бэкап. Если значения остались без бэкапа —
        /// удаляем только те, что совпадают со значениями твика.
        /// </summary>
        public static void RemoveNdisWatchdogs(TweakContext context)
        {
            if (context == null)
            {
                return;
            }

            var values = new[]
            {
                new KeyValuePair<string, int>("DisableNDISWatchDog", 1),
                new KeyValuePair<string, int>("DisableNaps", 1),
                new KeyValuePair<string, int>("NoPauseOnSuspend", 1),
                new KeyValuePair<string, int>("DebugLoggingMode", 0),
                new KeyValuePair<string, int>("DisableWDIWatchdogForceBugcheck", 1),
                new KeyValuePair<string, int>("DisableReenumerateTimeoutBugcheck", 1),
                new KeyValuePair<string, int>("EnableNicAutoPowerSaverInSleepStudy", 0),
            };

            bool applied = context.Store.IsApplied(NdisId);
            if (applied)
            {
                if (context.Store.Restore(NdisId))
                {
                    context.Log.Info("Cleanup", "твик extra.ndis откачен по бэкапу");
                }
                else
                {
                    context.Log.Error("Cleanup", "не удалось откатить extra.ndis по бэкапу (бэкап сохранён)", null);
                }

                return;
            }

            bool removed = false;
            foreach (KeyValuePair<string, int> value in values)
            {
                object current = context.Registry.GetValue(
                    RegistryHive.LocalMachine, NdisParameters, value.Key);
                if (current == null)
                {
                    continue;
                }

                int number;
                if (!int.TryParse(Convert.ToString(current), out number) || number != value.Value)
                {
                    continue;
                }

                context.Registry.DeleteValue(
                    RegistryHive.LocalMachine, NdisParameters, value.Key);
                removed = true;
            }

            context.Store.Remove(NdisId);
            if (removed)
            {
                context.Log.Info("Cleanup", "удалены оставшиеся значения extra.ndis");
            }
        }

        /// <summary>
        /// Твик «Энергосбережение NVIDIA: максимум» убран. Если он был
        /// применён — возвращаем бэкап, если бэкапа нет — удаляем только
        /// значения PowerMizer на NVIDIA-адаптерах и чистим состояние.
        /// </summary>
        public static void RemoveNvidiaPower(TweakContext context)
        {
            if (context == null)
            {
                return;
            }

            var adapterList = new List<string>(NvidiaRegistry.AdapterPaths(context));
            try
            {
                string legacyAdapter = NvidiaRegistry.DisplayClass + "\\0000";
                bool already = false;
                foreach (string adapter in adapterList)
                {
                    if (string.Equals(adapter, legacyAdapter, StringComparison.OrdinalIgnoreCase))
                    {
                        already = true;
                        break;
                    }
                }

                if (!already && context.Registry.KeyExists(RegistryHive.LocalMachine, legacyAdapter))
                {
                    adapterList.Add(legacyAdapter);
                }
            }
            catch
            {
            }

            string[] adapters = adapterList.ToArray();
            bool hasValues = false;
            foreach (string adapter in adapters)
            {
                foreach (string name in NvidiaPowerValues)
                {
                    if (context.Registry.ValueExists(RegistryHive.LocalMachine, adapter, name))
                    {
                        hasValues = true;
                        break;
                    }
                }

                if (hasValues)
                {
                    break;
                }
            }

            bool applied = context.Store.IsApplied(NvidiaPowerId);
            bool hasBackup = context.Store.HasBackup(NvidiaPowerId);
            if (!hasValues && !applied && !hasBackup)
            {
                return;
            }

            if (hasBackup)
            {
                if (context.Store.Restore(NvidiaPowerId))
                {
                    context.Log.Info("Cleanup", "твик gpu.nvpower откачен по бэкапу");
                }
                else
                {
                    context.Log.Error("Cleanup", "не удалось откатить gpu.nvpower по бэкапу (бэкап сохранён)", null);
                }

                return;
            }

            try
            {
                foreach (string adapter in adapters)
                {
                    foreach (string name in NvidiaPowerValues)
                    {
                        context.Registry.DeleteValue(RegistryHive.LocalMachine, adapter, name);
                    }
                }
            }
            catch (Exception exception)
            {
                context.Log.Error("Cleanup", "не удалось удалить значения gpu.nvpower", exception);
            }

            // Состояние старой установки без бэкапа: Restore штатно очистит
            // его и не будет держать вечную ошибку.
            context.Store.Restore(NvidiaPowerId);
            context.Log.Info("Cleanup", "твик gpu.nvpower удалён из системы");
        }
    }
}
