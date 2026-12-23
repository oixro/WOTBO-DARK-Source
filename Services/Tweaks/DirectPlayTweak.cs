using System;
using System.IO;
using WOTBO.App;
using WOTBO.Services.Processes;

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
            VbsTweak.LaunchTypeState launchType = VbsTweak.CaptureLaunchType(context);
            ProcessOutput result = context.Processes
                .RunAsync("dism.exe", "/online /Enable-Feature /FeatureName:DirectPlay /All", 300000, null)
                .GetAwaiter()
                .GetResult();

            if (!result.Ok)
            {
                VbsTweak.RestoreLaunchTypeAfterDism(context, launchType);
                throw new TweakApplyException(
                    "DISM не смог включить DirectPlay (код 0x"
                    + ((uint)result.ExitCode).ToString("X8") + ").\n\n" + Tail(result.Text));
            }

            context.Log.Info("Tweak:gpu.directplay", "DISM включил DirectPlay: " + Tail(result.Text));
            VbsTweak.RestoreLaunchTypeAfterDism(context, launchType);
        }

        public override void Rollback(TweakContext context)
        {
            if (context.Store.IsExternalMatch(Id))
            {
                context.Log.Debug("Tweak:gpu.directplay", "значение уже совпадало с Windows — откат пропущен");
                return;
            }

            VbsTweak.LaunchTypeState launchType = VbsTweak.CaptureLaunchType(context);
            ProcessOutput result = context.Processes
                .RunAsync("dism.exe", "/online /Disable-Feature /FeatureName:DirectPlay", 300000, null)
                .GetAwaiter()
                .GetResult();

            if (!result.Ok)
            {
                VbsTweak.RestoreLaunchTypeAfterDism(context, launchType);
                throw new TweakApplyException(
                    "DISM не смог отключить DirectPlay (код 0x"
                    + ((uint)result.ExitCode).ToString("X8") + ").\n\n" + Tail(result.Text));
            }

            context.Log.Info("Tweak:gpu.directplay", "DISM отключил DirectPlay: " + Tail(result.Text));
            VbsTweak.RestoreLaunchTypeAfterDism(context, launchType);
        }

        private static string Tail(string text)
        {
            string line = (text ?? string.Empty).Replace("\r", string.Empty).Trim();
            return line.Length <= 400 ? line : line.Substring(line.Length - 400);
        }
    }
}
