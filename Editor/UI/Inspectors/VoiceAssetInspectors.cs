using System;
using System.Linq;
using System.Threading;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kokoro.VoiceGeneration
{
    internal abstract class VoiceAssetInspector : UnityEditor.Editor
    {
        protected VisualElement Root()
        {
            var root = new VisualElement();
            root.AddToClassList("voice-asset");
            VoiceGenerationUI.AddStyles(root, VoiceGenerationUI.Common, "c748c6f5bb4a426c9334033f85787246");
            return root;
        }

        protected void Field(VisualElement parent, string property, VisualElement control)
        {
            var value = serializedObject.FindProperty(property);
            control.tooltip = value.tooltip;
            control.AddToClassList("voice-asset-field");
            ((IBindable)control).bindingPath = value.propertyPath;
            parent.Add(control);
        }

        protected Button OpenButton()
        {
            return new Button(() => VoiceGenerationWindow.OpenWith((ScriptableObject)target))
            {
                text = "Apply in Voice Generation",
                tooltip = "Copy these settings to the speech window without generating audio."
            };
        }
    }

    [CustomEditor(typeof(VoiceGenerationPresetSO))]
    internal sealed class GenerationPresetInspector : VoiceAssetInspector
    {
        public override VisualElement CreateInspectorGUI()
        {
            var root = Root();
            var timing = VoiceGenerationUI.CreateSection("Timing", true, root);
            var speed = new Slider("Speed", 0.5f, 2f) { showInputField = true };
            Field(timing, "speed", speed);
            Field(timing, "durationSeconds", new FloatField("Duration (s)"));
            Field(timing, "paragraphGapMilliseconds", new IntegerField("Paragraph gap (ms)"));
            root.TrackPropertyValue(serializedObject.FindProperty("durationSeconds"), p => speed.SetEnabled(p.floatValue <= 0));
            speed.SetEnabled(((VoiceGenerationPresetSO)target)._durationSeconds <= 0);
            var quality = VoiceGenerationUI.CreateSection("Generation settings", true, root);
            Field(quality, "seed", new IntegerField("Seed"));
            Field(quality, "steps", new IntegerField("Steps"));
            Field(quality, "guidanceScale", new FloatField("Guidance"));
            Field(quality, "denoise", new Toggle("Denoise"));
            Field(quality, "bitDepth", new EnumField("WAV bit depth", VoiceBitDepth.Pcm16));
            var eleven = VoiceGenerationUI.CreateSection("ElevenLabs", false, root);
            Field(eleven, "stability", new Slider("Stability", 0, 1) { showInputField = true });
            Field(eleven, "similarityBoost", new Slider("Similarity", 0, 1) { showInputField = true });
            Field(eleven, "style", new Slider("Style", 0, 1) { showInputField = true });
            Field(eleven, "speakerBoost", new Toggle("Speaker boost"));
            root.Add(OpenButton());
            return root;
        }
    }

    [CustomEditor(typeof(VoiceProfileSO))]
    internal sealed class VoiceProfileInspector : VoiceAssetInspector
    {
        CancellationTokenSource pending;

        public override VisualElement CreateInspectorGUI()
        {
            var root = Root();
            var voice = VoiceGenerationUI.CreateSection("Voice", true, root);
            var language = new TextField("Language");
            language.textEdition.placeholder = "Auto";
            Field(voice, "language", language);
            Field(voice, "source", new EnumField("Voice source", VoiceSource.Default));
            var server = new VisualElement();
            voice.Add(server);
            var reference = new VisualElement();
            voice.Add(reference);
            Field(reference, "referenceAudio", new ObjectField("AudioClip") { allowSceneObjects = false, objectType = typeof(AudioClip) });
            Field(reference, "referenceText", new TextField("Transcript") { multiline = true });
            var tags = new TextField("Voice tags");
            tags.textEdition.placeholder = "female, young adult, low pitch";
            Field(voice, "instructions", tags);
            Field(voice, "defaultPreset", new ObjectField("Default preset") { allowSceneObjects = false, objectType = typeof(VoiceGenerationPresetSO) });
            var info = new Label();
            info.AddToClassList("voice-asset-note");
            var list = new DropdownField("Saved voice") { tooltip = "Choose a profile from the active provider." };
            var refresh = new Button { text = "Fetch voices", tooltip = "List existing voices on the active server." };
            server.Add(info);
            server.Add(list);
            server.Add(refresh);
            VoiceInfo[] voices = Array.Empty<VoiceInfo>();
            string connection = null;
            list.SetEnabled(false);
            list.RegisterValueChangedCallback(_ =>
            {
                {
                    if (list.index < 0 || list.index >= voices.Length || connection != (VoiceGeneration.Providers.Active as IVoiceServerProvider)?.Server.Id)
                    {
                        return;
                    }
                }//Validation
                serializedObject.Update();
                serializedObject.FindProperty("providerId").stringValue = VoiceGeneration.Providers.Active.Id;
                serializedObject.FindProperty("serverId").stringValue = connection;
                serializedObject.FindProperty("profileId").stringValue = voices[list.index].Id;
                serializedObject.ApplyModifiedProperties();
            });
            void Describe()
            {
                var profile = (VoiceProfileSO)target;
                var owner = VoiceGeneration.Servers.All.FirstOrDefault(s => s.Id == profile._serverId);
                info.text = string.IsNullOrEmpty(profile._profileId) ? "No voice selected." :
                    $"{owner?.Name ?? profile._providerId ?? "Unknown provider"} · {profile._profileId}";
                int index = Array.FindIndex(voices, x => x.Id == profile._profileId && (connection ?? string.Empty) == (profile._serverId ?? string.Empty) && profile._providerId == VoiceGeneration.Providers.Active.Id);
                list.SetValueWithoutNotify(index < 0 ? "Select voice…" : list.choices[index]);
            }
            void ShowFields()
            {
                var mode = ((VoiceProfileSO)target)._source;
                server.EnableInClassList("voice-asset-hidden", mode != VoiceSource.ServerProfile);
                reference.EnableInClassList("voice-asset-hidden", mode != VoiceSource.ReferenceAudio);
                tags.EnableInClassList("voice-asset-hidden", mode != VoiceSource.VoiceDesign);
                Describe();
            }
            void ResetServer()
            {
                pending?.Cancel();
                voices = Array.Empty<VoiceInfo>();
                list.SetEnabled(false);
                Describe();
            }
            refresh.clicked += async () =>
            {
                using var operation = CancellationTokenSource.CreateLinkedTokenSource(SpeechLifetime.Token);
                pending = operation;
                refresh.SetEnabled(false);
                list.SetEnabled(false);
                try
                {
                    var provider = VoiceGeneration.Providers.Active;
                    {
                        if (provider is not IVoiceDiscoveryProvider || provider is not IVoiceServerProvider && provider is not ElevenLabsProvider)
                        {
                            throw new InvalidOperationException("This provider does not expose saved server voices.");
                        }
                        connection = (provider as IVoiceServerProvider)?.Server.Id;
                    }//Validation
                    var results = await ((IVoiceDiscoveryProvider)provider).DiscoverAsync(operation.Token);
                    operation.Token.ThrowIfCancellationRequested();
                    voices = results.Voices.ToArray();
                    list.choices = voices.Select(x => $"{x.Name} · {x.Id}").ToList();
                    list.SetEnabled(voices.Length > 0);
                    Describe();
                    if (voices.Length == 0)
                    {
                        info.text = "No saved voices on " + provider.DisplayName;
                    }
                }
                catch (Exception e)
                {
                    if (!operation.IsCancellationRequested)
                    {
                        info.text = e.Message;
                    }
                }
                finally
                {
                    if (pending == operation)
                    {
                        pending = null;
                        refresh.SetEnabled(true);
                    }
                }
            };
            root.TrackSerializedObjectValue(serializedObject, _ => ShowFields());
            root.RegisterCallback<AttachToPanelEvent>(_ =>
            {
                VoiceGeneration.Servers.Changed += ResetServer;
                VoiceGeneration.Providers.Changed += ResetServer;
            });
            root.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                VoiceGeneration.Servers.Changed -= ResetServer;
                VoiceGeneration.Providers.Changed -= ResetServer;
                pending?.Cancel();
            });
            ShowFields();
            root.Add(OpenButton());
            AddPreview(root);
            return root;
        }

        void AddPreview(VisualElement root)
        {
            var section = VoiceGenerationUI.CreateSection("Test voice", false, root);
            var text = new TextField { multiline = true, tooltip = "Test text is not stored in the asset." };
            text.textEdition.placeholder = "Enter test speech…";
            text.AddToClassList("voice-asset-test");
            var message = new Label();
            message.AddToClassList("voice-asset-note");
            var button = new Button();
            var player = new VoicePreviewElement();
            player.AddToClassList("voice-asset-hidden");
            section.Add(text);
            section.Add(button);
            section.Add(message);
            section.Add(player);
            CancellationTokenSource job = null;
            void UpdateButton()
            {
                var provider = VoiceGeneration.Providers.Active;
                var server = (provider as IVoiceServerProvider)?.Server;
                button.text = job == null ? $"Generate preview · {server?.Name ?? provider.DisplayName}" : "Cancel preview";
                button.tooltip = $"Send test text and any reference audio to {server?.BaseUri.ToString() ?? provider.DisplayName}.";
                button.SetEnabled(job != null || !string.IsNullOrWhiteSpace(text.value));
            }
            button.clicked += async () =>
            {
                if (job != null)
                {
                    job.Cancel();
                    return;
                }
                using var operation = CancellationTokenSource.CreateLinkedTokenSource(SpeechLifetime.Token);
                job = operation;
                var token = operation.Token;
                UpdateButton();
                try
                {
                    var provider = VoiceGeneration.Providers.Active;
                    var name = (provider as IVoiceServerProvider)?.Server.Name ?? provider.DisplayName;
                    var request = VoiceGeneration.CreateRequest(text.value, (VoiceProfileSO)target);
                    message.text = "Generating on " + name + "…";
                    var progress = new Progress<VoiceGenerationProgress>(value =>
                    {
                        if (job == operation && !token.IsCancellationRequested)
                        {
                            message.text = value.Percentage.HasValue ? $"Loading model · {value.Percentage:0}%" : value.Message;
                        }
                    });
                    var result = await VoiceGeneration.GenerateAsync(request, progress, token);
                    var audio = await VoiceAudio.DecodeAsync(result.AudioBytes, token);
                    token.ThrowIfCancellationRequested();
                    player.Audio = audio;
                    player.RemoveFromClassList("voice-asset-hidden");
                    message.text = name;
                }
                catch (OperationCanceledException)
                {
                    message.text = "Cancelled.";
                }
                catch (Exception e)
                {
                    message.text = e.Message;
                }
                finally
                {
                    job = null;
                    UpdateButton();
                }
            };
            text.RegisterValueChangedCallback(_ => UpdateButton());
            root.RegisterCallback<AttachToPanelEvent>(_ =>
            {
                VoiceGeneration.Servers.Changed += UpdateButton;
                VoiceGeneration.Providers.Changed += UpdateButton;
            });
            root.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                VoiceGeneration.Servers.Changed -= UpdateButton;
                VoiceGeneration.Providers.Changed -= UpdateButton;
                job?.Cancel();
            });
            UpdateButton();
        }
    }
}
