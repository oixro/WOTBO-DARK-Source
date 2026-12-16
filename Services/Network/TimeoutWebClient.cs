using System;
using System.Net;

namespace WOTBO.Services.Network
{
    /// <summary>WebClient с явными таймаутами: иначе запрос может висеть минутами.</summary>
    internal sealed class TimeoutWebClient : WebClient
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
