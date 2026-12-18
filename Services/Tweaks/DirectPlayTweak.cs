using System;
using System.IO;
using WOTBO.App;

namespace WOTBO.Services.Tweaks
{
    public sealed class DirectPlayTweak : TweakBase
    {
        public override string Id { get { return "gpu.directplay"; } }
        public override string Category { get { return "GPU"; } }

        public override TweakState Detect(TweakContext context)
        {
            string[] roots = { AppPaths.SysWOW64, AppPaths.System32 };
            foreach (string root in roots)
            {
                try
                {
                    if (Directory.GetFiles(root, "dpnet.dll.mui", SearchOption.AllDirectories).Length > 0)
                    {
                        return TweakState.Applied;
                    }
                }
                catch (UnauthorizedAccessException)
                {
                }
                catch (IOException)
                {
                }
            }

            return TweakState.NotApplied;
        }

        public override void Apply(TweakContext context)
        {
            context.Processes.StartCaptured("dism /online /Enable-Feature /FeatureName:DirectPlay /All");
        }

        public override void Rollback(TweakContext context)
        {
            if (context.Store.IsExternalMatch(Id))
            {
                context.Log.Debug("Tweak:gpu.directplay", "значение уже совпадало с Windows — откат пропущен");
                return;
            }

            context.Processes.StartCaptured("Dism /online /Disable-Feature /FeatureName:DirectPlay");
        }
    }
}
