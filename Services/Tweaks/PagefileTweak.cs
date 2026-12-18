using System;
using System.IO;
using Microsoft.Win32;
using WOTBO.App;
using WOTBO.Services.Registry;

namespace WOTBO.Services.Tweaks
{
    /// <summary>Файл подкачки: &lt;системный диск&gt;:\pagefile.sys 16 32768.</summary>
    public sealed class PagefileTweak : TweakBase
    {
        private const string Value = "PagingFiles";
        private static readonly string PagefilePath = Path.Combine(
            Path.GetPathRoot(AppPaths.Windows) ?? (AppPaths.SystemDrive.TrimEnd('\\') + "\\"),
            "pagefile.sys");
        private static readonly string AppliedValue = PagefilePath + " 16 32768";
        private static readonly string DefaultValue = PagefilePath + " 0 0";

        public override string Id
        {
            get { return "main.pagefile"; }
        }

        public override string Category
        {
            get { return "Main"; }
        }

        public override TweakState Detect(TweakContext context)
        {
            object current = Read(RegistryHive.LocalMachine, RegistryPaths.MemoryManagement, Value, context);
            string[] lines = current as string[];
            if (lines == null)
            {
                return TweakState.NotApplied;
            }

            foreach (string line in lines)
            {
                string[] parts = line.Split(' ');
                if (parts.Length >= 3
                    && parts[0].Equals(PagefilePath, StringComparison.OrdinalIgnoreCase)
                    && parts[1] == "16"
                    && parts[2] == "32768")
                {
                    return TweakState.Applied;
                }
            }

            return TweakState.NotApplied;
        }

        public override void Apply(TweakContext context)
        {
            context.Registry.WriteValue(
                RegistryHive.LocalMachine,
                RegistryPaths.MemoryManagement,
                Value,
                new[] { AppliedValue },
                RegistryValueKind.MultiString);
        }

        public override void Rollback(TweakContext context)
        {
            if (context.Store.IsExternalMatch(Id))
            {
                context.Log.Debug("Tweak:main.pagefile", "значение уже совпадало с Windows — откат пропущен");
                return;
            }

            context.Registry.WriteValue(
                RegistryHive.LocalMachine,
                RegistryPaths.MemoryManagement,
                Value,
                new[] { DefaultValue },
                RegistryValueKind.MultiString);
        }
    }
}
