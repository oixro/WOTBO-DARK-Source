using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;

namespace WOTBO.Services.Network
{
    public sealed class BetaCheckResult
    {
        public bool UpdateAvailable { get; set; }
        public string CurrentCommit { get; set; }
        public string LatestCommit { get; set; }
        public int RunNumber { get; set; }
        public string CreatedAt { get; set; }
        public string ReleaseName { get; set; }
        public string ReleaseNotes { get; set; }
        public bool ChangesAreDelta { get; set; }
        public string Error { get; set; }
    }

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

        public const string RunsApiUrl =
            "https://api.github.com/repos/oixro/WOTBO-DARK-Source/actions/workflows/build.yml/runs?branch=master&status=success&per_page=1";

        private const string RawChangelogUrl =
            "https://raw.githubusercontent.com/oixro/WOTBO-DARK-Source/{0}/CHANGELOG.md";

        private const string MirrorChangelogUrl =
            "https://cdn.jsdelivr.net/gh/oixro/WOTBO-DARK-Source@{0}/CHANGELOG.md";

        private const string BuildCommitKey = "BuildCommit";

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

        /// <summary>Коммит, из которого собран запущенный exe (метаданные сборки).</summary>
        public static string ReadBuildCommit(Assembly assembly)
        {
            if (assembly == null)
            {
                return string.Empty;
            }

            try
            {
                object[] attributes = assembly.GetCustomAttributes(typeof(AssemblyMetadataAttribute), false);
                for (int i = 0; i < attributes.Length; i++)
                {
                    var metadata = attributes[i] as AssemblyMetadataAttribute;
                    if (metadata != null
                        && string.Equals(metadata.Key, BuildCommitKey, StringComparison.Ordinal))
                    {
                        return NormalizeCommit(metadata.Value);
                    }
                }
            }
            catch
            {
            }

            return string.Empty;
        }

        public static string NormalizeCommit(string value)
        {
            string text = (value ?? string.Empty).Trim().ToLowerInvariant();
            return string.Equals(text, "unknown", StringComparison.Ordinal) ? string.Empty : text;
        }

