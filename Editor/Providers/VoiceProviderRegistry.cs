using System;
using System.Collections.Generic;
using System.Linq;

namespace Kokoro.VoiceGeneration
{
    /// <summary>Editor-session provider selection. Register extensions on the main thread after each assembly reload.</summary>
    public sealed class VoiceProviderRegistry
    {
        readonly Dictionary<string, IVoiceGenerationProvider> providers = new(StringComparer.Ordinal);
        readonly string defaultId;
        string activeId;

        internal VoiceProviderRegistry(IVoiceGenerationProvider initial)
        {
            Register(initial);
            defaultId = initial.Id;
            activeId = initial.Id;
        }

        /// <summary>Raised when registration or selection changes.</summary>
        public event Action Changed;

        internal void RefreshActive() => Changed?.Invoke();
        /// <summary>Registered providers in this editor session.</summary>
        public IReadOnlyList<IVoiceGenerationProvider> All => providers.Values.ToArray();
        /// <summary>Provider for new requests.</summary>
        public IVoiceGenerationProvider Active => Get(activeId);

        /// <summary>Register a provider with a unique stable identifier without switching the selection.</summary>
        public void Register(IVoiceGenerationProvider provider)
        {
            {
                if (provider == null || string.IsNullOrWhiteSpace(provider.Id) || string.IsNullOrWhiteSpace(provider.DisplayName))
                {
                    throw new ArgumentException("Provider ID and display name are required.", nameof(provider));
                }
                if (providers.ContainsKey(provider.Id) || providers.Values.Any(x => x.DisplayName == provider.DisplayName))
                {
                    throw new ArgumentException("Provider ID or display name already registered.", nameof(provider));
                }
            }//Validation
            providers.Add(provider.Id, provider);
            Changed?.Invoke();
        }

        /// <summary>Remove an extension. Removing the active provider restores the built-in default.</summary>
        public void Unregister(string id)
        {
            {
                if (id == defaultId || id == ElevenLabsProvider.ProviderId)
                {
                    throw new InvalidOperationException("The built-in provider must remain registered.");
                }
                if (!providers.Remove(id))
                {
                    return;
                }
            }//Validation
            if (activeId == id)
            {
                activeId = defaultId;
            }
            Changed?.Invoke();
        }

        /// <summary>Look up a provider without changing the active selection.</summary>
        public IVoiceGenerationProvider Get(string id) => providers.TryGetValue(id, out var provider)
            ? provider : throw new ArgumentException("Unknown voice provider.", nameof(id));

        /// <summary>Select a registered provider for future calls.</summary>
        public void SetActive(string id)
        {
            {
                if (Get(id).Id == activeId)
                {
                    return;
                }
            }//Validation
            activeId = id;
            if (id == defaultId || id == ElevenLabsProvider.ProviderId)
            {
                UnityEditor.EditorPrefs.SetBool(ElevenLabsProvider.Preference, id == ElevenLabsProvider.ProviderId);
            }
            Changed?.Invoke();
        }
    }
}
