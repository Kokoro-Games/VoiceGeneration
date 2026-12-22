using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace Kokoro.VoiceGeneration
{
    /// <summary>Editor-thread entry points. Generation uses the active provider unless a client is selected explicitly.</summary>
    public static class VoiceGeneration
    {
        /// <summary>Project import, replacement and external WAV export operations.</summary>
        public static VoiceAssetService Assets { get; } = new VoiceAssetService();
        /// <summary>Shared editor playback session.</summary>
        public static VoicePreviewService Preview { get; } = new VoicePreviewService();

        /// <summary>Generate on the active provider and import a new WAV under Assets. Existing files are never replaced.</summary>
        public static async Task<AudioClip> GenerateAudioClipAsync(VoiceGenerationRequest request, string assetPath, CancellationToken token = default)
        {
            Assets.CheckNewPath(assetPath);
            var result = await GenerateAsync(request, token);
            return await Assets.SaveAsync(result, assetPath, token);
        }

        /// <summary>Project connections for this user on this machine.</summary>
        public static VoiceServerRegistry Servers { get; } = new VoiceServerRegistry();
        /// <summary>Registered providers for this editor session. VoiceStudio is the built-in default.</summary>
        public static VoiceProviderRegistry Providers { get; } = new VoiceProviderRegistry(new VoiceStudioProvider(Servers));

        static VoiceGeneration()
        {
            Providers.Register(new ElevenLabsProvider());
            if (UnityEditor.EditorPrefs.GetBool(ElevenLabsProvider.Preference, false))
            {
                Providers.SetActive(ElevenLabsProvider.ProviderId);
            }
        }

        /// <summary>Bind a VoiceStudio client to a saved connection without changing the active selection. Null selects the active connection.</summary>
        public static VoiceStudioClient CreateClient(string serverId = null) => Servers.CreateClient(serverId);
        /// <summary>Generate WAV data on the active provider without creating a project asset.</summary>
        public static Task<VoiceGenerationResult> GenerateAsync(VoiceGenerationRequest request, CancellationToken token = default) =>
            GenerateAsync(request, null, token);

        /// <summary>Report generation stages on the active connection. Percentages apply to the current stage.</summary>
        public static async Task<VoiceGenerationResult> GenerateAsync(VoiceGenerationRequest request,
            IProgress<VoiceGenerationProgress> progress, CancellationToken token = default)
        {
            var provider = Providers.Active;
            request = request?.ForProvider();
            {
                token.ThrowIfCancellationRequested();
                if (string.IsNullOrWhiteSpace(request?.Text))
                {
                    throw new ArgumentException("Speech text is required.", nameof(request));
                }
                if (!MatchesProvider(request, provider))
                {
                    throw new VoiceGenerationException("This voice belongs to another provider or server.", code: VoiceGenerationErrorCode.ServerMismatch);
                }
            }//Validation
            using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token, SpeechLifetime.Token);
            var result = await provider.GenerateAsync(request, progress, lifetime.Token);
            lifetime.Token.ThrowIfCancellationRequested();
            return result;
        }

        static bool MatchesProvider(VoiceGenerationRequest request, IVoiceGenerationProvider provider) =>
            (string.IsNullOrWhiteSpace(request?.ProviderId) || request.ProviderId == provider.Id) &&
            (string.IsNullOrWhiteSpace(request?.ServerId) || request.ServerId == (provider as IVoiceServerProvider)?.Server.Id);

        /// <summary>Build an editable request. Profile values take priority over project defaults.
        /// An explicit preset replaces the profile's default preset.</summary>
        public static VoiceGenerationRequest CreateRequest(string text, VoiceProfileSO profile = null, VoiceGenerationPresetSO preset = null)
        {
            {
                if (string.IsNullOrWhiteSpace(text))
                {
                    throw new ArgumentException("Enter speech text.", nameof(text));
                }
                if (profile is not null && profile == null || preset is not null && preset == null)
                {
                    throw new ArgumentException("The selected profile or preset was destroyed.");
                }
            }//Validation

            var defaults = VoiceProjectSettings.Load();
            var request = profile != null ? profile.CreateRequest(text, preset) : new VoiceGenerationRequest { Text = text };
            if (profile == null)
            {
                if (Providers.Active is ElevenLabsProvider)
                {
                    request.ProviderId = ElevenLabsProvider.ProviderId;
                }
                preset?.ApplyTo(request);
            }
            if (Providers.Active is ElevenLabsProvider eleven)
            {
                request.ProviderId ??= eleven.Id;
                request.Engine ??= eleven.DefaultEngine;
                return request;
            }
            if (string.IsNullOrWhiteSpace(request.Language) && !string.IsNullOrWhiteSpace(defaults.DefaultLanguage))
            {
                request.Language = defaults.DefaultLanguage.Trim();
            }
            if (string.IsNullOrWhiteSpace(request.Engine))
            {
                request.Engine = string.IsNullOrWhiteSpace(defaults.DefaultEngine)
                    ? (Providers.Active as IVoiceDiscoveryProvider)?.DefaultEngine
                    : defaults.DefaultEngine.Trim();
            }
            return request;
        }

        /// <summary>Generate on the active provider. Use CreateClient(serverId) for a different connection.</summary>
        public static Task<VoiceGenerationResult> GenerateAsync(string text, VoiceProfileSO profile,
            VoiceGenerationPresetSO preset = null, CancellationToken token = default) =>
            GenerateAsync(CreateRequest(text, profile, preset), token);

        /// <summary>Check the request and reference data locally against the active provider or an explicit VoiceStudio connection.
        /// Does not check server availability or installed models.</summary>
        public static VoiceValidationResult Validate(VoiceGenerationRequest request, VoiceServer server = null)
        {
            request = request?.ForProvider();
            {
                if (string.IsNullOrWhiteSpace(request?.Text))
                {
                    return new VoiceValidationResult(false, "Speech text is required.", VoiceGenerationErrorCode.InvalidRequest);
                }
            }//Validation
            if (server != null)
            {
                return VoiceStudioProvider.Validate(request, server);
            }
            var provider = Providers.Active;
            return MatchesProvider(request, provider) ? provider.Validate(request) :
                new VoiceValidationResult(false, "This voice belongs to another provider or server.", VoiceGenerationErrorCode.ServerMismatch);
        }

        /// <summary>Generate a temporary clip on the active provider. Destroy it with DestroyImmediate when finished.</summary>
        public static async Task<AudioClip> GenerateClipAsync(VoiceGenerationRequest request, CancellationToken token = default)
        {
            var result = await GenerateAsync(request, token);
            var audio = await VoiceAudio.DecodeAsync(result.AudioBytes, token);
            token.ThrowIfCancellationRequested();
            return audio.CreateClip();
        }
    }

    /// <summary>Outcome of checking a request locally before generation.</summary>
    public readonly struct VoiceValidationResult
    {
        /// <summary>True when the request passed local checks.</summary>
        public bool IsValid { get; }
        /// <summary>Explanation of the first failed check, empty on success.</summary>
        public string Message { get; }

        /// <summary>Category of the first failed check, null on success.</summary>
        public VoiceGenerationErrorCode? ErrorCode { get; }

        /// <summary>Create the result of a local provider check.</summary>
        public VoiceValidationResult(bool valid, string message, VoiceGenerationErrorCode? code = null)
        {
            ErrorCode = code;
            IsValid = valid;
            Message = message;
        }
    }
}
