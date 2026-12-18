using System;

namespace Kokoro.VoiceGeneration
{
    /// <summary>Validated WAV response and metadata for one generation.</summary>
    public sealed class VoiceGenerationResult
    {
        /// <summary>Complete WAV file including its header. Treat the array as read-only.</summary>
        public byte[] AudioBytes { get; }
        /// <summary>Connection that generated the recording.</summary>
        public string ServerId { get; }
        /// <summary>Engine requested for synthesis.</summary>
        public string RequestedEngine { get; }
        /// <summary>Seed returned by the server, when supplied.</summary>
        public int? Seed { get; }
        /// <summary>Sample frames per second.</summary>
        public int SampleRate { get; }
        /// <summary>Number of interleaved audio channels.</summary>
        public int Channels { get; }
        /// <summary>Bits per channel sample.</summary>
        public int BitsPerSample { get; }
        /// <summary>Playback duration calculated from the WAV frames.</summary>
        public double DurationSeconds { get; }
        /// <summary>Time spent preparing the model and generating the response.</summary>
        public TimeSpan Elapsed { get; }

        /// <summary>Identifier of the provider that produced this take, when supplied.</summary>
        public string ProviderId { get; }

        /// <summary>Build a result from a complete WAV. The caller must leave the supplied bytes unchanged.</summary>
        public VoiceGenerationResult(byte[] bytes, string serverId, string engine, int? seed, TimeSpan elapsed, string providerId = null)
        {
            ProviderId = providerId;
            var wave = WaveData.Inspect(bytes ?? throw new ArgumentNullException(nameof(bytes)));
            AudioBytes = bytes;
            ServerId = serverId;
            RequestedEngine = engine;
            Seed = seed;
            Elapsed = elapsed;
            SampleRate = wave.rate;
            Channels = wave.channels;
            BitsPerSample = wave.bits;
            DurationSeconds = wave.duration;
        }
    }
}
