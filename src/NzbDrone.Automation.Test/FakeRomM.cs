using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace NzbDrone.Automation.Test
{
    /// <summary>
    /// Stands in for a RomM server on a free loopback port: answers the three
    /// calls Gamarr makes and remembers every request.
    /// </summary>
    public sealed class FakeRomM : IDisposable
    {
        private readonly HttpListener _listener = new ();
        private readonly ConcurrentQueue<Request> _requests = new ();

        public FakeRomM()
        {
            Port = FreePort();

            _listener.Prefixes.Add($"http://127.0.0.1:{Port}/");
            _listener.Start();

            _ = Task.Run(ServeAsync);
        }

        public int Port { get; }

        public List<Request> Requests => _requests.ToList();

        public void Dispose()
        {
            _listener.Close();
        }

        private static int FreePort()
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();

            var port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();

            return port;
        }

        private async Task ServeAsync()
        {
            while (_listener.IsListening)
            {
                try
                {
                    await AnswerAsync(await _listener.GetContextAsync());
                }
                catch (Exception) when (!_listener.IsListening)
                {
                    return;
                }
            }
        }

        private async Task AnswerAsync(HttpListenerContext context)
        {
            using var reader = new StreamReader(context.Request.InputStream);

            var request = new Request
            {
                Method = context.Request.HttpMethod,
                Path = context.Request.Url.AbsolutePath,
                Authorization = context.Request.Headers["Authorization"],
                Body = await reader.ReadToEndAsync()
            };

            _requests.Enqueue(request);

            var (status, content) = (request.Method, request.Path) switch
            {
                ("GET", "/api/heartbeat") => (200, "{\"SYSTEM\":{\"VERSION\":\"5.5.2\"}}"),
                ("GET", "/api/tasks") => (200, "{}"),
                ("POST", "/api/tasks/scan") => (202, "{}"),
                _ => (404, "{}")
            };

            var bytes = Encoding.UTF8.GetBytes(content);

            context.Response.StatusCode = status;
            context.Response.ContentType = "application/json";
            await context.Response.OutputStream.WriteAsync(bytes);
            context.Response.Close();
        }

        public class Request
        {
            public string Method { get; init; }
            public string Path { get; init; }
            public string Authorization { get; init; }
            public string Body { get; init; }

            public override string ToString()
            {
                return $"{Method} {Path}";
            }
        }
    }
}
