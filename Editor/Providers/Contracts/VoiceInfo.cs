using Newtonsoft.Json;

namespace Kokoro.VoiceGeneration
{
    /// <summary>Saved voice on the connection that returned it.</summary>
    public sealed class VoiceInfo
    {
        /// <summary>Server voice identifier for the request profile field.</summary>
        [JsonProperty("voice_id", Required = Required.Always)] public string Id { get; set; }
        /// <summary>Display name of the voice.</summary>
        [JsonProperty("name")] public string Name { get; set; }
        /// <summary>Server-defined voice category.</summary>
        [JsonProperty("type")] public string Type { get; set; }
        /// <summary>Optional voice description.</summary>
        [JsonProperty("description")] public string Description { get; set; }
    }
}
