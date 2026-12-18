using System;
using System.IO;
using Newtonsoft.Json;

namespace Kokoro.VoiceStudio
{
    public sealed class VoiceProjectSettings
    {
        const string FileName = "ProjectSettings/Kokoro.VoiceStudio.json";

        public string OutputFolder { get; set; } = "Assets/Audio/Generated";
        public string DefaultEngine { get; set; } = "";
        public string DefaultLanguage { get; set; } = "";
        public bool CacheEnabled { get; set; } = true;
        public int Concurrency { get; set; } = 1;

        public static VoiceProjectSettings Load()
        {
            return File.Exists(FileName)
                ? JsonConvert.DeserializeObject<VoiceProjectSettings>(File.ReadAllText(FileName)) ?? new VoiceProjectSettings()
                : new VoiceProjectSettings();
        }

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
