using UnityEngine.UIElements;

namespace Kokoro.VoiceGeneration
{
    internal sealed class GpuMonitorElement : VisualElement
    {
        readonly Label device = new Label();
        readonly Label state = new Label();
        readonly ProgressBar memory;
        readonly ProgressBar usage;

        internal GpuMonitorElement(Button refresh)
        {
            var header = new VisualElement();
            header.AddToClassList("vs-line");
            device.AddToClassList("vs-title");
            header.Add(device);
            state.AddToClassList("vs-state");
            header.Add(state);
            header.Add(refresh);
            Add(header);
            memory = Meter("VRAM", "Video memory in use across the server GPU, including other applications.");
            usage = Meter("GPU usage", "GPU utilization reported by the selected server.");
        }

        ProgressBar Meter(string name, string hint)
        {
            var line = new VisualElement();
            line.AddToClassList("vs-line");
            var label = new Label(name) { tooltip = hint };
            label.AddToClassList("vs-metric");
            line.Add(label);
            var bar = new ProgressBar { highValue = 100, tooltip = hint };
            line.Add(bar);
            Add(line);
            return bar;
        }

        static void SetMeter(ProgressBar bar, double? percent, string prefix = "")
        {
            bar.value = (float)(percent ?? 0);
            bar.title = percent.HasValue ? $"{prefix}{percent:0}%" : "Unavailable";
            bar.EnableInClassList("vs-low", percent is >= 0 and < 70);
            bar.EnableInClassList("vs-medium", percent is >= 70 and < 90);
            bar.EnableInClassList("vs-high", percent >= 90);
        }

        internal void Display(VoiceGpuInfo gpu, string server)
        {
            device.text = gpu?.Name ?? server;
            device.tooltip = $"{server} · {device.text}";
            SetMeter(memory, gpu?.TotalGB > 0 ? gpu.UsedGB * 100 / gpu.TotalGB : null,
                $"{gpu?.UsedGB:0.##} / {gpu?.TotalGB:0.##} GB   ");
            SetMeter(usage, gpu?.Utilization);
        }

        internal void Status(string text, bool ready = false, bool busy = false, bool failed = false)
        {
            state.text = "● " + text;
            state.tooltip = "Speech model status on the selected server.";
            state.EnableInClassList("vs-ready", ready);
            state.EnableInClassList("vs-busy", busy);
            state.EnableInClassList("vs-error", failed);
        }
    }
}
