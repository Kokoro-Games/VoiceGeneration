using System;
using System.Net;
using Newtonsoft.Json;

namespace Kokoro.VoiceStudio
{
    public sealed class VoiceServer
    {
        public string Id { get; }
        public string Name { get; }
        public Uri BaseUri { get; }
        public int TimeoutSeconds { get; }
        public int GenerationTimeoutSeconds { get; }
        public int LoadingTimeoutSeconds { get; }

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
