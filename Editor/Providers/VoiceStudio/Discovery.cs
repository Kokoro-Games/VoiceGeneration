using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace Kokoro.VoiceGeneration
{
    /// <summary>Discovery and speech operations for a single server connection.</summary>
    public interface IVoiceStudioClient : IVoiceModelService, IVoiceMonitoringProvider
    {
        /// <summary>Generate WAV data with installed OmniVoice. Supply Unity clip references on the main thread.</summary>
        Task<VoiceGenerationResult> GenerateAsync(VoiceGenerationRequest request, CancellationToken token = default);
        /// <summary>Read the current server health and active engine.</summary>
        Task<VoiceHealth> CheckHealthAsync(CancellationToken token = default);
        /// <summary>Query supported protocol features.</summary>
        Task<VoiceCapabilities> GetCapabilitiesAsync(CancellationToken token = default);
        /// <summary>List synthesis engines and their capabilities.</summary>
        Task<VoiceEngines> GetEnginesAsync(CancellationToken token = default);
        /// <summary>List saved voices on this connection.</summary>
        Task<IReadOnlyList<VoiceInfo>> GetVoicesAsync(CancellationToken token = default);
    }

    /// <summary>Server health snapshot.</summary>
    public sealed class VoiceHealth
    {
        /// <summary>Service status reported by the server.</summary>
        [JsonProperty("status", Required = Required.Always)] public string Status { get; private set; }
        /// <summary>VoiceStudio version when provided.</summary>
        [JsonProperty("version")] public string Version { get; private set; }
        /// <summary>Active compute device.</summary>
        [JsonProperty("device")] public string Device { get; private set; }
        /// <summary>Active speech engine ID.</summary>
        [JsonProperty("engine")] public string Engine { get; private set; }
    }

    /// <summary>Advertised API compatibility and features.</summary>
    public sealed class VoiceCapabilities
    {
        /// <summary>Protocol identifier.</summary>
        [JsonProperty("protocol", Required = Required.Always)] public string Protocol { get; private set; }
        /// <summary>Advertised protocol version.</summary>
        [JsonProperty("protocol_version")] public string ProtocolVersion { get; private set; }
        /// <summary>Authentication requirements by connection type.</summary>
        [JsonProperty("authentication")] public VoiceAuthentication Authentication { get; private set; }
        /// <summary>Server-specific feature values.</summary>
        [JsonProperty("features")] public IReadOnlyDictionary<string, object> Features { get; private set; }
    }

    /// <summary>Authentication policy advertised by the server.</summary>
    public sealed class VoiceAuthentication
    {
        /// <summary>Policy for loopback connections.</summary>
        [JsonProperty("loopback")] public string Loopback { get; private set; }
        /// <summary>Policy for remote clients.</summary>
        [JsonProperty("remote")] public string Remote { get; private set; }
    }

    /// <summary>Speech engine catalog and current selection.</summary>
    public sealed class VoiceEngines
    {
        /// <summary>Active engine ID.</summary>
        [JsonProperty("active")] public string Active { get; private set; }
        /// <summary>Active model identifier.</summary>
        [JsonProperty("active_model")] public string ActiveModel { get; private set; }
        /// <summary>Engine descriptions supplied by the server.</summary>
        [JsonProperty("backends", Required = Required.Always)] public IReadOnlyList<VoiceEngine> Backends { get; private set; }
    }

    /// <summary>Capabilities of one advertised engine. Missing flags indicate unknown support.</summary>
    public sealed class VoiceEngine
    {
        /// <summary>Engine identifier used in generation requests.</summary>
        [JsonProperty("id", Required = Required.Always)] public string Id { get; private set; }
        /// <summary>Display name supplied by the server.</summary>
        [JsonProperty("display_name")] public string Name { get; private set; }
        /// <summary>Whether the engine is available.</summary>
        [JsonProperty("available")] public bool? Available { get; private set; }
        /// <summary>Explanation of engine availability.</summary>
        [JsonProperty("reason")] public string Reason { get; private set; }
        /// <summary>Whether reference voice cloning is supported.</summary>
        [JsonProperty("supports_cloning")] public bool? SupportsCloning { get; private set; }
        /// <summary>Whether voice design instructions are supported.</summary>
        [JsonProperty("supports_voice_design")] public bool? SupportsDesign { get; private set; }
        /// <summary>Whether the engine advertises voice conversion.</summary>
        [JsonProperty("supports_voice_conversion")] public bool? SupportsConversion { get; private set; }
        /// <summary>Whether emotion controls are supported.</summary>
        [JsonProperty("supports_emotion")] public bool? SupportsEmotion { get; private set; }
        /// <summary>Instruction vocabulary accepted by the engine.</summary>
        [JsonProperty("instruct_vocabulary")] public string InstructionMode { get; private set; }
        /// <summary>Maximum reference recording length in seconds.</summary>
        [JsonProperty("max_ref_seconds")] public double? MaxReferenceSeconds { get; private set; }
        /// <summary>Advertised output sample rate in hertz.</summary>
        [JsonProperty("output_sample_rate")] public int? SampleRate { get; private set; }
        /// <summary>Advertised output channel count.</summary>
        [JsonProperty("output_channels")] public int? Channels { get; private set; }
        /// <summary>Supported synthesis language names.</summary>
        [JsonProperty("supported_language_names")] public IReadOnlyList<string> Languages { get; private set; }
        /// <summary>Additional engine modes and tags.</summary>
        [JsonProperty("capabilities")] public VoiceEngineOptions Options { get; private set; }
    }

    /// <summary>Optional engine vocabulary and operating modes.</summary>
    public sealed class VoiceEngineOptions
    {
        /// <summary>Inline reaction tags recognized by the engine.</summary>
        [JsonProperty("native_reaction_tags")] public IReadOnlyList<string> ReactionTags { get; private set; }
        /// <summary>Modes advertised by the engine.</summary>
        [JsonProperty("modes")] public IReadOnlyList<string> Modes { get; private set; }
    }
}
