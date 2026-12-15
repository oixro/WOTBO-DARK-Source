using System;
using System.Net;
using System.Threading.Tasks;

namespace WOTBO.Services.Network
{
    /// <summary>Ответ условного запроса строки (с If-None-Match).</summary>
    public sealed class ConditionalDownload
    {
        public bool NotModified { get; set; }
        public string Text { get; set; }
        public string ETag { get; set; }
    }

    /// <summary>
    /// Проверка сети и загрузки. URL и поведение прежние.
    /// </summary>
    public interface INetworkService
    {
        /// <summary>Доступен ли GitHub. DNS-проверка с таймаутом.</summary>
        bool IsAvailable();

        string DownloadString(string url);

        /// <summary>
        /// Скачивает строку с условным запросом: если сервер вернул 304,
        /// NotModified = true и тело не передаётся. Ответ 304 не расходует
        /// лимит GitHub API.
        /// </summary>
        ConditionalDownload DownloadStringConditional(string url, string etag);

        void DownloadFile(string url, string path);

        Task DownloadFileAsync(string url, string path);
    }
}
