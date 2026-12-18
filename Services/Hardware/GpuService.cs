using System;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;
using WOTBO.App;
using WOTBO.App.Logging;
using WOTBO.Services.Hardware;
using WOTBO.Services.Processes;
using WOTBO.Services.Registry;

namespace WOTBO.Services.Hardware
{
    public interface IGpuService
    {
        string GetName();

        bool IsNvidia(string name);

        /// <summary>Есть ли в системе NVIDIA, даже если основным адаптером числится Intel.</summary>
        bool IsNvidiaPresent();

        bool IsHdcpDisabled();

        bool IsNvidiaTweaksApplied();

        /// <summary><c>true</c> — Ansel выключен, <c>false</c> — включён, <c>null</c> — утилита не найдена.</summary>
        System.Threading.Tasks.Task<bool?> IsAnselDisabledAsync();

        /// <summary>Включить/выключить Ansel. <c>false</c>, если утилита не найдена.</summary>
        bool SetAnsel(bool enabled);
    }

    public sealed class GpuService : IGpuService
    {
        private const string Category = "GPU";
        private const string HdcpPath = RegistryPaths.HdcpPath;
        private const string NvidiaTweaksPath = RegistryPaths.NvidiaTweaksPath;

        /// <summary>Сколько ищем NvCameraEnable.exe в DriverStore.</summary>
        private const int SearchBudgetMs = 3000;

        /// <summary>Сколько ждём ответа самого NvCameraEnable.exe.</summary>
        private const int ToolTimeoutMs = 5000;

        private static readonly string[] DirectPaths = BuildDirectPaths();

        private static string[] BuildDirectPaths()
        {
            string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            return new[]
            {
                Path.Combine(programFiles, @"NVIDIA Corporation\NVIDIA Ansel\NvCameraEnable.exe"),
                Path.Combine(programFiles, @"NVIDIA Corporation\Ansel\NvCameraEnable.exe"),
                Path.Combine(programFiles, @"NVIDIA Corporation\NvCamera\NvCameraEnable.exe"),
            };
        }

        private readonly IWmiSystemInfoService _wmi;
        private readonly IRegistryService _registry;
        private readonly IProcessService _process;
        private readonly IAppLogger _log;

        public GpuService(
            IWmiSystemInfoService wmi,
            IRegistryService registry,
            IProcessService process,
            IAppLogger log)
        {
            _wmi = wmi ?? throw new ArgumentNullException(nameof(wmi));
            _registry = registry ?? throw new ArgumentNullException(nameof(registry));
            _process = process ?? throw new ArgumentNullException(nameof(process));
            _log = log ?? throw new ArgumentNullException(nameof(log));
        }

        public string GetName()
        {
            return _wmi.GetString("Win32_VideoController", "Name");
        }

        public bool IsNvidia(string name)
        {
            return !string.IsNullOrEmpty(name)
                && name.IndexOf("NVIDIA", StringComparison.Ordinal) >= 0;
        }

