using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.Networking;

namespace Kokoro.VoiceGeneration
{
    // Keep Unity's version-sensitive preview methods in one adapter.
    internal static class EditorAudio
    {
        static T Bind<T>(string method) where T : Delegate
        {
            var type = typeof(AudioImporter).Assembly.GetType("UnityEditor.AudioUtil");
            var member = type?.GetMethod(method);
            {
                if (member == null)
                {
                    throw new NotSupportedException($"This Unity version does not expose AudioUtil.{method}.");
                }
            }//Validation
            return (T)member.CreateDelegate(typeof(T));
        }

        internal static readonly Action<AudioClip, int, bool> Play = Bind<Action<AudioClip, int, bool>>("PlayPreviewClip");
        internal static readonly Action Stop = Bind<Action>("StopAllPreviewClips");
        internal static readonly Action Pause = Bind<Action>("PausePreviewClip");
        internal static readonly Action Resume = Bind<Action>("ResumePreviewClip");
        internal static readonly Func<bool> Playing = Bind<Func<bool>>("IsPreviewClipPlaying");
        internal static readonly Func<int> Position = Bind<Func<int>>("GetPreviewClipSamplePosition");
        internal static readonly Action<AudioClip, int> Seek = Bind<Action<AudioClip, int>>("SetPreviewClipSamplePosition");
        internal static readonly Action<bool> Loop = Bind<Action<bool>>("LoopPreviewClip");
    }

    /// <summary>Controls a single temporary editor preview. Call controls from the Unity main thread.</summary>
    public sealed class VoicePreviewService
    {
        AudioClip clip;
        UnityWebRequest pending;
        string temporary;
        int startFrame;
        int revision;
        bool loop;
        /// <summary>Recording associated with the current preview.</summary>
        public VoiceAudio Audio { get; private set; }
        /// <summary>Whether playback is paused.</summary>
        public bool IsPaused { get; private set; }
        /// <summary>Whether the editor is playing this preview.</summary>
        public bool IsPlaying => clip != null && !IsPaused && EditorAudio.Playing();
        /// <summary>Playback position in seconds.</summary>
        public float PositionSeconds => clip != null ? Math.Max(0, EditorAudio.Position()) / (float)clip.frequency :
            Audio == null ? 0 : startFrame / (float)Audio.SampleRate;
        /// <summary>Whether to repeat the preview.</summary>
        public bool Loop
        {
            get => loop;
            set
            {
                loop = value;
                if (clip != null)
                {
                    EditorAudio.Loop(loop);
                }
            }
        }

        internal VoicePreviewService()
        {
        }

        /// <summary>Decode a generation result and start playback. Completion does not wait for playback to finish.</summary>
        public async Task PlayAsync(VoiceGenerationResult result, CancellationToken token = default)
        {
            int request = ++revision;
            using var cancel = CancellationTokenSource.CreateLinkedTokenSource(token, SpeechLifetime.Token);
            var audio = await VoiceAudio.DecodeAsync(result.AudioBytes, cancel.Token);
            await Awaitable.MainThreadAsync();
            cancel.Token.ThrowIfCancellationRequested();
            if (revision == request)
            {
                await StartAsync(audio, 1, 0, cancel.Token);
            }
        }

        /// <summary>Start a decoded preview at the given volume and time on the main thread. Playback errors are logged.</summary>
        public async void Play(VoiceAudio audio, float volume = 1f, float startSeconds = 0)
        {
            try
            {
                await StartAsync(audio, volume, startSeconds, SpeechLifetime.Token);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception error)
            {
                Debug.LogException(error);
            }
        }

        async Task StartAsync(VoiceAudio audio, float volume, float startSeconds, CancellationToken token)
        {
            {
                if (audio == null)
                {
                    throw new ArgumentNullException(nameof(audio));
                }
                if (!(volume >= 0 && volume <= 1))
                {
                    throw new ArgumentOutOfRangeException(nameof(volume));
                }
            }//Validation
            Stop();
            startFrame = Frame(audio, startSeconds);
            Audio = audio;
            AssemblyReloadEvents.beforeAssemblyReload += Stop;
            EditorApplication.quitting += Stop;
            EditorApplication.playModeStateChanged += OnModeChanged;
            var path = Path.GetFullPath(FileUtil.GetUniqueTempPathInProject() + ".wav");
            temporary = path;
            try
            {
                audio.WritePreview(path, volume);
                var request = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, AudioType.WAV);
                pending = request;
                await request.SendWebRequest();
                if (pending != request)
                {
                    return;
                }
                token.ThrowIfCancellationRequested();
                clip = DownloadHandlerAudioClip.GetContent(request);
                if (clip == null || clip.loadState != AudioDataLoadState.Loaded)
                {
                    throw new InvalidDataException("Unity could not decode the preview WAV.");
                }
                EditorAudio.Play(clip, startFrame, loop);
                if (IsPaused)
                {
                    EditorAudio.Pause();
                }
                EditorApplication.update += CheckFinished;
                ClearRequest();
            }
            catch
            {
                if (temporary != path)
                {
                    return;
                }
                Release();
                throw;
            }
        }

        static int Frame(VoiceAudio audio, float seconds) =>
            (int)Math.Clamp((double)seconds * audio.SampleRate, 0, audio.Frames - 1);

        /// <summary>Pause the current preview.</summary>
        public void Pause()
        {
            if (pending != null)
            {
                IsPaused = true;
                return;
            }
            if (IsPlaying)
            {
                EditorAudio.Pause();
                IsPaused = true;
            }
        }

        /// <summary>Continue a paused preview.</summary>
        public void Resume()
        {
            if (IsPaused)
            {
                if (clip != null)
                {
                    EditorAudio.Resume();
                }
                IsPaused = false;
            }
        }

        /// <summary>Move playback to the requested time in seconds.</summary>
        public void Seek(float seconds)
        {
            if (pending != null)
            {
                startFrame = Frame(Audio, seconds);
            }
            if (clip != null)
            {
                EditorAudio.Seek(clip, Frame(Audio, seconds));
            }
        }

        void CheckFinished()
        {
            if (!IsPaused && !IsPlaying)
            {
                Release();
            }
        }

        void OnModeChanged(PlayModeStateChange state) => Stop();

        /// <summary>Cancel pending preview loading and release temporary playback resources.</summary>
        public void Stop()
        {
            revision++;
            if (pending != null)
            {
                Release();
                return;
            }
            if (clip != null)
            {
                try
                {
                    EditorAudio.Stop();
                }
                finally
                {
                    Release();
                }
            }
        }

        void ClearRequest()
        {
            var request = pending;
            pending = null;
            request?.Dispose();
            if (temporary != null)
            {
                File.Delete(temporary);
                temporary = null;
            }
        }

        void Release()
        {
            EditorApplication.update -= CheckFinished;
            AssemblyReloadEvents.beforeAssemblyReload -= Stop;
            EditorApplication.quitting -= Stop;
            EditorApplication.playModeStateChanged -= OnModeChanged;
            ClearRequest();
            if (clip != null)
            {
                UnityEngine.Object.DestroyImmediate(clip);
            }
            clip = null;
            Audio = null;
            IsPaused = false;
        }
    }
}
