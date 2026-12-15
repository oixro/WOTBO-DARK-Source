using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using WOTBO.App.Logging;
using WOTBO.Services.Network;

namespace WOTBO.Services.Network
{
    /// <summary>Проверка и установка обновления WOTBO.</summary>
    public sealed class UpdateCoordinator
    {
        private const string Category = "Update";

        private const string UpdateUrl = "https://raw.githubusercontent.com/oixro/WOTBO/main/WOTBO.exe";

        /// <summary>SHA-256 скачанного exe. Публикуется вместе с релизом.</summary>
        private const string HashUrl = "https://raw.githubusercontent.com/oixro/WOTBO/main/WOTBO.exe.sha256";

        /// <summary>Страница, с которой можно скачать новую версию руками.</summary>
        public const string ManualDownloadUrl = "https://github.com/oixro/WOTBO";

        private readonly IGitHubUpdateService _updates;
        private readonly INetworkService _network;
        private readonly IAppLogger _log;

        public UpdateCoordinator(
            IGitHubUpdateService updates,
            INetworkService network,
            IAppLogger log)
        {
            _updates = updates ?? throw new ArgumentNullException(nameof(updates));
            _network = network ?? throw new ArgumentNullException(nameof(network));
            _log = log ?? throw new ArgumentNullException(nameof(log));
        }

        public Task<UpdateInfo> CheckAsync(string localVersion)
        {
            return _updates.CheckAsync(localVersion);
        }

        /// <summary>
        /// Скачать и запустить установку. Загрузка идёт в фоне; перед
        /// установкой проверяется SHA-256 скачанного exe по опубликованному
        /// хешу. Без проверки обновление не запускается.
        /// </summary>
        public async Task InstallAsync(UpdateInfo update, string exename, string exepath, string contexpath)
        {
            if (update == null) throw new ArgumentNullException(nameof(update));

            string expectedHash = await Task.Run(() => DownloadExpectedHash());
            await Task.Run(() => DownloadNewVersion(expectedHash));

            await InstallPreparedAsync(
                Path.GetFullPath("new.exe"),
                update.ChangeLog ?? string.Empty,
                exename,
                exepath,
                contexpath);
        }

        /// <summary>
        /// Заменить текущий exe уже подготовленным файлом (публичное или
        /// beta-обновление) и перезапустить WOTBO. Скрипт ждёт завершения
        /// процесса, копирует файл и удаляет временный exe.
        /// </summary>
        public Task InstallPreparedAsync(
            string newExePath,
            string changeLog,
            string exename,
            string exepath,
            string contexpath)
        {
            string newPath = Path.GetFullPath(newExePath);
            if (!File.Exists(newPath))
            {
                throw new FileNotFoundException("Нет подготовленного exe для установки.", newPath);
            }

            if (changeLog != null)
            {
                File.WriteAllText("lastchange.json", changeLog);
            }

            string scriptPath = Path.Combine(
                Path.GetTempPath(),
                "wotbo-update-" + Guid.NewGuid().ToString("N") + ".cmd");
            string targetPath = Path.GetFullPath(exepath);
            string contextPath = Path.GetFullPath(contexpath);

            string script =
                "@echo off\r\n" +
                "setlocal\r\n" +
                "set \"NEW=" + newPath + "\"\r\n" +
                "set \"TARGET=" + targetPath + "\"\r\n" +
                "set \"CONTE=" + contextPath + "\"\r\n" +
                ":retry\r\n" +
                "taskkill /f /im \"" + exename + "\" >nul 2>&1\r\n" +
                "timeout /t 1 /nobreak >nul\r\n" +
                "if exist \"%TARGET%\" del /f /q \"%TARGET%\" >nul 2>&1\r\n" +
                "if exist \"%TARGET%\" goto retry\r\n" +
                "copy /y \"%NEW%\" \"%TARGET%\" >nul\r\n" +
                "if errorlevel 1 exit /b 1\r\n" +
                "copy /y \"%TARGET%\" \"%CONTE%\" >nul 2>&1\r\n" +
                "del /f /q \"%NEW%\" >nul 2>&1\r\n" +
                (changeLog != null ? "del /f /q \"lastchange.json\" >nul 2>&1\r\n" : string.Empty) +
                "start \"\" \"%TARGET%\"\r\n" +
                "del /f /q \"" + scriptPath + "\" >nul 2>&1\r\n" +
                "exit /b 0\r\n";

            File.WriteAllText(scriptPath, script, Encoding.Default);

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = "/c \"" + scriptPath + "\"",
                    WindowStyle = ProcessWindowStyle.Hidden,
                });
            }
            catch (Exception exception)
            {
                _log.Error(Category, "не удалось запустить обновление", exception);
                throw new InvalidOperationException("Не удалось запустить установку обновления.", exception);
            }

            return Task.CompletedTask;
        }

        private string DownloadExpectedHash()
        {
            string text;
            try
            {
                text = _network.DownloadString(HashUrl);
            }
            catch (Exception exception)
            {
                _log.Error(Category, "не удалось получить SHA-256 обновления", exception);
                throw new InvalidDataException(
                    "Не удалось получить SHA-256 обновления. Автообновление остановлено.",
                    exception);
            }

            string[] parts = (text ?? string.Empty).Trim().TrimStart('\uFEFF').Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            string hash = parts.Length > 0 ? parts[0].Trim() : string.Empty;
            if (hash.Length != 64 || !IsHex(hash))
            {
                throw new InvalidDataException("Опубликованный SHA-256 обновления имеет неверный формат.");
            }

            return hash;
        }

        /// <summary>
        /// Скачивает новый exe и сверяет SHA-256. Без хеша файл не принимается:
        /// иначе вместо exe мог оказаться HTML от прокси или captive portal.
        /// </summary>
        private void DownloadNewVersion(string expectedHash)
        {
            _log.Info(Category, "скачиваем новую: " + UpdateUrl);
            TryDelete("new.exe");
            _network.DownloadFile(UpdateUrl, "new.exe");

            if (!LooksLikeExecutable("new.exe"))
            {
                TryDelete("new.exe");
                throw new InvalidDataException("скачанный файл не похож на WOTBO.exe");
            }

            string actualHash = ComputeSha256("new.exe");
            if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
            {
                TryDelete("new.exe");
                _log.Error(
                    Category,
                    "SHA-256 не совпал: ожидался " + expectedHash + ", получен " + actualHash,
                    null);
                throw new InvalidDataException("SHA-256 скачанного обновления не совпал с опубликованным.");
            }

            _log.Info(Category, "SHA-256 обновления подтверждён: " + actualHash);
        }

        private static string ComputeSha256(string path)
        {
            using (var sha = SHA256.Create())
            using (FileStream stream = File.OpenRead(path))
            {
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", string.Empty);
            }
        }

        private static bool IsHex(string text)
        {
            foreach (char c in text)
            {
                bool hex = (c >= '0' && c <= '9')
                    || (c >= 'a' && c <= 'f')
                    || (c >= 'A' && c <= 'F');
                if (!hex)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>PE-файл начинается с «MZ»; плюс отсекаем заведомо короткие ответы.</summary>
        private static bool LooksLikeExecutable(string path)
        {
            try
            {
                var file = new FileInfo(path);
                if (!file.Exists || file.Length < 100 * 1024) return false;

                using (FileStream stream = File.OpenRead(path))
                {
                    return stream.ReadByte() == 'M' && stream.ReadByte() == 'Z';
                }
            }
            catch
            {
                return false;
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch
            {
                // мусорный файл не должен мешать сообщить об ошибке
            }
        }
    }
}
