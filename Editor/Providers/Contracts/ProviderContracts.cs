using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Kokoro.VoiceGeneration
{
    /// <summary>Editor speech backend. Implementations validate locally and return complete WAV data.</summary>
    public interface IVoiceGenerationProvider
    {
        /// <summary>Stable registration key used by saved provider-bound voices.</summary>
        string Id { get; }
        /// <summary>Provider name shown in the editor.</summary>
        string DisplayName { get; }
        /// <summary>Check the request without contacting a remote service.</summary>
        VoiceValidationResult Validate(VoiceGenerationRequest request);
        /// <summary>Generate one take, observing cancellation and reporting available progress.</summary>
        Task<VoiceGenerationResult> GenerateAsync(VoiceGenerationRequest request,
            IProgress<VoiceGenerationProgress> progress = null, CancellationToken token = default);
    }

    /// <summary>Optional discovery for providers with configurable speech features.</summary>
    public interface IVoiceDiscoveryProvider
    {
        /// <summary>Default engine for new requests, or null when chosen by the backend.</summary>
        string DefaultEngine { get; }
        /// <summary>Read the available features and voices for this connection.</summary>
        Task<VoiceProviderCapabilities> DiscoverAsync(CancellationToken token = default);
    }

    /// <summary>Optional GPU monitoring, independent of model control.</summary>
    public interface IVoiceMonitoringProvider
    {
        /// <summary>Read current device utilization and video memory.</summary>
        Task<VoiceGpuInfo> GetGpuInfoAsync(CancellationToken token = default);
    }

    /// <summary>Optional binding to a connection in the shared server registry.</summary>
    public interface IVoiceServerProvider
    {
        /// <summary>Connection used by this provider.</summary>
        VoiceServer Server { get; }
    }

    /// <summary>Editor controls advertised by a provider. An empty description supports plain text.</summary>
    public sealed class VoiceProviderCapabilities
    {
        /// <summary>Selected synthesis engine identifier.</summary>
        internal System.Collections.Generic.Dictionary<string, string[]> ModelLanguages { get; set; }
        public string Engine { get; set; }
        /// <summary>Short status label for the toolbar.</summary>
        public string Status { get; set; }
        /// <summary>Additional connection details for the toolbar tooltip.</summary>
        public string Details { get; set; }
        /// <summary>Selectable server voices for the current connection.</summary>
        public IReadOnlyList<VoiceInfo> Voices { get; set; } = Array.Empty<VoiceInfo>();
        /// <summary>Accepted language names. Empty hides the language selector.</summary>
        public IReadOnlyList<string> Languages { get; set; } = Array.Empty<string>();
        /// <summary>Expressions supported directly in speech text.</summary>
        public IReadOnlyList<string> ReactionTags { get; set; } = Array.Empty<string>();
        /// <summary>Whether a reference recording can supply voice identity.</summary>
        public bool SupportsCloning { get; set; }
        /// <summary>Whether voice design instructions are accepted.</summary>
        public bool SupportsDesign { get; set; }
        /// <summary>Maximum recording duration when restricted.</summary>
        public double? MaxReferenceSeconds { get; set; }
        /// <summary>Whether the speech rate can be adjusted.</summary>
        public bool SupportsSpeed { get; set; }
        /// <summary>Whether the provider accepts the advanced synthesis preset controls.</summary>
        public bool SupportsAdvancedSettings { get; set; }
    }
}
