using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace Kokoro.VoiceStudio
{
    public sealed class VoiceStudioException : Exception
    {
        public HttpStatusCode? StatusCode { get; }

        internal VoiceStudioException(string message, HttpStatusCode? status = null) : base(message)
        {
            StatusCode = status;
        }
    }

    public sealed partial class VoiceStudioClient : IVoiceStudioClient
    {
        static readonly HttpClient Shared = new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false
        })
        {
            Timeout = Timeout.InfiniteTimeSpan,
            MaxResponseContentBufferSize = 128 * 1024 * 1024
        };

        readonly HttpClient http;
        readonly AuthenticationHeaderValue auth;
        public VoiceServer Server { get; }

        // An injected transport is caller-owned and must disable redirects.
        public VoiceStudioClient(VoiceServer server, string bearer = null, HttpClient transport = null)
        {
            Server = server ?? throw new ArgumentNullException(nameof(server));
            http = transport ?? Shared;
            {
                if (!string.IsNullOrWhiteSpace(bearer))
                {
                    if (!AuthenticationHeaderValue.TryParse("Bearer " + bearer.Trim(), out auth)
                        || bearer.Contains("\r") || bearer.Contains("\n"))
                    {
                        throw new ArgumentException("Invalid bearer token.");
                    }
                }
            }//Validation
        }

        public Task<VoiceHealth> CheckHealthAsync(CancellationToken token = default) =>
            GetAsync<VoiceHealth>("health", token);

        public Task<VoiceCapabilities> GetCapabilitiesAsync(CancellationToken token = default) =>
            GetAsync<VoiceCapabilities>("v1/audio/capabilities", token);

        public Task<VoiceEngines> GetEnginesAsync(CancellationToken token = default) =>
            GetAsync<VoiceEngines>("engines/tts", token);

        public async Task<IReadOnlyList<VoiceInfo>> GetVoicesAsync(CancellationToken token = default)
        {
            var response = await GetAsync<VoiceList>("v1/audio/voices", token).ConfigureAwait(false);
            return response.Voices;
        }

        sealed class VoiceList
        {
            [JsonProperty("voices", Required = Required.Always)] public List<VoiceInfo> Voices { get; private set; }
        }

        Task<T> GetAsync<T>(string path, CancellationToken token) where T : class =>
            SendAsync(path, null, Server.TimeoutSeconds, ReadJsonAsync<T>, token);

        async Task<T> SendAsync<T>(string path, HttpContent body, int seconds,
            Func<HttpResponseMessage, Task<T>> read, CancellationToken token)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(seconds));
            using var request = new HttpRequestMessage(body == null ? HttpMethod.Get : HttpMethod.Post, new Uri(Server.BaseUri, path));
            request.Content = body;
            request.Headers.Authorization = auth;
            try
            {
                timeout.Token.ThrowIfCancellationRequested();
                using var response = await http.SendAsync(request, timeout.Token).ConfigureAwait(false);
                {
                    if (!response.IsSuccessStatusCode)
                    {
                        string hint = (int)response.StatusCode switch
                        {
                            403 when await RequiresLicenseAsync(response).ConfigureAwait(false) =>
                                "Review the selected model's license in VoiceStudio before generating speech.",
                            401 or 403 => "Check the server token and access permissions.",
                            400 or 422 => "Check engine, voice, language and synthesis options.",
                            413 => "Reduce the reference audio or text size.",
                            429 or 503 => "Server busy or engine unavailable. Check model status before retrying.",
                            _ => "Check the base URL, VoiceStudio version and server logs."
                        };
                        throw new VoiceStudioException($"{path} returned HTTP {(int)response.StatusCode}. {hint}", response.StatusCode);
                    }
                }//Validation

                var result = await read(response).ConfigureAwait(false);
                timeout.Token.ThrowIfCancellationRequested();
                return result;
            }
            catch (JsonException)
            {
                throw new VoiceStudioException($"Invalid VoiceStudio response from {path}. Check server compatibility.");
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                throw new TimeoutException($"{path} timed out. Check connectivity or increase the timeout.");
            }
            catch (HttpRequestException)
            {
                token.ThrowIfCancellationRequested();
                throw new VoiceStudioException($"Cannot reach {path}. Check the server address, network and TLS certificate.");
            }
        }

        static async Task<bool> RequiresLicenseAsync(HttpResponseMessage response)
        {
            try
            {
                var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                return Newtonsoft.Json.Linq.JObject.Parse(body).SelectToken("detail.code")?.ToString() == "model_licence_required";
            }
            catch (JsonException)
            {
                return false;
            }
        }

        static async Task<T> ReadJsonAsync<T>(HttpResponseMessage response) where T : class
        {
            var json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            return JsonConvert.DeserializeObject<T>(json, new JsonSerializerSettings
            {
                TypeNameHandling = TypeNameHandling.None,
                MaxDepth = 64,
                CheckAdditionalContent = true
            }) ?? throw new JsonSerializationException();
        }
    }
}
