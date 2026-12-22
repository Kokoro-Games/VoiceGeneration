using System;
using System.Linq;
using System.Threading;
using UnityEditor;
using UnityEngine.UIElements;

namespace Kokoro.VoiceGeneration
{
    internal static class ElevenLabsSettingsView
    {
        internal static VisualElement Create()
        {
            var root = new VisualElement();
            root.AddToClassList("voice-settings");
            var provider = (ElevenLabsProvider)VoiceGeneration.Providers.Get(ElevenLabsProvider.ProviderId);
            var key = new TextField("API key") { isPasswordField = true };
            var status = new Label();
            var models = new DropdownField("Default model");
            models.SetValueWithoutNotify(provider.DefaultEngine);
            models.RegisterValueChangedCallback(e =>
            {
                EditorPrefs.SetString(ElevenLabsProvider.Preference + ".model", e.newValue);
                VoiceGeneration.Providers.RefreshActive();
            });
            void Describe()
            {
                try
                {
                    status.text = ElevenLabsCredentials.Local.Read() != null ? "Local key configured." :
                        string.IsNullOrWhiteSpace(ElevenLabsProvider.ApiKey) ? "No key configured." : "Using ELEVENLABS_API_KEY.";
                }
                catch (VoiceGenerationException ex)
                {
                    status.text = ex.Message;
                }
            }
            Describe();
#if UNITY_EDITOR_WIN
            root.Add(new Label("After a successful test, Windows Credential Manager saves the key for this project."));
            const string clearLabel = "Remove saved key";
#else
            root.Add(new Label("Set ELEVENLABS_API_KEY for persistent access."));
            const string clearLabel = "Clear session key";
#endif
            root.Add(key);
            var test = new Button { text = "Apply key and test connection" };
            CancellationTokenSource pending = null;
            bool active = false;
            void SelectionChanged()
            {
                bool selected = VoiceGeneration.Providers.Active == provider;
                {
                    if (selected == active)
                    {
                        return;
                    }
                }//Validation
                active = selected;
                pending?.Cancel();
                if (active)
                {
                    Load(true);
                }
            }
            root.RegisterCallback<AttachToPanelEvent>(_ =>
            {
                VoiceGeneration.Providers.Changed += SelectionChanged;
                SelectionChanged();
            });
            root.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                VoiceGeneration.Providers.Changed -= SelectionChanged;
                active = false;
                pending?.Cancel();
            });
            test.clicked += () => Load(false);
            async void Load(bool automatic)
            {
                using var operation = CancellationTokenSource.CreateLinkedTokenSource(SpeechLifetime.Token);
                pending = operation;
                test.SetEnabled(false);
                models.SetEnabled(false);
                var candidate = automatic ? "" : key.value.Trim();
                if (!automatic)
                {
                    key.SetValueWithoutNotify("");
                }
                try
                {
                    string credential = candidate.Length == 0 ? ElevenLabsProvider.ApiKey : candidate;
                    {
                        if (automatic && string.IsNullOrWhiteSpace(credential))
                        {
                            Describe();
                            return;
                        }
                    }//Validation
                    status.text = automatic ? "Loading models..." : "Checking voices and models...";
                    var result = await new ElevenLabsProvider(key: () => credential).DiscoverAsync(automatic, operation.Token);
                    operation.Token.ThrowIfCancellationRequested();
                    if (root.panel == null || VoiceGeneration.Providers.Active != provider)
                    {
                        return;
                    }
                    if (candidate.Length > 0)
                    {
                        ElevenLabsCredentials.Local.Save(candidate);
                    }
                    models.choices = result.ModelLanguages.Keys.ToList();
                    models.SetValueWithoutNotify(result.Engine);
                    if (automatic)
                    {
                        status.text = $"Loaded {models.choices.Count} models.";
                        return;
                    }
                    EditorPrefs.SetString(ElevenLabsProvider.Preference + ".model", result.Engine);
                    status.text = $"Connected. {result.Voices.Count} voices, {models.choices.Count} models.";
                    VoiceGeneration.Providers.RefreshActive();
                }
                catch (VoiceGenerationException ex)
                {
                    if (!operation.IsCancellationRequested)
                    {
                        status.text = ex.Message;
                    }
                }
                catch (OperationCanceledException) when (operation.IsCancellationRequested)
                {
                }
                finally
                {
                    if (pending == operation)
                    {
                        pending = null;
                        test.SetEnabled(true);
                        models.SetEnabled(models.choices.Count > 0);
                    }
                }
            }
            root.Add(test);
            root.Add(new Button(() =>
            {
                if (!test.enabledSelf)
                {
                    return;
                }
                try
                {
                    ElevenLabsCredentials.Local.Clear();
                    models.choices = new System.Collections.Generic.List<string>();
                    models.SetEnabled(false);
                }
                catch (VoiceGenerationException ex)
                {
                    status.text = ex.Message;
                    return;
                }
                key.SetValueWithoutNotify("");
                Describe();
                VoiceGeneration.Providers.RefreshActive();
            }) { text = clearLabel });
            root.Add(status);
            root.Add(models);
            return root;
        }
    }
}
