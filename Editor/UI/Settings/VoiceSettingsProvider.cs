using System;
using System.Linq;
using System.Threading;
using UnityEditor;
using UnityEngine.UIElements;

namespace Kokoro.VoiceStudio
{
    sealed class VoiceSettingsProvider : SettingsProvider
    {
        readonly VoiceServerRegistry registry = VoiceStudio.Servers;
        VisualElement panel;
        ModelPanel models;
        CancellationTokenSource pending;

        VoiceSettingsProvider() : base("Project/Kokoro/VoiceStudio", SettingsScope.Project)
        {
        }

        [SettingsProvider]
        public static SettingsProvider Create() => new VoiceSettingsProvider();

        public override void OnActivate(string searchContext, VisualElement rootElement)
        {
            panel = new VisualElement();
            panel.AddToClassList("voice-settings");
            var scroll = new ScrollView();
            scroll.AddToClassList("voice-settings-scroll");
            VisualElementUtilities.LoadAndSetStyleSheet(scroll, "KokoroMonoBehaviourEditor_USS");
            var path = AssetDatabase.GUIDToAssetPath("9982eb537f5c408c92d7bd049c136024");
            var sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(path);
            if (sheet != null)
            {
                scroll.styleSheets.Add(sheet);
            }
            rootElement.Add(scroll);
            InspectorUtilities.CreateSection("Server connections", true, scroll).Add(panel);
            var section = InspectorUtilities.CreateSection("GPU and loaded models", true, scroll);
            models = new ModelPanel(registry, section);
            section.Add(models);
            DrawDefaults(InspectorUtilities.CreateSection("Shared project defaults", true, scroll));
            registry.Changed += Refresh;
            AssemblyReloadEvents.beforeAssemblyReload += Cancel;
            EditorApplication.quitting += Cancel;
            Refresh();
        }

        public override void OnDeactivate()
        {
            registry.Changed -= Refresh;
            models?.Stop();
            AssemblyReloadEvents.beforeAssemblyReload -= Cancel;
            EditorApplication.quitting -= Cancel;
            Cancel();
        }

        static void DrawDefaults(VisualElement root)
        {
            VoiceProjectSettings defaults;
            try
            {
                defaults = VoiceProjectSettings.Load();
            }
            catch (Exception)
            {
                root.Add(new HelpBox("Check ProjectSettings/Kokoro.VoiceStudio.json for read or JSON errors.", HelpBoxMessageType.Error));
                return;
            }
            var group = new VisualElement();
            group.AddToClassList("voice-settings");
            root.Add(group);
            var path = new TextField("Output folder") { value = defaults.OutputFolder };
            path.labelElement.tooltip = "Folder under Assets/ where generated audio will be saved.";
            var engine = new TextField("Preferred engine ID") { value = defaults.DefaultEngine };
            engine.labelElement.tooltip = "Preferred synthesis engine ID, such as omnivoice. Leave blank for no preference.";
            var language = new TextField("Preferred language") { value = defaults.DefaultLanguage };
            language.labelElement.tooltip = "Preferred speech language. Leave blank for no preference.";
            var cache = new Toggle("Cache enabled") { value = defaults.CacheEnabled };
            cache.labelElement.tooltip = "Allow reuse of previously generated audio for matching requests.";
            var count = new IntegerField("Concurrency") { value = defaults.Concurrency };
            count.labelElement.tooltip = "Maximum number of simultaneous generation requests. Use 1 to process them one at a time.";
            group.Add(path);
            group.Add(engine);
            group.Add(language);
            group.Add(cache);
            group.Add(count);
            var message = new Label();
            group.Add(new Button(() =>
            {
                defaults.OutputFolder = path.value;
                defaults.DefaultEngine = engine.value;
                defaults.DefaultLanguage = language.value;
                defaults.CacheEnabled = cache.value;
                defaults.Concurrency = count.value;
                try
                {
                    defaults.Save();
                    message.text = "Project defaults saved.";
                }
                catch (Exception e)
                {
                    message.text = e.Message;
                }
            }) { text = "Save project defaults" });
            group.Add(message);
        }

        void Cancel()
        {
            pending?.Cancel();
            pending = null;
        }

        void Refresh()
        {
            Draw(registry.Active);
            models.Refresh();
        }

