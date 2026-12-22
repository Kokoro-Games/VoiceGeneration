using System;
using System.IO;
using System.Linq;
using System.Threading;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kokoro.VoiceGeneration
{
    /// <summary>Editor window for speech authoring, preview and WAV import.</summary>
    public sealed class VoiceGenerationWindow : EditorWindow
    {
        VoiceServerRegistry Registry => VoiceGeneration.Servers;
        DropdownField server;
        DropdownField providerSelector;
        Tab monitoring;
        Label connection;
        Button refresh;
        SpeechForm form;
        ModelPanel models;
        Button generate;
        Button cancel;
        Label status;
        Foldout generationSection;
        ProgressBar modelProgress;
        VisualElement activity;
        HelpBox generationError;
        GenerationLog log;
        Label metadata;
        Label saved;
        HelpBox problem;
        VoicePreviewElement preview;
        Foldout output;
        VisualElement saveActions;
        Button replace;
        Button ping;
        CancellationTokenSource lifetime;
        CancellationTokenSource discovery;
        CancellationTokenSource job;
        VoiceGenerationResult take;
        AudioClip lastSaved;
        bool ready;
        bool writing;
        bool confirm;
        string draft;
        bool stripRichText = true;
        ScriptableObject queuedAsset;
        TabView workspace;
        Tab generation;

        internal static void OpenWith(ScriptableObject asset)
        {
            Open();
            var window = GetWindow<VoiceGenerationWindow>();
            if (window.workspace != null)
            {
                window.workspace.activeTab = window.generation;
            }
            window.queuedAsset = asset;
            window.ApplyQueuedAsset();
        }

        void ApplyQueuedAsset()
        {
            {
                if (queuedAsset == null || form == null || (!ready && queuedAsset is VoiceProfileSO))
                {
                    return;
                }
            }//Validation
            var asset = queuedAsset;
            queuedAsset = null;
            try
            {
                if (asset is VoiceProfileSO profile)
                {
                    form.ApplyProfile(profile);
                }
                else if (asset is VoiceGenerationPresetSO preset)
                {
                    form.ApplyPreset(preset);
                }
                ValidateForm();
            }
            catch (Exception e)
            {
                problem.text = e.Message;
                problem.RemoveFromClassList("speech-hidden");
            }
        }

        /// <summary>Open or focus the speech authoring window.</summary>
        [MenuItem("Kokoro/Audio/Voice Generation")]
        public static void Open()
        {
            var window = GetWindow<VoiceGenerationWindow>();
            window.titleContent = new GUIContent("Voice Generation");
            window.minSize = new Vector2(370, 375);
            window.Show();
        }

        /// <summary>Build the authoring controls when Unity creates the visual tree.</summary>
        public void CreateGUI()
        {
            Disconnect();
            lifetime = new CancellationTokenSource();
            var root = rootVisualElement;
            root.Clear();
            root.AddToClassList("speech-window");
            VoiceGenerationUI.AddStyles(root, VoiceGenerationUI.Common, VoiceGenerationUI.Settings, VoiceGenerationUI.Window);

            var toolbar = new Toolbar();
            var library = new ToolbarToggle { text = "Library", tooltip = "Show project voice profiles and presets." };
            toolbar.Add(library);
            providerSelector = new DropdownField { tooltip = "Speech provider for new requests." };
            providerSelector.RegisterValueChangedCallback(_ =>
            {
                if (providerSelector.index >= 0)
                {
                    VoiceGeneration.Providers.SetActive(VoiceGeneration.Providers.All[providerSelector.index].Id);
                }
            });
            toolbar.Add(providerSelector);
            server = new DropdownField { name = "speech-server", tooltip = "Active server for new requests." };
            server.AddToClassList("speech-grow");
            server.RegisterValueChangedCallback(e => Registry.SetActive(Registry.All.First(x => x.Name == e.newValue).Id));
            toolbar.Add(server);
            connection = new Label();
            toolbar.Add(connection);
            refresh = new ToolbarButton(Discover) { text = "Refresh", tooltip = "Refresh server voices, languages and model availability." };
            toolbar.Add(refresh);
            toolbar.Add(new ToolbarButton(() => SettingsService.OpenProjectSettings("Project/Kokoro/Voice Generation"))
            {
                text = "Settings",
                tooltip = "Manage server connections and shared project defaults."
            });
            root.Add(toolbar);
            workspace = new TabView { name = "voice-workspace" };
            generation = new Tab("Generation");
            monitoring = new Tab("Monitoring");
            var scroll = new ScrollView();
            scroll.AddToClassList("speech-scroll");
            var monitorScroll = new ScrollView();
            monitorScroll.AddToClassList("speech-scroll");
            generation.Add(scroll);
            monitoring.Add(monitorScroll);
            workspace.Add(generation);
            workspace.Add(monitoring);
            workspace.activeTab = generation;
            var split = new TwoPaneSplitView(0, 205, TwoPaneSplitViewOrientation.Horizontal)
            {
                viewDataKey = "VoiceGeneration.AssetLibrary"
            };
            split.AddToClassList("voice-library-split");
            bool compact = position.width < 570;
            bool showLibrary = EditorPrefs.GetBool("Kokoro.VoiceGeneration.ShowLibrary", true);
            var tree = new VoiceAssetTree(asset =>
            {
                workspace.activeTab = generation;
                queuedAsset = asset;
                ApplyQueuedAsset();
                if (compact)
                {
                    library.value = false;
                }
            });
            split.Add(tree);
            split.Add(workspace);
            root.Add(split);
            void UpdateMonitoring()
            {
                models?.SetWorkspaceVisible(workspace.activeTab == monitoring && !(compact && library.value));
            }
            workspace.activeTabChanged += (_, selected) =>
            {
                UpdateMonitoring();
                if (selected == generation)
                {
                    RetryDiscovery();
                }
            };
            void UpdateLibrary()
            {
                split.UnCollapse();
                if (!library.value || compact)
                {
                    split.CollapseChild(library.value ? 1 : 0);
                }
                UpdateMonitoring();
            }
            library.SetValueWithoutNotify(showLibrary && !compact);
            library.RegisterValueChangedCallback(e =>
            {
                if (!compact)
                {
                    showLibrary = e.newValue;
                    EditorPrefs.SetBool("Kokoro.VoiceGeneration.ShowLibrary", showLibrary);
                }
                UpdateLibrary();
            });
            split.RegisterCallback<GeometryChangedEvent>(e =>
            {
                bool narrow = e.newRect.width < 570;
                if (narrow != compact)
                {
                    compact = narrow;
                    library.SetValueWithoutNotify(!compact && showLibrary);
                    UpdateLibrary();
                }
            });
            split.schedule.Execute(UpdateLibrary);
            problem = new HelpBox("", HelpBoxMessageType.Warning);
            scroll.Add(problem);
            string language = "";
            try
            {
                language = VoiceProjectSettings.Load().DefaultLanguage;
            }
            catch (Exception)
            {
                Debug.LogWarning("Voice Generation could not read the preferred language. Using Auto.");
            }
            form = new SpeechForm(language);
            form.RefreshVoices.clicked += () => Discover(false);
            form.Speech.value = draft ?? "";
            form.StripRichText.SetValueWithoutNotify(stripRichText);
            form.StripRichText.RegisterValueChangedCallback(e => stripRichText = e.newValue);
            form.Speech.RegisterValueChangedCallback(e => draft = e.newValue);
            form.Changed += ValidateForm;
            scroll.Add(form);

            output = VoiceGenerationUI.CreateSection("Preview", true, scroll);
            metadata = new Label();
            metadata.AddToClassList("speech-note");
            output.Add(metadata);
            preview = new VoicePreviewElement();
            output.Add(preview);
            saveActions = new VisualElement();
            saveActions.AddToClassList("speech-files");
            output.Add(saveActions);
            ping = new Button(() => EditorGUIUtility.PingObject(lastSaved)) { text = "Ping", tooltip = "Locate the saved clip in the Project window." };
            replace = new Button(Replace) { text = "Replace", tooltip = "Replace the last saved clip and preserve its GUID." };
            saveActions.Add(ping);
            saveActions.Add(replace);
            saveActions.Add(new Button(() => Save(false, true)) { text = "Export WAV…", tooltip = "Write a new WAV outside this Unity project." });
            saveActions.Add(new Button(() => Save(false, false)) { text = "Save AudioClip…", tooltip = "Create a new WAV asset under Assets/." });
            saved = new Label();
            saved.AddToClassList("speech-note");
            output.Add(saved);
            output.parent.AddToClassList("speech-hidden");
            CreateGenerationControls(scroll);
            var section = VoiceGenerationUI.CreateSection("GPU and models", true, monitorScroll, "Monitoring.GPU");
            models = new ModelPanel(section, () => VoiceGeneration.Providers.Active);
            models.ConnectionConfirmed += RetryDiscovery;
            section.Add(models);
            UpdateMonitoring();
            Registry.Changed += Discover;
            VoiceGeneration.Providers.Changed += Discover;
            Discover();
        }

        void CreateGenerationControls(ScrollView scroll)
        {
            generationSection = VoiceGenerationUI.CreateSection("Generation", true, scroll);
            var actions = new VisualElement();
            actions.AddToClassList("speech-row");
            actions.AddToClassList("speech-actions");
            status = new Label();
            status.AddToClassList("speech-grow");
            actions.Add(status);
            cancel = new Button(() => job?.Cancel()) { text = "Cancel", tooltip = "Stop waiting. Server inference may continue." };
            actions.Add(cancel);
            generate = new Button(Generate) { name = "generate-speech", text = "Generate Speech" };
            actions.Add(generate);
            generationSection.Add(actions);
            modelProgress = new ProgressBar { highValue = 100, tooltip = "Progress for the current generation stage." };
            modelProgress.AddToClassList("speech-hidden");
            generationSection.Add(modelProgress);
            activity = new VisualElement();
            activity.AddToClassList("generation-activity");
            activity.AddToClassList("speech-hidden");
            activity.Add(new VisualElement());
            generationSection.Add(activity);
            generationError = new HelpBox("", HelpBoxMessageType.Error);
            generationError.AddToClassList("speech-hidden");
            generationSection.Add(generationError);
            log = new GenerationLog(generationSection);
            form.Speech.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.actionKey && e.keyCode is KeyCode.Return or KeyCode.KeypadEnter)
                {
                    e.StopImmediatePropagation();
                    Generate();
                }
            }, TrickleDown.TrickleDown);
        }

        void OnDisable() => Disconnect();

        void Disconnect()
        {
            if (lifetime == null)
            {
                return;
            }
            Registry.Changed -= Discover;
            VoiceGeneration.Providers.Changed -= Discover;
            models?.Stop();
            lifetime.Cancel();
            lifetime.Dispose();
            lifetime = null;
            job = null;
            discovery = null;
            writing = false;
            take = null;
            lastSaved = null;
            confirm = false;
        }

        void OnFocus() => RetryDiscovery();

        void RetryDiscovery()
        {
            {
                if (ready || lifetime == null || models == null || discovery != null)
                {
                    return;
                }
            }//Validation
            Discover(false);
        }

        void Discover() => Discover(true);

        async void Discover(bool refreshMonitoring)
        {
            discovery?.Cancel();
            using var operation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            discovery = operation;
            var token = operation.Token;
            var providers = VoiceGeneration.Providers;
            var provider = providers.Active;
            var endpoint = (provider as IVoiceServerProvider)?.Server;
            providerSelector.choices = providers.All.Select(x => x.DisplayName).ToList();
            providerSelector.SetValueWithoutNotify(provider.DisplayName);
            providerSelector.EnableInClassList("speech-hidden", providers.All.Count == 1);
            server.EnableInClassList("speech-hidden", endpoint == null);
            server.choices = Registry.All.Select(x => x.Name).ToList();
            server.SetValueWithoutNotify(endpoint?.Name ?? "");
            bool canMonitor = provider is IVoiceModelService or IVoiceMonitoringProvider;
            if (!canMonitor && monitoring.parent != null)
            {
                workspace.activeTab = generation;
                workspace.Remove(monitoring);
            }
            else if (canMonitor && monitoring.parent == null)
            {
                workspace.Add(monitoring);
            }
            connection.text = "Connecting…";
            connection.tooltip = endpoint?.BaseUri.ToString() ?? provider.DisplayName;
            ready = false;
            form.ClearDestination();
            refresh.SetEnabled(false);
            form.RefreshVoices.SetEnabled(false);
            problem.AddToClassList("speech-hidden");
            if (refreshMonitoring)
            {
                models.Refresh();
            }
            ValidateForm();
            try
            {
                var capabilities = provider is IVoiceDiscoveryProvider discoveryProvider
                    ? await discoveryProvider.DiscoverAsync(token)
                    : new VoiceProviderCapabilities();
                token.ThrowIfCancellationRequested();
                form.Configure(provider, capabilities);
                problem.text = string.Empty;
                connection.text = "● " + (capabilities.Status ?? provider.DisplayName);
                connection.tooltip = capabilities.Details ?? provider.DisplayName;
                ready = true;
                ApplyQueuedAsset();
            }
            catch (Exception e)
            {
                if (!token.IsCancellationRequested)
                {
                    connection.text = "Unavailable";
                    problem.text = e.Message;
                    problem.RemoveFromClassList("speech-hidden");
                }
            }
            finally
            {
                if (discovery == operation)
                {
                    discovery = null;
                    refresh.SetEnabled(true);
                    form.RefreshVoices.SetEnabled(true);
                    ValidateForm();
                }
            }
        }

        void ValidateForm()
        {
            string reason = !ready ? "Waiting for an available server." : form.ValidationError();
            generate.SetEnabled(reason == null && job == null && !writing);
            generate.tooltip = reason ?? "Generate a new take (Ctrl+Enter or Cmd+Enter).";
            generate.EnableInClassList("speech-hidden", job != null);
            cancel.EnableInClassList("speech-hidden", job == null);
            if (job == null)
            {
                status.text = writing ? "Saving…" : reason ?? "Ready";
                status.tooltip = status.text;
            }
        }

        async void Generate()
        {
            {
                if (!ready || job != null || writing || form.ValidationError() != null)
                {
                    return;
                }
            }//Validation
            using var operation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            job = operation;
            var token = operation.Token;
            var provider = VoiceGeneration.Providers.Active;
            var endpoint = (provider as IVoiceServerProvider)?.Server;
            var sourceName = endpoint?.Name ?? provider.DisplayName;
            string outcome = null;
            string stage = "Preparing request…";
            var timer = System.Diagnostics.Stopwatch.StartNew();
            void UpdateElapsed()
            {
                status.text = $"{stage}  {timer.Elapsed.TotalSeconds:0.0} s";
                status.tooltip = status.text;
            }
            generationSection.value = true;
            generationError.AddToClassList("speech-hidden");
            activity.RemoveFromClassList("speech-hidden");
            var pulse = activity[0].schedule.Execute(() => activity[0].ToggleInClassList("generation-moving")).Every(900);
            var elapsed = status.schedule.Execute(UpdateElapsed).Every(100);
            UpdateElapsed();
            log.Write("Generation started");
            saveActions.SetEnabled(false);
            ValidateForm();
            try
            {
                var request = await form.SnapshotAsync(token);
                token.ThrowIfCancellationRequested();
                string previous = null;
                var progress = new Progress<VoiceGenerationProgress>(value =>
                {
                    if (job == operation && !token.IsCancellationRequested)
                    {
                        stage = value.Stage == VoiceGenerationStage.Completed ? "Preparing preview…" : value.Message;
                        activity.EnableInClassList("speech-hidden", value.Percentage.HasValue);
                        modelProgress.EnableInClassList("speech-hidden", !value.Percentage.HasValue);
                        if (value.Percentage.HasValue)
                        {
                            modelProgress.value = (float)value.Percentage.Value;
                            modelProgress.title = $"{value.Percentage:0}%";
                        }
                        string entry = value.Stage switch
                        {
                            VoiceGenerationStage.Validating => "Validating request",
                            VoiceGenerationStage.PreparingAudio => "Preparing audio",
                            VoiceGenerationStage.LoadingModel => "Checking or loading model",
                            VoiceGenerationStage.Generating => "Generating speech",
                            VoiceGenerationStage.ProcessingAudio => "Processing audio",
                            VoiceGenerationStage.Completed => "Preparing preview",
                            _ => "Generation in progress"
                        };
                        if (value.Percentage.HasValue)
                        {
                            entry += $" · {value.Percentage:0}%";
                        }
                        if (previous != entry)
                        {
                            log.Write(entry);
                            previous = entry;
                        }
                        UpdateElapsed();
                    }
                });
                {
                    if (provider != VoiceGeneration.Providers.Active || endpoint?.Id != (provider as IVoiceServerProvider)?.Server.Id ||
                        endpoint?.BaseUri != (provider as IVoiceServerProvider)?.Server.BaseUri)
                    {
                        throw new InvalidOperationException("Connection changed while preparing the request. Generate again.");
                    }
                }//Validation
                var result = await VoiceGeneration.GenerateAsync(request, progress, token);
                var audio = await VoiceAudio.DecodeAsync(result.AudioBytes, token);
                token.ThrowIfCancellationRequested();
                preview.Audio = audio;
                take = result;
                output.parent.RemoveFromClassList("speech-hidden");
                output.value = true;
                outcome = $"Generated in {timer.Elapsed.TotalSeconds:0.0} s";
                log.Write(outcome, HelpBoxMessageType.Info);
                metadata.text = $"{sourceName} · {result.SampleRate / 1000f:0.##} kHz · {result.Channels} ch · {result.BitsPerSample}-bit · {result.Elapsed.TotalSeconds:0.0} s to generate";
                if (result.Seed.HasValue)
                {
                    metadata.text += $" · Seed {result.Seed}";
                }
                metadata.tooltip = request.Text;
                saved.text = "";
                ResetReplace();
                output.schedule.Execute(() =>
                {
                    if (workspace.activeTab == generation)
                    {
                        output.GetFirstAncestorOfType<ScrollView>()?.ScrollTo(output);
                    }
                });
            }
            catch (OperationCanceledException)
            {
                outcome = "Cancelled.";
                if (job == operation)
                {
                    log.Write("Generation cancelled", HelpBoxMessageType.Warning);
                }
            }
            catch (Exception e)
            {
                if (job == operation)
                {
                    outcome = "Generation failed.";
                    generationError.text = e.Message;
                    generationError.RemoveFromClassList("speech-hidden");
                    log.Failure("Generation", e);
                }
            }
            finally
            {
                elapsed.Pause();
                pulse.Pause();
                if (job == operation)
                {
                    job = null;
                    activity.AddToClassList("speech-hidden");
                    modelProgress.AddToClassList("speech-hidden");
                    saveActions.SetEnabled(true);
                    ValidateForm();
                    if (!string.IsNullOrEmpty(outcome))
                    {
                        status.text = outcome;
                        status.tooltip = outcome;
                    }
                }
            }
        }

        void ResetReplace()
        {
            confirm = false;
            replace.text = "Replace";
            replace.EnableInClassList("speech-hidden", lastSaved == null);
            ping.EnableInClassList("speech-hidden", lastSaved == null);
            replace.tooltip = lastSaved == null ? "" : "Replace " + AssetDatabase.GetAssetPath(lastSaved);
        }

        void Replace()
        {
            if (!confirm)
            {
                confirm = true;
                replace.text = "Confirm replace";
                saved.text = "Replace " + AssetDatabase.GetAssetPath(lastSaved) + "?";
                return;
            }
            Save(true, false);
        }

        async void Save(bool overwrite, bool export)
        {
            {
                if (take == null || writing || job != null)
                {
                    return;
                }
            }//Validation
            var token = lifetime.Token;
            writing = true;
            saveActions.SetEnabled(false);
            ValidateForm();
            ResetReplace();
            saved.text = "";
            try
            {
                if (export)
                {
                    string file = EditorUtility.SaveFilePanel("Export WAV", "", "Speech", "wav");
                    if (string.IsNullOrEmpty(file))
                    {
                        return;
                    }
                    await VoiceGeneration.Assets.ExportAsync(take, file, token);
                    token.ThrowIfCancellationRequested();
                    saved.text = "Exported " + file;
                    log.Write("WAV exported", HelpBoxMessageType.Info);
                    return;
                }
                AudioClip result;
                if (overwrite)
                {
                    result = await VoiceGeneration.Assets.ReplaceAsync(take, lastSaved, token);
                }
                else
                {
                    string folder = Path.GetDirectoryName(VoiceGeneration.Assets.DefaultPath("Speech.wav")).Replace('\\', '/');
                    Directory.CreateDirectory(folder);
                    string path = EditorUtility.SaveFilePanelInProject("Save AudioClip", "Speech", "wav", "Choose a new WAV asset.", folder);
                    if (string.IsNullOrEmpty(path))
                    {
                        return;
                    }
                    result = await VoiceGeneration.Assets.SaveAsync(take, path, token);
                }
                token.ThrowIfCancellationRequested();
                lastSaved = result;
                saved.text = "Saved " + AssetDatabase.GetAssetPath(result);
                log.Write(overwrite ? "AudioClip replaced" : "AudioClip saved", HelpBoxMessageType.Info);
                EditorGUIUtility.PingObject(result);
                ResetReplace();
            }
            catch (Exception e)
            {
                if (!token.IsCancellationRequested)
                {
                    saved.text = e.Message;
                    log.Failure(export ? "Export" : overwrite ? "Replace" : "Save", e);
                }
            }
            finally
            {
                if (!token.IsCancellationRequested)
                {
                    writing = false;
                    saveActions.SetEnabled(true);
                    ValidateForm();
                }
            }
        }
    }
}
