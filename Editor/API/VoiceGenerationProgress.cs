using System;

namespace Kokoro.VoiceGeneration
{
    /// <summary>Current phase of a speech request, independent of overall completion percentage.</summary>
    public enum VoiceGenerationStage
    {
        /// <summary>Checking request parameters and target connection.</summary>
        Validating,
        /// <summary>Encoding or checking reference audio.</summary>
        PreparingAudio,
        /// <summary>Verifying installation or waiting for model readiness.</summary>
        LoadingModel,
        /// <summary>Submitting speech and waiting for the buffered response.</summary>
        Generating,
        /// <summary>Inspecting the returned WAV and metadata.</summary>
        ProcessingAudio,
        /// <summary>Generation succeeded. Asset import and playback are separate operations.</summary>
        Completed
    }

    /// <summary>One generation update, with optional model loading progress.</summary>
    public readonly struct VoiceGenerationProgress
    {
        /// <summary>Operation currently in progress.</summary>
        public VoiceGenerationStage Stage { get; }
        /// <summary>Short editor-facing description of the current stage.</summary>
        public string Message { get; }
        /// <summary>Server-reported percentage for this stage only, or null when indeterminate.</summary>
        public double? Percentage { get; }

        /// <summary>Create a stage update, optionally with a measured percentage.</summary>
        public VoiceGenerationProgress(VoiceGenerationStage stage, string message, double? percentage = null)
        {
            Stage = stage;
            Message = message;
            Percentage = percentage is >= 0 and <= 100 ? percentage : null;
        }
    }
}
