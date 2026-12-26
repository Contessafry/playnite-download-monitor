using System.Collections.Generic;

namespace DownloadMonitor.Core
{
    public interface IHttpGetClient
    {
        HttpGetResult Get(string url, IReadOnlyDictionary<string, string>? headers = null);
    }

    public sealed class HttpGetResult
    {
        public HttpGetResult(int statusCode, string body, string? error)
        {
            StatusCode = statusCode;
            Body = body ?? string.Empty;
            Error = error;
        }

        public int StatusCode { get; }
        public string Body { get; }
        public string? Error { get; }
        public bool Success => StatusCode >= 200 && StatusCode < 300;
        public bool ConnectionFailed => StatusCode == 0;
    }
}
