using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace Kokoro.VoiceGeneration
{
    /// <summary>Device and model lifecycle operations for this connection.</summary>
    public sealed partial class VoiceStudioClient : IVoiceModelService
    {
        /// <summary>Repository accepted by LoadModelAsync for the installed OmniVoice checkpoint.</summary>
        public const string OmniVoiceRepository = "k2-fsa/OmniVoice";

        sealed class Configuration
        {
            [JsonProperty("model_checkpoint")] public string Checkpoint { get; private set; }
        }

        sealed class Warmup
        {
            [JsonProperty("status")] public string Status { get; private set; }
        }

        internal static bool IsOmniVoice(InstalledVoiceModel model) =>
            model.Repository == OmniVoiceRepository && model.Role == "TTS" && model.Engines?.Contains("omnivoice") == true;

        async Task VerifyCheckpointAsync(CancellationToken token)
        {
            var installed = await GetInstalledModelsAsync(token).ConfigureAwait(false);
            {
                if (!installed.Any(IsOmniVoice))
                {
                    throw new VoiceGenerationException("No complete OmniVoice installation verified. Manage models in VoiceStudio.", code: VoiceGenerationErrorCode.ModelNotInstalled);
                }
            }//Validation
            var config = await GetAsync<Configuration>("system/info", token).ConfigureAwait(false);
            {
                if (config.Checkpoint != OmniVoiceRepository)
                {
                    throw new VoiceGenerationException("The server checkpoint does not match the installed OmniVoice model.", code: VoiceGenerationErrorCode.ModelLoadFailed);
                }
            }//Validation
        }

        /// <summary>Warm the existing OmniVoice checkpoint. The server may repair its weights.</summary>
        public async Task<VoiceModelStatus> LoadModelAsync(string repository, IProgress<VoiceModelStatus> progress = null, CancellationToken token = default)
        {
            {
                if (repository != OmniVoiceRepository)
                {
                    throw new ArgumentException("The warm-up endpoint only targets k2-fsa/OmniVoice.");
                }
            }//Validation
            using var operation = CancellationTokenSource.CreateLinkedTokenSource(token, SpeechLifetime.Token);
            operation.CancelAfter(TimeSpan.FromSeconds(Server.LoadingTimeoutSeconds));
            try
            {
                var ct = operation.Token;
                await VerifyCheckpointAsync(ct).ConfigureAwait(false);
                var status = await GetModelStatusAsync(ct).ConfigureAwait(false);
                if (!status.Loaded && !status.Loading)
                {
                    var response = await SendAsync("setup/warmup", new ByteArrayContent(Array.Empty<byte>()),
                        Server.TimeoutSeconds, ReadJsonAsync<Warmup>, ct).ConfigureAwait(false);
                    if (response.Status != "warmup_started")
                    {
                        throw new VoiceGenerationException("Server did not confirm warm-up.", code: VoiceGenerationErrorCode.ModelLoadFailed);
                    }
                    // The background task can start after the first cached idle response.
                    for (int i = 0; i < 10; i++)
                    {
                        await Task.Delay(500, ct).ConfigureAwait(false);
                        status = await GetModelStatusAsync(ct).ConfigureAwait(false);
                        if (status.Loaded || status.Loading || !string.IsNullOrEmpty(status.Error))
                        {
                            break;
                        }
                    }
                }
                if (status.Loading)
                {
                    status = await WaitForModelAsync(progress, ct).ConfigureAwait(false);
                }
                {
                    if (!status.Loaded || status.Checkpoint != repository || !string.IsNullOrEmpty(status.Error))
                    {
                        throw new VoiceGenerationException("OmniVoice is not ready. Check the server's model status and license.", code: VoiceGenerationErrorCode.ModelLoadFailed);
                    }
                }//Validation
                return status;
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested && !SpeechLifetime.Token.IsCancellationRequested)
            {
                throw new TimeoutException("Model loading timed out. Check VoiceStudio before retrying.");
            }
        }

        sealed class Inventory<T>
        {
            [JsonProperty("models", Required = Required.Always)] public List<T> Models { get; private set; }
        }

        sealed class Release
        {
            [JsonProperty("success")] public bool Success { get; private set; }
            [JsonProperty("unloaded")] public string Id { get; private set; }
        }

        /// <summary>Query current GPU statistics.</summary>
        public Task<VoiceGpuInfo> GetGpuInfoAsync(CancellationToken token = default) =>
            GetAsync<VoiceGpuInfo>("sysinfo", token);

        /// <summary>Read speech model readiness without initiating a load.</summary>
        public Task<VoiceModelStatus> GetModelStatusAsync(CancellationToken token = default) =>
            GetAsync<VoiceModelStatus>("model/status", token);

        /// <summary>List complete model installations only.</summary>
        public async Task<IReadOnlyList<InstalledVoiceModel>> GetInstalledModelsAsync(CancellationToken token = default)
        {
            var inventory = await GetAsync<Inventory<InstalledVoiceModel>>("models", token).ConfigureAwait(false);
            var installed = inventory.Models.Where(m => m?.Installed == true && m.Incomplete == false
                && !string.IsNullOrWhiteSpace(m.Repository)).ToArray();
            foreach (var model in installed)
            {
                model.CanLoad = IsOmniVoice(model);
            }
            return installed;
        }

        /// <summary>List resident models and their unload permissions.</summary>
        public async Task<IReadOnlyList<LoadedVoiceModel>> GetLoadedModelsAsync(CancellationToken token = default)
        {
            var inventory = await GetAsync<Inventory<LoadedVoiceModel>>("model/loaded", token).ConfigureAwait(false);
            return inventory.Models.Where(m => m != null).ToArray();
        }

        /// <summary>Observe an existing server load. Never initiate a load or installation.</summary>
        public async Task<VoiceModelStatus> WaitForModelAsync(IProgress<VoiceModelStatus> progress = null, CancellationToken token = default)
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token, SpeechLifetime.Token);
            deadline.CancelAfter(TimeSpan.FromSeconds(Server.LoadingTimeoutSeconds));
            try
            {
                while (true)
                {
                    var status = await GetModelStatusAsync(deadline.Token).ConfigureAwait(false);
                    progress?.Report(status);
                    if (!status.Loading || !string.IsNullOrEmpty(status.Error))
                    {
                        return status;
                    }
                    await Task.Delay(2000, deadline.Token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (deadline.IsCancellationRequested && !token.IsCancellationRequested && !SpeechLifetime.Token.IsCancellationRequested)
            {
                throw new TimeoutException("Stopped waiting for the server model. Loading may still be in progress.");
            }
        }

        /// <summary>Release one resident model by its runtime ID. This may affect other clients on the server.</summary>
        public async Task UnloadModelAsync(string id, CancellationToken token = default)
        {
            {
                if (string.IsNullOrWhiteSpace(id) || id == "sidecars" || id == "." || id == ".."
                    || id.Any(c => !char.IsLetterOrDigit(c) && !"-_.:".Contains(c)))
                {
                    throw new ArgumentException("Select a single loaded model ID.");
                }
                var models = await GetLoadedModelsAsync(token).ConfigureAwait(false);
                if (!models.Any(m => m.Id == id && m.Unloadable))
                {
                    throw new VoiceGenerationException("The model is no longer loaded or cannot be unloaded separately.", code: VoiceGenerationErrorCode.InvalidRequest);
                }
                if ((await GetModelStatusAsync(token).ConfigureAwait(false)).Loading)
                {
                    throw new VoiceGenerationException("Wait for model loading to finish before unloading.", code: VoiceGenerationErrorCode.InvalidRequest);
                }
            }//Validation
            var result = await SendAsync("model/unload/" + Uri.EscapeDataString(id), new ByteArrayContent(Array.Empty<byte>()),
                Server.TimeoutSeconds, ReadJsonAsync<Release>, token).ConfigureAwait(false);
            if (!result.Success || result.Id != id)
            {
                throw new VoiceGenerationException("The server did not confirm release. The model may be busy.", code: VoiceGenerationErrorCode.InvalidRequest);
            }
        }
    }
}
