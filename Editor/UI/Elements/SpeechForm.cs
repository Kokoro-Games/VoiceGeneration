using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kokoro.VoiceGeneration
{
    internal sealed partial class SpeechForm : VisualElement
    {
        const string Default = "Default";
        const string Profile = "Server profile";
        const string Reference = "Reference audio";
        const string Design = "Voice design";
        readonly DropdownField model = new DropdownField("Model");
        readonly Slider stability = new Slider("Stability", 0, 1) { value = 0.5f, showInputField = true };
        readonly Slider similarity = new Slider("Similarity", 0, 1) { value = 0.75f, showInputField = true };
        readonly Slider styleAmount = new Slider("Style", 0, 1) { showInputField = true };
        readonly Toggle speakerBoost = new Toggle("Speaker boost") { value = true };
        readonly Toggle allowClone = new Toggle("I have permission to clone this voice");
        readonly DropdownField source = new DropdownField("Voice source");
        readonly VisualElement voiceRow = Row();
        internal readonly Button RefreshVoices = new Button { text = "Refresh", tooltip = "Reload available voices." };
        readonly DropdownField profiles = new DropdownField("Profile");
        readonly TextField language = new TextField("Language");
        readonly DropdownField languages = new DropdownField();
        readonly VisualElement reference = new VisualElement();
        readonly ObjectField clip = new ObjectField("AudioClip") { objectType = typeof(AudioClip), allowSceneObjects = false };
        readonly TextField transcript = new TextField("Transcript") { multiline = true };
        readonly Label filename = new Label();
        readonly TextField instructions = new TextField("Voice tags");
        readonly DropdownField tags = new DropdownField();
        readonly Slider speed = new Slider("Speed", 0.5f, 2f) { value = 1, showInputField = true };
        readonly IntegerField seed = new IntegerField("Seed") { value = -1 };
        readonly FloatField duration = new FloatField("Duration (s)");
        readonly IntegerField steps = new IntegerField("Steps");
        readonly FloatField guidance = new FloatField("Guidance") { value = 2 };
        readonly Toggle denoise = new Toggle("Denoise") { value = true };
        readonly IntegerField gap = new IntegerField("Paragraph gap (ms)");
        readonly DropdownField bits = new DropdownField("WAV bit depth", new List<string> { "16", "24", "32" }, 0);
        readonly HelpBox notice = new HelpBox("", HelpBoxMessageType.Warning);
        readonly Dictionary<string, string> ids = new Dictionary<string, string>();
        List<string> names = new List<string>();
        string external;
        string origin;
        string serverName;
        string providerId;
        VoiceProviderCapabilities capabilities = new VoiceProviderCapabilities();
        readonly VisualElement languageRow;
        readonly Foldout advanced;
        bool remote;
        double? limit;
        internal readonly TextField Speech = new TextField { multiline = true, name = "speech-text" };
        internal readonly Toggle StripRichText = new Toggle
        {
            text = "Strip rich text",
            value = true,
            tooltip = "Remove Unity and TextMeshPro formatting for speech. Keep expressions like [sigh] and convert <br> to a line break."
        };
        internal event Action Changed;

        internal SpeechForm(string initialLanguage)
        {
            AddAssetControls();
            var voice = VoiceGenerationUI.CreateSection("Voice", true, this);
            Field(voice, model, "Select the ElevenLabs model for this project.");
            model.RegisterValueChangedCallback(e =>
            {
                if (capabilities.ModelLanguages?.ContainsKey(e.newValue) == true)
                {
                    EditorPrefs.SetString(ElevenLabsProvider.Preference + ".model", e.newValue);
                    SelectModel(e.newValue);
                }
            });
            var row = Row();
            languageRow = row;
            language.value = initialLanguage ?? "";
            language.textEdition.placeholder = "Auto";
            language.AddToClassList("speech-grow");
            Field(row, language, "Type a language name to filter the list. Leave blank for automatic detection.");
            languages.tooltip = "Choose a language from the filtered server list.";
            languages.AddToClassList("speech-picker");
            row.Add(languages);
            voice.Add(row);
            language.RegisterValueChangedCallback(_ => FilterLanguages());
            languages.RegisterValueChangedCallback(e =>
            {
                language.value = e.newValue == "Auto" ? "" : e.newValue;
                FilterLanguages();
            });
            Field(voice, source, "Use the default voice, a saved profile, a reference recording or voice design tags.");
            Field(voiceRow, profiles, "Saved voice on the selected server.");
            profiles.AddToClassList("speech-grow");
            voiceRow.Add(RefreshVoices);
            voice.Add(voiceRow);
            Field(voice, instructions, "Comma-separated voice design tags, for example female, young adult, low pitch.");
            instructions.textEdition.placeholder = "female, young adult, low pitch";
            var files = Row();
            Field(reference, clip, "Drop a readable AudioClip here or browse for a WAV file.");
            files.AddToClassList("speech-files");
            files.Add(new Button(Browse) { text = "Browse WAV…", tooltip = "Choose a WAV outside the project." });
            files.Add(new Button(() => SetFile(null)) { text = "Clear", tooltip = "Remove the reference recording." });
            reference.Add(files);
            filename.AddToClassList("speech-note");
            reference.Add(filename);
            SetFile(null);
            Field(reference, transcript, "Optional transcript of the original recording.");
            reference.Add(allowClone);
            allowClone.RegisterValueChangedCallback(_ => Changed?.Invoke());
            clip.RegisterValueChangedCallback(_ => SetFile(null, false));
            voice.Add(reference);
            Field(voice, speed, "Speech rate. 1 is normal speed. A target duration overrides speed.");
            Field(voice, stability, "Higher stability reduces variation.");
            Field(voice, similarity, "How closely to match the voice.");
            Field(voice, styleAmount, "Exaggerate speaking style.");
            Field(voice, speakerBoost, "Increase speaker similarity.");
            voice.Add(notice);
            source.RegisterValueChangedCallback(_ => ShowMode());

            advanced = VoiceGenerationUI.CreateSection("Advanced settings", false, this);
            Field(advanced, seed, "Use -1 for the server default, or a fixed non-negative seed for repeatable takes.");
            Field(advanced, duration, "Set a target duration in seconds. Zero uses the speed setting.");
            duration.RegisterValueChangedCallback(e => speed.SetEnabled(!capabilities.SupportsAdvancedSettings || e.newValue == 0));
            Field(advanced, steps, "Number of synthesis steps. Zero uses the server default.");
            Field(advanced, guidance, "Guidance scale for speech synthesis.");
            Field(advanced, gap, "Pause between paragraphs, from 0 to 5000 milliseconds.");
            Field(advanced, denoise, "Apply server denoising.");
            Field(advanced, bits, "Bit depth requested for the output WAV.");

            var text = VoiceGenerationUI.CreateSection("Speech", true, this);
            Speech.AddToClassList("speech-input");
            Speech.tooltip = "Text sent to the selected speech provider when you generate.";
            Speech.textEdition.placeholder = "Enter text to generate speech…";
            text.Add(Speech);
            text.Add(StripRichText);
            StripRichText.RegisterValueChangedCallback(_ => Changed?.Invoke());
            tags.tooltip = "Insert an engine-supported expression at the cursor.";
            tags.AddToClassList("speech-tags");
            tags.RegisterValueChangedCallback(e =>
            {
                int start = Mathf.Clamp(Math.Min(Speech.cursorIndex, Speech.selectIndex), 0, Speech.value.Length);
                int end = Mathf.Clamp(Math.Max(Speech.cursorIndex, Speech.selectIndex), start, Speech.value.Length);
                string insert = e.newValue + " ";
                Speech.value = Speech.value.Remove(start, end - start).Insert(start, insert);
                tags.SetValueWithoutNotify("Insert expression…");
                Speech.Focus();
                Speech.SelectRange(start + insert.Length, start + insert.Length);
            });
            text.Add(tags);

            RegisterCallback<ChangeEvent<string>>(_ => Changed?.Invoke());
            RegisterCallback<ChangeEvent<int>>(_ => Changed?.Invoke());
            RegisterCallback<ChangeEvent<float>>(_ => Changed?.Invoke());
            source.SetValueWithoutNotify(Default);
            ShowMode();
            FilterLanguages();
        }

        static VisualElement Row()
        {
            var row = new VisualElement();
            row.AddToClassList("speech-row");
            return row;
        }

        static void Field<T>(VisualElement parent, BaseField<T> field, string hint)
        {
            field.labelElement.tooltip = hint;
            field.tooltip = hint;
            field.AddToClassList("speech-field");
            parent.Add(field);
        }

        void Browse()
        {
            string file = EditorUtility.OpenFilePanel("Reference WAV", "", "wav");
            if (!string.IsNullOrEmpty(file))
            {
                SetFile(file);
            }
        }

        void SetFile(string file, bool clearClip = true)
        {
            if (clearClip)
            {
                clip.SetValueWithoutNotify(null);
            }
            allowClone.SetValueWithoutNotify(false);
            external = file;
            filename.text = Path.GetFileName(file) ?? "";
            filename.tooltip = file ?? "";
            filename.EnableInClassList("speech-hidden", file == null);
            Changed?.Invoke();
        }

        void FilterLanguages()
        {
            string query = language.value.Trim();
            var matches = names.Where(x => x.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            languages.choices = new List<string> { "Auto" }.Concat(matches).ToList();
            languages.SetValueWithoutNotify(query.Length == 0 ? "Choose…" : $"{matches.Count} matches");
        }

        internal void ClearDestination()
        {
            remote = false;
            serverName = null;
            ShowMode();
        }

        void SelectModel(string id)
        {
            capabilities.Engine = id;
            capabilities.Languages = capabilities.ModelLanguages[id];
            names = capabilities.Languages.Distinct().OrderBy(x => x).ToList();
            language.SetValueWithoutNotify("");
            FilterLanguages();
            bool v3 = id == "eleven_v3";
            similarity.EnableInClassList("speech-hidden", v3);
            styleAmount.EnableInClassList("speech-hidden", v3);
            speakerBoost.EnableInClassList("speech-hidden", v3);
            stability.pageSize = v3 ? 0.5f : 0.01f;
        }

        internal void Configure(IVoiceGenerationProvider provider, VoiceProviderCapabilities engine)
        {
            capabilities = engine;
            bool eleven = provider is ElevenLabsProvider && engine.ModelLanguages != null;
            if (providerId != provider.Id && (eleven || providerId == ElevenLabsProvider.ProviderId))
            {
                language.SetValueWithoutNotify("");
            }
            providerId = provider.Id;
            model.EnableInClassList("speech-hidden", !eleven);
            allowClone.SetValueWithoutNotify(false);
            allowClone.EnableInClassList("speech-hidden", !eleven);
            transcript.EnableInClassList("speech-hidden", eleven);
            profiles.label = eleven ? "Voice" : "Profile";
            profiles.tooltip = eleven ? "Select an ElevenLabs account voice." : "Saved voice on the selected server.";
            stability.pageSize = engine.Engine == "eleven_v3" ? 0.5f : 0.01f;
            speed.lowValue = eleven ? 0.7f : 0.5f;
            speed.highValue = eleven ? 1.2f : 2f;
            stability.EnableInClassList("speech-hidden", !eleven);
            similarity.EnableInClassList("speech-hidden", !eleven || engine.Engine == "eleven_v3");
            styleAmount.EnableInClassList("speech-hidden", !eleven || engine.Engine == "eleven_v3");
            speakerBoost.EnableInClassList("speech-hidden", !eleven || engine.Engine == "eleven_v3");
            if (eleven)
            {
                model.choices = engine.ModelLanguages.Keys.ToList();
                model.SetValueWithoutNotify(engine.Engine);
            }
            var server = (provider as IVoiceServerProvider)?.Server;
            var voices = engine.Voices;
            string previous = source.value;
            string key = provider.Id + "|" + server?.Id + "|" + server?.BaseUri;
            string profile = origin == key && ids.TryGetValue(profiles.value ?? "", out var current) ? current : null;
            origin = key;
            configuredServer = server?.Id;
            remote = server == null || !server.BaseUri.IsLoopback;
            serverName = server?.Name ?? provider.DisplayName;
            localPreset.parent.EnableInClassList("speech-hidden", !engine.SupportsSpeed && !engine.SupportsAdvancedSettings);
            speed.EnableInClassList("speech-hidden", !engine.SupportsSpeed);
            speed.SetEnabled(!engine.SupportsAdvancedSettings || duration.value == 0);
            advanced.parent.EnableInClassList("speech-hidden", !engine.SupportsAdvancedSettings);
            languageRow.EnableInClassList("speech-hidden", engine.Languages.Count == 0);
            limit = engine.MaxReferenceSeconds;
            names = engine.Languages?.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().OrderBy(x => x).ToList() ?? new List<string>();
            FilterLanguages();
            ids.Clear();
            foreach (var voice in voices)
            {
                string name = string.IsNullOrWhiteSpace(voice.Name) ? voice.Id : voice.Name;
                if (ids.ContainsKey(name))
                {
                    name += " · " + voice.Id;
                }
                ids[name] = voice.Id;
            }
            profiles.choices = ids.Keys.ToList();
            profiles.SetValueWithoutNotify(ids.FirstOrDefault(x => x.Value == profile).Key ?? "Select profile…");
            var modes = eleven ? new List<string> { Profile } : new List<string> { Default };
            if (server != null && ids.Count > 0)
            {
                modes.Add(Profile);
            }
            if (engine.SupportsCloning == true)
            {
                modes.Add(Reference);
            }
            if (engine.SupportsDesign == true)
            {
                modes.Add(Design);
            }
            source.choices = modes;
            source.SetValueWithoutNotify(modes.Contains(previous) ? previous : modes[0]);
            tags.choices = engine.ReactionTags?.ToList() ?? new List<string>();
            tags.SetValueWithoutNotify("Insert expression…");
            tags.EnableInClassList("speech-hidden", tags.choices.Count == 0);
            ShowMode();
        }

        void ShowMode()
        {
            voiceRow.EnableInClassList("speech-hidden", source.value != Profile);
            instructions.EnableInClassList("speech-hidden", source.value != Design);
            reference.EnableInClassList("speech-hidden", source.value != Reference);
            notice.EnableInClassList("speech-hidden", !remote);
            if (!remote)
            {
                notice.text = string.Empty;
                return;
            }
            if (providerId == ElevenLabsProvider.ProviderId && source.value == Reference)
            {
                notice.text = "Generate sends text to ElevenLabs and uploads the recording to save a voice in your account if no matching clone exists. This uses a voice slot.";
                return;
            }
            notice.text = source.value == Reference
                ? $"Text and reference audio will be uploaded to {serverName}."
                : $"Text will be sent to {serverName}.";
        }

        string SelectedLanguage => names.FirstOrDefault(x => string.Equals(x, language.value.Trim(), StringComparison.OrdinalIgnoreCase));

        internal string ValidationError(bool requireText = true)
        {
            {
                if (names.Count > 0 && !string.IsNullOrWhiteSpace(language.value) && SelectedLanguage == null)
                {
                    return "Choose a matching language or clear the field for Auto.";
                }
                if (source.value == Profile && !ids.ContainsKey(profiles.value ?? ""))
                {
                    return "Select a voice.";
                }
                if (source.value == Reference && clip.value == null && external == null)
                {
                    return "Choose a reference recording.";
                }
                if (requireText && source.value == Reference && providerId == ElevenLabsProvider.ProviderId && !allowClone.value)
                {
                    return "Confirm permission to clone this recording.";
                }
                if (source.value == Reference && clip.value is AudioClip audio && audio.length > limit)
                {
                    return $"Choose a reference of {limit:0.#} seconds or less.";
                }
                if (source.value == Design && string.IsNullOrWhiteSpace(instructions.value))
                {
                    return "Enter voice design tags.";
                }
                if (capabilities.SupportsAdvancedSettings && (seed.value < -1 || duration.value < 0 || steps.value < 0 || gap.value is < 0 or > 5000))
                {
                    return "Check seed, duration, steps and paragraph gap in Advanced settings.";
                }
                if (requireText && string.IsNullOrWhiteSpace(StripRichText.value ? SpeechMarkup.Strip(Speech.value) : Speech.value))
                {
                    return "Enter speech text.";
                }
            }//Validation
            return null;
        }

        VoiceGenerationRequest CurrentSettings()
        {
            var request = new VoiceGenerationRequest
            {
                Text = Speech.value,
                StripRichText = this.StripRichText.value,
                Engine = capabilities.Engine,
                ProviderId = source.value == Profile ? providerId : null,
                Language = SelectedLanguage,
                ProfileId = source.value == Profile && ids.TryGetValue(profiles.value ?? "", out var id) ? id : null,
                ServerId = source.value == Profile ? configuredServer : null,
                Instructions = source.value == Design ? instructions.value.Trim() : null,
                Speed = capabilities.SupportsSpeed && (!capabilities.SupportsAdvancedSettings || duration.value == 0) ? speed.value : null
            };
            if (providerId == ElevenLabsProvider.ProviderId)
            {
                request.Stability = stability.value;
                request.SimilarityBoost = similarity.value;
                request.Style = styleAmount.value;
                request.SpeakerBoost = speakerBoost.value;
            }
            if (capabilities.SupportsAdvancedSettings)
            {
                request.DurationSeconds = duration.value > 0 ? duration.value : null;
                request.Seed = seed.value >= 0 ? seed.value : null;
                request.Steps = steps.value > 0 ? steps.value : null;
                request.ParagraphGapMilliseconds = gap.value;
                request.GuidanceScale = guidance.value;
                request.Denoise = denoise.value;
                request.WavBits = int.Parse(bits.value);
            }
            if (source.value == Reference)
            {
                request.ReferenceAudio = clip.value as AudioClip;
                if (providerId == ElevenLabsProvider.ProviderId)
                {
                    request.ProviderId = providerId;
                    request.AllowElevenLabsCloning = allowClone.value;
                }
                else
                {
                    request.ReferenceText = transcript.value;
                }
            }
            return request;
        }

        internal async Task<VoiceGenerationRequest> SnapshotAsync(CancellationToken token)
        {
            var request = CurrentSettings();
            if (source.value == Reference && external != null)
            {
                request.ReferenceWav = await File.ReadAllBytesAsync(external, token);
                if (WaveData.Inspect(request.ReferenceWav).duration > limit)
                {
                    throw new ArgumentException($"Choose a reference of {limit:0.#} seconds or less.");
                }
            }
            return request;
        }
    }
}
