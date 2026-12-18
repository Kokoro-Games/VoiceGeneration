using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine.UIElements;

namespace Kokoro.VoiceStudio
{
    sealed class ModelPanel : VisualElement
    {
        readonly VoiceServerRegistry registry;
        readonly Foldout section;
        readonly GpuMonitorElement gpu;
        readonly ModelListElement list;
        readonly Button refresh;
        readonly Toggle automatic = new Toggle { text = "Auto refresh", tooltip = "Refresh GPU and model status while this section is open." };
        readonly int[] seconds = { 1, 3, 5, 10, 30 };
        readonly DropdownField interval = new DropdownField(new List<string> { "1 s", "3 s", "5 s", "10 s", "30 s" }, 1);
        readonly HelpBox warning = new HelpBox("", HelpBoxMessageType.Warning);
        readonly ProgressBar progress = new ProgressBar { highValue = 100, tooltip = "Speech model loading progress." };
        readonly IVisualElementScheduledItem poll;
        IReadOnlyList<InstalledVoiceModel> installed;
        CancellationTokenSource current;
        bool loading;

        internal ModelPanel(VoiceServerRegistry registry, Foldout section)
        {
            this.registry = registry;
            this.section = section;
            AddToClassList("voice-settings");
            AddToClassList("vs-monitor");
            refresh = new Button(() => Read(true)) { text = "Refresh", tooltip = "Refresh hardware, installed models and memory usage." };
            gpu = new GpuMonitorElement(refresh);
            Add(gpu);
            Add(progress);
            var controls = new VisualElement();
            controls.AddToClassList("vs-line");
            controls.AddToClassList("vs-controls");
            controls.Add(automatic);
            interval.tooltip = "Time between automatic updates.";
            interval.SetEnabled(false);
            controls.Add(interval);
            Add(controls);
            Add(warning);
            list = new ModelListElement(id => Read(false, true, id));
            Add(list);
            poll = schedule.Execute(() => Read(false));
            poll.Pause();
            automatic.RegisterValueChangedCallback(e =>
            {
                interval.SetEnabled(e.newValue);
                ScheduleNext();
            });
            interval.RegisterValueChangedCallback(_ => ScheduleNext());
            section.RegisterValueChangedCallback(e =>
            {
                if (e.target != section)
                {
                    return;
                }
                if (e.newValue)
                {
                    Refresh();
                }
                else
                {
                    Stop();
                }
            });
            RegisterCallback<GeometryChangedEvent>(e =>
            {
                EnableInClassList("vs-compact", e.newRect.width < 610);
                EnableInClassList("vs-narrow", e.newRect.width < 455);
            });
            RegisterCallback<DetachFromPanelEvent>(_ => Stop());
        }

        internal void Stop()
        {
            poll.Pause();
            current?.Cancel();
            current = null;
            loading = false;
        }

        internal void Refresh()
        {
            Stop();
            installed = null;
            list.AddToClassList("vs-hidden");
            progress.AddToClassList("vs-hidden");
            warning.AddToClassList("vs-hidden");
            gpu.Display(null, registry.Active.Name);
            gpu.Status("Connecting");
            if (section.value)
            {
                Read(true);
            }
        }

        void ScheduleNext()
        {
            poll.Pause();
            if (section.value && current == null && (automatic.value || loading))
            {
                poll.ExecuteLater(loading ? 2000 : seconds[interval.index] * 1000);
            }
        }

        void ShowProgress(VoiceModelStatus status)
        {
            loading = status.Loading;
            bool failed = !string.IsNullOrEmpty(status.Error);
            gpu.Status(failed ? "Failed" : loading ? "Loading" : status.Loaded ? "Ready" : "Idle",
                status.Loaded && !failed, loading, failed);
            progress.EnableInClassList("vs-hidden", !loading);
            progress.value = (float)(status.Progress ?? 0);
            progress.title = status.Progress.HasValue ? $"Loading · {status.Progress:0}%" : "Loading…";
        }

        async void Read(bool catalog, bool action = false, string release = null)
        {
            {
                if (current != null || !section.value)
                {
                    return;
                }
            }//Validation
            poll.Pause();
            using var operation = CancellationTokenSource.CreateLinkedTokenSource(SpeechLifetime.Token);
            current = operation;
            var token = operation.Token;
            var client = registry.CreateClient();
            refresh.SetEnabled(false);
            bool available = false;
            try
            {
                if (action)
                {
                    list.SetEnabled(false);
                    gpu.Status(release == null ? "Loading" : "Unloading", busy: true);
                    if (release == null)
                    {
                        var monitor = new Progress<VoiceModelStatus>(value =>
                        {
                            if (current == operation)
                            {
                                ShowProgress(value);
                            }
                        });
                        await client.LoadModelAsync(VoiceStudioClient.OmniVoiceRepository, monitor, token);
                    }
                    else
                    {
                        await client.UnloadModelAsync(release, token);
                    }
                }

                var hardware = await client.GetGpuInfoAsync(token);
                var status = await client.GetModelStatusAsync(token);
                var loaded = await client.GetLoadedModelsAsync(token);
                var models = catalog || installed == null ? await client.GetInstalledModelsAsync(token) : installed;
                token.ThrowIfCancellationRequested();
                installed = models;
                gpu.Display(hardware, client.Server.Name);
                ShowProgress(status);
                list.Display(models, loaded, status);
                list.RemoveFromClassList("vs-hidden");
                available = !loading;
                warning.text = "Speech model failed to load. Check VoiceStudio for details.";
                warning.EnableInClassList("vs-hidden", string.IsNullOrEmpty(status.Error));
            }
            catch (Exception e)
            {
                if (token.IsCancellationRequested)
                {
                    return;
                }
                loading = false;
                gpu.Status("Unavailable", failed: true);
                progress.AddToClassList("vs-hidden");
                warning.text = e.Message;
                warning.RemoveFromClassList("vs-hidden");
            }
            finally
            {
                if (current == operation)
                {
                    current = null;
                    list.SetEnabled(available);
                    refresh.SetEnabled(true);
                    ScheduleNext();
                }
            }
        }
    }
}
