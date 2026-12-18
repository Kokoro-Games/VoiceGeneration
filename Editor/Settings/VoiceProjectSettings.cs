using System;
using System.IO;
using Newtonsoft.Json;

namespace Kokoro.VoiceGeneration
{
    /// <summary>Shared speech defaults stored in the project settings file.</summary>
    public sealed class VoiceProjectSettings
    {
        const string FileName = "ProjectSettings/Kokoro.VoiceGeneration.json";

        /// <summary>Default folder under Assets for importing generated WAVs.</summary>
        public string OutputFolder { get; set; } = "Assets/Audio/Generated";
        /// <summary>Engine preference used when constructing requests without a profile.</summary>
        public string DefaultEngine { get; set; } = "";
        /// <summary>Language fallback for requests without a language.</summary>
        public string DefaultLanguage { get; set; } = "";
        /// <summary>Reserved preference. Generation currently bypasses caching.</summary>
        public bool CacheEnabled { get; set; } = true;
        /// <summary>Reserved preference. No generation queue is active.</summary>
        public int Concurrency { get; set; } = 1;

        /// <summary>Read the saved preferences or create defaults when the file is absent.</summary>
        public static VoiceProjectSettings Load()
        {
            return File.Exists(FileName)
                ? JsonConvert.DeserializeObject<VoiceProjectSettings>(File.ReadAllText(FileName)) ?? new VoiceProjectSettings()
                : new VoiceProjectSettings();
        }

        /// <summary>Validate the output folder and concurrency value and persist these preferences.</summary>
        public void Save()
        {
            string folder = OutputFolder?.Trim().Replace('\\', '/').TrimEnd('/');
            {
                if (string.IsNullOrEmpty(folder) || !folder.StartsWith("Assets/", StringComparison.Ordinal))
                {
                    throw new ArgumentException("Choose a folder under Assets/.");
                }
                foreach (var part in folder.Split('/'))
                {
                    if (string.IsNullOrWhiteSpace(part) || part == "." || part == ".." || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    {
                        throw new ArgumentException("Invalid output folder.");
                    }
                }
                if (Concurrency < 1)
                {
                    throw new ArgumentException("Concurrency must be positive.");
                }
            }//Validation
            OutputFolder = folder;
            File.WriteAllText(FileName, JsonConvert.SerializeObject(this, Formatting.Indented));
        }
    }
}
