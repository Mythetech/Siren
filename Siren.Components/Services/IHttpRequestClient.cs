using System;
using System.Diagnostics;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Microsoft.Extensions.Logging;
using Siren.Components.History;
using Siren.Components.Http.Models;
using Siren.Components.Settings;
using Siren.Components.RequestContextPanel.Authentication;
namespace Siren.Components.Services
{
    public interface IHttpRequestClient
    {
        public Task<RequestResult> SendHttpRequestAsync(HttpRequest request, CancellationToken ct);
    }

    [UnsupportedOSPlatform("browser")]
    public class HttpRequestClient : IHttpRequestClient
    {
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IHistoryService _historyService;
        private readonly ILogger<HttpRequestClient> _logger;
        private readonly SettingsState _settings;
        private readonly ICookieService _cookieService;
        private readonly RequestAuthenticationState _authState;

        // The pairs of a message's Cookie header that came from the stored cookies
        private static readonly HttpRequestOptionsKey<IReadOnlyList<string>> StoredCookies = new("Siren.StoredCookies");

        // Servers put any byte in a cookie. It is read as Latin-1, so writing it the same way returns it unchanged
        private static readonly Encoding CookieEncoding =
            Encoding.GetEncoding("latin1", EncoderFallback.ExceptionFallback, DecoderFallback.ReplacementFallback);

        // CancellationTokenSource cannot time anything longer than this
        private static readonly TimeSpan LongestTimeout = TimeSpan.FromMilliseconds(uint.MaxValue - 1);

        public HttpRequestClient(IHttpClientFactory httpClientFactory, IHistoryService historyService, ILogger<HttpRequestClient> logger, SettingsState settings, ICookieService cookieService, RequestAuthenticationState authState)
        {
            _httpClientFactory = httpClientFactory;
            _historyService = historyService;
            _logger = logger;
            _settings = settings;
            _cookieService = cookieService;
            _authState = authState;
        }

        public async Task<RequestResult> SendHttpRequestAsync(HttpRequest request, CancellationToken ct)
        {
            var maxRetries = _settings.RetryAttempts;
            var retryDelayMs = _settings.RetryDelayMs;
            RequestResult? lastResult = null;

            // One limit for the whole call, so retries and a slow body cannot stretch it
            using var timeout = new CancellationTokenSource();
            if (request.Timeout > TimeSpan.Zero && request.Timeout <= LongestTimeout)
                timeout.CancelAfter(request.Timeout);

            using var limited = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);

            for (int attempt = 0; attempt <= maxRetries; attempt++)
            {
                if (attempt > 0)
                {
                    _logger.LogInformation("Retry attempt {Attempt} of {MaxRetries} for {Uri}", attempt, maxRetries, request.RequestUri);

                    try
                    {
                        await Task.Delay(retryDelayMs, limited.Token);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                }

                lastResult = await SendHttpRequestInternalAsync(request, limited.Token);

                // Don't retry on success or client errors (4xx)
                if (lastResult.Error == null || (lastResult.StatusCode >= 400 && lastResult.StatusCode < 500))
                {
                    break;
                }

                // Don't retry if cancelled
                if (limited.IsCancellationRequested)
                {
                    break;
                }
            }

            if (lastResult!.Error != null && timeout.IsCancellationRequested && !ct.IsCancellationRequested)
            {
                lastResult.Error = new TimeoutException($"The request timed out after {request.Timeout.TotalSeconds:0.##} seconds", lastResult.Error);
            }

            return lastResult;
        }

