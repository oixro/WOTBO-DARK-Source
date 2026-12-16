using System.IO;
using System.IO.Compression;
using System.Threading;
using WOTBO.App;

namespace WOTBO.Services.Tweaks
{
    /// <summary>Прозрачный проводник (ExplorerBlurMica).</summary>
    public sealed class MicaTweak : TweakBase
    {
        private static readonly string Dll = Path.Combine(AppPaths.Windows, "ExplorerBlurMica.dll");
        private static readonly string Config = Path.Combine(AppPaths.Windows, "config.ini");

        public override string Id { get { return "ui.mica"; } }
        public override string Category { get { return "UI"; } }

        public override TweakState Detect(TweakContext context)
        {
            return File.Exists(Dll) ? TweakState.Applied : TweakState.NotApplied;
        }

        public override void Apply(TweakContext context)
        {
            string root = context.Workspace.Root;
            string zip = Path.Combine(root, "Release_x64.zip");
            if (!File.Exists(zip))
            {
                string url = context.LatestVersions
                    .GetProgramUrlAsync("explorerblurmica")
                    .GetAwaiter()
                    .GetResult();

                if (string.IsNullOrEmpty(url))
                {
                    url = "https://github.com/Maplespe/ExplorerBlurMica/releases/download/2.1.0/Release_x64.zip";
                }

                ResourceDownload.Ensure(context, url, zip, "ExplorerBlurMica.zip");
                ZipFile.ExtractToDirectory(zip, root);
            }

            context.BackupFile(Dll);
            context.BackupFile(Config);
            File.Copy(Path.Combine(root, "Release", "ExplorerBlurMica.dll"), Dll, true);
            File.Copy(Path.Combine(root, "Release", "config.ini"), Config, true);
            context.Processes.StartCaptured(
                "regsvr32 /s \"" + Dll + "\" & taskkill /f /im explorer.exe & explorer.exe & timeout /t 1 & explorer.exe");
        }

        public override void Rollback(TweakContext context)
        {
            if (File.Exists(Dll))
            {
                try
                {
                    context.Processes
                        .RunAsync("regsvr32.exe", "/s /u \"" + Dll + "\"", 15000, null)
                        .GetAwaiter()
                        .GetResult();
                }
                catch
                {
                }
            }

            if (File.Exists(Dll)) File.Delete(Dll);
            if (File.Exists(Config)) File.Delete(Config);
            // Перезапуск Explorer выполняет afterRollback уже после TweakScope.Restore.
        }

        public static void RestoreExplorerAfterRollback(TweakContext context)
        {
            if (File.Exists(Dll))
            {
                try
                {
                    context.Processes
                        .RunAsync("regsvr32.exe", "/s \"" + Dll + "\"", 15000, null)
                        .GetAwaiter()
                        .GetResult();
                }
                catch
                {
                }
            }

            context.Processes.StartCaptured(
                "taskkill /f /im explorer.exe & timeout /t 1 && explorer.exe");
        }
    }
}
