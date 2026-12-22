using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace Kokoro.VoiceGeneration
{
    /// <summary>Speech submission and model preparation on the bound connection.</summary>
    public sealed partial class VoiceStudioClient
    {
        /// <summary>Generate with installed OmniVoice. Supply AudioClip references on the Unity main thread.</summary>
        public Task<VoiceGenerationResult> GenerateAsync(VoiceGenerationRequest request, CancellationToken token = default) =>
            GenerateAsync(request, null, token);

        sealed class ModelProgress : IProgress<VoiceModelStatus>
        {
            readonly IProgress<VoiceGenerationProgress> target;

            internal ModelProgress(IProgress<VoiceGenerationProgress> target)
            {
                this.target = target;
            }

            public void Report(VoiceModelStatus status)
            {
                target.Report(new VoiceGenerationProgress(VoiceGenerationStage.LoadingModel, "Loading model…", status.Progress));
            }
        }

        /// <summary>Use Progress&lt;VoiceGenerationProgress&gt; created on the editor thread for UI updates.
        /// Cancellation stops waiting and may leave inference running on the server.</summary>
        public async Task<VoiceGenerationResult> GenerateAsync(VoiceGenerationRequest request,
            IProgress<VoiceGenerationProgress> progress, CancellationToken token = default)
        {
            using var operation = CancellationTokenSource.CreateLinkedTokenSource(token, SpeechLifetime.Token);
            operation.Token.ThrowIfCancellationRequested();
            void Report(VoiceGenerationStage stage, string message)
            {
                operation.Token.ThrowIfCancellationRequested();
                progress?.Report(new VoiceGenerationProgress(stage, message));
                operation.Token.ThrowIfCancellationRequested();
            }

            Report(VoiceGenerationStage.Validating, "Validating request…");
            ValidateRequest(request, Server);
            if (request.ReferenceAudio != null || request.ReferenceWav != null)
            {
                Report(VoiceGenerationStage.PreparingAudio, "Preparing reference audio…");
            }
            var path = request.Endpoint == SpeechEndpoint.Native ? "generate" : "v1/audio/speech";
            bool useActive = !Has(request.Engine);
            var body = BuildContent(request);
            var timer = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                Report(VoiceGenerationStage.LoadingModel, "Checking model…");
                if (useActive && (await CheckHealthAsync(operation.Token).ConfigureAwait(false)).Engine != "omnivoice")
                {
                    throw new VoiceGenerationException("Select installed OmniVoice explicitly or make it the active engine.", code: VoiceGenerationErrorCode.UnsupportedFeature);
                }
                await LoadModelAsync(OmniVoiceRepository, progress == null ? null : new ModelProgress(progress), operation.Token).ConfigureAwait(false);
                Report(VoiceGenerationStage.Generating, "Generating speech…");
            }
            catch
            {
                body.Dispose();
                throw;
            }
            // SendAsync transfers ownership to HttpRequestMessage. Mono multipart content cannot be disposed twice.
            var result = await SendAsync(path, body, Server.GenerationTimeoutSeconds, async response =>
            {
                Report(VoiceGenerationStage.ProcessingAudio, "Processing audio…");
                var bytes = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                int? seed = null;
                if (response.Headers.TryGetValues("X-Seed", out var values) && int.TryParse(values.FirstOrDefault(), out int used))
                {
                    seed = used;
                }
                return new VoiceGenerationResult(bytes, Server.Id, "omnivoice", seed, timer.Elapsed, VoiceStudioProvider.ProviderId);
            }, operation.Token).ConfigureAwait(false);
            Report(VoiceGenerationStage.Completed, "Speech generated.");
            return result;
        }

        static bool Has(string value) => !string.IsNullOrWhiteSpace(value);

        internal static void ValidateRequest(VoiceGenerationRequest request, VoiceServer server)
        {
            Validate(request);
            {
                if (Has(request.ProviderId) && request.ProviderId != VoiceStudioProvider.ProviderId)
                {
                    throw new VoiceGenerationException("This voice belongs to another provider.", code: VoiceGenerationErrorCode.ServerMismatch);
                }
                if (Has(request.ServerId) && request.ServerId != server.Id)
                {
                    throw new VoiceGenerationException("This voice belongs to another server. Select its original connection.", code: VoiceGenerationErrorCode.ServerMismatch);
                }
                if (Has(request.Engine) && request.Engine != "omnivoice")
                {
                    throw new VoiceGenerationException("Only the installed OmniVoice checkpoint has a verified loading route.", code: VoiceGenerationErrorCode.UnsupportedFeature);
                }
            }//Validation
        }

        static void Validate(VoiceGenerationRequest r)
        {
            {
                if (r == null || !Has(r.SpeechText))
                {
                    throw new ArgumentException("Speech text is required.");
                }
                if (r.Endpoint is not (SpeechEndpoint.Native or SpeechEndpoint.OpenAICompatible))
                {
                    throw new ArgumentException("Unknown speech endpoint.");
                }
                if (r.Speed <= 0 || r.DurationSeconds <= 0 || r.Steps <= 0 ||
                    r.MaxChunkCharacters < 0 || r.CrossfadeMilliseconds is < 0 or > 1000 ||
                    r.ParagraphGapMilliseconds is < 0 or > 5000 || r.WavBits is not (null or 16 or 24 or 32))
                {
                    throw new ArgumentException("Check speed, duration, steps, chunking, timing and WAV bit depth.");
                }
                int sources = (Has(r.ProfileId) ? 1 : 0) + (Has(r.PresetVoice) ? 1 : 0)
                    + (r.ReferenceAudio != null ? 1 : 0) + (r.ReferenceWav != null ? 1 : 0);
                if (sources > 1 || (Has(r.ReferenceText) && r.ReferenceAudio == null && r.ReferenceWav == null))
                {
                    throw new ArgumentException("Choose one voice source. Reference text requires reference audio.");
                }
            }//Validation
        }

        static Dictionary<string, object> Fields(VoiceGenerationRequest r)
        {
            bool native = r.Endpoint == SpeechEndpoint.Native;
            var fields = new Dictionary<string, object>();
            void Add(object value, string key, string compatible = null)
            {
                {
                    if (value == null || value is string text && !Has(text))
                    {
                        return;
                    }
                    if (value is float number && (float.IsNaN(number) || float.IsInfinity(number)))
                    {
                        throw new ArgumentException($"Invalid numeric value for {key}.");
                    }
                    if (!native && compatible == null)
                    {
                        throw new ArgumentException($"{key} requires the native speech endpoint.");
                    }
                }//Validation
                fields.Add(native ? key : compatible, value);
            }

            Add(r.SpeechText, "text", "input");
            Add(r.ProfileId, "profile_id", "voice");
            Add(r.PresetVoice, "preset_voice", "voice");
            Add(r.ReferenceText, "ref_text");
            Add(Has(r.Engine) ? r.Engine : "omnivoice", "engine", "model");
            Add(r.Language, "language", "language");
            Add(r.Instructions, "instruct", "instructions");
            Add(r.Speed, "speed", "speed");
            Add(r.DurationSeconds, "duration", "duration");
            Add(r.Seed, "seed", "seed");
            Add(r.Steps, "num_step", "num_step");
            Add(r.GuidanceScale, "guidance_scale", "guidance_scale");
            Add(r.Denoise, "denoise", "denoise");
            Add(r.PostProcess, "postprocess_output");
            Add(r.WavBits, "wav_bits");
            Add(r.EffectPreset, "effect_preset");
            Add(r.MaxChunkCharacters, "max_chunk_chars");
            Add(r.CrossfadeMilliseconds, "crossfade_ms");
            Add(r.ParagraphGapMilliseconds, "paragraph_gap_ms");
            Add(r.TrimSilence, "trim_engine_silence");
            Add(r.Pronounce, "pronounce");
            Add(r.TimeShift, "t_shift");
            Add(r.LayerPenalty, "layer_penalty_factor");
            Add(r.PositionTemperature, "position_temperature");
            Add(r.ClassTemperature, "class_temperature");
            Add(r.Emotion, "emotion");
            if (!native)
            {
                {
                    if (r.ReferenceWav != null || r.ReferenceAudio != null || r.Speed is < 0.25f or > 4f)
                    {
                        throw new ArgumentException("Use native synthesis for reference audio. Compatible speed must be 0.25–4.");
                    }
                }//Validation
                fields.Add("response_format", "wav");
            }
            return fields;
        }

        internal static HttpContent BuildContent(VoiceGenerationRequest r)
        {
            var fields = Fields(r);
            if (r.Endpoint == SpeechEndpoint.OpenAICompatible)
            {
                return new StringContent(JsonConvert.SerializeObject(fields), Encoding.UTF8, "application/json");
            }

            byte[] wav = r.ReferenceAudio != null ? WaveData.Encode(r.ReferenceAudio) : (byte[])r.ReferenceWav?.Clone();
            if (wav != null)
            {
                WaveData.Inspect(wav);
            }
            var form = new MultipartFormDataContent();
            foreach (var field in fields)
            {
                var text = Convert.ToString(field.Value, CultureInfo.InvariantCulture);
                form.Add(new StringContent(text, Encoding.UTF8), field.Key);
            }
            if (wav != null)
            {
                var audio = new ByteArrayContent(wav);
                audio.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
                form.Add(audio, "ref_audio", "reference.wav");
            }
            return form;
        }
    }
}
