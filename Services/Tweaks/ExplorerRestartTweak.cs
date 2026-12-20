using System.IO;
using Microsoft.Win32;
using WOTBO.App;
using WOTBO.Services.Registry;

namespace WOTBO.Services.Tweaks
{
    /// <summary>Пункт «Перезапустить проводник» в контекстном меню.</summary>
    public sealed class ExplorerRestartTweak : TweakBase
    {
        private static readonly string ExplorerBat = Path.Combine(AppPaths.System32, "explorer.bat");

        public override string Id { get { return "ui.explorerrestart"; } }
        public override string Category { get { return "UI"; } }

        public override TweakState Detect(TweakContext context)
        {
            return context.Registry.KeyExists(RegistryHive.ClassesRoot, RegistryPaths.DesktopBackgroundExplorer)
                ? TweakState.Applied
                : TweakState.NotApplied;
        }

        public override void Apply(TweakContext context)
        {
            context.BackupRegistryKey(RegistryHive.ClassesRoot, RegistryPaths.DesktopBackgroundExplorer);
            context.BackupFile(ExplorerBat);
            string key = RegistryPaths.DesktopBackgroundExplorer;
            context.Registry.WriteValue(RegistryHive.ClassesRoot, key, string.Empty, "Перезапустить проводник", RegistryValueKind.String);

            bool win10 = context.WindowsVersion.Detect().IsWindows10;
            context.Registry.WriteValue(
                RegistryHive.ClassesRoot,
                key,
                "icon",
                win10 ? "imageres.dll,264" : "imageres.dll,265",
                RegistryValueKind.String);

            context.Registry.WriteValue(
                RegistryHive.ClassesRoot,
                key + @"\command",
                string.Empty,
                ExplorerBat,
                RegistryValueKind.String);
        }

        public override void Rollback(TweakContext context)
        {
            context.Registry.DeleteKey(RegistryHive.ClassesRoot, RegistryPaths.DesktopBackgroundExplorer);
        }
    }
}
