using System;
using Microsoft.Win32;
using WOTBO.Services.Registry;

namespace WOTBO.Services.Tweaks
{
    /// <summary>Скрытие Home/Gallery в проводнике Windows 11.</summary>
    public sealed class HomeGalleryTweak : TweakBase
    {
        public override string Id { get { return "pro.homegallery"; } }
        public override string Category { get { return "Pro"; } }

        public override TweakState Detect(TweakContext context)
        {
            if (context.WindowsVersion.Detect().IsWindows10)
            {
                return TweakState.NotApplied;
            }

            object hub = context.Registry.GetValue(RegistryHive.LocalMachine, RegistryPaths.Explorer, "HubMode");
            object home = context.Registry.GetValue(
                RegistryHive.ClassesRoot,
                RegistryPaths.HomeGalleryClsid,
                "System.IsPinnedToNameSpaceTree");
            object gallery = context.Registry.GetValue(
                RegistryHive.CurrentUser,
                RegistryPaths.GalleryClsid,
                "System.IsPinnedToNameSpaceTree");

            return MatchesNumber(hub, 0, 1)
                && MatchesNumber(home, -1, 0)
                && MatchesNumber(gallery, -1, 0)
                ? TweakState.Applied
                : TweakState.NotApplied;
        }

        private static bool MatchesNumber(object value, int defaultValue, int expected)
        {
            if (value == null)
            {
                return defaultValue == expected;
            }

            int actual;
            return RegistryValueConvert.TryToInt32(value, out actual) && actual == expected;
        }

        public override void Apply(TweakContext context)
        {
            // Ветку Explorer целиком не экспортируем: она огромная и общая.
            // Значение HubMode сохраняется автоматически как RegistryBackupValue.
            context.BackupRegistryKey(RegistryHive.ClassesRoot, RegistryPaths.HomeGalleryClsid);
            context.BackupRegistryKey(RegistryHive.CurrentUser, RegistryPaths.GalleryClsid);

            context.Registry.WriteValue(
                RegistryHive.LocalMachine,
                RegistryPaths.Explorer,
                "HubMode",
                0x00000001,
                RegistryValueKind.DWord);
            // Пишем через RegistryService: точное прежнее значение попадёт
            // в бэкап и восстановится при откате.
            context.Registry.WriteValue(
                RegistryHive.ClassesRoot,
                RegistryPaths.HomeGalleryClsid,
                "System.IsPinnedToNameSpaceTree",
                0x00000000,
                RegistryValueKind.DWord);
            context.Registry.WriteValue(
                RegistryHive.CurrentUser,
                RegistryPaths.GalleryClsid,
                "System.IsPinnedToNameSpaceTree",
                0x00000000,
                RegistryValueKind.DWord);
            context.Processes.StartCaptured("taskkill /f /im explorer.exe && timeout /t 1 && explorer.exe");
        }

        public override void Rollback(TweakContext context)
        {
            // Если твик ставила старая версия без бэкапа WOTBO, возвращаем
            // стандартную видимость разделов. При наличии бэкапа TweakScope
            // восстановит точные прежние значения после этого метода.
            if (!context.Store.HasBackup(Id))
            {
                context.Registry.DeleteValue(
                    RegistryHive.LocalMachine, RegistryPaths.Explorer, "HubMode");

                context.Registry.WriteValue(
                    RegistryHive.ClassesRoot,
                    RegistryPaths.HomeGalleryClsid,
                    "System.IsPinnedToNameSpaceTree",
                    0x00000001,
                    RegistryValueKind.DWord);

                context.Registry.WriteValue(
                    RegistryHive.CurrentUser,
                    RegistryPaths.GalleryClsid,
                    "System.IsPinnedToNameSpaceTree",
                    0x00000001,
                    RegistryValueKind.DWord);
            }
        }
    }
}
