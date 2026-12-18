using System;
using System.Net;
using Newtonsoft.Json;

namespace Kokoro.VoiceGeneration
{
    /// <summary>Immutable connection settings without authentication credentials.</summary>
    public sealed class VoiceServer
    {
        /// <summary>Stable key used by the local connection registry.</summary>
        public string Id { get; }
        /// <summary>Name shown in the editor.</summary>
        public string Name { get; }
        /// <summary>Normalized absolute server root including a trailing slash.</summary>
        public Uri BaseUri { get; }
        /// <summary>Time limit in seconds for individual discovery calls.</summary>
        public int TimeoutSeconds { get; }
        /// <summary>Time limit in seconds for the speech HTTP request.</summary>
        public int GenerationTimeoutSeconds { get; }
        /// <summary>Time limit in seconds for model preparation.</summary>
        public int LoadingTimeoutSeconds { get; }

        /// <summary>Create a connection with a generated or supplied ID. Remote connections require HTTPS.</summary>
        [JsonConstructor]
        public VoiceServer(string name, Uri baseUri, int timeoutSeconds = 15,
            int generationTimeoutSeconds = 300, string id = null, int loadingTimeoutSeconds = 1200)
        {
            {
                if (string.IsNullOrWhiteSpace(name))
                {
                    throw new ArgumentException("Enter a server name.");
                }
                if (baseUri == null || !baseUri.IsAbsoluteUri || string.IsNullOrEmpty(baseUri.Host)
                    || baseUri.UserInfo.Length > 0 || baseUri.Query.Length > 0 || baseUri.Fragment.Length > 0)
                {
                    throw new ArgumentException("Enter an absolute server URL without credentials, query or fragment.");
                }
                bool local = baseUri.Host == "localhost" ||
                    (IPAddress.TryParse(baseUri.DnsSafeHost, out var ip) && IPAddress.IsLoopback(ip));
                if (baseUri.Scheme != "https" && !(local && baseUri.Scheme == "http"))
                {
                    throw new ArgumentException("Use HTTPS for remote VoiceStudio servers.");
                }
                if (timeoutSeconds is < 1 or > 86400 || generationTimeoutSeconds is < 1 or > 86400 || loadingTimeoutSeconds is < 1 or > 86400)
                {
                    throw new ArgumentException("Timeouts must be between 1 and 86400 seconds.");
                }
            }//Validation
            Name = name.Trim();
            BaseUri = new Uri(baseUri.AbsoluteUri.TrimEnd('/') + "/");
            TimeoutSeconds = timeoutSeconds;
            GenerationTimeoutSeconds = generationTimeoutSeconds;
            LoadingTimeoutSeconds = loadingTimeoutSeconds;
            Id = id ?? Guid.NewGuid().ToString("N");
        }
    }
}
