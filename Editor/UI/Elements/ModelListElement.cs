using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.UIElements;

namespace Kokoro.VoiceGeneration
{
    internal sealed class ModelListElement : VisualElement
    {
        readonly Label summary = new Label();
        readonly DropdownField filter = new DropdownField(new List<string> { "All types" }, 0);
        readonly VisualElement rows = new VisualElement();
        readonly Action<string, string> run;
        string snapshot;

        internal ModelListElement(Action<string, string> run)
        {
            this.run = run;
            var toolbar = new VisualElement();
            toolbar.AddToClassList("vs-line");
            toolbar.AddToClassList("vs-list-top");
            summary.AddToClassList("vs-title");
            summary.tooltip = "Complete installations and models currently in memory on this server.";
            toolbar.Add(summary);
            filter.tooltip = "Filter models by type.";
            filter.AddToClassList("vs-filter");
            filter.RegisterValueChangedCallback(_ => ApplyFilter());
            toolbar.Add(filter);
            Add(toolbar);
            var header = Line();
            header.AddToClassList("vs-header");
            Cell(header, "Model", "name", "Hover over a model to see its full identifier.");
            Cell(header, "Type", "type", "Speech, recognition or translation.");
            Cell(header, "Status", "status", "Current memory state.");
            Cell(header, "Device", "device", "Execution device reported by the provider.");
            Cell(header, "VRAM", "memory", "Reported model memory. A dash means unavailable.");
            Cell(header, "Action", "action", "Only supported actions are shown.");
            Add(header);
            Add(rows);
        }

        static VisualElement Line()
        {
            var line = new VisualElement();
            line.AddToClassList("vs-line");
            line.AddToClassList("vs-model");
            return line;
        }

        static Label Cell(VisualElement line, string text, string column, string hint = null)
        {
            var label = new Label(text) { tooltip = hint ?? text, enableRichText = false };
            label.AddToClassList("vs-" + column);
            line.Add(label);
            return label;
        }

        void ApplyFilter()
        {
            int visible = 0;
            foreach (var row in rows.Children())
            {
                bool show = filter.index <= 0 || (string)row.userData == filter.value;
                row.EnableInClassList("vs-hidden", !show);
                row.EnableInClassList("vs-stripe", show && visible++ % 2 == 1);
            }
        }

        internal void Display(IReadOnlyList<InstalledVoiceModel> installed, IReadOnlyList<LoadedVoiceModel> loaded, VoiceModelStatus status)
        {
            var key = string.Join("|", installed.Select(m => $"{m.Repository}:{m.Role}:{m.CanLoad}"))
                + "/" + string.Join("|", loaded.Select(m => $"{m.Id}:{m.Name}:{m.Checkpoint}:{m.Device}:{m.VramMB}:{m.Unloadable}:{m.Note}"))
                + $"/{status.Loaded}:{status.Loading}:{status.Checkpoint}:{status.Error}";
            if (key == snapshot)
            {
                return;
            }
            snapshot = key;
            summary.text = $"Models   ·   {installed.Count} installed   ·   {loaded.Count} loaded";
            rows.Clear();
            var remaining = loaded.ToList();
            foreach (var model in installed)
            {
                var match = remaining.FirstOrDefault(m => m.Checkpoint == model.Repository);
                remaining.Remove(match);
                AddRow(model, match, status);
            }
            foreach (var model in remaining)
            {
                AddRow(null, model, status);
            }
            string previous = filter.value;
            var types = rows.Children().Select(x => (string)x.userData).Distinct().ToList();
            types.Insert(0, "All types");
            filter.choices = types;
            filter.SetValueWithoutNotify(types.Contains(previous) ? previous : types[0]);
            ApplyFilter();
        }

        void AddRow(InstalledVoiceModel model, LoadedVoiceModel resident, VoiceModelStatus status)
        {
            var line = Line();
            rows.Add(line);
            string id = model?.Repository ?? resident.Checkpoint ?? resident.Id;
            string role = model?.Role ?? "Other";
            line.userData = role;
            bool loadable = model != null && model.CanLoad;
            bool loading = loadable && status.Loading;
            bool failed = loadable && !string.IsNullOrEmpty(status.Error);
            bool ready = resident != null || (loadable && status.Loaded && status.Checkpoint == id);
            string state = loading ? "Loading" : failed ? "Failed" : ready ? "Loaded" : "Idle";
            string name = model == null ? resident.Name ?? resident.Id : id.Substring(id.LastIndexOf('/') + 1);
            Cell(line, name, "name", id);
            Cell(line, role, "type");
            var badge = Cell(line, "● " + state, "status", resident?.Note ?? state);
            badge.EnableInClassList("vs-ready", state == "Loaded");
            badge.EnableInClassList("vs-busy", loading);
            badge.EnableInClassList("vs-error", failed);
            Cell(line, resident?.Device ?? "—", "device");
            Cell(line, resident?.VramMB > 0 ? $"{resident.VramMB:0} MB" : "—", "memory");
            var action = new VisualElement();
            action.AddToClassList("vs-action");
            line.Add(action);
            if (resident?.Unloadable == true && resident.Id != "sidecars")
            {
                var button = new Button { text = "Unload", tooltip = "Release this model for all clients on the server. Click twice to confirm." };
                bool confirm = false;
                button.clicked += () =>
                {
                    if (confirm)
                    {
                        run(null, resident.Id);
                        return;
                    }
                    confirm = true;
                    button.text = "Confirm";
                    button.schedule.Execute(() =>
                    {
                        confirm = false;
                        button.text = "Unload";
                    }).StartingIn(4000);
                };
                action.Add(button);
            }
            else if (loadable && !ready && !status.Loaded && !loading)
            {
                action.Add(new Button(() => run(id, null)) { text = failed ? "Retry" : "Load", tooltip = "Load this installed model. The provider may repair missing weights." });
            }
        }
    }
}
