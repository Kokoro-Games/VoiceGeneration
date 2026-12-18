using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Kokoro.VoiceGeneration
{
    /// <summary>VoiceStudio adapter for the configured, installed OmniVoice checkpoint.</summary>
    public sealed class VoiceStudioProvider : IVoiceGenerationProvider, IVoiceServerProvider,
        IVoiceDiscoveryProvider, IVoiceMonitoringProvider, IVoiceModelService
    {
        /// <summary>Stable ID for connection-bound VoiceStudio profiles.</summary>
        public const string ProviderId = "voicestudio";
        readonly VoiceServerRegistry servers;
        readonly VoiceStudioClient bound;
        VoiceStudioClient Client => bound ?? servers.CreateClient();

        internal VoiceStudioProvider(VoiceServerRegistry servers)
        {
            this.servers = servers;
        }

        /// <summary>Target a particular client without switching providers or global connections.</summary>
        public VoiceStudioProvider(VoiceStudioClient client)
        {
            bound = client ?? throw new ArgumentNullException(nameof(client));
        }

        /// <summary>Registration key for this integration.</summary>
        public string Id => ProviderId;
        /// <summary>Backend name displayed in the editor.</summary>
        public string DisplayName => "VoiceStudio";
        /// <summary>The supported engine with a verified installed-model loading route.</summary>
        public string DefaultEngine => "omnivoice";
        /// <summary>Explicit connection or the currently selected server.</summary>
        public VoiceServer Server => bound?.Server ?? servers.Active;

        /// <summary>Check the request and reference data without contacting VoiceStudio.</summary>
        public VoiceValidationResult Validate(VoiceGenerationRequest request) => Validate(request, Server);

        internal static VoiceValidationResult Validate(VoiceGenerationRequest request, VoiceServer server)
        {
            try
            {
                VoiceStudioClient.ValidateRequest(request, server);
                using var content = VoiceStudioClient.BuildContent(request);
                return new VoiceValidationResult(true, string.Empty);
            }
            catch (Exception error) when (error is ArgumentException or VoiceGenerationException or System.IO.EndOfStreamException)
            {
                var code = error is VoiceGenerationException failure ? failure.ErrorCode : VoiceGenerationErrorCode.InvalidRequest;
                return new VoiceValidationResult(false, error.Message, code);
            }
        }

        /// <summary>Generate a WAV on the connection selected when the operation begins.</summary>
        public Task<VoiceGenerationResult> GenerateAsync(VoiceGenerationRequest request,
            IProgress<VoiceGenerationProgress> progress = null, CancellationToken token = default) =>
            Client.GenerateAsync(request, progress, token);

        /// <summary>Check the installed engine and discover voice features without initiating a load.</summary>
        public async Task<VoiceProviderCapabilities> DiscoverAsync(CancellationToken token = default)
        {
            var client = Client;
            var health = await client.CheckHealthAsync(token).ConfigureAwait(false);
            VoiceEngines engines;
            try
            {
                engines = await client.GetEnginesAsync(token).ConfigureAwait(false);
            }
            catch (TimeoutException) when (!token.IsCancellationRequested)
            {
                engines = await client.GetEnginesAsync(token).ConfigureAwait(false);
            }
            var installed = await client.GetInstalledModelsAsync(token).ConfigureAwait(false);
            var engine = engines.Backends.FirstOrDefault(x => x.Id == DefaultEngine && x.Available == true);
            {
                if (health.Status != "ok" || engine == null || !installed.Any(x => x.CanLoad))
                {
                    throw new VoiceGenerationException("No available, complete OmniVoice installation. Check the selected server in VoiceStudio.",
                        code: VoiceGenerationErrorCode.ModelNotInstalled);
                }
            }//Validation
            var voices = await client.GetVoicesAsync(token).ConfigureAwait(false);
            return new VoiceProviderCapabilities
            {
                Engine = engine.Id,
                Status = "OmniVoice",
                Details = $"{client.Server.BaseUri} · VoiceStudio {health.Version} · {health.Device}",
                Voices = voices.Where(x => x.Type == "profile").ToArray(),
                Languages = engine.Languages ?? Array.Empty<string>(),
                ReactionTags = engine.Options?.ReactionTags ?? Array.Empty<string>(),
                SupportsCloning = engine.SupportsCloning == true,
                SupportsDesign = engine.SupportsDesign == true,
                MaxReferenceSeconds = engine.MaxReferenceSeconds,
                SupportsSpeed = true,
                SupportsAdvancedSettings = true
            };
        }

        /// <summary>Read current GPU usage.</summary>
        public Task<VoiceGpuInfo> GetGpuInfoAsync(CancellationToken token = default) => Client.GetGpuInfoAsync(token);
        /// <summary>List complete installations.</summary>
        public Task<IReadOnlyList<InstalledVoiceModel>> GetInstalledModelsAsync(CancellationToken token = default) =>
            Client.GetInstalledModelsAsync(token);
        /// <summary>List models resident in memory.</summary>
        public Task<IReadOnlyList<LoadedVoiceModel>> GetLoadedModelsAsync(CancellationToken token = default) =>
            Client.GetLoadedModelsAsync(token);
        /// <summary>Read current model readiness.</summary>
        public Task<VoiceModelStatus> GetModelStatusAsync(CancellationToken token = default) => Client.GetModelStatusAsync(token);
        /// <summary>Observe a pending model load.</summary>
        public Task<VoiceModelStatus> WaitForModelAsync(IProgress<VoiceModelStatus> progress = null, CancellationToken token = default) =>
            Client.WaitForModelAsync(progress, token);
        /// <summary>Warm an installed OmniVoice repository after verifying the server checkpoint.</summary>
        public Task<VoiceModelStatus> LoadModelAsync(string repository, IProgress<VoiceModelStatus> progress = null,
            CancellationToken token = default) => Client.LoadModelAsync(repository, progress, token);
        /// <summary>Release an unloadable resident model.</summary>
        public Task UnloadModelAsync(string id, CancellationToken token = default) => Client.UnloadModelAsync(id, token);
    }
}