        /// <summary>Путь к кешу ответа GitHub API (ETag и последний JSON).</summary>
        public static string DefaultCachePath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "oixro",
                    "wotbo",
                    "beta-runs.cache");
            }
        }

        /// <summary>
        /// Сверяет коммит установленной сборки с последней успешной сборкой
        /// master в GitHub Actions. Если коммит другой — доступно обновление
        /// beta и скачивается список изменений первого раздела CHANGELOG.md.
        /// </summary>
        public static BetaCheckResult CheckForUpdate(INetworkService network, string localCommit)
        {
            return CheckForUpdate(network, localCommit, DefaultCachePath);
        }

        /// <summary>
        /// То же с явным путём кеша. Ответ API запрашивается условно по ETag:
        /// если он не изменился, GitHub отвечает 304 и не тратит лимит запросов.
        /// При ошибке сети используется последний сохранённый ответ.
        /// </summary>
        public static BetaCheckResult CheckForUpdate(
            INetworkService network,
            string localCommit,
            string cachePath)
        {
            if (network == null) throw new ArgumentNullException(nameof(network));

            var result = new BetaCheckResult
            {
                CurrentCommit = NormalizeCommit(localCommit),
            };

            try
            {
                string json = DownloadLatestRunJson(network, cachePath);
                WorkflowRunDto run = ParseLatestRun(json);
                if (run == null || string.IsNullOrEmpty(run.HeadSha))
                {
                    result.Error = "В GitHub Actions нет успешных сборок beta.";
                    return result;
                }

                result.LatestCommit = NormalizeCommit(run.HeadSha);
                result.RunNumber = run.RunNumber;
                result.CreatedAt = run.CreatedAt;
                result.UpdateAvailable = result.CurrentCommit.Length == 0
                    || !string.Equals(result.CurrentCommit, result.LatestCommit, StringComparison.Ordinal);

                if (result.UpdateAvailable)
                {
                    try
                    {
                        string latestChangelog = DownloadChangelog(network, result.LatestCommit);
                        string releaseName;
                        result.ReleaseNotes = ExtractReleaseNotes(latestChangelog, out releaseName);
                        result.ReleaseName = releaseName;
                        result.ChangesAreDelta = false;

                        // Если известен коммит установленной сборки, показываем
                        // только новые пункты CHANGELOG относительно неё.
                        if (result.CurrentCommit.Length > 0)
                        {
                            try
                            {
                                string currentChangelog = DownloadChangelog(network, result.CurrentCommit);
                                string deltaRelease;
                                bool delta;
                                string deltaNotes = ExtractChangesSince(
                                    currentChangelog,
                                    latestChangelog,
                                    out deltaRelease,
                                    out delta);

                                result.ReleaseName = deltaRelease;
                                result.ChangesAreDelta = delta;
                                result.ReleaseNotes = delta
                                    ? (string.IsNullOrEmpty(deltaNotes)
                                        ? "Нет новых пунктов в CHANGELOG.md — изменения в этой сборке не описаны."
                                        : deltaNotes)
                                    : deltaNotes;
                            }
                            catch (Exception exception)
                            {
                                // Старый коммит мог быть недоступен — показываем
                                // весь раздел текущего релиза.
                                result.ReleaseNotes = result.ReleaseNotes
                                    + "\n\n(Не удалось сравнить с установленной сборкой: "
                                    + exception.Message + ")";
                            }
                        }
                    }
                    catch (Exception exception)
                    {
                        result.ReleaseNotes = "Не удалось загрузить список изменений: " + exception.Message;
                    }
                }
            }
            catch (Exception exception)
            {
                result.Error = DescribeError(exception);
            }

            return result;
        }

        private static string DownloadLatestRunJson(INetworkService network, string cachePath)
        {
            string cachedEtag;
            string cachedBody;
            ReadCache(cachePath, out cachedEtag, out cachedBody);

            ConditionalDownload download = null;
            Exception requestError = null;
            try
            {
                download = network.DownloadStringConditional(RunsApiUrl, cachedEtag);
            }
            catch (Exception exception)
            {
                requestError = exception;
            }

            if (requestError != null)
            {
                // GitHub API мог упереться в лимит запросов. Последний
                // успешно полученный ответ всё ещё актуален: успешная сборка
                // из истории никуда не исчезает.
                if (!string.IsNullOrEmpty(cachedBody))
                {
                    return cachedBody;
                }

                throw requestError;
            }

            if (download != null && download.NotModified && !string.IsNullOrEmpty(cachedBody))
            {
                return cachedBody;
            }

            if (download != null && !download.NotModified && !string.IsNullOrEmpty(download.Text))
            {
                SaveCache(cachePath, download.ETag, download.Text);
                return download.Text;
            }

            // Сервер сказал 304, но кеш пропал или повреждён — запрашиваем заново без ETag.
            if (!string.IsNullOrEmpty(cachedEtag))
            {
                ConditionalDownload fresh = network.DownloadStringConditional(RunsApiUrl, null);
                if (fresh != null && !fresh.NotModified && !string.IsNullOrEmpty(fresh.Text))
                {
                    SaveCache(cachePath, fresh.ETag, fresh.Text);
                    return fresh.Text;
                }
            }

            return string.Empty;
        }

        private static void ReadCache(string path, out string etag, out string body)
        {
            etag = string.Empty;
            body = string.Empty;
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            try
            {
                if (!File.Exists(path))
                {
                    return;
                }

                string text = File.ReadAllText(path, Encoding.UTF8);
                int separator = text.IndexOf('\n');
                if (separator < 0)
                {
                    return;
                }

                etag = text.Substring(0, separator).Trim();
                body = text.Substring(separator + 1);
            }
            catch
            {
                etag = string.Empty;
                body = string.Empty;
            }
        }

        private static void SaveCache(string path, string etag, string body)
        {
            if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(body))
            {
                return;
            }

            try
            {
                string directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.WriteAllText(
                        temp,
                        (etag ?? string.Empty) + "\n" + body,
                        new UTF8Encoding(false));
                    if (File.Exists(path))
                    {
                        try
                        {
                            File.Replace(temp, path, null);
                        }
                        catch
                        {
                            try
                            {
                                File.Copy(temp, path, true);
                            }
                            catch
                            {
                                try
                                {
                                    File.Delete(path);
                                }
                                catch
                                {
                                }

                                File.Move(temp, path);
                            }
                        }
                    }
                    else
                    {
                        File.Move(temp, path);
                    }
                }
                finally
                {
                    TryDelete(temp);
                }
            }
            catch
            {
                // Кеш не критичен: следующая проверка просто сделает полный запрос.
            }
        }

        private static string DescribeError(Exception exception)
        {
            var web = exception as WebException;
            var response = web != null ? web.Response as HttpWebResponse : null;
            if (response != null)
            {
                int status = (int)response.StatusCode;
                bool rateLimited = status == 429
                    || string.Equals(response.Headers["X-RateLimit-Remaining"], "0", StringComparison.Ordinal);
                if (status == 403 && rateLimited)
                {
                    return "GitHub ограничил частоту запросов (HTTP 403). Проверка beta повторится при следующем запуске.";
                }

                if (status == 429)
                {
                    return "GitHub временно ограничил запросы (HTTP 429). Проверка beta повторится при следующем запуске.";
                }
            }

            return exception.Message;
        }

        private static string DownloadChangelog(INetworkService network, string commit)
        {
            string rawUrl = string.Format(RawChangelogUrl, commit);
            try
            {
                return network.DownloadString(rawUrl);
            }
            catch
            {
                return network.DownloadString(string.Format(MirrorChangelogUrl, commit));
            }
        }

        private static WorkflowRunDto ParseLatestRun(string json)
        {
            if (string.IsNullOrEmpty(json))
            {
                return null;
            }

            var serializer = new DataContractJsonSerializer(typeof(WorkflowRunsResponse));
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            {
                var response = serializer.ReadObject(stream) as WorkflowRunsResponse;
                if (response == null || response.WorkflowRuns == null || response.WorkflowRuns.Count == 0)
                {
                    return null;
                }

                return response.WorkflowRuns[0];
            }
        }

        /// <summary>
        /// Берёт первый раздел CHANGELOG.md (текущий релиз) и убирает
        /// markdown-разметку, чтобы показать изменения обычным текстом.
        /// </summary>
        public static string ExtractReleaseNotes(string markdown, out string title)
        {
            string section = ExtractFirstSection(markdown, out title);
            return CleanMarkdownText(section);
        }

        /// <summary>
        /// Новые пункты последнего раздела CHANGELOG относительно раздела
        /// из установленной сборки. Если заголовок релиза сменился (вышла
        /// новая версия), возвращает весь новый раздел и delta = false.
        /// Если новых пунктов нет, возвращает пустую строку и delta = true.
        /// </summary>
        public static string ExtractChangesSince(
            string currentMarkdown,
            string latestMarkdown,
            out string releaseName,
            out bool delta)
        {
            string currentTitle;
            string currentSection = ExtractFirstSection(currentMarkdown, out currentTitle);
            string latestTitle;
            string latestSection = ExtractFirstSection(latestMarkdown, out latestTitle);
            releaseName = latestTitle;
            delta = false;

            if (string.IsNullOrEmpty(currentTitle)
                || !string.Equals(currentTitle, latestTitle, StringComparison.OrdinalIgnoreCase))
            {
                return CleanMarkdownText(latestSection);
            }

            delta = true;
            List<string> currentBlocks = SplitBlocks(currentSection);
            var oldKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < currentBlocks.Count; i++)
            {
                oldKeys.Add(NormalizeBlock(currentBlocks[i]));
            }

            List<string> latestBlocks = SplitBlocks(latestSection);
            var added = new List<string>();
            for (int i = 0; i < latestBlocks.Count; i++)
            {
                if (!oldKeys.Contains(NormalizeBlock(latestBlocks[i])))
                {
                    added.Add(CleanMarkdownText(latestBlocks[i]));
                }
            }

            return string.Join("\n\n", added.ToArray());
        }

        private static string ExtractFirstSection(string markdown, out string title)
        {
            title = string.Empty;
            string normalized = (markdown ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n');
            string[] lines = normalized.Split('\n');

            int headingIndex = -1;
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].TrimStart().StartsWith("## ", StringComparison.Ordinal))
                {
                    title = lines[i].Trim().Substring(3).Trim();
                    headingIndex = i;
                    break;
                }
            }

            if (headingIndex < 0)
            {
                return normalized.Trim();
            }

            var builder = new StringBuilder();
            for (int i = headingIndex + 1; i < lines.Length; i++)
            {
                if (lines[i].TrimStart().StartsWith("## ", StringComparison.Ordinal))
                {
                    break;
                }

                builder.AppendLine(lines[i]);
            }

            return builder.ToString().Trim();
        }

        private static string CleanMarkdownText(string text)
        {
            string normalized = (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n');
            string[] lines = normalized.Split('\n');
            var builder = new StringBuilder();
            for (int i = 0; i < lines.Length; i++)
            {
                builder.AppendLine(CleanMarkdownLine(lines[i]));
            }

            return builder.ToString().Trim();
        }

        private static List<string> SplitBlocks(string section)
        {
            var blocks = new List<string>();
            string normalized = (section ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n');
            string[] lines = normalized.Split('\n');
            var current = new StringBuilder();

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].TrimEnd();
                if (line.Length == 0)
                {
                    FlushBlock(blocks, current);
                    continue;
                }

                if (current.Length > 0 && !char.IsWhiteSpace(line[0]))
                {
                    FlushBlock(blocks, current);
                }

                if (current.Length > 0) current.Append('\n');
                current.Append(line);
            }

            FlushBlock(blocks, current);
            return blocks;
        }

        private static void FlushBlock(List<string> blocks, StringBuilder current)
        {
            if (current.Length == 0) return;
            blocks.Add(current.ToString());
            current.Length = 0;
        }

        private static string NormalizeBlock(string block)
        {
            string[] words = (block ?? string.Empty).Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            return string.Join(" ", words);
        }

        private static string CleanMarkdownLine(string line)
        {
            string text = line ?? string.Empty;
            string trimmed = text.TrimStart();
            if (trimmed.StartsWith("### ", StringComparison.Ordinal))
            {
                text = trimmed.Substring(4);
            }
            else if (trimmed.StartsWith("## ", StringComparison.Ordinal))
            {
                text = trimmed.Substring(3);
            }
            else if (trimmed.StartsWith("# ", StringComparison.Ordinal))
            {
                text = trimmed.Substring(2);
            }

            return text
                .Replace("**", string.Empty)
                .Replace("`", string.Empty)
                .TrimEnd();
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

        [DataContract]
        private sealed class WorkflowRunsResponse
        {
            [DataMember(Name = "workflow_runs")]
            public List<WorkflowRunDto> WorkflowRuns { get; set; }
        }

        [DataContract]
        private sealed class WorkflowRunDto
        {
            [DataMember(Name = "id")]
            public long Id { get; set; }

            [DataMember(Name = "run_number")]
            public int RunNumber { get; set; }

            [DataMember(Name = "head_sha")]
            public string HeadSha { get; set; }

            [DataMember(Name = "created_at")]
            public string CreatedAt { get; set; }
        }
    }
}
