using System;
using System.Collections.Generic;
using System.Net.Http;

namespace DownloadMonitor.Core
{
    public sealed class HttpGetClient : IHttpGetClient, IDisposable
    {
        private readonly HttpClient _client;

        public HttpGetClient(TimeSpan timeout)
        {
            _client = new HttpClient
            {
                Timeout = timeout
            };
        }

        public HttpGetResult Get(string url, IReadOnlyDictionary<string, string>? headers = null)
        {
            try
            {
                using (var request = new HttpRequestMessage(HttpMethod.Get, url))
                {
                    if (headers != null)
                    {
                        foreach (var pair in headers)
                        {
                            request.Headers.TryAddWithoutValidation(pair.Key, pair.Value);
                        }
                    }

                    using (var response = _client.SendAsync(request).GetAwaiter().GetResult())
                    {
                        var body = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                        return new HttpGetResult((int)response.StatusCode, body, null);
                    }
                }
            }
            catch (Exception ex)
            {
                return new HttpGetResult(0, string.Empty, ex.GetType().Name);
            }
        }

        public void Dispose()
        {
            _client.Dispose();
        }
    }
}
