using System;
using System.IO;
using System.Linq;
using System.Management;
using WOTBO.Properties;

namespace WOTBO.Services.Tweaks
{
    /// <summary>
    /// Настройка mmagent и prefetcher под объём RAM и тип диска.
    /// </summary>
    public sealed class MmAgentTweak : TweakBase
    {
        public override string Id { get { return "main.mmagent"; } }
        public override string Category { get { return "Main"; } }

        public override TweakState Detect(TweakContext context)
        {
            // Быстрый путь: WMI-провайдер отвечает за миллисекунды и обычно
            // не врёт, когда твик уже применён.
            TweakState wmi = DetectViaWmi(context);
            if (wmi == TweakState.Applied)
            {
                return TweakState.Applied;
            }

            // Если WMI говорит «нет», проверяем через PowerShell: на части
            // сборок Win10 провайдер отдаёт неполные значения, из-за чего
            // применённый твик выглядел неприменённым.
            bool? applicationPreLaunch;
            bool? memoryCompression;
            bool? pageCombining;

            if (TryReadSettings(context, out applicationPreLaunch, out memoryCompression, out pageCombining))
            {
                context.Log.Debug(
                    "Tweak:main.mmagent",
                    "ApplicationPreLaunch=" + applicationPreLaunch
                    + ", MemoryCompression=" + memoryCompression
                    + ", PageCombining=" + pageCombining);

                return applicationPreLaunch == true && pageCombining == false
                    ? TweakState.Applied
                    : TweakState.NotApplied;
            }

            return wmi;
        }

        private static TweakState DetectViaWmi(TweakContext context)
        {
            try
            {
                var scope = new ManagementScope(@"root\Microsoft\Windows\PS_MMAgent");
                scope.Connect();
                using (var cls = new ManagementClass(scope, new ManagementPath("PS_MMAgent"), null))
                {
                    ManagementBaseObject inParams = cls.GetMethodParameters("Get");
                    using (ManagementBaseObject outParams = cls.InvokeMethod("Get", inParams, null))
                    {
                        var output = outParams["cmdletOutput"] as ManagementBaseObject;
                        if (output != null)
                        {
                            bool apl = Convert.ToBoolean(output["ApplicationPreLaunch"]);
                            bool pc = Convert.ToBoolean(output["PageCombining"]);

                            context.Log.Debug(
                                "Tweak:main.mmagent",
                                "WMI: ApplicationPreLaunch=" + apl + ", PageCombining=" + pc);

                            return apl && !pc ? TweakState.Applied : TweakState.NotApplied;
                        }
                    }
                }
            }
            catch (Exception exception)
            {
                context.Log.Debug("Tweak:main.mmagent", "detect: " + exception.Message);
            }

            return context.Store.IsApplied("main.mmagent") ? TweakState.Applied : TweakState.NotApplied;
        }

        /// <summary>
        /// Читает настройки mmagent через PowerShell в JSON: WMI-провайдер
        /// PS_MMAgent на части систем отвечает неполно, а JSON одинаков
        /// на всех языках (имена свойств не локализуются).
        /// </summary>
        private static bool TryReadSettings(
            TweakContext context,
            out bool? applicationPreLaunch,
            out bool? memoryCompression,
            out bool? pageCombining)
        {
            applicationPreLaunch = null;
            memoryCompression = null;
            pageCombining = null;

            try
            {
                string json = context.Processes
                    .ReadOutputAsync(
                        "powershell.exe",
                        "-NoProfile -Command \"Get-MMAgent | Select-Object ApplicationPreLaunch,MemoryCompression,PageCombining | ConvertTo-Json -Compress\"",
                        15000,
                        System.Text.Encoding.UTF8)
                    .GetAwaiter()
                    .GetResult();

                applicationPreLaunch = ReadBool(json, "ApplicationPreLaunch");
                memoryCompression = ReadBool(json, "MemoryCompression");
                pageCombining = ReadBool(json, "PageCombining");

                return applicationPreLaunch.HasValue;
            }
            catch (Exception exception)
            {
                context.Log.Debug("Tweak:main.mmagent", "Get-MMAgent: " + exception.Message);
                return false;
            }
        }

        private static bool? ReadBool(string json, string name)
        {
            if (string.IsNullOrEmpty(json)) return null;

            string marker = "\"" + name + "\":";
            int index = json.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (index < 0) return null;

            string tail = json.Substring(index + marker.Length).TrimStart();
            if (tail.StartsWith("true", StringComparison.OrdinalIgnoreCase)) return true;
            if (tail.StartsWith("false", StringComparison.OrdinalIgnoreCase)) return false;

            return null;
        }

        public override void Apply(TweakContext context)
        {
            string root = context.Workspace.Root;
            string hdd = Path.Combine(root, "prefetcher hdd.reg");
            string ssd = Path.Combine(root, "prefetcher ssd.reg");
            File.WriteAllText(hdd, Resources.prefetcher_hdd);
            File.WriteAllText(ssd, Resources.prefetcher_ssd);

            int ramGB = ReadRamGb(context);
            int mmMemory = ramGB * 32;
            if (mmMemory <= 128)
            {
                mmMemory = 128;
            }
            else if (mmMemory >= 1024)
            {
                mmMemory = 1024;
            }

            bool isSsd = IsSystemDiskSsd(context);

            string settingsBefore = TryGetSettingsJson(context);
            if (!string.IsNullOrEmpty(settingsBefore))
            {
                context.Store.WriteExtra(Id, "mmagentBefore", settingsBefore);
            }

            string prefetcher = isSsd ? ssd : hdd;
            context.BackupRegFile(prefetcher);
            var regResult = context.Processes
                .RunAsync("regedit.exe", "/s \"" + prefetcher + "\"", 60000, null)
                .GetAwaiter()
                .GetResult();
            if (regResult.ExitCode != 0)
            {
                throw new TweakApplyException(
                    "regedit завершился с кодом " + regResult.ExitCode + " для " + prefetcher + ": " + regResult.Text);
            }

            bool win10 = context.WindowsVersion.Detect().IsWindows10;

            // Команды ждём, а не отправляем «в никуда»: иначе Detect сразу
            // после применения видел старые значения и твик выглядел неприменённым.
            RunPowerShell(context, "Enable-MMAgent -ApplicationPreLaunch");
            RunPowerShell(context, win10
                ? "Disable-MMAgent -MemoryCompression"
                : "Enable-MMAgent -MemoryCompression");
            RunPowerShell(context, "Disable-MMAgent -PageCombining");
            RunPowerShell(context, "Set-MMAgent -MaxOperationAPIFiles " + mmMemory);
        }

