using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace Kokoro.VoiceStudio
{
    public interface IVoiceStudioClient : IVoiceModelService
    {
        Task<VoiceGenerationResult> GenerateAsync(VoiceGenerationRequest request, CancellationToken token = default);
        Task<VoiceHealth> CheckHealthAsync(CancellationToken token = default);
        Task<VoiceCapabilities> GetCapabilitiesAsync(CancellationToken token = default);
        Task<VoiceEngines> GetEnginesAsync(CancellationToken token = default);
        Task<IReadOnlyList<VoiceInfo>> GetVoicesAsync(CancellationToken token = default);
    }

    public sealed class VoiceHealth
    {
        [JsonProperty("status", Required = Required.Always)] public string Status { get; private set; }
        [JsonProperty("version")] public string Version { get; private set; }
        [JsonProperty("device")] public string Device { get; private set; }
        [JsonProperty("engine")] public string Engine { get; private set; }
    }

    public sealed class VoiceCapabilities
    {
        [JsonProperty("protocol", Required = Required.Always)] public string Protocol { get; private set; }
        [JsonProperty("protocol_version")] public string ProtocolVersion { get; private set; }
        [JsonProperty("authentication")] public VoiceAuthentication Authentication { get; private set; }
        [JsonProperty("features")] public IReadOnlyDictionary<string, object> Features { get; private set; }
    }

    public sealed class VoiceAuthentication
    {
        [JsonProperty("loopback")] public string Loopback { get; private set; }
        [JsonProperty("remote")] public string Remote { get; private set; }
    }

    public sealed class VoiceEngines
    {
        [JsonProperty("active")] public string Active { get; private set; }
        [JsonProperty("active_model")] public string ActiveModel { get; private set; }
        [JsonProperty("backends", Required = Required.Always)] public IReadOnlyList<VoiceEngine> Backends { get; private set; }
    }

    public sealed class VoiceEngine
    {
        [JsonProperty("id", Required = Required.Always)] public string Id { get; private set; }
        [JsonProperty("display_name")] public string Name { get; private set; }
        [JsonProperty("available")] public bool? Available { get; private set; }
        [JsonProperty("reason")] public string Reason { get; private set; }
        [JsonProperty("supports_cloning")] public bool? SupportsCloning { get; private set; }
        [JsonProperty("supports_voice_design")] public bool? SupportsDesign { get; private set; }
        [JsonProperty("supports_voice_conversion")] public bool? SupportsConversion { get; private set; }
        [JsonProperty("supports_emotion")] public bool? SupportsEmotion { get; private set; }
        [JsonProperty("instruct_vocabulary")] public string InstructionMode { get; private set; }
        [JsonProperty("max_ref_seconds")] public double? MaxReferenceSeconds { get; private set; }
        [JsonProperty("output_sample_rate")] public int? SampleRate { get; private set; }
        [JsonProperty("output_channels")] public int? Channels { get; private set; }
        [JsonProperty("supported_language_names")] public IReadOnlyList<string> Languages { get; private set; }
        [JsonProperty("capabilities")] public VoiceEngineOptions Options { get; private set; }
    }

    public sealed class VoiceEngineOptions
    {
        [JsonProperty("native_reaction_tags")] public IReadOnlyList<string> ReactionTags { get; private set; }
        [JsonProperty("modes")] public IReadOnlyList<string> Modes { get; private set; }
    }

    public sealed class VoiceInfo
    {
        [JsonProperty("voice_id", Required = Required.Always)] public string Id { get; private set; }
        [JsonProperty("name")] public string Name { get; private set; }
        [JsonProperty("type")] public string Type { get; private set; }
        [JsonProperty("description")] public string Description { get; private set; }
    }
}
