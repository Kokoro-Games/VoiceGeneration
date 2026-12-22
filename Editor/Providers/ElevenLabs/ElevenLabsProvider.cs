using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;

namespace Kokoro.VoiceGeneration
{
    internal sealed partial class ElevenLabsProvider : IVoiceGenerationProvider, IVoiceDiscoveryProvider
    {
        internal const string ProviderId = "elevenlabs";
        internal const string DefaultModel = "eleven_multilingual_v2";
        static readonly HttpClient Shared = new(new HttpClientHandler { AllowAutoRedirect = false });
        readonly HttpClient client;
        readonly Func<string> key;
        internal static string ApiKey => ElevenLabsCredentials.Local.Read() ?? Environment.GetEnvironmentVariable("ELEVENLABS_API_KEY");
        internal static string Preference => "Kokoro.ElevenLabs." + UnityEngine.Application.dataPath;
        public string Id => ProviderId;
        public string DisplayName => "ElevenLabs";
        public string DefaultEngine => EditorPrefs.GetString(Preference + ".model", DefaultModel);

        internal ElevenLabsProvider(HttpClient client = null, Func<string> key = null)
        {
            this.client = client ?? Shared;
            this.key = key ?? (() => ApiKey);
        }

        async Task<byte[]> Send(string path, CancellationToken token, JObject body = null, HttpContent upload = null, string credential = null)
        {
            credential ??= key();
            {
                if (string.IsNullOrWhiteSpace(credential))
                {
                    throw new VoiceGenerationException("Set an ElevenLabs API key in Project Settings.", code: VoiceGenerationErrorCode.AuthenticationFailed);
                }
            }//Validation
            using var message = new HttpRequestMessage(body == null && upload == null ? HttpMethod.Get : HttpMethod.Post, "https://api.elevenlabs.io/" + path);
            {
                if (credential.Any(char.IsControl))
                {
                    throw new VoiceGenerationException("Invalid API key format.", code: VoiceGenerationErrorCode.AuthenticationFailed);
                }
            }//Validation
            message.Headers.Add("xi-api-key", credential.Trim());
            message.Content = upload;
            if (body != null)
            {
                message.Content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json");
            }
            try
            {
                using var response = await client.SendAsync(message, token);
                token.ThrowIfCancellationRequested();
                if (!response.IsSuccessStatusCode)
                {
                    int status = (int)response.StatusCode;
                    string reason = status switch
                    {
                        401 or 403 => "Check your API key, permissions and remaining credits.",
                        429 => "Rate limit reached. Try again later.",
                        422 or 400 => "Check the voice, model, language and speech settings.",
                        404 => "The selected voice or model is unavailable.",
                        _ => "Request failed."
                    };
                    var code = status is 401 or 403 ? VoiceGenerationErrorCode.AuthenticationFailed :
                        status >= 500 || status == 429 ? VoiceGenerationErrorCode.ServerUnavailable : VoiceGenerationErrorCode.InvalidRequest;
                    throw new VoiceGenerationException($"ElevenLabs HTTP {status}. {reason}", response.StatusCode, code);
                }
                return await response.Content.ReadAsByteArrayAsync();
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is OperationCanceledException && !token.IsCancellationRequested)
            {
                throw new VoiceGenerationException("Could not reach ElevenLabs.", code: VoiceGenerationErrorCode.ServerUnavailable);
            }
        }

        public Task<VoiceProviderCapabilities> DiscoverAsync(CancellationToken token = default) =>
            DiscoverAsync(false, token);

        internal async Task<VoiceProviderCapabilities> DiscoverAsync(bool modelsOnly, CancellationToken token)
        {
            try
            {
                var models = JArray.Parse(Encoding.UTF8.GetString(await Send("v1/models", token)))
                    .Where(m => (bool?)m["can_do_text_to_speech"] == true)
                    .ToDictionary(m => (string)m["model_id"], m => (m["languages"] as JArray ?? new JArray())
                        .Select(l => (string)l["language_id"]).Where(s => !string.IsNullOrEmpty(s)).ToArray());
                {
                    if (models.Count == 0)
                    {
                        throw new VoiceGenerationException("No accessible ElevenLabs speech models.", code: VoiceGenerationErrorCode.InvalidResponse);
                    }
                }//Validation
                string model = models.ContainsKey(DefaultEngine) ? DefaultEngine : models.Keys.First();
                var result = new VoiceProviderCapabilities
                {
                    Engine = model,
                    ModelLanguages = models,
                    Languages = models[model],
                    SupportsCloning = true,
                    SupportsSpeed = true,
                    Status = "ElevenLabs"
                };
                if (modelsOnly)
                {
                    return result;
                }
                var voices = new List<VoiceInfo>();
                string next = null;
                var pages = new HashSet<string>();
                do
                {
                    string query = next == null ? "" : "&next_page_token=" + Uri.EscapeDataString(next);
                    var page = JObject.Parse(Encoding.UTF8.GetString(await Send("v2/voices?page_size=100" + query, token)));
                    voices.AddRange(page["voices"]?.ToObject<VoiceInfo[]>() ?? throw new JsonException());
                    next = (bool?)page["has_more"] == true ? (string)page["next_page_token"] ?? throw new JsonException() : null;
                    if (!pages.Add(next))
                    {
                        throw new JsonException();
                    }
                } while (next != null);
                result.Voices = voices;
                return result;
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException or FormatException or InvalidCastException or InvalidOperationException)
            {
                token.ThrowIfCancellationRequested();
                throw new VoiceGenerationException("Invalid ElevenLabs discovery response.", code: VoiceGenerationErrorCode.InvalidResponse);
            }
        }

        static bool Invalid(float? value) => value.HasValue && !(value >= 0 && value <= 1);

