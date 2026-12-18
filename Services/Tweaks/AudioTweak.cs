using System;
using System.IO;
using Microsoft.Win32;
using WOTBO.Services.Registry;

namespace WOTBO.Services.Tweaks
{
    /// <summary>Аудио-твик: BackgroundAudioPolicy + параметры Audio.</summary>
    public sealed class AudioTweak : TweakBase
    {
        public override string Id
        {
            get { return "main.audio"; }
        }

        public override string Category
        {
            get { return "Main"; }
        }

        public override TweakState Detect(TweakContext context)
        {
            object current = Read(
                RegistryHive.LocalMachine,
                RegistryPaths.BackgroundAudioPolicy,
                RegistryPaths.AllowHeadlessExecution,
                context);

            return string.Equals(Convert.ToString(current), "1", StringComparison.Ordinal)
                ? TweakState.Applied
                : TweakState.NotApplied;
        }

        public override void Apply(TweakContext context)
        {
            string reg = Path.Combine(context.Workspace.Root, "Audio_Lantency.reg");
            if (!File.Exists(reg))
            {
                throw new TweakApplyException("Не найден Audio_Lantency.reg в рабочей папке.");
            }

            // Бэкап значений .reg до импорта: откат вернёт точные прежние
            // значения, включая AllowMultipleBackgroundTasks и InactivityTimeoutMs.
            context.BackupRegFile(reg);
            try
            {
                RegistryRegFile.Import(context.Log, "Tweak:main.audio", reg);
            }
            catch (Exception exception)
            {
                throw new TweakApplyException(
                    "Не удалось применить аудио-твик: " + exception.Message,
                    exception);
            }
            context.Registry.WriteValue(RegistryHive.LocalMachine, RegistryPaths.Audio, "DisableSpatialOnComboEndpoints", 1, RegistryValueKind.DWord);
            context.Registry.WriteValue(RegistryHive.LocalMachine, RegistryPaths.Audio, "DisableProtectedAudioDG", 1, RegistryValueKind.DWord);
            context.Registry.WriteValue(RegistryHive.LocalMachine, RegistryPaths.Audio, "DisableProtectedAudio", 1, RegistryValueKind.DWord);
        }

        public override void Rollback(TweakContext context)
        {
            // При наличии бэкапа точное восстановление делает TweakScope.Restore.
            if (context.Store.HasBackup(Id))
            {
                return;
            }

            string reg = Path.Combine(context.Workspace.Root, "Audio_Lantency_delete.reg");
            if (File.Exists(reg))
            {
                try
                {
                    RegistryRegFile.Import(context.Log, "Tweak:main.audio", reg);
                }
                catch (Exception exception)
                {
                    throw new TweakApplyException(
                        "Не удалось откатить аудио-твик: " + exception.Message,
                        exception);
                }
            }

            context.Registry.WriteValue(RegistryHive.LocalMachine, RegistryPaths.Audio, "DisableSpatialOnComboEndpoints", 0, RegistryValueKind.DWord);
            context.Registry.DeleteValue(RegistryHive.LocalMachine, RegistryPaths.Audio, "DisableProtectedAudioDG");
            context.Registry.DeleteValue(RegistryHive.LocalMachine, RegistryPaths.Audio, "DisableProtectedAudio");
        }
    }
}
