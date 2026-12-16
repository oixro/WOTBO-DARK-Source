using System;
using System.Diagnostics;
using System.IO;
using WOTBO.App;
using WOTBO.App.Logging;
using WOTBO.Services.Defender;
using WOTBO.Services.Processes;
using WOTBO.Services.State;

namespace WOTBO.Services.Windows
{
    /// <summary>Одноразовая уборка legacy-артефактов при старте.</summary>
    public interface ILegacyCleanupService
    {
        void Cleanup();
    }

    public sealed class LegacyCleanupService : ILegacyCleanupService
    {
        private const string Category = "System";
        private static readonly string BackgroundMonitoring =
            Path.Combine(AppPaths.System32, "drivers", "BackgroundMonitoringServices.exe");

        private readonly IProcessService _processes;
        private readonly TweakStateStore _store;
        private readonly IAppLogger _log;

        public LegacyCleanupService(IProcessService processes, TweakStateStore store, IAppLogger log)
        {
            _processes = processes ?? throw new ArgumentNullException(nameof(processes));
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _log = log ?? throw new ArgumentNullException(nameof(log));
        }

        public void Cleanup()
        {
            try
            {
                RemoveBackgroundMonitoring();
            }
            catch (Exception exception)
            {
                _log.Error(Category, "уборка BackgroundMonitoringServices не удалась", exception);
            }

            try
            {
                DefenderSafeMode.CleanupStaleUndoBat(_log);
            }
            catch (Exception exception)
            {
                _log.Error(Category, "уборка аварийного bat Defender не удалась", exception);
            }

            try
            {
                ResetBcdedit();
            }
            catch (Exception exception)
            {
                _log.Error(Category, "откат main.bcdedit не удался", exception);
            }
        }

        private void RemoveBackgroundMonitoring()
        {
            if (!File.Exists(BackgroundMonitoring)) return;

            Process[] processes = Process.GetProcessesByName("BackgroundMonitoringServices");
            if (processes.Length > 0)
            {
                _log.Info(Category, $"BackgroundMonitoringServices был найден - {processes.Length}");
                TryStartCaptured("taskkill /f /im BackgroundMonitoringServices.exe");
            }

            try
            {
                File.Delete(BackgroundMonitoring);
            }
            catch (Exception exception)
            {
                _log.Error(Category, "не удалось удалить BackgroundMonitoringServices.exe", exception);
            }
        }

        private void TryStartCaptured(string command)
        {
            try
            {
                _processes.StartCaptured(command);
            }
            catch (Exception exception)
            {
                _log.Error(Category, "команда не запущена: " + command, exception);
            }
        }

        private void ResetBcdedit()
        {
            if (!_store.IsApplied("main.bcdedit")) return;

            _log.Warn("Tweak:main.bcdedit", "bcdedit был применён, откатываем");
            TryStartCaptured("bcdedit /deletevalue tscsyncpolicy");
            TryStartCaptured("bcdedit /deletevalue bootux");
            TryStartCaptured("bcdedit /set bootmenupolicy standard");
            TryStartCaptured("bcdedit /set hypervisorlaunchtype Auto");
            TryStartCaptured("bcdedit /deletevalue tpmbootentropy");
            TryStartCaptured("bcdedit /deletevalue quietboot");
            TryStartCaptured("bcdedit /set nx optin");
            TryStartCaptured("bcdedit /set allowedinmemorysettings 0x17000077");
            TryStartCaptured("bcdedit /set isolatedcontext Yes");
            TryStartCaptured("bcdedit /deletevalue vsmlaunchtype");
            TryStartCaptured("bcdedit /deletevalue vm");
            TryStartCaptured("reg delete \"HKLM\\Software\\Policies\\Microsoft\\FVE\" /v \"DisableExternalDMAUnderLock\" /f");
            TryStartCaptured("reg delete \"HKLM\\Software\\Policies\\Microsoft\\Windows\\DeviceGuard\" /v \"EnableVirtualizationBasedSecurity\" /f");
            TryStartCaptured("reg delete \"HKLM\\Software\\Policies\\Microsoft\\Windows\\DeviceGuard\" /v \"HVCIMATRequired\" /f");
            TryStartCaptured("bcdedit /deletevalue firstmegabytepolicy");
            TryStartCaptured("bcdedit /deletevalue avoidlowmemory");
            TryStartCaptured("bcdedit /deletevalue nolowmem");
            TryStartCaptured("bcdedit /deletevalue configaccesspolicy");
            TryStartCaptured("bcdedit /deletevalue x2apicpolicy");
            TryStartCaptured("bcdedit /deletevalue usephysicaldestination");
            TryStartCaptured("bcdedit /deletevalue usefirmwarepcisettings");
            TryStartCaptured("bcdedit /deletevalue uselegacyapicmode");
            _store.Remove("main.bcdedit");
        }
    }
}