        /// <summary>
        /// Тип системного диска через WMI хранилища: без smartctl и без
        /// скачивания чего-либо. MediaType: 3 — HDD, 4 — SSD, 5 — SCM.
        /// </summary>
        private static bool IsSystemDiskSsd(TweakContext context)
        {
            try
            {
                var searcher = new ManagementObjectSearcher(
                    @"root\\Microsoft\\Windows\\Storage",
                    "SELECT DeviceId, MediaType FROM MSFT_PhysicalDisk");

                int best = 0;

                using (ManagementObjectCollection disks = searcher.Get())
                {
                    foreach (ManagementBaseObject disk in disks)
                    {
                        using (disk)
                        {
                            int media = Convert.ToInt32(disk["MediaType"]);

                            if (media == 4 || media == 5)
                            {
                                return true;
                            }

                            if (media > best) best = media;
                        }
                    }
                }

                context.Log.Debug("Tweak:main.mmagent", "MediaType диска: " + best);
            }
            catch (Exception exception)
            {
                context.Log.Debug("Tweak:main.mmagent", "не удалось определить тип диска: " + exception.Message);
            }

            // Не смогли определить — считаем SSD: для SSD-набора префетчера
            // это безопаснее, чем HDD-настройки на твердотельнике.
            return true;
        }

        private static void RunPowerShell(TweakContext context, string command)
        {
            var result = context.Processes
                .RunAsync(
                    "powershell.exe",
                    "-NoProfile -Command \"" + command + "\"",
                    30000,
                    System.Text.Encoding.UTF8)
                .GetAwaiter()
                .GetResult();

            if (!string.IsNullOrWhiteSpace(result.Text))
            {
                context.Log.Debug("Tweak:main.mmagent", command + ": " + result.Text.Trim());
            }

            if (result.ExitCode != 0)
            {
                throw new TweakApplyException(
                    "Команда mmagent завершилась с кодом " + result.ExitCode + ": " + command
                    + "\n" + result.Text);
            }
        }

        private static string TryGetSettingsJson(TweakContext context)
        {
            try
            {
                var result = context.Processes
                    .RunAsync(
                        "powershell.exe",
                        "-NoProfile -Command \"Get-MMAgent | Select-Object ApplicationPreLaunch,MemoryCompression,PageCombining,MaxOperationAPIFiles | ConvertTo-Json -Compress\"",
                        15000,
                        System.Text.Encoding.UTF8)
                    .GetAwaiter()
                    .GetResult();
                if (result.ExitCode == 0 && !string.IsNullOrWhiteSpace(result.Text))
                {
                    return result.Text.Trim();
                }
            }
            catch (Exception exception)
            {
                context.Log.Warn("Tweak:main.mmagent", "не удалось сохранить исходные настройки: " + exception.Message);
            }

            return null;
        }

        public override void Rollback(TweakContext context)
        {
            // Prefetcher-значения восстановит бэкап TweakScope. Настройки
            // mmagent возвращаем из сохранённого JSON (или к дефолтам).
            string json = context.Store.ReadExtra(Id, "mmagentBefore") as string;
            if (string.IsNullOrWhiteSpace(json))
            {
                json = "{\"ApplicationPreLaunch\":true,\"MemoryCompression\":true,\"PageCombining\":false,\"MaxOperationAPIFiles\":128}";
            }

            string base64 = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(json));
            string command =
                "$m=([Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('" + base64 + "'))|ConvertFrom-Json);" +
                "if($m.ApplicationPreLaunch){Enable-MMAgent -ApplicationPreLaunch}else{Disable-MMAgent -ApplicationPreLaunch};" +
                "if($m.MemoryCompression){Enable-MMAgent -MemoryCompression}else{Disable-MMAgent -MemoryCompression};" +
                "if($m.PageCombining){Enable-MMAgent -PageCombining}else{Disable-MMAgent -PageCombining};" +
                "if($m.MaxOperationAPIFiles){Set-MMAgent -MaxOperationAPIFiles ([int]$m.MaxOperationAPIFiles)}";

            RunPowerShell(context, command);
        }

        private static int ReadRamGb(TweakContext context)
        {
            string output = context.Processes
                .ReadOutputAsync(
                    "powershell.exe",
                    "/command (Get-WmiObject Win32_PhysicalMemory).capacity | Measure-Object -Sum | Foreach {[int]($_.Sum/1GB)}")
                .GetAwaiter()
                .GetResult();

            foreach (string line in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Reverse())
            {
                int value;
                if (int.TryParse(line.Trim(), out value))
                {
                    return value;
                }
            }

            context.Log.Warn("Tweak:main.mmagent", "не удалось определить объём RAM, используется 4 ГБ");
            return 4;
        }
    }
}