        public bool IsNvidiaPresent()
        {
            foreach (string name in _wmi.GetStrings("Win32_VideoController", "Name"))
            {
                if (IsNvidia(name))
                {
                    return true;
                }
            }

            // На гибридных ноутбуках WMI иногда отдаёт только «Базовый
            // видеоадаптер», хотя дискретка установлена. Проверяем драйверы.
            try
            {
                const string displayClass =
                    @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
                using (RegistryKey key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(displayClass))
                {
                    if (key != null)
                    {
                        foreach (string name in key.GetSubKeyNames())
                        {
                            using (RegistryKey adapter = key.OpenSubKey(name))
                            {
                                if (adapter == null)
                                {
                                    continue;
                                }

                                foreach (string valueName in new[] { "DriverDesc", "ProviderName", "MatchingDeviceId" })
                                {
                                    string value = adapter.GetValue(valueName) as string;
                                    if (IsNvidia(value))
                                    {
                                        return true;
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception exception)
            {
                _log.Debug(Category, "NVIDIA registry: " + exception.Message);
            }

            try
            {
                using (RegistryKey key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                    @"SYSTEM\CurrentControlSet\Services\nvlddmkm"))
                {
                    if (key != null)
                    {
                        return true;
                    }
                }
            }
            catch
            {
            }

            return false;
        }

        public bool IsHdcpDisabled()
        {
            string[] adapters = NvidiaAdapterPaths();
            if (adapters.Length == 0)
            {
                return false;
            }

            foreach (string path in adapters)
            {
                if (!_registry.ValueExists(RegistryHive.LocalMachine, path, "RMHdcpKeyglobZero"))
                {
                    return false;
                }
            }

            return true;
        }

        private string[] NvidiaAdapterPaths()
        {
            var result = new System.Collections.Generic.List<string>();
            try
            {
                const string displayClass =
                    @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
                foreach (string subName in _registry.GetSubKeyNames(RegistryHive.LocalMachine, displayClass))
                {
                    if (subName.Length != 4)
                    {
                        continue;
                    }

                    string path = displayClass + "\\" + subName;
                    foreach (string valueName in new[] { "DriverDesc", "ProviderName", "MatchingDeviceId" })
                    {
                        object value = _registry.GetValue(RegistryHive.LocalMachine, path, valueName);
                        if (IsNvidia(Convert.ToString(value)))
                        {
                            result.Add(path);
                            break;
                        }
                    }
                }
            }
            catch (Exception exception)
            {
                _log.Debug(Category, "NVIDIA adapter paths: " + exception.Message);
            }

            return result.ToArray();
        }

        public bool IsNvidiaTweaksApplied()
        {
            return _registry.ValueExists(RegistryHive.LocalMachine, NvidiaTweaksPath, "DisplayPowerSaving");
        }

        public async System.Threading.Tasks.Task<bool?> IsAnselDisabledAsync()
        {
            string tool = FindAnselTool();
            if (string.IsNullOrEmpty(tool))
            {
                return null;
            }

            // ConfigureAwait(false) — чтобы не зависеть от UI-контекста:
            // раньше Detect вызывал этот метод через GetResult() в UI-потоке
            // и на этом самом await получался дедлок.
            string state = (await _process.ReadOutputQuietAsync(tool, string.Empty, ToolTimeoutMs).ConfigureAwait(false)).Trim();
            return state == "0";
        }

        public bool SetAnsel(bool enabled)
        {
            string tool = FindAnselTool();
            if (string.IsNullOrEmpty(tool))
            {
                return false;
            }

            // Сохраняем прежнюю fire-and-forget семантику hcmd.
            _process.StartCaptured($"\"{tool}\" {(enabled ? "on" : "off")}");
            return true;
        }

        /// <summary>
        /// Ищет NvCameraEnable.exe. Раньше это был рекурсивный обход всего
        /// C:\Windows\System32\DriverStore — на живой системе десятки тысяч
        /// файлов, поиск занимал минуты и подвешивал окно. Теперь сначала
        /// проверяются известные пути, а DriverStore обходится не глубже
        /// каталога драйвера и с ограничением по времени.
        /// </summary>
        private string FindAnselTool()
        {
            foreach (string path in DirectPaths)
            {
                try
                {
                    if (File.Exists(path)) return path;
                }
                catch
                {
                    // нет доступа — просто идём дальше
                }
            }

            try
            {
                string repository = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                    "System32", "DriverStore", "FileRepository");

                if (!Directory.Exists(repository)) return null;

                var watch = Stopwatch.StartNew();

                foreach (string folder in Directory.EnumerateDirectories(repository, "nv*"))
                {
                    if (watch.ElapsedMilliseconds > SearchBudgetMs)
                    {
                        _log.Debug(Category, "поиск NvCameraEnable.exe остановлен по таймауту");
                        return null;
                    }

                    string candidate = Path.Combine(folder, "NvCameraEnable.exe");
                    if (File.Exists(candidate)) return candidate;

                    candidate = Path.Combine(folder, "NvCamera", "NvCameraEnable.exe");
                    if (File.Exists(candidate)) return candidate;
                }

                // На всякий случай — неглубокий обход внутри папок драйвера.
                foreach (string folder in Directory.EnumerateDirectories(repository, "nv*"))
                {
                    if (watch.ElapsedMilliseconds > SearchBudgetMs)
                    {
                        _log.Debug(Category, "поиск NvCameraEnable.exe остановлен по таймауту");
                        return null;
                    }

                    try
                    {
                        string[] files = Directory.GetFiles(folder, "NvCameraEnable.exe", SearchOption.AllDirectories);
                        if (files.Length > 0) return files[0];
                    }
                    catch
                    {
                        // папка может быть недоступна
                    }
                }
            }
            catch (Exception ex)
            {
                _log.Debug(Category, "поиск NvCameraEnable.exe: " + ex.Message);
            }

            return null;
        }
    }
}
