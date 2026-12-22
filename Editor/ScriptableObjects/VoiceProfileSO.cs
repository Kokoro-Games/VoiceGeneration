using System;
using UnityEngine;

namespace Kokoro.VoiceGeneration
{
    /// <summary>Selects how the voice identity is supplied.</summary>
    public enum VoiceSource
    {
        /// <summary>Use the engine default voice.</summary>
        Default,
        /// <summary>Use a saved voice on its original server.</summary>
        ServerProfile,
        /// <summary>Condition speech on a recording.</summary>
        ReferenceAudio,
        /// <summary>Describe the voice using engine instructions.</summary>
        VoiceDesign
    }

    /// <summary>Editor-only voice identity and optional default synthesis settings.</summary>
    [CreateAssetMenu(menuName = "Kokoro/Voice Generation/Voice Profile", fileName = "Voice Profile")]
    public sealed class VoiceProfileSO : ScriptableObject
    {
        [Tooltip("Leave empty for automatic detection. Otherwise use a language from the server list.")]
        [SerializeField] string language;
        [Tooltip("Select the source of the voice.")]
        [SerializeField] VoiceSource source;
        [SerializeField] string providerId;
        [SerializeField] string serverId;
        [SerializeField] string profileId;
        [Tooltip("Use an imported, readable reference recording.")]
        [SerializeField] AudioClip referenceAudio;
        [Tooltip("Optional transcript of the original recording.")]
        [SerializeField] string referenceText;
        [Tooltip("Comma-separated voice design tags, for example female, young adult, low pitch.")]
        [SerializeField] string instructions;
        [Tooltip("Optional generation settings to apply with this voice.")]
        [SerializeField] VoiceGenerationPresetSO defaultPreset;

        /// <summary>Preferred synthesis language, blank when unspecified.</summary>
        public string _language => language;
        /// <summary>Voice identity mode used to construct requests.</summary>
        public VoiceSource _source => source;
        /// <summary>Provider that owns a server voice. Portable profiles are unbound.</summary>
        public string _providerId => source == VoiceSource.ServerProfile ? providerId : null;
        /// <summary>Connection that owns the saved voice.</summary>
        public string _serverId => serverId;
        /// <summary>Identifier of the saved server voice.</summary>
        public string _profileId => profileId;
        /// <summary>Recording used for reference-based synthesis.</summary>
        public AudioClip _referenceAudio => referenceAudio;
        /// <summary>Optional transcript for the recording.</summary>
        public string _referenceText => referenceText;
        /// <summary>Design tags used in voice design mode.</summary>
        public string _instructions => instructions;
        /// <summary>Preset applied when no override is provided.</summary>
        public VoiceGenerationPresetSO _defaultPreset => defaultPreset;

        /// <summary>Create a new portable speech request. An explicit preset overrides the profile default.</summary>
        public VoiceGenerationRequest CreateRequest(string text, VoiceGenerationPresetSO preset = null)
        {
            {
                if (string.IsNullOrWhiteSpace(text))
                {
                    throw new ArgumentException("Enter speech text.");
                }
                if (source == VoiceSource.ServerProfile && (string.IsNullOrWhiteSpace(providerId) || (providerId != ElevenLabsProvider.ProviderId && string.IsNullOrWhiteSpace(serverId)) || string.IsNullOrWhiteSpace(profileId)))
                {
                    throw new InvalidOperationException("Choose a saved server voice.");
                }
                if (source == VoiceSource.ReferenceAudio && referenceAudio == null)
                {
                    throw new InvalidOperationException("Assign a reference AudioClip.");
                }
                if (source == VoiceSource.VoiceDesign && string.IsNullOrWhiteSpace(instructions))
                {
                    throw new InvalidOperationException("Enter voice design tags.");
                }
            }//Validation
            var request = new VoiceGenerationRequest
            {
                Text = text,
                Language = string.IsNullOrWhiteSpace(language) ? null : language.Trim()
            };
            switch (source)
            {
                case VoiceSource.ServerProfile:
                    request.ProviderId = providerId;
                    request.ServerId = serverId;
                    request.ProfileId = profileId;
                    break;
                case VoiceSource.ReferenceAudio:
                    request.ReferenceAudio = referenceAudio;
                    request.ReferenceText = referenceText;
                    break;
                case VoiceSource.VoiceDesign:
                    request.Instructions = instructions.Trim();
                    break;
                case VoiceSource.Default:
                    break;
                default:
                    throw new InvalidOperationException("Unknown voice source.");
            }
            var settings = preset != null ? preset : defaultPreset;
            if (settings != null)
            {
                settings.ApplyTo(request);
            }
            return request;
        }

        internal void Capture(VoiceGenerationRequest request, VoiceGenerationPresetSO preset)
        {
            language = request.Language;
            providerId = string.IsNullOrEmpty(request.ProfileId) ? null : request.ProviderId ?? VoiceGeneration.Providers.Active.Id;
            serverId = request.ServerId;
            profileId = request.ProfileId;
            referenceAudio = request.ReferenceAudio;
            referenceText = request.ReferenceText;
            instructions = request.Instructions;
            defaultPreset = preset;
            source = !string.IsNullOrEmpty(profileId) ? VoiceSource.ServerProfile :
                referenceAudio != null ? VoiceSource.ReferenceAudio :
                !string.IsNullOrWhiteSpace(instructions) ? VoiceSource.VoiceDesign : VoiceSource.Default;
        }
    }
}
