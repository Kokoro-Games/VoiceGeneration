using System;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Kokoro.VoiceGeneration
{
    /// <summary>Selects the speech request format.</summary>
    public enum SpeechEndpoint
    {
        /// <summary>VoiceStudio multipart generation with reference audio support.</summary>
        Native,
        /// <summary>JSON speech endpoint with a smaller set of options.</summary>
        OpenAICompatible
    }

    /// <summary>Editable speech input. Omitted optional values use server defaults. Validate against the intended connection before sending.</summary>
    [Serializable]
    public sealed class VoiceGenerationRequest
    {
        /// <summary>Optional provider restriction for a saved voice. Does not change the active provider.</summary>
        public string ProviderId;
        /// <summary>Request format, native by default.</summary>
        public SpeechEndpoint Endpoint;
        // Include engine-supported reaction tags inline, for example [sigh].
        /// <summary>Speech text including any supported inline reaction tags.</summary>
        public string Text;
        /// <summary>Remove Unity and TextMeshPro formatting before generation. Keeps inline expressions and leaves Text unchanged.</summary>
        public bool StripRichText = true;

        internal string SpeechText => StripRichText ? SpeechMarkup.Strip(Text) : Text;

        internal VoiceGenerationRequest ForProvider()
        {
            string speech = SpeechText;
            if (speech == Text)
            {
                return this;
            }

            var copy = (VoiceGenerationRequest)MemberwiseClone();
            copy.Text = speech;
            // Literal markup inside noparse must survive forwarding to another client.
            copy.StripRichText = false;
            return copy;
        }
        /// <summary>Saved voice identifier on the target server.</summary>
        public string ProfileId;
        /// <summary>Required connection identity for a server-bound voice. This does not switch servers.</summary>
        public string ServerId;
        /// <summary>Named engine voice instead of a profile or recording.</summary>
        public string PresetVoice;
        /// <summary>Readable Unity recording to encode on the main thread.</summary>
        public AudioClip ReferenceAudio;
        /// <summary>Complete WAV file as an alternative to a Unity clip.</summary>
        public byte[] ReferenceWav;
        public bool AllowElevenLabsCloning;
        /// <summary>Transcript corresponding to the reference recording.</summary>
        public string ReferenceText;
        /// <summary>Optional provider-specific engine ID.</summary>
        public string Engine;
        /// <summary>Language name understood by the engine.</summary>
        public string Language;
        /// <summary>Voice design tags or synthesis instructions.</summary>
        public string Instructions;
        /// <summary>Speech rate multiplier relative to normal speed.</summary>
        public float? Speed;
        public float? Stability;
        public float? SimilarityBoost;
        public float? Style;
        public bool? SpeakerBoost;
        /// <summary>Target speech length in seconds.</summary>
        public float? DurationSeconds;
        /// <summary>Requested random seed for synthesis.</summary>
        public int? Seed;
        /// <summary>Number of synthesis steps.</summary>
        public int? Steps;
        /// <summary>Strength of synthesis guidance.</summary>
        public float? GuidanceScale;
        /// <summary>Request server-side denoising.</summary>
        public bool? Denoise;
        /// <summary>Enable engine output postprocessing.</summary>
        public bool? PostProcess;
        /// <summary>Requested WAV sample depth of 16, 24 or 32 bits.</summary>
        public int? WavBits;
        /// <summary>Server effect preset identifier.</summary>
        public string EffectPreset;
        /// <summary>Text chunk size limit in characters.</summary>
        public int? MaxChunkCharacters;
        /// <summary>Overlap between chunks in milliseconds, from 0 to 1000.</summary>
        public int? CrossfadeMilliseconds;
        /// <summary>Paragraph pause in milliseconds, from 0 to 5000.</summary>
        public int? ParagraphGapMilliseconds;
        /// <summary>Request removal of surrounding silence.</summary>
        public bool? TrimSilence;
        /// <summary>Enable engine pronunciation processing.</summary>
        public bool? Pronounce;
        /// <summary>Engine time shift parameter.</summary>
        public float? TimeShift;
        /// <summary>Engine layer penalty parameter.</summary>
        public float? LayerPenalty;
        /// <summary>Sampling temperature for positions.</summary>
        public float? PositionTemperature;
        /// <summary>Sampling temperature for classes.</summary>
        public float? ClassTemperature;
        /// <summary>Engine-specific emotion setting.</summary>
        public string Emotion;
    }

    internal static class SpeechMarkup
    {
        static readonly Regex Tags = new Regex(
            @"<(?<literal>/?noparse)>|<(?<line>br)\s*/?>|<#(?:[0-9a-f]{3,4}|[0-9a-f]{6}(?:[0-9a-f]{2})?)>|" +
            @"</?(?:align|allcaps|alpha|b|color|cspace|font|font-weight|gradient|i|indent|line-height|" +
            @"line-indent|link|lowercase|margin|margin-left|margin-right|mark|material|mspace|nobr|" +
            @"page|pos|quad|rotate|s|size|smallcaps|space|sprite|strikethrough|style|sub|sup|u|" +
            @"uppercase|voffset|width)(?:[=\s][^<>]*)?/?>",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        internal static string Strip(string text)
        {
            {
                if (string.IsNullOrEmpty(text) || !text.Contains('<'))
                {
                    return text;
                }
            }//Validation

            bool literal = false;
            return Tags.Replace(text, match =>
            {
                if (match.Groups["literal"].Success)
                {
                    literal = match.Value[1] != '/';
                    return string.Empty;
                }
                if (literal)
                {
                    return match.Value;
                }
                return match.Groups["line"].Success ? "\n" : string.Empty;
            });
        }
    }
}
