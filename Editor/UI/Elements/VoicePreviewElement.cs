using Codice.Client.Common;
using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kokoro.VoiceGeneration
{
    /// <summary>Embeddable UI Toolkit transport for decoded speech. Set Audio on Unity's main thread.</summary>
    public sealed class VoicePreviewElement : VisualElement
    {
        readonly VoicePreviewService player = VoiceGeneration.Preview;
        readonly VisualElement waveform = new VisualElement();
        readonly Button play;
        readonly Button stop;
        readonly Label time = new Label();
        readonly Slider volume = new Slider(0, 1) { value = 1, tooltip = "Preview volume. Saved audio is unchanged." };
        readonly Toggle loop = new Toggle { text = "Loop", tooltip = "Repeat this preview." };
        VoiceAudio audio;
        Vector2[] peaks = Array.Empty<Vector2>();
        float position;
        bool tracking;

        /// <summary>Recording displayed by this transport. Assign null to clear the waveform.</summary>
        public VoiceAudio Audio
        {
            get => audio;
            set
            {
                Stop();
                audio = value;
                SetEnabled(audio != null);
                UpdatePeaks();
                UpdateControls();
            }
        }

        bool OwnsPlayback => audio != null && player.Audio == audio;

        /// <summary>Build a waveform and transport using the shared editor preview session.</summary>
        public VoicePreviewElement()
        {
            AddToClassList("voice-preview");
            VoiceGenerationUI.AddStyles(this, VoiceGenerationUI.Preview);
            waveform.AddToClassList("voice-waveform");
            waveform.tooltip = "Click to seek.";
            waveform.generateVisualContent += Draw;
            waveform.RegisterCallback<GeometryChangedEvent>(_ => UpdatePeaks());
            waveform.RegisterCallback<PointerDownEvent>(e =>
            {
                {
                    if (e.button != 0 || audio == null || waveform.contentRect.width <= 0)
                    {
                        return;
                    }
                }//Validation
                position = Mathf.Clamp01(e.localPosition.x / waveform.contentRect.width) * (float)audio.Duration;
                if (OwnsPlayback)
                {
                    player.Seek(position);
                }
                UpdateControls();
            });
            Add(waveform);
            var controls = new VisualElement();
            controls.AddToClassList("voice-transport");

            var playTex = EditorGUIUtility.FindTexture("animation.play");
            play = new Button(TogglePlayback) { 
                text = "Play", 
                tooltip = "Play, pause or resume speech.",
                iconImage = Background.FromTexture2D(playTex)
            };
            var stopTex = EditorGUIUtility.FindTexture("StopButton");
            stop = new Button(Stop) { 
                text = "Stop", 
                tooltip = "Stop playback and return to the beginning.",
                iconImage = Background.FromTexture2D(stopTex)
            };
            controls.Add(loop);
            loop.AddToClassList("loop-control");
            //controls.Add(new Label("Volume") { tooltip = volume.tooltip });
            controls.Add(volume);
            time.AddToClassList("time-control");
            controls.Add(time);
            controls.Add(stop);
            controls.Add(play);
            Add(controls);
            loop.RegisterValueChangedCallback(e =>
            {
                if (OwnsPlayback)
                {
                    player.Loop = e.newValue;
                }
            });
            volume.RegisterCallback<PointerCaptureOutEvent>(_ => ApplyVolume());
            volume.RegisterCallback<KeyUpEvent>(_ => ApplyVolume());
            RegisterCallback<DetachFromPanelEvent>(_ => Stop());
            schedule.Execute(Tick).Every(50);
            Audio = null;
        }

        void ApplyVolume()
        {
            if (OwnsPlayback)
            {
                bool paused = player.IsPaused;
                player.Play(audio, volume.value, player.PositionSeconds);
                if (paused)
                {
                    player.Pause();
                }
            }
        }

        void TogglePlayback()
        {
            if (!OwnsPlayback)
            {
                player.Play(audio, volume.value, position);
                player.Loop = loop.value;
                tracking = true;
            }
            else if (player.IsPaused)
            {
                player.Resume();
            }
            else
            {
                player.Pause();
            }
            UpdateControls();
        }

        void Stop()
        {
            if (OwnsPlayback)
            {
                player.Stop();
            }
            position = 0;
            tracking = false;
            UpdateControls();
        }

        void Tick()
        {
            if (tracking && !OwnsPlayback)
            {
                Stop();
            }
            else if (tracking && !player.IsPaused)
            {
                position = player.PositionSeconds;
                UpdateControls();
            }
        }

        void UpdateControls()
        {

            var playTex = EditorGUIUtility.FindTexture("animation.play");
            var pauseTex = EditorGUIUtility.FindTexture("d_PauseButton On");
            play.iconImage = !OwnsPlayback ? playTex : player.IsPaused ? playTex:pauseTex/*player.IsPaused ? "Resume" : "Pause"*/;
            play.text = !OwnsPlayback ? "Play" : player.IsPaused ? "Resume" : "Pause";
            stop.SetEnabled(OwnsPlayback || position > 0);
            time.text = $"{position:0.00} / {audio?.Duration ?? 0:0.00} s";
            waveform.MarkDirtyRepaint();
        }

        void UpdatePeaks()
        {
            int width = Mathf.RoundToInt(waveform.contentRect.width);
            peaks = audio != null && width > 0 ? audio.GetWaveform(Math.Min(width, 4096)) : Array.Empty<Vector2>();
            waveform.MarkDirtyRepaint();
        }

        void Draw(MeshGenerationContext context)
        {
            {
                if (peaks.Length == 0)
                {
                    return;
                }
            }//Validation
            var painter = context.painter2D;
            float half = waveform.contentRect.height / 2;
            float width = waveform.contentRect.width;
            painter.strokeColor = waveform.resolvedStyle.color;
            painter.lineWidth = 1;
            painter.BeginPath();
            for (int i = 0; i < peaks.Length; i++)
            {
                float x = (i + 0.5f) * width / peaks.Length;
                painter.MoveTo(new Vector2(x, half - peaks[i].y * (half - 1) - 0.5f));
                painter.LineTo(new Vector2(x, half - peaks[i].x * (half - 1) + 0.5f));
            }
            painter.Stroke();
            float cursor = Mathf.Clamp01(position / (float)audio.Duration) * width;
            painter.strokeColor = resolvedStyle.color;
            painter.lineWidth = 2;
            painter.BeginPath();
            painter.MoveTo(new Vector2(cursor, 0));
            painter.LineTo(new Vector2(cursor, half * 2));
            painter.Stroke();
        }
    }
}
