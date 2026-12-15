using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using WOTBO.App.Logging;

namespace WOTBO.Services.Network
{
    /// <summary>
    /// Реализация <see cref="INetworkService"/> на <see cref="WebClient"/>.
    ///
    /// Проверка сети больше не может висеть бесконечно: DNS-запрос
    /// ограничен таймаутом. Загрузки логируются, ошибки не глотаются.
    /// </summary>
    public sealed class NetworkService : INetworkService
    {
        private const string Category = "Network";
        private const int DnsTimeoutMs = 2000;
        private const int ProbeCacheMs = 10000;

        // Проверяем несколько имён: GitHub в части сетей заблокирован,
        // Google и Яндекс могут быть недоступны в других. Интернет считается
        // доступным, если разрешилось хотя бы одно имя.
        private static readonly string[] ProbeHosts =
        {
            "www.google.com",
            "ya.ru",
            "www.microsoft.com",
            "github.com",
        };

        // WebClient сам таймаутов не ставит: зависший сервер держал запрос
        // до 100 секунд (HTTP) и до 5 минут на чтение. Обновление проверяется
        // при старте, поэтому ожидание было заметно как «подвисшая» программа.
        private const int StringTimeoutMs = 20000;
        private const int FileTimeoutMs = 30000;

        private static readonly object ProbeSync = new object();
        private static bool _probeResult;
        private static DateTime _probeTime;

        private readonly IAppLogger _log;

        public NetworkService(IAppLogger log)
        {
            _log = log ?? throw new ArgumentNullException(nameof(log));

            // GitHub отдаёт только TLS 1.2+. На чистом .NET Framework
            // WebClient не всегда включает его сам.
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        }

        public bool IsAvailable()
        {
            lock (ProbeSync)
            {
                if (_probeTime != DateTime.MinValue
                    && (DateTime.UtcNow - _probeTime).TotalMilliseconds < ProbeCacheMs)
                {
                    return _probeResult;
                }
            }

            bool ok = Probe();
            lock (ProbeSync)
            {
                _probeResult = ok;
                _probeTime = DateTime.UtcNow;
            }

            return ok;
        }

        private bool Probe()
        {
            if (ProbeDns())
            {
                return true;
            }

            // DNS может тормозить даже при рабочем интернете (особенно на
            // ноутбуках после сна). Проверяем TCP по IP, без DNS.
            if (ProbeTcp("1.1.1.1", 443) || ProbeTcp("8.8.8.8", 53))
            {
                _log.Debug(Category, "проверка сети: есть (TCP)");
                return true;
            }

            _log.Warn(Category, "проверка сети: нет");
            return false;
        }

        private bool ProbeDns()
        {
            var pending = new List<Task<HostProbe>>();

            foreach (string host in ProbeHosts)
            {
                string probe = host;
                pending.Add(Task.Run(delegate
                {
                    try
                    {
                        return new HostProbe(probe, Dns.GetHostEntry(probe), null);
                    }
                    catch (Exception exception)
                    {
                        return new HostProbe(probe, null, exception.Message);
                    }
                }));
            }

            DateTime deadline = DateTime.UtcNow.AddMilliseconds(DnsTimeoutMs * 2);

            while (pending.Count > 0)
            {
                int remaining = (int)(deadline - DateTime.UtcNow).TotalMilliseconds;
                if (remaining <= 0)
                {
                    break;
                }

                Task<Task<HostProbe>> any = Task.WhenAny(pending);
                if (!any.Wait(remaining))
                {
                    break;
                }

                Task<HostProbe> done = any.Result;
                pending.Remove(done);

                if (done.Status == TaskStatus.RanToCompletion
                    && done.Result.Entry != null
                    && done.Result.Entry.AddressList.Length > 0)
                {
                    _log.Debug(Category, "проверка сети: есть (" + done.Result.Host + ")");
                    return true;
                }

                if (done.Status == TaskStatus.RanToCompletion)
                {
                    _log.Debug(
                        Category,
                        "проверка " + done.Result.Host + ": "
                        + (done.Result.Error ?? "нет адресов"));
                }
            }

            _log.Debug(Category, "проверка DNS: нет ответа");
            return false;
        }

        private bool ProbeTcp(string host, int port)
        {
            try
            {
                using (var client = new TcpClient())
                {
                    Task connect = client.ConnectAsync(host, port);
                    if (!connect.Wait(2000))
                    {
                        return false;
                    }

                    return client.Connected;
                }
            }
            catch (Exception ex)
            {
                _log.Debug(Category, "проверка TCP " + host + ":" + port + ": " + ex.Message);
                return false;
            }
        }

        private sealed class HostProbe
        {
            public HostProbe(string host, IPHostEntry entry, string error)
            {
                Host = host;
                Entry = entry;
                Error = error;
            }

            public string Host { get; private set; }

            public IPHostEntry Entry { get; private set; }

            public string Error { get; private set; }
        }