        public VoiceValidationResult Validate(VoiceGenerationRequest request)
        {
            {
                if (string.IsNullOrWhiteSpace(request?.SpeechText))
                {
                    return new(false, "Enter text and select an ElevenLabs voice.", VoiceGenerationErrorCode.InvalidRequest);
                }
                bool reference = request.ReferenceAudio != null || request.ReferenceWav != null;
                bool saved = !string.IsNullOrWhiteSpace(request.ProfileId);
                if (reference == saved || request.ReferenceAudio != null && request.ReferenceWav != null)
                {
                    return new(false, "Choose either one reference recording or a saved voice.", VoiceGenerationErrorCode.InvalidRequest);
                }
                if (reference && !request.AllowElevenLabsCloning)
                {
                    return new(false, "Confirm permission to save a clone on ElevenLabs.", VoiceGenerationErrorCode.InvalidRequest);
                }
                if (request.ReferenceWav != null)
                {
                    try
                    {
                        WaveData.Inspect(request.ReferenceWav);
                    }
                    catch (VoiceGenerationException ex)
                    {
                        return new(false, ex.Message, VoiceGenerationErrorCode.InvalidAudio);
                    }
                }
                if (!string.IsNullOrEmpty(request.Instructions))
                {
                    return new(false, "Choose an existing ElevenLabs voice.", VoiceGenerationErrorCode.UnsupportedFeature);
                }
                if (request.Speed.HasValue && !(request.Speed >= 0.7f && request.Speed <= 1.2f) ||
                    Invalid(request.Stability) || Invalid(request.SimilarityBoost) || Invalid(request.Style))
                {
                    return new(false, "Use speed 0.7 to 1.2 and voice settings between 0 and 1.", VoiceGenerationErrorCode.InvalidRequest);
                }
                if (string.IsNullOrWhiteSpace(key()))
                {
                    return new(false, "Set an ElevenLabs API key in Project Settings.", VoiceGenerationErrorCode.AuthenticationFailed);
                }
            }//Validation
            return new(true, "");
        }

        public async Task<VoiceGenerationResult> GenerateAsync(VoiceGenerationRequest request,
            IProgress<VoiceGenerationProgress> progress = null, CancellationToken token = default)
        {
            {
                token.ThrowIfCancellationRequested();
                var check = Validate(request);
                if (!check.IsValid)
                {
                    throw new VoiceGenerationException(check.Message, code: check.ErrorCode.Value);
                }
            }//Validation
            var timer = Stopwatch.StartNew();
            string model = string.IsNullOrEmpty(request.Engine) ? DefaultEngine : request.Engine;
            var settings = new JObject();
            if (request.Speed.HasValue)
            {
                settings["speed"] = request.Speed.Value;
            }
            if (request.Stability.HasValue)
            {
                float stability = request.Stability.Value;
                settings["stability"] = model == "eleven_v3" ? UnityEngine.Mathf.Round(stability * 2) / 2 : stability;
            }
            if (model != "eleven_v3")
            {
                if (request.SimilarityBoost.HasValue)
                {
                    settings["similarity_boost"] = request.SimilarityBoost.Value;
                }
                if (request.Style.HasValue)
                {
                    settings["style"] = request.Style.Value;
                }
                if (request.SpeakerBoost.HasValue)
                {
                    settings["use_speaker_boost"] = request.SpeakerBoost.Value;
                }
            }
            var body = new JObject { ["text"] = request.SpeechText, ["model_id"] = model };
            if (settings.Count > 0)
            {
                body["voice_settings"] = settings;
            }
            if (!string.IsNullOrWhiteSpace(request.Language))
            {
                body["language_code"] = request.Language;
            }
            string credential = key();
            string voiceId = request.ProfileId;
            if (string.IsNullOrWhiteSpace(voiceId))
            {
                progress?.Report(new VoiceGenerationProgress(VoiceGenerationStage.PreparingAudio, "Preparing ElevenLabs voice clone..."));
                var wav = request.ReferenceWav?.ToArray() ?? WaveData.Encode(request.ReferenceAudio);
                voiceId = await ResolveCloneAsync(wav, credential, token);
            }
            progress?.Report(new VoiceGenerationProgress(VoiceGenerationStage.Generating, "Generating speech with ElevenLabs..."));
            var pcm = await Send("v1/text-to-speech/" + Uri.EscapeDataString(voiceId) + "?output_format=pcm_24000", token, body, credential: credential);
            token.ThrowIfCancellationRequested();
            progress?.Report(new VoiceGenerationProgress(VoiceGenerationStage.ProcessingAudio, "Preparing WAV..."));
            var result = new VoiceGenerationResult(WrapPcm(pcm), null, model, null, timer.Elapsed, Id);
            progress?.Report(new VoiceGenerationProgress(VoiceGenerationStage.Completed, "Speech ready."));
            return result;
        }

        static byte[] WrapPcm(byte[] pcm)
        {
            {
                if (pcm.Length == 0 || pcm.Length % 2 != 0)
                {
                    throw new VoiceGenerationException("Invalid ElevenLabs PCM audio.", code: VoiceGenerationErrorCode.InvalidAudio);
                }
            }//Validation
            using var stream = new MemoryStream(44 + pcm.Length);
            using var writer = new BinaryWriter(stream);
            writer.Write(Encoding.ASCII.GetBytes("RIFF"));
            writer.Write(36 + pcm.Length);
            writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(24000);
            writer.Write(48000);
            writer.Write((short)2);
            writer.Write((short)16);
            writer.Write(Encoding.ASCII.GetBytes("data"));
            writer.Write(pcm.Length);
            writer.Write(pcm);
            return stream.GetBuffer();
        }
    }
}
