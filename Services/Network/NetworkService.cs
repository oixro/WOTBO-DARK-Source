using System;
using System.Net;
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
            foreach (string host in ProbeHosts)
            {
                try
                {
                    string probe = host;
                    Task<IPHostEntry> lookup = Task.Run(() => Dns.GetHostEntry(probe));

                    if (!lookup.Wait(DnsTimeoutMs))
                    {
                        _log.Debug(Category, "проверка " + probe + ": таймаут DNS");
                        continue;
                    }

                    if (lookup.Result != null && lookup.Result.AddressList.Length > 0)
                    {
                        _log.Debug(Category, "проверка сети: есть (" + probe + ")");
                        return true;
                    }
                }
                catch (Exception ex)
                {
                    _log.Debug(Category, "проверка " + host + ": " + ex.Message);
                }
            }

            _log.Warn(Category, "проверка сети: нет");
            return false;
        }

        public string DownloadString(string url)
        {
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

                    // Иногда файл приходит с BOM — Version.TryParse на нём падает.
                    return text.TrimStart('\uFEFF');
                }
            }
            catch (Exception ex)
            {
                _log.Error(Category, "не удалось скачать строку: " + url, ex);
                throw;
            }
        }

        public void DownloadFile(string url, string path)
        {
            try
            {
                _log.Info(Category, "скачивание: " + url);
                using (var client = new TimeoutWebClient(FileTimeoutMs))
                {
                    client.DownloadFile(url, path);
                }
            }
            catch (Exception ex)
            {
                _log.Error(Category, "не удалось скачать файл: " + url, ex);
                throw;
            }
        }

        public async Task DownloadFileAsync(string url, string path)
        {
            try
            {
                _log.Info(Category, "скачивание: " + url);
                using (var client = new TimeoutWebClient(FileTimeoutMs))
                {
                    await client.DownloadFileTaskAsync(new Uri(url), path);
                }
            }
            catch (Exception ex)
            {
                _log.Error(Category, "не удалось скачать файл: " + url, ex);
                throw;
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