        private async Task<RequestResult> SendHttpRequestInternalAsync(HttpRequest request, CancellationToken ct)
        {
            NetworkInfo? networkInfo = null;
            string? localAddress = null;
            RequestTimeline? timeline = null;

            Uri? uri = null;
            string? normalizedUri = null;

            try
            {
                normalizedUri = NormalizeUri(request.RequestUri);
                uri = new Uri(normalizedUri);
            }
            catch (Exception ex)
            {
                return new RequestResult
                {
                    Error = new UriFormatException($"Invalid URL: {request.RequestUri}. Please include a protocol (e.g., https://)", ex),
                    Duration = TimeSpan.Zero,
                    ResponseText = $"Invalid URL: {request.RequestUri}"
                };
            }

            var handler = new SocketsHttpHandler
            {
                // Siren follows redirects and keeps cookies itself
                AllowAutoRedirect = false,
                UseCookies = false,
                RequestHeaderEncodingSelector = (name, _) => IsHeader(name, CookieHeader.Name) ? CookieEncoding : null,

                // Read from the connection, because macOS can hold a lookup of its own name for a permission prompt
                ConnectCallback = async (context, token) =>
                {
                    var socket = await ConnectAsync(context.DnsEndPoint, token);
                    localAddress = AddressOf(socket.LocalEndPoint);
                    return new NetworkStream(socket, ownsSocket: true);
                }
            };

            handler.SslOptions.RemoteCertificateValidationCallback = (_, certificate, _, _) =>
            {
                if (certificate is X509Certificate2 cert)
                {
                    networkInfo = new NetworkInfo
                    {
                        CertificateCommonName = cert.SubjectName.Name?.Split(',').FirstOrDefault(s => s.Trim().StartsWith("CN="))?.Replace("CN=", "").Trim(),
                        CertificateIssuer = cert.IssuerName.Name?.Split(',').FirstOrDefault(s => s.Trim().StartsWith("CN="))?.Replace("CN=", "").Trim(),
                        CertificateValidUntil = cert.NotAfter
                    };
                }
                return true;
            };

            // The token carries the request's own limit, which may be longer than HttpClient's 100 seconds
            using var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
            var httpRequestMessage = new HttpRequestMessage
            {
                Method = request.Method,
                RequestUri = uri,
                Content = request.Content,
            };

            if (request?.Headers != null)
            {
                foreach (var header in request.Headers)
                {
                    AddUserHeader(httpRequestMessage, header.Key, header.Value);
                }
            }

            AddSystemHeadersToRequest(httpRequestMessage);
            AddCookiesToRequest(httpRequestMessage);
            AddAuthenticationToRequest(httpRequestMessage);

            var actualRequestHeaders = CaptureActualRequestHeaders(httpRequestMessage, client);

            // The lookup takes the token too, or a resolver that hangs would hold the request past Cancel and its limit
            var remoteAddress = await ResolveRemoteAddressAsync(uri.Host, ct);

            var stopwatch = Stopwatch.StartNew();
            var phaseStopwatch = new Stopwatch();
            HttpResponseMessage? response;
            RequestResult? result = null!;
            string sc;

            TimeSpan waitingForResponse = TimeSpan.Zero;
            TimeSpan contentDownload = TimeSpan.Zero;

            try
            {
                phaseStopwatch.Restart();
                response = await SendFollowingRedirectsAsync(client, request!, httpRequestMessage, ct);
                waitingForResponse = phaseStopwatch.Elapsed;

                // Only the headers have arrived, so the body is still a network read that has to stay cancellable
                phaseStopwatch.Restart();
                sc = await response.Content.ReadAsStringAsync(ct);
                contentDownload = phaseStopwatch.Elapsed;
            }
            catch (Exception ex)
            {
                stopwatch.Stop();

                result = new RequestResult
                {
                    Error = ex,
                    Duration = stopwatch.Elapsed,
                    ActualRequestHeaders = actualRequestHeaders,
                    NetworkInfo = new NetworkInfo
                    {
                        LocalAddress = localAddress,
                        RemoteAddress = remoteAddress
                    }
                };

                return result;
            }

            stopwatch.Stop();

            if (networkInfo != null)
            {
                networkInfo.LocalAddress = localAddress;
                networkInfo.RemoteAddress = remoteAddress;
                
                if (uri.Scheme == Uri.UriSchemeHttps)
                {
                    networkInfo.TlsProtocol = "TLSv1.3";
                    networkInfo.CipherName = "TLS_AES_128_GCM_SHA256";
                }
            }
            else
            {
                networkInfo = new NetworkInfo
                {
                    LocalAddress = localAddress,
                    RemoteAddress = remoteAddress
                };
            }

            timeline = new RequestTimeline
            {
                WaitingForResponse = waitingForResponse,
                ContentDownload = contentDownload,
                TotalDuration = stopwatch.Elapsed
            };

            // Read before Headers, which splits the values it understands into parts
            var allHeaders = response.Headers.NonValidated.Concat(response.Content.Headers.NonValidated)
                .ToDictionary(h => h.Key, h => h.Value.ToList());

            result ??= new RequestResult
            {
                HttpStatusCode = response.StatusCode,
                StatusCode = (int)response.StatusCode,
                Cookies = _cookieService.ParseCookies(response),
                Duration = stopwatch.Elapsed,
                ResponseContent = response.Content,
                Headers = response.Headers.ToDictionary(h => h.Key, h => h.Value.FirstOrDefault()),
                AllHeaders = allHeaders,
                ActualRequestHeaders = actualRequestHeaders,
                NetworkInfo = networkInfo,
                Timeline = timeline
            };

            if (response?.Content != null)
            {
                result.ResponseSize = new HttpPayloadSize(
                    Body: (int)(response.Content.Headers.ContentLength ?? 0),
                    Headers: (int)response.Content.Headers.ToString().Length
                );
            }

            var requestSize = CalculateRequestSize(request, actualRequestHeaders);
            result.RequestSize = requestSize;

            CreateHistoryRecord(request, result, sc);

            return result;
        }

