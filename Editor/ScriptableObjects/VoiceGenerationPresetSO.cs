using System;
using UnityEngine;

namespace Kokoro.VoiceGeneration
{
    /// <summary>WAV output precision requested from the native endpoint.</summary>
    public enum VoiceBitDepth
    {
        /// <summary>16-bit PCM samples.</summary>
        Pcm16 = 16,
        /// <summary>24-bit PCM samples.</summary>
        Pcm24 = 24,
        /// <summary>32-bit PCM samples.</summary>
        Pcm32 = 32
    }

    /// <summary>Reusable synthesis options. Applying a preset leaves text and voice selection intact.</summary>
    [CreateAssetMenu(menuName = "Kokoro/Voice Generation/Generation Preset", fileName = "Voice Generation Preset")]
    public sealed class VoiceGenerationPresetSO : ScriptableObject
    {
        [Tooltip("Normal speed is 1. Target duration takes precedence.")]
        [Range(0.5f, 2f)]
        [SerializeField] float speed = 1;
        [Tooltip("Zero uses the speed setting.")]
        [Min(0)]
        [SerializeField] float durationSeconds;
        [Tooltip("Use -1 for the server default.")]
        [Min(-1)]
        [SerializeField] int seed = -1;
        [Tooltip("Zero uses the server default.")]
        [Min(0)]
        [SerializeField] int steps;
        [Tooltip("Guidance scale for speech synthesis.")]
        [SerializeField] float guidanceScale = 2;
        [Tooltip("Pause between paragraphs in milliseconds.")]
        [Range(0, 5000)]
        [SerializeField] int paragraphGapMilliseconds;
        [Tooltip("Apply server denoising.")]
        [SerializeField] bool denoise = true;
        [Tooltip("Requested WAV bit depth.")]
        [SerializeField] VoiceBitDepth bitDepth = VoiceBitDepth.Pcm16;

        /// <summary>Rate multiplier when no target duration is set.</summary>
        [SerializeField] float stability = 0.5f;
        [SerializeField] float similarityBoost = 0.75f;
        [SerializeField] float style;
        [SerializeField] bool speakerBoost = true;

        public float _stability => stability;
        public float _similarityBoost => similarityBoost;
        public float _style => style;
        public bool _speakerBoost => speakerBoost;

        public float _speed => speed;
        /// <summary>Target seconds, or zero to use speed.</summary>
        public float _durationSeconds => durationSeconds;
        /// <summary>Requested seed, or minus one for the server default.</summary>
        public int _seed => seed;
        /// <summary>Synthesis steps, or zero for the server default.</summary>
        public int _steps => steps;
        /// <summary>Strength of synthesis guidance.</summary>
        public float _guidanceScale => guidanceScale;
        /// <summary>Pause between paragraphs in milliseconds.</summary>
        public int _paragraphGapMilliseconds => paragraphGapMilliseconds;
        /// <summary>Whether to request server denoising.</summary>
        public bool _denoise => denoise;
        /// <summary>Requested sample precision.</summary>
        public VoiceBitDepth _bitDepth => bitDepth;

        /// <summary>Copy synthesis settings to a request, giving positive duration priority over speed.</summary>
        public void ApplyTo(VoiceGenerationRequest request)
        {
            {
                if (request == null)
                {
                    throw new ArgumentNullException(nameof(request));
                }
            }//Validation
            if (request.ProviderId == ElevenLabsProvider.ProviderId)
            {
                request.Speed = Mathf.Clamp(speed, 0.7f, 1.2f);
                request.Stability = stability;
                request.SimilarityBoost = similarityBoost;
                request.Style = style;
                request.SpeakerBoost = speakerBoost;
                return;
            }
            request.Speed = durationSeconds > 0 ? null : speed;
            request.DurationSeconds = durationSeconds > 0 ? durationSeconds : null;
            request.Seed = seed < 0 ? null : seed;
            request.Steps = steps > 0 ? steps : null;
            request.GuidanceScale = guidanceScale;
            request.ParagraphGapMilliseconds = paragraphGapMilliseconds;
            request.Denoise = denoise;
            request.WavBits = (int)bitDepth;
        }

        internal void Capture(VoiceGenerationRequest request)
        {
            stability = request.Stability ?? 0.5f;
            similarityBoost = request.SimilarityBoost ?? 0.75f;
            style = request.Style ?? 0;
            speakerBoost = request.SpeakerBoost ?? true;
            speed = request.Speed ?? 1;
            durationSeconds = request.DurationSeconds ?? 0;
            seed = request.Seed ?? -1;
            steps = request.Steps ?? 0;
            guidanceScale = request.GuidanceScale ?? 2;
            paragraphGapMilliseconds = request.ParagraphGapMilliseconds ?? 0;
            denoise = request.Denoise ?? true;
            bitDepth = (VoiceBitDepth)(request.WavBits ?? 16);
        }
    }
}
