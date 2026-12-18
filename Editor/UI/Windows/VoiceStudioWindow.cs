using System;
using System.IO;
using System.Linq;
using System.Threading;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kokoro.VoiceStudio
{
    public sealed class VoiceStudioWindow : EditorWindow
    {
        VoiceServerRegistry Registry => VoiceStudio.Servers;
        DropdownField server;
        Label connection;
        Button refresh;
        SpeechForm form;
        ModelPanel models;
        Button generate;
        Button cancel;
        Label status;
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

        [MenuItem("Window/Kokoro/VoiceStudio")]
        public static void Open()
        {
            var window = GetWindow<VoiceStudioWindow>();
            window.titleContent = new GUIContent("VoiceStudio");
            window.minSize = new Vector2(370, 375);
            window.Show();
        }

        public void CreateGUI()
        {
            Disconnect();
            lifetime = new CancellationTokenSource();
            var root = rootVisualElement;
            root.Clear();
            root.AddToClassList("speech-window");
            root.AddToClassList("voice-settings-scroll");
            VisualElementUtilities.LoadAndSetStyleSheet(root, "KokoroMonoBehaviourEditor_USS");
            foreach (var guid in new[] { "9982eb537f5c408c92d7bd049c136024", "4a93346a50ed433cb683f52c70cbadc7" })
            {
                var sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(AssetDatabase.GUIDToAssetPath(guid));
                if (sheet != null)
                {
                    root.styleSheets.Add(sheet);
                }
            }

            var toolbar = new Toolbar();
            server = new DropdownField { name = "speech-server", tooltip = "Active VoiceStudio server for new requests." };
            server.AddToClassList("speech-grow");
            server.RegisterValueChangedCallback(e => Registry.SetActive(Registry.All.First(x => x.Name == e.newValue).Id));
            toolbar.Add(server);
            connection = new Label();
            toolbar.Add(connection);
            refresh = new ToolbarButton(Discover) { text = "Refresh", tooltip = "Refresh server voices, languages and model availability." };
            toolbar.Add(refresh);
            toolbar.Add(new ToolbarButton(() => SettingsService.OpenProjectSettings("Project/Kokoro/VoiceStudio"))
            {
                text = "Settings",
                tooltip = "Manage server connections and shared project defaults."
            });
            root.Add(toolbar);
            var scroll = new ScrollView();
            scroll.AddToClassList("speech-scroll");
            root.Add(scroll);
            problem = new HelpBox("", HelpBoxMessageType.Warning);
            scroll.Add(problem);
            string language = "";
            try
            {
                language = VoiceProjectSettings.Load().DefaultLanguage;
            }
            catch (Exception)
            {
                Debug.LogWarning("VoiceStudio could not read the preferred language. Using Auto.");
            }
            form = new SpeechForm(language);
            form.Speech.value = draft ?? "";
            form.Speech.RegisterValueChangedCallback(e => draft = e.newValue);
            form.Changed += ValidateForm;
            scroll.Add(form);

            var actions = new VisualElement();
            actions.AddToClassList("speech-row");
            actions.AddToClassList("speech-actions");
            status = new Label();
            status.AddToClassList("speech-grow");
            actions.Add(status);
            cancel = new Button(() => job?.Cancel()) { text = "Cancel", tooltip = "Stop waiting. Server inference may continue." };
            actions.Add(cancel);
            generate = new Button(Generate) { name = "generate-speech", text = "Generate speech" };
            actions.Add(generate);
            scroll.Add(actions);

            output = InspectorUtilities.CreateSection("Preview", true, scroll);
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
            var section = InspectorUtilities.CreateSection("GPU and models", false, scroll);
            models = new ModelPanel(Registry, section);
            section.Add(models);
            Registry.Changed += Discover;
            Discover();
        }

        void OnDisable() => Disconnect();

        void Disconnect()
        {
            if (lifetime == null)
            {
                return;
            }
            Registry.Changed -= Discover;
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

        async void Discover()
        {
            discovery?.Cancel();
            using var operation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            discovery = operation;
            var token = operation.Token;
            var client = Registry.CreateClient();
            server.choices = Registry.All.Select(x => x.Name).ToList();
            server.SetValueWithoutNotify(client.Server.Name);
            connection.text = "Connecting…";
            connection.tooltip = client.Server.BaseUri.ToString();
            ready = false;
            refresh.SetEnabled(false);
            problem.AddToClassList("speech-hidden");
            models.Refresh();
            ValidateForm();
            try
            {
                var health = await client.CheckHealthAsync(token);
                VoiceEngines engines;
                try
                {
                    engines = await client.GetEnginesAsync(token);
                }
                catch (TimeoutException) when (!token.IsCancellationRequested)
                {
                    connection.text = "Retrying…";
                    engines = await client.GetEnginesAsync(token);
                }
                var installed = await client.GetInstalledModelsAsync(token);
                var voices = await client.GetVoicesAsync(token);
                token.ThrowIfCancellationRequested();
                var engine = engines.Backends.FirstOrDefault(x => x.Id == "omnivoice" && x.Available == true);
                {
                    if (health.Status != "ok" || engine == null || !installed.Any(VoiceStudioClient.IsOmniVoice))
                    {
                        throw new VoiceStudioException("No available, complete OmniVoice installation. Check the selected server in VoiceStudio.");
                    }
                }//Validation
                form.Configure(client.Server, engine, voices);
                connection.text = "● OmniVoice";
                connection.tooltip = $"{client.Server.BaseUri} · VoiceStudio {health.Version} · {health.Device}";
                ready = true;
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
                    ValidateForm();
                }
            }
        }

        void ValidateForm()
        {
            string reason = !ready ? "Waiting for an available server." : form.ValidationError();
            generate.SetEnabled(reason == null && job == null && !writing);
            generate.tooltip = reason ?? "Generate a new take with the current settings.";
            cancel.EnableInClassList("speech-hidden", job == null);
            if (job == null)
            {
                status.text = ready ? reason ?? "" : "";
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
            var client = Registry.CreateClient();
            string outcome = "";
            status.text = $"Generating on {client.Server.Name}…";
            saveActions.SetEnabled(false);
            ValidateForm();
            try
            {
                var request = await form.SnapshotAsync(token);
                token.ThrowIfCancellationRequested();
                var result = await client.GenerateAsync(request, token);
                var audio = await VoiceAudio.DecodeAsync(result.AudioBytes, token);
                token.ThrowIfCancellationRequested();
                preview.Audio = audio;
                take = result;
                output.parent.RemoveFromClassList("speech-hidden");
                output.value = true;
                generate.text = "Regenerate";
                metadata.text = $"{client.Server.Name} · {result.SampleRate / 1000f:0.##} kHz · {result.Channels} ch · {result.BitsPerSample}-bit · {result.Elapsed.TotalSeconds:0.0} s to generate";
                if (result.Seed.HasValue)
                {
                    metadata.text += $" · Seed {result.Seed}";
                }
                metadata.tooltip = request.Text;
                saved.text = "";
                ResetReplace();
                output.schedule.Execute(() => output.GetFirstAncestorOfType<ScrollView>()?.ScrollTo(output));
            }
            catch (OperationCanceledException)
            {
                outcome = "Cancelled.";
            }
            catch (Exception e)
            {
                outcome = e.Message;
            }
            finally
            {
                if (job == operation)
                {
                    job = null;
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
                    await VoiceStudio.Assets.ExportAsync(take, file, token);
                    token.ThrowIfCancellationRequested();
                    saved.text = "Exported " + file;
                    return;
                }
                AudioClip result;
                if (overwrite)
                {
                    result = await VoiceStudio.Assets.ReplaceAsync(take, lastSaved, token);
                }
                else
                {
                    string folder = Path.GetDirectoryName(VoiceStudio.Assets.DefaultPath("Speech.wav")).Replace('\\', '/');
                    Directory.CreateDirectory(folder);
                    string path = EditorUtility.SaveFilePanelInProject("Save AudioClip", "Speech", "wav", "Choose a new WAV asset.", folder);
                    if (string.IsNullOrEmpty(path))
                    {
                        return;
                    }
                    result = await VoiceStudio.Assets.SaveAsync(take, path, token);
                }
                token.ThrowIfCancellationRequested();
                lastSaved = result;
                saved.text = "Saved " + AssetDatabase.GetAssetPath(result);
                EditorGUIUtility.PingObject(result);
                ResetReplace();
            }
            catch (Exception e)
            {
                if (!token.IsCancellationRequested)
                {
                    saved.text = e.Message;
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