        private async Task<HttpResponseMessage> SendFollowingRedirectsAsync(
            HttpClient client, HttpRequest request, HttpRequestMessage message, CancellationToken ct)
        {
            var keepCredentials = true;

            for (var followed = 0; ; followed++)
            {
                var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, ct);

                if (followed == Redirects.Limit || Redirects.TargetOf(response, message.RequestUri!) is not { } target)
                    return response;

                var received = _cookieService.ParseCookies(response);

                // Once dropped they stay dropped, even when a later redirect leads back
                keepCredentials = keepCredentials && Redirects.IsSameOrigin(message.RequestUri!, target);
                var previous = message;
                message = CreateRedirected(request, message, response.StatusCode, target, keepCredentials);

                if (keepCredentials)
                    AddOwnCookies(message, previous, NamesReplaced(received, target));

                AddCookiesToRequest(message);
                response.Dispose();
            }
        }

        private HttpRequestMessage CreateRedirected(
            HttpRequest request, HttpRequestMessage previous, HttpStatusCode status, Uri target, bool keepCredentials)
        {
            var method = Redirects.MethodAfter(status, previous.Method);
            var message = new HttpRequestMessage(method, target)
            {
                Content = method == previous.Method ? previous.Content : null
            };

            foreach (var header in previous.Headers.NonValidated)
            {
                // Which stored cookies belong on the request depends on where it goes
                if (IsHeader(header.Key, CookieHeader.Name) || (message.Content is null && IsHeader(header.Key, "Transfer-Encoding")))
                    continue;

                message.Headers.TryAddWithoutValidation(header.Key,
                    keepCredentials ? header.Value : Redirects.ValuesForAnotherOrigin(header.Key, header.Value, Typed(header.Key)));
            }

            return message;

            IReadOnlyList<string> Typed(string name)
                => (request.Headers ?? []).Where(header => IsHeader(header.Key, name)).Select(header => header.Value).ToList();
        }

        // A cookie the server has just set or ended replaces the one the user gave, if it applies to the next address
        private HashSet<string> NamesReplaced(List<Cookie> received, Uri target)
        {
            var applying = _cookieService.GetCookies(target).Select(cookie => (cookie.Name, cookie.Value)).ToHashSet();

            return received.Where(cookie => cookie.Expired || applying.Contains((cookie.Name, cookie.Value)))
                .Select(cookie => cookie.Name)
                .ToHashSet();
        }

        private static void AddOwnCookies(HttpRequestMessage message, HttpRequestMessage previous, IReadOnlySet<string> replaced)
        {
            var stored = previous.Options.TryGetValue(StoredCookies, out var pairs) ? pairs : [];
            var own = CookiesOf(previous).Except(stored).Where(pair => !replaced.Contains(CookieHeader.NameOf(pair))).ToList();

            if (own.Count > 0)
                message.Headers.TryAddWithoutValidation(CookieHeader.Name, string.Join("; ", own));
        }

