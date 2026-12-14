using System;
using System.IO;
using Microsoft.Win32;
using WOTBO.Services.Registry;

namespace WOTBO.Services.Tweaks
{
    /// <summary>Дополнительные настройки проводника.</summary>
    public sealed class ExplorerDetailsTweak : TweakBase
    {
        private const string Advanced =
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Advanced";

        public override string Id { get { return "ui.explorerdetails"; } }
        public override string Category { get { return "UI"; } }

        public override TweakState Detect(TweakContext context)
        {
            return context.Store.IsApplied(Id) ? TweakState.Applied : TweakState.NotApplied;
        }

        public override void Apply(TweakContext context)
        {
            bool win10 = context.WindowsVersion.Detect().IsWindows10;
            string ui = context.Workspace.Ui;
            string reg = Path.Combine(ui, "things.reg");

            if (File.Exists(reg))
            {
                context.BackupRegFile(reg);
                RunRegedit(context, reg);
            }

            // Папку %userprofile%\3D Objects больше не удаляем: это данные
            // пользователя, а не настройка. Внешний вид задаётся реестром.

            if (!win10)
            {
                // UseCompactMode пишем через RegistryService, чтобы попасть в бэкап.
                context.Registry.WriteValue(
                    RegistryHive.CurrentUser,
                    Advanced,
                    "UseCompactMode",
                    1,
                    RegistryValueKind.DWord);
            }
            else
            {
                string taskmgr = Path.Combine(ui, "Taskmgr_win10_new.reg");
                if (File.Exists(taskmgr))
                {
                    context.BackupRegFile(taskmgr);
                    RunRegedit(context, taskmgr);
                }
            }

            context.Registry.WriteValue(RegistryHive.CurrentUser, RegistryPaths.Desktop, "MenuShowDelay", "0", RegistryValueKind.String);
            context.Registry.WriteValue(RegistryHive.CurrentUser, RegistryPaths.Desktop, "MouseHoverTime", "50", RegistryValueKind.String);

            RestartExplorer(context);
        }

        public override void Rollback(TweakContext context)
        {
            // Точные значения восстановит бэкап TweakScope. Для старых
            // установок без бэкапа оставляем прежний откат.
            if (!context.Store.HasBackup(Id))
            {
                bool win10 = context.WindowsVersion.Detect().IsWindows10;
                string ui = context.Workspace.Ui;
                string reg = Path.Combine(ui, "un_things.reg");
                if (File.Exists(reg))
                {
                    RunRegedit(context, reg);
                }

                if (!win10)
                {
                    context.Registry.WriteValue(
                        RegistryHive.CurrentUser,
                        Advanced,
                        "UseCompactMode",
                        0,
                        RegistryValueKind.DWord);
                }
                else
                {
                    string taskmgr = Path.Combine(ui, "Taskmgr_win10_default.reg");
                    if (File.Exists(taskmgr))
                    {
                        RunRegedit(context, taskmgr);
                    }
                }

                context.Registry.WriteValue(RegistryHive.CurrentUser, RegistryPaths.Desktop, "MenuShowDelay", "400", RegistryValueKind.String);
                context.Registry.WriteValue(RegistryHive.CurrentUser, RegistryPaths.Desktop, "MouseHoverTime", "400", RegistryValueKind.String);
            }

            RestartExplorer(context);
        }

        private static void RunRegedit(TweakContext context, string path)
        {
            var result = context.Processes
                .RunAsync("regedit.exe", "/s \"" + path + "\"", 60000, null)
                .GetAwaiter()
                .GetResult();
            if (result.ExitCode != 0)
            {
                throw new TweakApplyException(
                    "regedit завершился с кодом " + result.ExitCode + " для " + path + ": " + result.Text);
            }
        }

        private static void RestartExplorer(TweakContext context)
        {
            try
            {
                context.Processes.RunAsync("taskkill.exe", "/f /im explorer.exe", 10000, null)
                    .GetAwaiter()
                    .GetResult();
            }
            catch
            {
            }

            context.Processes.StartCaptured("explorer.exe");
        }
    }
}