        void Draw(VoiceServer server, bool duplicate = false)
        {
            Cancel();
            panel.Clear();
            var names = registry.All.Select(x => x.Name).ToList();
            var selector = new DropdownField("Active server", names, names.IndexOf(registry.Active.Name));
            selector.labelElement.tooltip = "Choose the saved connection for new requests. Switching discards unsaved connection edits.";
            selector.RegisterValueChangedCallback(e => registry.SetActive(registry.All.First(x => x.Name == e.newValue).Id));
            panel.Add(selector);
            var actions = new VisualElement();
            actions.AddToClassList("voice-actions");
            panel.Add(actions);
            actions.Add(new Button(() => Draw(null)) { text = "Add server" });
            actions.Add(new Button(() => Draw(registry.Active, true)) { text = "Duplicate active" });
            actions.Add(new Button(Refresh) { text = "Reset form" });

            var name = new TextField("Name") { value = duplicate ? server.Name + " copy" : server?.Name ?? "" };
            name.labelElement.tooltip = "Unique display name for this connection on this machine.";
            var url = new TextField("Server URL") { value = server?.BaseUri.AbsoluteUri ?? "https://" };
            url.labelElement.tooltip = "VoiceStudio base URL. Remote connections require HTTPS. Changing the URL clears the saved token.";
            var timeout = new IntegerField("Discovery timeout (s)") { value = server?.TimeoutSeconds ?? 15 };
            timeout.labelElement.tooltip = "Seconds to wait for each health, engine, capability or voice lookup.";
            var generation = new IntegerField("Generation timeout (s)") { value = server?.GenerationTimeoutSeconds ?? 300 };
            var loading = new IntegerField("Model wait timeout (s)") { value = server?.LoadingTimeoutSeconds ?? 1200 };
            loading.labelElement.tooltip = "How long to monitor a loading model before stopping automatic refresh. This does not start a load.";
            generation.labelElement.tooltip = "Seconds to wait for a speech generation request.";
            var bearer = new TextField("Bearer token") { isPasswordField = true };
            bearer.labelElement.tooltip = "Enter the server API key without the Bearer prefix. Leave blank to keep the current session token.";
            var clear = new Toggle("Forget token");
            clear.labelElement.tooltip = "Clear this server’s session token when you save, even if you entered a new one.";
            panel.Add(name);
            panel.Add(url);
            panel.Add(timeout);
            panel.Add(loading);
            panel.Add(generation);
            panel.Add(bearer);
            panel.Add(clear);
            panel.Add(new HelpBox("Connections are local to this project on this machine. Tokens stay in memory until script reload or editor exit. Leave blank to keep the current token. Changing the URL clears it.", HelpBoxMessageType.Info));
            var status = new Label();
            status.AddToClassList("voice-status");
            panel.Add(new Button(() =>
            {
                try
                {
                    var config = new VoiceServer(name.value, new Uri(url.value, UriKind.Absolute),
                        timeout.value, generation.value, duplicate ? null : server?.Id, loading.value);
                    registry.Save(config, clear.value ? "" : string.IsNullOrWhiteSpace(bearer.value) ? null : bearer.value);
                    registry.SetActive(config.Id);
                }
                catch (Exception e)
                {
                    status.text = e.Message;
                }
            }) { text = "Save and activate" });
            panel.Add(new Button(() => Test(status)) { text = "Test saved active server" });
            if (server != null && !duplicate && names.Count > 1)
            {
                var remove = new Button(() =>
                {
                    registry.Remove(server.Id);
                }) { text = "Remove active server" };
                remove.SetEnabled(false);
                var confirm = new Toggle("Allow removal");
                confirm.labelElement.tooltip = "Enable the removal button for this local connection. Server data is unaffected.";
                confirm.RegisterValueChangedCallback(e => remove.SetEnabled(e.newValue));
                panel.Add(confirm);
                panel.Add(remove);
            }
            panel.Add(status);
        }

        async void Test(Label status)
        {
            Cancel();
            using var operation = new CancellationTokenSource();
            pending = operation;
            var client = registry.CreateClient();
            status.text = $"Checking {client.Server.Name}…";
            try
            {
                var health = await client.CheckHealthAsync(operation.Token);
                var caps = await client.GetCapabilitiesAsync(operation.Token);
                var engines = await client.GetEnginesAsync(operation.Token);
                var voices = await client.GetVoicesAsync(operation.Token);
                operation.Token.ThrowIfCancellationRequested();
                status.text = $"{health.Status} · {health.Version} · {health.Device} · {caps.Protocol}\n" +
                    $"{engines.Active} · {engines.Backends.Count(x => x.Available == true)} available engines · " +
                    $"{voices.Count(x => x.Type == "profile")} saved voices";
            }
            catch (Exception e)
            {
                if (!operation.IsCancellationRequested)
                {
                    status.text = e.Message;
                }
            }
            finally
            {
                if (pending == operation)
                {
                    pending = null;
                }
            }
        }
    }
}
