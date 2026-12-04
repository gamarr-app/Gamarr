using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using NUnit.Framework;

namespace NzbDrone.Automation.Test
{
    /// <summary>
    /// Thin JSON client for the throwaway instance's v3 API. Fixtures use it to
    /// seed data and to verify what the UI actually changed. Every failure
    /// surfaces the response body, so a broken seed step names its cause.
    /// </summary>
    public class GamarrApi : IDisposable
    {
        private readonly HttpClient _client;

        public GamarrApi(string baseUrl, string apiKey)
        {
            _client = new HttpClient
            {
                BaseAddress = new Uri($"{baseUrl.TrimEnd('/')}/api/v3/"),
                Timeout = TimeSpan.FromSeconds(60)
            };
            _client.DefaultRequestHeaders.Add("X-Api-Key", apiKey);
            _client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        }

        public Task<JsonNode> GetAsync(string path)
        {
            return SendAsync(HttpMethod.Get, path, null);
        }

        public Task<JsonNode> PostAsync(string path, JsonNode body)
        {
            return SendAsync(HttpMethod.Post, path, body);
        }

        public Task<JsonNode> PutAsync(string path, JsonNode body)
        {
            return SendAsync(HttpMethod.Put, path, body);
        }

        public Task<JsonNode> DeleteAsync(string path)
        {
            return SendAsync(HttpMethod.Delete, path, null);
        }

        /// <summary>
        /// Polls a backend-side condition (a command finishing, a scan
        /// registering a file) that the UI offers no event to wait on.
        /// Fails with the last observed value once the deadline passes.
        /// </summary>
        public static async Task<T> PollAsync<T>(Func<Task<T>> probe, Func<T, bool> isDone, string description, int timeoutSeconds = 60)
        {
            var deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);
            T last;

            while (true)
            {
                last = await probe();

                if (isDone(last))
                {
                    return last;
                }

                if (DateTime.UtcNow > deadline)
                {
                    Assert.Fail($"Timed out after {timeoutSeconds}s waiting for {description}. Last value: {last}");
                }

                await Task.Delay(500);
            }
        }

        private async Task<JsonNode> SendAsync(HttpMethod method, string path, JsonNode body)
        {
            using var request = new HttpRequestMessage(method, path.TrimStart('/'));

            if (body != null)
            {
                request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
            }

            using var response = await _client.SendAsync(request);
            var text = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                throw new HttpRequestException($"{method} {path} returned {(int)response.StatusCode} {response.ReasonPhrase}: {text}");
            }

            return string.IsNullOrWhiteSpace(text) ? null : JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { AllowTrailingCommas = true });
        }

        public void Dispose()
        {
            _client.Dispose();
        }
    }
}