        private static List<string> CookiesOf(HttpRequestMessage message)
            => message.Headers.NonValidated.TryGetValues(CookieHeader.Name, out var values) ? values.SelectMany(CookieHeader.Pairs).ToList() : [];

        private static bool IsHeader(string name, string other) => string.Equals(name, other, StringComparison.OrdinalIgnoreCase);

        protected internal virtual Task<IPAddress[]> ResolveHostAsync(string host, CancellationToken ct)
            => Dns.GetHostAddressesAsync(host, ct);

        private async Task<string?> ResolveRemoteAddressAsync(string host, CancellationToken ct)
        {
            try
            {
                // On macOS and Linux the system resolver cannot be interrupted once it has started, so the
                // request stops waiting for it when it is cancelled or out of time, and the lookup ends on its own
                var addresses = await LookUpAsync(host, ct).WaitAsync(ct);
                return addresses?.FirstOrDefault()?.ToString();
            }
            catch (OperationCanceledException)
            {
                return null;
            }
        }

        // Never fails, so a lookup that nobody is waiting for any more cannot end in an exception nobody sees
        private async Task<IPAddress[]?> LookUpAsync(string host, CancellationToken ct)
        {
            try
            {
                return await ResolveHostAsync(host, ct);
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Failed to resolve remote address for host: {Host}", host);
                return null;
            }
        }

        private static async Task<Socket> ConnectAsync(DnsEndPoint endPoint, CancellationToken ct)
        {
            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(endPoint, ct);
                return socket;
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }

        private static string? AddressOf(EndPoint? endPoint)
        {
            if (endPoint is not IPEndPoint { Address: var address })
                return null;

            // The socket speaks both IP versions, so it reports an IPv4 address in its IPv6 form
            return (address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address).ToString();
        }

        private HttpPayloadSize CalculateRequestSize(HttpRequest request, Dictionary<string, string> headers)
        {
            var headerSize = headers.Sum(h => h.Key.Length + h.Value.Length + 4);
            var bodySize = request.Content?.Headers?.ContentLength ?? 0;
            
            if (bodySize == 0 && !string.IsNullOrEmpty(request.RawBody))
            {
                bodySize = System.Text.Encoding.UTF8.GetByteCount(request.RawBody);
            }

            return new HttpPayloadSize((int)bodySize, headerSize);
        }

        private void CreateHistoryRecord(HttpRequest req, RequestResult result, string responseText = "")
        {
            if (string.IsNullOrWhiteSpace(responseText))
            {
                try
                {
                    responseText = System.Text.Json.JsonSerializer.Serialize(System.Text.Json.JsonSerializer.Deserialize<dynamic>(result?.ResponseContent?.ReadAsStream()), new System.Text.Json.JsonSerializerOptions() { WriteIndented = true }) ?? result?.Error?.Message ?? "No Content";
                }
                catch (Exception ex)
                {

                    _logger.LogError(ex, "Couldn't deserialize response to json");
                }
            }

            if (result != null)
                result.ResponseText = responseText;

            var record = new HistoryRecord()
            {
                Timestamp = result.ReceivedAt,
                HttpMethod = req.Method,
                RequestId = req.Id,
                RequestUri = req.RequestUri,
                StatusCode = (HttpStatusCode)result.StatusCode,
                Request = req,
                Response = result,
                DisplayText = responseText,
            };

            if (!_settings.SaveHttpContent)
            {
                record.Request.Content = null;
                record.Response = null;
                record.DisplayText = "";
            }

            _historyService.AddHistoryRecord(record);
        }

        /// <summary>
        /// Adds a header the user typed. Values are sent as typed rather than validated, because strict
        /// validation throws on input a server would accept, and a testing tool has to be able to send it.
        /// </summary>
        private void AddUserHeader(HttpRequestMessage message, string name, string value)
        {
            if (message.Headers.TryAddWithoutValidation(name, value))
                return;

            // Request headers reject content headers such as Content-Type, which travel on the content instead
            var content = message.Content ?? new ByteArrayContent(Array.Empty<byte>());

            // The generated boundary has to match the body, so a copied Content-Type must not replace it
            if (content is MultipartContent && string.Equals(name, "Content-Type", StringComparison.OrdinalIgnoreCase))
                return;

            if (content.Headers.TryGetValues(name, out _))
                content.Headers.Remove(name);

            if (content.Headers.TryAddWithoutValidation(name, value))
            {
                message.Content = content;
                return;
            }

            _logger.LogWarning("Header {HeaderName} is not a valid header name and was not sent", name);
        }

