using UnityEngine;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace Kokoro.VoiceGeneration
{
    /// <summary>Speech and discovery client bound to one connection.</summary>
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
        /// <summary>Immutable connection used by this client.</summary>
        public VoiceServer Server { get; }

        // An injected transport is caller-owned and must disable redirects.
        /// <summary>Create a client with optional bearer credentials. A supplied transport remains caller-owned and must disable redirects.</summary>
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

        /// <summary>Read server health and the active engine.</summary>
        public Task<VoiceHealth> CheckHealthAsync(CancellationToken token = default) =>
            GetAsync<VoiceHealth>("health", token);

        /// <summary>Read the advertised protocol and authentication options.</summary>
        public Task<VoiceCapabilities> GetCapabilitiesAsync(CancellationToken token = default) =>
            GetAsync<VoiceCapabilities>("v1/audio/capabilities", token);

        /// <summary>Discover synthesis engines without loading them.</summary>
        public Task<VoiceEngines> GetEnginesAsync(CancellationToken token = default) =>
            GetAsync<VoiceEngines>("engines/tts", token);

        /// <summary>List saved voices on this connection.</summary>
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
                        var (code, hint) = (int)response.StatusCode switch
                        {
                            403 when await RequiresLicenseAsync(response).ConfigureAwait(false) =>
                                (VoiceGenerationErrorCode.LicenseRequired, "Review the selected model's license in VoiceStudio before generating speech."),
                            401 or 403 => (VoiceGenerationErrorCode.AuthenticationFailed, "Check the server token and access permissions."),
                            400 or 422 => (VoiceGenerationErrorCode.InvalidRequest, "Check engine, voice, language and synthesis options."),
                            413 => (VoiceGenerationErrorCode.InvalidRequest, "Reduce the reference audio or text size."),
                            429 or 503 => (VoiceGenerationErrorCode.ServerUnavailable, "Server busy or engine unavailable. Check model status before retrying."),
                            _ => (path switch
                            {
                                "generate" or "v1/audio/speech" => VoiceGenerationErrorCode.GenerationFailed,
                                "setup/warmup" => VoiceGenerationErrorCode.ModelLoadFailed,
                                _ => VoiceGenerationErrorCode.Unknown
                            }, "Check the base URL, VoiceStudio version and server logs.")
                        };
                        throw new VoiceGenerationException($"{path} returned HTTP {(int)response.StatusCode}. {hint}", response.StatusCode, code);
                    }
                }//Validation

                var result = await read(response).ConfigureAwait(false);
                timeout.Token.ThrowIfCancellationRequested();
                return result;
            }
            catch (JsonException)
            {
                throw new VoiceGenerationException($"Invalid VoiceStudio response from {path}. Check server compatibility.", code: VoiceGenerationErrorCode.InvalidResponse);
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                throw new TimeoutException($"{path} timed out. Check connectivity or increase the timeout.");
            }
            catch (HttpRequestException)
            {
                token.ThrowIfCancellationRequested();
                if (timeout.IsCancellationRequested)
                {
                    throw new TimeoutException($"{path} timed out. Check connectivity or increase the timeout.");
                }
                throw new VoiceGenerationException($"Cannot reach {path}. Check the server address, network and TLS certificate.", code: VoiceGenerationErrorCode.ServerUnavailable);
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

        /// <summary>Generate on this connection without changing the active server.</summary>
        public Task<VoiceGenerationResult> GenerateAsync(string text, VoiceProfileSO profile,
            VoiceGenerationPresetSO preset = null, CancellationToken token = default) =>
            GenerateAsync(CreateProfileRequest(text, profile, preset), token);

        static VoiceGenerationRequest CreateProfileRequest(string text, VoiceProfileSO profile, VoiceGenerationPresetSO preset)
        {
            var request = VoiceGeneration.CreateRequest(text, profile, preset);
            request.Engine = "omnivoice";
            return request;
        }

        /// <summary>Call on the editor thread. The caller must destroy the returned temporary clip with DestroyImmediate.</summary>
        public async Task<AudioClip> GenerateClipAsync(VoiceGenerationRequest request, CancellationToken token = default)
        {
            var result = await GenerateAsync(request, token);
            var audio = await VoiceAudio.DecodeAsync(result.AudioBytes, token);
            token.ThrowIfCancellationRequested();
            return audio.CreateClip();
        }
    }
}
