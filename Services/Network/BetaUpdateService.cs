using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;

namespace WOTBO.Services.Network
{
    /// <summary>
    /// Beta-канал WOTBO: последняя успешная сборка master из GitHub Actions
    /// (артефакт WOTBO-x64) через публичную ссылку nightly.link.
    /// </summary>
    public static class BetaUpdateService
    {
        public const string DownloadUrl =
            "https://nightly.link/oixro/WOTBO-DARK-Source/workflows/build/master/WOTBO-x64.zip";

        public const string WorkflowUrl =
            "https://github.com/oixro/WOTBO-DARK-Source/actions/workflows/build.yml";

        private const long MinExecutableBytes = 100L * 1024L;
        private const long MaxExecutableBytes = 32L * 1024L * 1024L;

        /// <summary>
        /// Достаёт WOTBO.exe из zip beta-сборки, проверяет PE-заголовок и
        /// размер, возвращает SHA-256 извлечённого файла. Посторонние файлы
        /// из архива не распаковываются.
        /// </summary>
        public static string ExtractExecutable(string zipPath, string destinationPath)
        {
            if (string.IsNullOrEmpty(zipPath)) throw new ArgumentException("Путь к архиву пуст.", nameof(zipPath));
            if (string.IsNullOrEmpty(destinationPath)) throw new ArgumentException("Путь назначения пуст.", nameof(destinationPath));

            using (ZipArchive archive = ZipFile.OpenRead(zipPath))
            {
                ZipArchiveEntry executable = null;
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    if (string.Equals(Path.GetFileName(entry.FullName), "WOTBO.exe", StringComparison.OrdinalIgnoreCase))
                    {
                        executable = entry;
                        break;
                    }
                }

                if (executable == null)
                {
                    throw new InvalidDataException("В архиве beta-сборки нет WOTBO.exe.");
                }

                if (executable.Length < MinExecutableBytes || executable.Length > MaxExecutableBytes)
                {
                    throw new InvalidDataException("WOTBO.exe в архиве beta-сборки имеет недопустимый размер.");
                }

                string directory = Path.GetDirectoryName(destinationPath);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                executable.ExtractToFile(destinationPath, true);
            }

            if (!LooksLikeExecutable(destinationPath))
            {
                TryDelete(destinationPath);
                throw new InvalidDataException("Файл из beta-сборки не похож на WOTBO.exe.");
            }

            return ComputeSha256(destinationPath);
        }

        public static string ComputeSha256(string path)
        {
            using (var sha = SHA256.Create())
            using (FileStream stream = File.OpenRead(path))
            {
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", string.Empty);
            }
        }

        private static bool LooksLikeExecutable(string path)
        {
            try
            {
                var file = new FileInfo(path);
                if (!file.Exists || file.Length < MinExecutableBytes || file.Length > MaxExecutableBytes)
                {
                    return false;
                }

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
            }
        }
    }
}