        public string DownloadString(string url)
        {
            var watch = Stopwatch.StartNew();
            _log.Debug(Category, "запрос строки: " + url);

            try
            {
                using (var client = new TimeoutWebClient(StringTimeoutMs))
                {
                    client.Headers[HttpRequestHeader.UserAgent] = "WOTBO";

                    // lastchange.json — UTF-8 с кириллицей. По умолчанию
                    // WebClient декодирует ответ системной ANSI-кодировкой,
                    // из-за чего в окне обновления был «Âûøå...».
                    client.Encoding = Encoding.UTF8;

                    string text = client.DownloadString(url);

                    _log.Debug(
                        Category,
                        "получено " + text.Length + " символов за "
                        + watch.ElapsedMilliseconds + " мс: " + url);

                    // Иногда файл приходит с BOM — Version.TryParse на нём падает.
                    return text.TrimStart('\uFEFF');
                }
            }
            catch (Exception ex)
            {
                _log.Error(
                    Category,
                    "не удалось скачать строку за " + watch.ElapsedMilliseconds + " мс: " + url,
                    ex);
                throw;
            }
        }

        public ConditionalDownload DownloadStringConditional(string url, string etag)
        {
            var watch = Stopwatch.StartNew();
            _log.Debug(Category, "условный запрос строки: " + url);

            try
            {
                using (var client = new TimeoutWebClient(StringTimeoutMs))
                {
                    client.Headers[HttpRequestHeader.UserAgent] = "WOTBO";
                    client.Encoding = Encoding.UTF8;
                    if (!string.IsNullOrEmpty(etag))
                    {
                        client.Headers["If-None-Match"] = etag;
                    }

                    try
                    {
                        string text = client.DownloadString(url);
                        string responseEtag = client.ResponseHeaders["ETag"];
                        _log.Debug(
                            Category,
                            "получено " + text.Length + " символов за "
                            + watch.ElapsedMilliseconds + " мс: " + url);
                        return new ConditionalDownload
                        {
                            NotModified = false,
                            Text = text.TrimStart('\uFEFF'),
                            ETag = responseEtag,
                        };
                    }
                    catch (WebException ex)
                    {
                        var response = ex.Response as HttpWebResponse;
                        if (response != null && response.StatusCode == HttpStatusCode.NotModified)
                        {
                            response.Close();
                            _log.Debug(
                                Category,
                                "не изменилось (304) за " + watch.ElapsedMilliseconds + " мс: " + url);
                            return new ConditionalDownload
                            {
                                NotModified = true,
                                ETag = etag,
                            };
                        }

                        throw;
                    }
                }
            }
            catch (Exception ex)
            {
                _log.Error(
                    Category,
                    "не удалось скачать строку за " + watch.ElapsedMilliseconds + " мс: " + url,
                    ex);
                throw;
            }
        }

        public void DownloadFile(string url, string path)
        {
            var watch = Stopwatch.StartNew();
            try
            {
                _log.Info(Category, "скачивание: " + url + " -> " + path);
                using (var client = new TimeoutWebClient(FileTimeoutMs))
                {
                    client.DownloadFile(url, path);
                }

                _log.Info(
                    Category,
                    "скачано " + SizeOf(path) + " за " + watch.ElapsedMilliseconds + " мс: " + url);
            }
            catch (Exception ex)
            {
                _log.Error(
                    Category,
                    "не удалось скачать файл за " + watch.ElapsedMilliseconds + " мс: " + url,
                    ex);
                throw;
            }
        }

        public async Task DownloadFileAsync(string url, string path)
        {
            var watch = Stopwatch.StartNew();
            try
            {
                _log.Info(Category, "скачивание: " + url + " -> " + path);
                using (var client = new TimeoutWebClient(FileTimeoutMs))
                {
                    await client.DownloadFileTaskAsync(new Uri(url), path);
                }

                _log.Info(
                    Category,
                    "скачано " + SizeOf(path) + " за " + watch.ElapsedMilliseconds + " мс: " + url);
            }
            catch (Exception ex)
            {
                _log.Error(
                    Category,
                    "не удалось скачать файл за " + watch.ElapsedMilliseconds + " мс: " + url,
                    ex);
                throw;
            }
        }

        private static string SizeOf(string path)
        {
            try
            {
                var info = new FileInfo(path);
                return info.Exists ? info.Length + " байт" : "? байт";
            }
            catch
            {
                return "? байт";
            }
        }
        /// <summary>WebClient с явными таймаутами: иначе запрос может висеть минутами.</summary>
        private sealed class TimeoutWebClient : WebClient
        {
            private readonly int _timeoutMs;

            public TimeoutWebClient(int timeoutMs)
            {
                _timeoutMs = timeoutMs;
            }

            protected override WebRequest GetWebRequest(Uri address)
            {
                WebRequest request = base.GetWebRequest(address);

                var http = request as HttpWebRequest;
                if (http != null)
                {
                    http.Timeout = _timeoutMs;
                    http.ReadWriteTimeout = _timeoutMs;
                }

                return request;
            }
        }
    }
}
