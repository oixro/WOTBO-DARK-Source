using System;
using System.Globalization;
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
        private const string LogName = "Tweak:main.mmagent";

        public override string Id { get { return "main.mmagent"; } }
        public override string Category { get { return "Main"; } }

        private sealed class MmAgentSettings
        {
            public bool? ApplicationPreLaunch { get; set; }
            public bool? MemoryCompression { get; set; }
            public bool? PageCombining { get; set; }
            public int? MaxOperationAPIFiles { get; set; }
        }

        public override TweakState Detect(TweakContext context)
        {
            // WMI-провайдер отвечает за миллисекунды, поэтому сначала
            // используем его. PowerShell нужен только как резерв для
            // сборок, где PS_MMAgent отдаёт неполные значения.
            MmAgentSettings settings;
            if (TryGetSettings(context, out settings))
            {
                context.Log.Debug(
                    LogName,
                    "WMI: ApplicationPreLaunch=" + settings.ApplicationPreLaunch
                    + ", MemoryCompression=" + settings.MemoryCompression
                    + ", PageCombining=" + settings.PageCombining);

                return settings.ApplicationPreLaunch == true && settings.PageCombining == false
                    ? TweakState.Applied
                    : TweakState.NotApplied;
            }

            bool? applicationPreLaunch;
            bool? memoryCompression;
            bool? pageCombining;

            if (TryReadSettings(context, out applicationPreLaunch, out memoryCompression, out pageCombining))
            {
                context.Log.Debug(
                    LogName,
                    "ApplicationPreLaunch=" + applicationPreLaunch
                    + ", MemoryCompression=" + memoryCompression
                    + ", PageCombining=" + pageCombining);

                return applicationPreLaunch == true && pageCombining == false
                    ? TweakState.Applied
                    : TweakState.NotApplied;
            }

            return context.Store.IsApplied(Id) ? TweakState.Applied : TweakState.NotApplied;
        }

        /// <summary>
        /// Читает PS_MMAgent.Get через WMI. Возвращает false, если провайдер
        /// недоступен или не отдал обязательные поля.
        /// </summary>
        private static bool TryGetSettings(TweakContext context, out MmAgentSettings settings)
        {
            settings = null;

            try
            {
                var scope = new ManagementScope(@"root\Microsoft\Windows\PS_MMAgent");
                scope.Connect();

                using (var cls = new ManagementClass(scope, new ManagementPath("PS_MMAgent"), null))
                {
                    ManagementBaseObject inParams = cls.GetMethodParameters("Get");
                    using (ManagementBaseObject outParams = cls.InvokeMethod("Get", inParams, null))
                    {
                        if (outParams == null)
                        {
                            return false;
                        }

                        var output = outParams["cmdletOutput"] as ManagementBaseObject;
                        if (output == null)
                        {
                            return false;
                        }

                        var result = new MmAgentSettings
                        {
                            ApplicationPreLaunch = ReadWmiBool(output, "ApplicationPreLaunch"),
                            MemoryCompression = ReadWmiBool(output, "MemoryCompression"),
                            PageCombining = ReadWmiBool(output, "PageCombining"),
                            MaxOperationAPIFiles = ReadWmiInt(output, "MaxOperationAPIFiles"),
                        };

                        if (!result.ApplicationPreLaunch.HasValue
                            || !result.MemoryCompression.HasValue
                            || !result.PageCombining.HasValue)
                        {
                            return false;
                        }

                        settings = result;
                        return true;
                    }
                }
            }
            catch (Exception exception)
            {
                context.Log.Debug(LogName, "WMI Get: " + exception.Message);
                return false;
            }
        }

        private static bool? ReadWmiBool(ManagementBaseObject output, string name)
        {
            try
            {
                object value = output[name];
                return value == null ? (bool?)null : Convert.ToBoolean(value);
            }
            catch
            {
                return null;
            }
        }

        private static int? ReadWmiInt(ManagementBaseObject output, string name)
        {
            try
            {
                object value = output[name];
                return value == null ? (int?)null : Convert.ToInt32(value, CultureInfo.InvariantCulture);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Резервное чтение через PowerShell: нужно только там, где
        /// WMI-провайдер PS_MMAgent отвечает неполно.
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
                context.Log.Debug(LogName, "Get-MMAgent: " + exception.Message);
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

        private static int? ReadInt(string json, string name)
        {
            if (string.IsNullOrEmpty(json)) return null;

            string marker = "\"" + name + "\":";
            int index = json.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (index < 0) return null;

            string tail = json.Substring(index + marker.Length).TrimStart();
            int end = 0;
            while (end < tail.Length && (char.IsDigit(tail[end]) || (end == 0 && tail[end] == '-')))
            {
                end++;
            }

            int value;
            if (end > 0 && int.TryParse(tail.Substring(0, end), NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
            {
                return value;
            }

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

            MmAgentSettings before;
            if (!TryGetSettings(context, out before))
            {
                before = null;
            }

            string settingsBefore = before != null && before.MaxOperationAPIFiles.HasValue
                ? ToJson(before)
                : TryGetSettingsJsonFallback(context);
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

            // WMI-методы PS_MMAgent заменяют четыре отдельных запуска
            // PowerShell. Каждый вызов провайдера всё равно занимает
            // секунды, поэтому меняем только отличающиеся значения и
            // объединяем однотипные изменения в один вызов Enable/Disable.
            ApplySettings(
                context,
                true,
                !win10,
                false,
                mmMemory,
                before);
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

            bool? pre = ReadBool(json, "ApplicationPreLaunch");
            bool? mem = ReadBool(json, "MemoryCompression");
            bool? page = ReadBool(json, "PageCombining");
            int? maxFiles = ReadInt(json, "MaxOperationAPIFiles");

            MmAgentSettings current;
            if (!TryGetSettings(context, out current))
            {
                current = null;
            }

            ApplySettings(
                context,
                pre.HasValue ? pre.Value : true,
                mem.HasValue ? mem.Value : true,
                page.HasValue ? page.Value : false,
                maxFiles.HasValue && maxFiles.Value > 0 ? maxFiles.Value : 128,
                current);
        }

        /// <summary>
        /// Приводит настройки mmagent к нужным значениям минимальным числом
        /// WMI-вызовов. Если текущее состояние неизвестно, выполняет все
        /// операции без сравнения.
        /// </summary>
        private static void ApplySettings(
            TweakContext context,
            bool applicationPreLaunch,
            bool memoryCompression,
            bool pageCombining,
            int maxOperationApiFiles,
            MmAgentSettings current)
        {
            bool changePre = current == null || current.ApplicationPreLaunch != applicationPreLaunch;
            bool changeMem = current == null || current.MemoryCompression != memoryCompression;
            bool changePage = current == null || current.PageCombining != pageCombining;

            bool enablePre = changePre && applicationPreLaunch;
            bool disablePre = changePre && !applicationPreLaunch;
            bool enableMem = changeMem && memoryCompression;
            bool disableMem = changeMem && !memoryCompression;
            bool enablePage = changePage && pageCombining;
            bool disablePage = changePage && !pageCombining;

            if (enablePre || enableMem || enablePage)
            {
                InvokeMmAgent(context, "Enable", delegate(ManagementBaseObject parameters)
                {
                    if (enablePre) parameters["ApplicationPreLaunch"] = true;
                    if (enableMem) parameters["MemoryCompression"] = true;
                    if (enablePage) parameters["PageCombining"] = true;
                });
            }

            if (disablePre || disableMem || disablePage)
            {
                InvokeMmAgent(context, "Disable", delegate(ManagementBaseObject parameters)
                {
                    if (disablePre) parameters["ApplicationPreLaunch"] = true;
                    if (disableMem) parameters["MemoryCompression"] = true;
                    if (disablePage) parameters["PageCombining"] = true;
                });
            }

            if (current == null || current.MaxOperationAPIFiles != maxOperationApiFiles)
            {
                InvokeMmAgent(context, "Set", delegate(ManagementBaseObject parameters)
                {
                    parameters["MaxOperationAPIFiles"] = (uint)maxOperationApiFiles;
                });
            }
        }

        private static void InvokeMmAgent(
            TweakContext context,
            string method,
            Action<ManagementBaseObject> fillParameters)
        {
            try
            {
                var scope = new ManagementScope(@"root\Microsoft\Windows\PS_MMAgent");
                scope.Connect();

                using (var cls = new ManagementClass(scope, new ManagementPath("PS_MMAgent"), null))
                {
                    ManagementBaseObject inParams = cls.GetMethodParameters(method);
                    fillParameters(inParams);

                    using (ManagementBaseObject outParams = cls.InvokeMethod(method, inParams, null))
                    {
                        object returnValue = outParams != null ? outParams["ReturnValue"] : null;
                        if (returnValue != null)
                        {
                            uint code = Convert.ToUInt32(returnValue, CultureInfo.InvariantCulture);
                            if (code != 0)
                            {
                                throw new TweakApplyException(
                                    "Команда mmagent " + method + " завершилась с кодом " + code + ".");
                            }
                        }
                    }
                }
            }
            catch (TweakApplyException)
            {
                throw;
            }
            catch (Exception exception)
            {
                context.Log.Error(LogName, "Ошибка WMI mmagent " + method, exception);
                throw new TweakApplyException(
                    "Не удалось выполнить настройку mmagent: " + method + ".",
                    exception);
            }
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
                    @"root\Microsoft\Windows\Storage",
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

                context.Log.Debug(LogName, "MediaType диска: " + best);
            }
            catch (Exception exception)
            {
                context.Log.Debug(LogName, "не удалось определить тип диска: " + exception.Message);
            }

            // Не смогли определить — считаем SSD: для SSD-набора префетчера
            // это безопаснее, чем HDD-настройки на твердотельнике.
            return true;
        }

        private static string ToJson(MmAgentSettings settings)
        {
            return "{\"ApplicationPreLaunch\":"
                + (settings.ApplicationPreLaunch == true ? "true" : "false")
                + ",\"MemoryCompression\":"
                + (settings.MemoryCompression == true ? "true" : "false")
                + ",\"PageCombining\":"
                + (settings.PageCombining == true ? "true" : "false")
                + ",\"MaxOperationAPIFiles\":"
                + settings.MaxOperationAPIFiles.Value.ToString(CultureInfo.InvariantCulture)
                + "}";
        }

        private static string TryGetSettingsJsonFallback(TweakContext context)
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
                context.Log.Warn(LogName, "не удалось сохранить исходные настройки: " + exception.Message);
            }

            return null;
        }

        private static int ReadRamGb(TweakContext context)
        {
            try
            {
                var searcher = new ManagementObjectSearcher(
                    @"root\CIMV2",
                    "SELECT Capacity FROM Win32_PhysicalMemory");

                long total = 0;
                using (ManagementObjectCollection items = searcher.Get())
                {
                    foreach (ManagementBaseObject item in items)
                    {
                        using (item)
                        {
                            object capacity = item["Capacity"];
                            if (capacity != null)
                            {
                                total += Convert.ToInt64(capacity, CultureInfo.InvariantCulture);
                            }
                        }
                    }
                }

                if (total > 0)
                {
                    int gb = (int)(total / (1024L * 1024L * 1024L));
                    if (gb > 0)
                    {
                        return gb;
                    }
                }
            }
            catch (Exception exception)
            {
                context.Log.Debug(LogName, "WMI Win32_PhysicalMemory: " + exception.Message);
            }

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

            context.Log.Warn(LogName, "не удалось определить объём RAM, используется 4 ГБ");
            return 4;
        }
    }
}