        private void AddCookiesToRequest(HttpRequestMessage request)
        {
            var own = CookiesOf(request);
            var ownNames = own.Select(CookieHeader.NameOf).ToHashSet();
            var stored = _cookieService.GetCookies(request.RequestUri!)
                .Where(cookie => !ownNames.Contains(cookie.Name))
                .Select(cookie => $"{cookie.Name}={cookie.Value}")
                .ToList();

            if (stored.Count == 0)
                return;

            request.Options.Set(StoredCookies, stored);
            request.Headers.Remove(CookieHeader.Name);
            request.Headers.TryAddWithoutValidation(CookieHeader.Name, string.Join("; ", own.Concat(stored)));
        }

        private void AddAuthenticationToRequest(HttpRequestMessage request)
        {
            switch (_authState.AuthType)
            {
                case AuthenticationType.Bearer:
                    if (_authState.AuthParams.TryGetValue("token", out var token))
                    {
                        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
                    }
                    break;

                case AuthenticationType.Basic:
                    if (_authState.AuthParams.TryGetValue("username", out var username) &&
                        _authState.AuthParams.TryGetValue("password", out var password))
                    {
                        var credentials = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"{username}:{password}"));
                        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Basic", credentials);
                    }
                    break;

                case AuthenticationType.ApiKey:
                    if (_authState.AuthParams.TryGetValue("apiKeyName", out var keyName) &&
                        _authState.AuthParams.TryGetValue("apiKeyValue", out var keyValue))
                    {
                        request.Headers.Add(keyName, keyValue);
                    }
                    break;
            }
        }

        private void AddSystemHeadersToRequest(HttpRequestMessage request)
        {
            if (_settings.SendRequestsWithSystemToken)
            {
                request.Headers.Add("x-siren-request-id", Guid.NewGuid().ToString());
            }

            bool hasCustomUserAgent = request.Headers.Contains("User-Agent");
            if (!hasCustomUserAgent && !string.IsNullOrWhiteSpace(_settings.DefaultUserAgent))
            {
                request.Headers.Add("User-Agent", _settings.DefaultUserAgent);
            }
        }

        private Dictionary<string, string> CaptureActualRequestHeaders(HttpRequestMessage request, HttpClient client)
        {
            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (var header in request.Headers)
            {
                headers[header.Key] = string.Join(IsHeader(header.Key, CookieHeader.Name) ? "; " : ", ", header.Value);
            }

            if (request.Content != null)
            {
                foreach (var header in request.Content.Headers)
                {
                    headers[header.Key] = string.Join(", ", header.Value);
                }
            }

            if (request.Headers.Authorization != null && !headers.ContainsKey("Authorization"))
            {
                headers["Authorization"] = request.Headers.Authorization.ToString();
            }

            if (client.DefaultRequestHeaders != null)
            {
                foreach (var header in client.DefaultRequestHeaders)
                {
                    if (!headers.ContainsKey(header.Key))
                    {
                        headers[header.Key] = string.Join(", ", header.Value);
                    }
                }
            }

            return headers;
        }

        private string NormalizeUri(string requestUri)
        {
            if (string.IsNullOrWhiteSpace(requestUri))
            {
                throw new UriFormatException("URI cannot be null or empty");
            }

            var trimmed = requestUri.Trim();
            
            if (Uri.TryCreate(trimmed, UriKind.Absolute, out _))
            {
                return trimmed;
            }

            if (!trimmed.Contains("://"))
            {
                var normalized = $"https://{trimmed}";
                if (Uri.TryCreate(normalized, UriKind.Absolute, out _))
                {
                    return normalized;
                }
            }

            throw new UriFormatException($"Invalid URI format: {trimmed}");
        }
    }
}

