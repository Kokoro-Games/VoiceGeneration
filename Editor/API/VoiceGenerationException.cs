using System;
using System.Net;

namespace Kokoro.VoiceGeneration
{
    /// <summary>Failure categories for request validation and server operations.</summary>
    public enum VoiceGenerationErrorCode
    {
        /// <summary>No more specific classification is available.</summary>
        Unknown,
        /// <summary>Invalid parameters or rejected input.</summary>
        InvalidRequest,
        /// <summary>Transport failure or temporarily unavailable service.</summary>
        ServerUnavailable,
        /// <summary>Credentials or permissions rejected.</summary>
        AuthenticationFailed,
        /// <summary>The provider requires a model license review.</summary>
        LicenseRequired,
        /// <summary>The selected voice belongs to another connection.</summary>
        ServerMismatch,
        /// <summary>A complete model installation could not be verified.</summary>
        ModelNotInstalled,
        /// <summary>Checkpoint verification or model warm-up failed.</summary>
        ModelLoadFailed,
        /// <summary>The requested engine or operation is unsupported.</summary>
        UnsupportedFeature,
        /// <summary>Speech endpoint failed without a more specific classification.</summary>
        GenerationFailed,
        /// <summary>Invalid WAV structure, sample data or clip conversion.</summary>
        InvalidAudio,
        /// <summary>The response could not be read as the expected server data.</summary>
        InvalidResponse
    }

    /// <summary>Speech provider operation failure with an optional HTTP status. Cancellation and timeouts use standard .NET exceptions.</summary>
    public sealed class VoiceGenerationException : Exception
    {
        /// <summary>Category for handling this failure without parsing the message.</summary>
        public VoiceGenerationErrorCode ErrorCode { get; }
        /// <summary>HTTP response status when the failure came from a rejected request.</summary>
        public HttpStatusCode? StatusCode { get; }

        /// <summary>Describe a provider failure with a category and optional HTTP status.</summary>
        public VoiceGenerationException(string message, HttpStatusCode? status = null,
            VoiceGenerationErrorCode code = VoiceGenerationErrorCode.Unknown) : base(message)
        {
            StatusCode = status;
            ErrorCode = code;
        }
    }
}
