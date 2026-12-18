using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace Kokoro.VoiceGeneration
{
    /// <summary>Inspect server devices and manage installed models without requesting new installations.</summary>
    public interface IVoiceModelService
    {
        /// <summary>Warm an installed repository. The server may repair missing weights.</summary>
        Task<VoiceModelStatus> LoadModelAsync(string repository, IProgress<VoiceModelStatus> progress = null, CancellationToken token = default);
        /// <summary>List installations reported as complete.</summary>
        Task<IReadOnlyList<InstalledVoiceModel>> GetInstalledModelsAsync(CancellationToken token = default);
        /// <summary>List models resident in server memory.</summary>
        Task<IReadOnlyList<LoadedVoiceModel>> GetLoadedModelsAsync(CancellationToken token = default);
        /// <summary>Read the current speech model state.</summary>
        Task<VoiceModelStatus> GetModelStatusAsync(CancellationToken token = default);
        /// <summary>Observe an existing load without initiating another.</summary>
        Task<VoiceModelStatus> WaitForModelAsync(IProgress<VoiceModelStatus> progress = null, CancellationToken token = default);
        /// <summary>Release a resident model by runtime ID when permitted.</summary>
        Task UnloadModelAsync(string id, CancellationToken token = default);
    }

    /// <summary>Device statistics supplied by the server.</summary>
    public sealed class VoiceGpuInfo
    {
        /// <summary>GPU display name.</summary>
        [JsonProperty("gpu_name")] public string Name { get; set; }
        /// <summary>GPU utilization percentage.</summary>
        [JsonProperty("gpu_utilization")] public double? Utilization { get; set; }
        /// <summary>Allocated video memory in gigabytes.</summary>
        [JsonProperty("vram")] public double? UsedGB { get; set; }
        /// <summary>Total video memory in gigabytes.</summary>
        [JsonProperty("total_vram")] public double? TotalGB { get; set; }
    }

    /// <summary>Complete installation reported by the model catalog.</summary>
    public sealed class InstalledVoiceModel
    {
        /// <summary>Whether this provider supports loading the installed repository.</summary>
        [JsonIgnore] public bool CanLoad { get; set; }
        /// <summary>Repository identifier used for checkpoint verification.</summary>
        [JsonProperty("repo_id")] public string Repository { get; set; }
        /// <summary>Server role such as speech synthesis or recognition.</summary>
        [JsonProperty("role")] public string Role { get; set; }
        /// <summary>Engine IDs associated with this installation.</summary>
        [JsonProperty("engines")] public IReadOnlyList<string> Engines { get; set; }
        [JsonProperty("installed")] internal bool? Installed { get; set; }
        [JsonProperty("incomplete")] internal bool? Incomplete { get; set; }
    }

    /// <summary>Model resident in server memory.</summary>
    public sealed class LoadedVoiceModel
    {
        /// <summary>Runtime identifier used for unload requests.</summary>
        [JsonProperty("id", Required = Required.Always)] public string Id { get; set; }
        /// <summary>Display name of the resident model.</summary>
        [JsonProperty("name")] public string Name { get; set; }
        /// <summary>Checkpoint identifier reported by the server.</summary>
        [JsonProperty("checkpoint")] public string Checkpoint { get; set; }
        /// <summary>Device hosting the model.</summary>
        [JsonProperty("device")] public string Device { get; set; }
        /// <summary>Reported video memory usage in megabytes.</summary>
        [JsonProperty("vram_mb")] public double? VramMB { get; set; }
        /// <summary>Whether the server permits individual release.</summary>
        [JsonProperty("unloadable")] public bool Unloadable { get; set; }
        /// <summary>Additional server information about this model.</summary>
        [JsonProperty("note")] public string Note { get; set; }
    }

    /// <summary>Snapshot of speech model readiness and loading.</summary>
    public sealed class VoiceModelStatus
    {
        /// <summary>Server-defined status name.</summary>
        [JsonProperty("status", Required = Required.Always)] public string State { get; set; }
        /// <summary>Checkpoint associated with the current state.</summary>
        [JsonProperty("checkpoint")] public string Checkpoint { get; set; }
        /// <summary>Whether the server reports a loaded model.</summary>
        [JsonProperty("loaded", Required = Required.Always)] public bool Loaded { get; set; }
        /// <summary>Whether loading is in progress.</summary>
        [JsonProperty("loading", Required = Required.Always)] public bool Loading { get; set; }
        /// <summary>Optional loading substage.</summary>
        [JsonProperty("sub_stage")] public string Stage { get; set; }
        /// <summary>Server-reported loading percentage when available.</summary>
        [JsonProperty("progress")] public double? Progress { get; set; }
        /// <summary>Model loading error when reported.</summary>
        [JsonProperty("error")] public string Error { get; set; }
    }
}
