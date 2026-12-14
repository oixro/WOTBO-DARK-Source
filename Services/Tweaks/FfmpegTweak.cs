using System;
using System.IO;
using System.IO.Compression;
using Microsoft.Win32;
using WOTBO.Services.Registry;

namespace WOTBO.Services.Tweaks
{
    /// <summary>FFmpeg: скачивает последний essentials build и регистрирует ассоциации.</summary>
    public sealed class FfmpegTweak : TweakBase
    {
        private const string FallbackUrl =
            "https://github.com/GyanD/codexffmpeg/releases/download/7.1/ffmpeg-7.1-essentials_build.zip";
        private const string RegUrl =
            "https://raw.githubusercontent.com/oixro/WOTBO/main/resources/ffmpeg.reg";
        private static readonly string TargetExe = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            "ffmpeg.exe");

        public override string Id { get { return "ui.ffmpeg"; } }
        public override string Category { get { return "UI"; } }

        public override TweakState Detect(TweakContext context)
        {
            return File.Exists(TargetExe)
                ? TweakState.Applied
                : TweakState.NotApplied;
        }

        public override void Apply(TweakContext context)
        {
            string root = context.Workspace.Root;
            string zip = Path.Combine(root, "ffmpeg.zip");
            string reg = Path.Combine(root, "ffmpeg.reg");
            string extract = Path.Combine(root, "ffmpeg-extract");

            string url = context.LatestVersions
                .GetLatestAssetUrlAsync("GyanD/codexffmpeg", "essentials_build", ".zip")
                .GetAwaiter()
                .GetResult();

            if (string.IsNullOrEmpty(url))
            {
                context.Log.Warn("Tweak:ui.ffmpeg", "не удалось определить последнюю версию, использую fallback");
                url = FallbackUrl;
            }

            ResourceDownload.Ensure(context, url, zip, "FFmpeg");
            ResourceDownload.Ensure(context, RegUrl, reg, "ffmpeg.reg");

            if (Directory.Exists(extract))
            {
                Directory.Delete(extract, true);
            }

            ZipFile.ExtractToDirectory(zip, extract);

            string ffmpegExe = FindFfmpeg(extract);
            if (string.IsNullOrEmpty(ffmpegExe))
            {
                throw new TweakApplyException("В архиве FFmpeg не найден ffmpeg.exe.");
            }

            if (File.Exists(TargetExe))
            {
                context.BackupFile(TargetExe);
                context.Processes.StartCaptured("taskkill /f /im ffmpeg.exe");
                File.Delete(TargetExe);
            }

            File.Copy(ffmpegExe, TargetExe, true);

            // BackupRegFile сам сохраняет и ветку, и каждое значение из .reg.
            context.BackupRegFile(reg);
            var result = context.Processes
                .RunAsync("regedit.exe", "/s \"" + reg + "\"", 60000, null)
                .GetAwaiter()
                .GetResult();
            if (result.ExitCode != 0)
            {
                throw new TweakApplyException(
                    "Не удалось импортировать ffmpeg.reg (код " + result.ExitCode + "): " + result.Text);
            }
        }

        public override void Rollback(TweakContext context)
        {
            context.Processes.StartCaptured("taskkill /f /im ffmpeg.exe");

            // Ветку SystemFileAssociations целиком не удаляем: в ней могут быть
            // чужие ассоциации. Точное восстановление делает бэкап TweakScope.
            if (!context.Store.HasBackup(Id))
            {
                context.Registry.DeleteKey(RegistryHive.CurrentUser, RegistryPaths.FileAssociations);
            }

            if (File.Exists(TargetExe))
            {
                File.Delete(TargetExe);
            }
        }

        private static string FindFfmpeg(string root)
        {
            foreach (string file in Directory.GetFiles(root, "ffmpeg.exe", SearchOption.AllDirectories))
            {
                return file;
            }

            return null;
        }
    }
}
