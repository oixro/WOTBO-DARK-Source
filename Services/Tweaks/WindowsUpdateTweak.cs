using System;
using System.IO;
using Microsoft.Win32;
using WOTBO.Services.Registry;

namespace WOTBO.Services.Tweaks
{
    /// <summary>Политики Windows Update из updates.reg.</summary>
    public sealed class WindowsUpdateTweak : TweakBase
    {
        private const string AuPath = RegistryPaths.WindowsUpdatePolicy + @"\AU";

        private static readonly string[] ValueNames =
        {
            "AUOptions",
            "NoAutoUpdate",
            "ScheduledInstallDay",
            "ScheduledInstallTime",
        };

        public override string Id { get { return "pro.windowsupdate"; } }
        public override string Category { get { return "Pro"; } }

        public override TweakState Detect(TweakContext context)
        {
            return ToInt(context.Registry.GetValue(RegistryHive.LocalMachine, AuPath, "AUOptions")) == 2
                && ToInt(context.Registry.GetValue(RegistryHive.LocalMachine, AuPath, "NoAutoUpdate")) == 1
                && ToInt(context.Registry.GetValue(RegistryHive.LocalMachine, AuPath, "ScheduledInstallDay")) == 0
                && ToInt(context.Registry.GetValue(RegistryHive.LocalMachine, AuPath, "ScheduledInstallTime")) == 3
                ? TweakState.Applied
                : TweakState.NotApplied;
        }

        public override void Apply(TweakContext context)
        {
            string path = Path.Combine(context.Workspace.Root, "updates.reg");
            if (!File.Exists(path))
            {
                throw new TweakApplyException(
                    "Не найден файл обновлений Windows: " + path + ".\n" +
                    "Твик не применён.");
            }

            context.BackupRegFile(path);
            var result = context.Processes
                .RunAsync("regedit.exe", "/s \"" + path + "\"", 60000, null)
                .GetAwaiter()
                .GetResult();
            if (result.ExitCode != 0)
            {
                throw new TweakApplyException(
                    "regedit не смог применить " + path + " (код " + result.ExitCode + ").\n" +
                    result.Text);
            }
        }

        public override void Rollback(TweakContext context)
        {
            // Трогаем только значения, которые записывал updates.reg.
            foreach (string name in ValueNames)
            {
                context.Registry.DeleteValue(RegistryHive.LocalMachine, AuPath, name);
            }

            // Если ветка AU стала пустой — убираем и её. Если в ней есть
            // чужие значения/подветки, оставляем её нетронутой.
            try
            {
                bool empty = context.Registry.ReadValues(RegistryHive.LocalMachine, AuPath).Count == 0
                    && context.Registry.GetSubKeyNames(RegistryHive.LocalMachine, AuPath).Count == 0;
                if (empty)
                {
                    context.Registry.DeleteKey(RegistryHive.LocalMachine, AuPath);
                }
            }
            catch (Exception exception)
            {
                context.Log.Warn("Tweak:pro.windowsupdate", "не удалось проверить пустоту AU: " + exception.Message);
            }
        }

        private static int ToInt(object value)
        {
            if (value == null)
            {
                return -1;
            }

            try
            {
                return Convert.ToInt32(value);
            }
            catch
            {
                return -1;
            }
        }
    }
}
