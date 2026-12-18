using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace Kokoro.VoiceGeneration
{
    /// <summary>Writes new WAVs by default. Only marked, explicitly selected clips can be replaced.</summary>
    public sealed class VoiceAssetService
    {
        const string Owner = "Kokoro.VoiceGeneration:";
        const ImportAssetOptions Import = ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate;

        /// <summary>Build a project WAV path in the configured output folder.</summary>
        public string DefaultPath(string filename)
        {
            {
                if (string.IsNullOrWhiteSpace(filename) || filename.Contains('/') || filename.Contains('\\'))
                {
                    throw new ArgumentException("Provide a WAV file name.");
                }
            }//Validation
            return ValidatePath(VoiceProjectSettings.Load().OutputFolder.TrimEnd('/') + "/" + filename);
        }

        internal static string ValidatePath(string path)
        {
            path = path?.Replace('\\', '/');
            {
                if (string.IsNullOrWhiteSpace(path) || !path.StartsWith("Assets/", StringComparison.Ordinal)
                    || !path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
                {
                    throw new ArgumentException("Use an Assets/ path ending in .wav.");
                }
                foreach (var part in path.Split('/'))
                {
                    if (string.IsNullOrWhiteSpace(part) || part.StartsWith(".") || part.EndsWith(".")
                        || part.EndsWith("~") || part.Trim() != part || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                        || part.Contains(':') || part.Equals("Editor", StringComparison.OrdinalIgnoreCase))
                    {
                        throw new ArgumentException("Choose a valid runtime audio path under Assets/.");
                    }
                }
                RejectLinks(Path.GetFullPath(path));
            }//Validation
            return path;
        }

        static void RejectLinks(string path)
        {
            for (string item = path; item != null; item = Path.GetDirectoryName(item))
            {
                if ((File.Exists(item) || Directory.Exists(item)) && (File.GetAttributes(item) & FileAttributes.ReparsePoint) != 0)
                {
                    throw new IOException("Linked output paths are not supported.");
                }
            }
        }

        internal void CheckNewPath(string path)
        {
            path = ValidatePath(path);
            {
                if (File.Exists(path) || Directory.Exists(path) || File.Exists(path + ".meta"))
                {
                    throw new IOException("The target already exists. Choose a new path or explicitly replace a generated clip.");
                }
            }//Validation
        }

        /// <summary>Import a generation result as a new project WAV and return the imported clip.</summary>
        public Task<AudioClip> SaveAsync(VoiceGenerationResult result, string path, CancellationToken token = default) =>
            SaveAsync(result.AudioBytes, path, token);

        /// <summary>Import complete WAV bytes at an unused path under Assets.</summary>
        public async Task<AudioClip> SaveAsync(byte[] wav, string path, CancellationToken token = default)
        {
            await Awaitable.MainThreadAsync();
            CheckNewPath(path);
            return await WriteAsync(wav, ValidatePath(path), null, token);
        }

        /// <summary>Replace a selected generated WAV while keeping its asset identity.</summary>
        public Task<AudioClip> ReplaceAsync(VoiceGenerationResult result, AudioClip clip, CancellationToken token = default) =>
            ReplaceAsync(result.AudioBytes, clip, token);

        /// <summary>Write new WAV bytes to a selected generated clip while retaining its GUID.</summary>
        public async Task<AudioClip> ReplaceAsync(byte[] wav, AudioClip clip, CancellationToken token = default)
        {
            await Awaitable.MainThreadAsync();
            {
                if (clip == null)
                {
                    throw new ArgumentNullException(nameof(clip));
                }
            }//Validation
            var path = ValidatePath(AssetDatabase.GetAssetPath(clip));
            var guid = AssetDatabase.AssetPathToGUID(path);
            CheckOwner(path, guid);
            return await WriteAsync(wav, path, guid, token);
        }

        static void CheckOwner(string path, string guid)
        {
            {
                if (string.IsNullOrEmpty(guid) || !File.Exists(path) || !File.Exists(path + ".meta")
                    || AssetDatabase.AssetPathToGUID(path) != guid || AssetImporter.GetAtPath(path)?.userData != Owner + guid
                    || !AssetDatabase.IsOpenForEdit(path))
                {
                    throw new IOException("Only writable WAVs created by Voice Generation can be replaced.");
                }
            }//Validation
        }

        static async Task<string> StageAsync(byte[] wav, string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var copy = (byte[])wav.Clone();
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp~";
            try
            {
                await Task.Run(() =>
                {
                    var info = WaveData.Inspect(copy);
                    if (info.floating)
                    {
                        for (int i = info.offset; i < info.offset + info.length; i += 4)
                        {
                            float value = BitConverter.ToSingle(copy, i);
                            if (float.IsNaN(value) || float.IsInfinity(value))
                            {
                                throw new VoiceGenerationException("The WAV contains invalid audio samples.");
                            }
                        }
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    using var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    stream.Write(copy, 0, copy.Length);
                }, token);
                return temp;
            }
            catch
            {
                File.Delete(temp);
                throw;
            }
        }

        // Cancellation ends at the atomic commit. Import and rollback run synchronously on Unity's main thread.
        internal async Task<AudioClip> WriteAsync(byte[] wav, string path, string guid, CancellationToken token,
            Func<string, AudioClip> load = null)
        {
            using var operation = CancellationTokenSource.CreateLinkedTokenSource(token, SpeechLifetime.Token);
            string temp = await StageAsync(wav, Path.GetFullPath(path), operation.Token);
            string backup = temp + ".bak~";
            try
            {
                await Awaitable.MainThreadAsync();
                operation.Token.ThrowIfCancellationRequested();
                if (guid == null)
                {
                    CheckNewPath(path);
                    File.Move(temp, path);
                }
                else
                {
                    CheckOwner(ValidatePath(path), guid);
                    File.Replace(temp, path, backup);
                }
                AudioClip clip;
                try
                {
                    AssetDatabase.ImportAsset(path, Import);
                    if (guid == null)
                    {
                        var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                        if (importer == null)
                        {
                            throw new IOException("Unity did not create an audio importer.");
                        }
                        importer.userData = Owner + AssetDatabase.AssetPathToGUID(path);
                        importer.SaveAndReimport();
                    }
                    clip = load == null ? AssetDatabase.LoadAssetAtPath<AudioClip>(path) : load(path);
                    if (clip == null || clip.samples <= 0 || clip.loadState == AudioDataLoadState.Failed
                        || (guid != null && AssetDatabase.AssetPathToGUID(path) != guid))
                    {
                        throw new IOException("Unity could not import the generated WAV.");
                    }
                }
                catch
                {
                    if (guid == null)
                    {
                        if (!AssetDatabase.DeleteAsset(path))
                        {
                            File.Delete(path);
                            File.Delete(path + ".meta");
                        }
                    }
                    else
                    {
                        File.Replace(backup, path, null);
                        AssetDatabase.ImportAsset(path, Import);
                    }
                    throw;
                }
                File.Delete(backup);
                return clip;
            }
            finally
            {
                File.Delete(temp);
            }
        }

        /// <summary>Write a generated WAV to an unused absolute path outside the project.</summary>
        public Task ExportAsync(VoiceGenerationResult result, string path, CancellationToken token = default) =>
            ExportAsync(result.AudioBytes, path, token);

        /// <summary>Export to a new absolute WAV path outside this Unity project.</summary>
        public async Task ExportAsync(byte[] wav, string path, CancellationToken token = default)
        {
            string full = Path.GetFullPath(path);
            string project = Path.GetFullPath(".").TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            {
                if (!Path.IsPathFullyQualified(path) || !full.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)
                    || full.StartsWith(project, StringComparison.OrdinalIgnoreCase) || File.Exists(full))
                {
                    throw new IOException("Choose a new absolute .wav path outside the Unity project.");
                }
                RejectLinks(full);
            }//Validation
            string temp = await StageAsync(wav, full, token);
            try
            {
                token.ThrowIfCancellationRequested();
                File.Move(temp, full);
            }
            finally
            {
                File.Delete(temp);
            }
        }
    }
}
