using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;

namespace Kokoro.VoiceStudio
{
    public static class VoiceStudio
    {
        public static VoiceAssetService Assets { get; } = new VoiceAssetService();
        public static VoicePreviewService Preview { get; } = new VoicePreviewService();

        public static async Task<AudioClip> GenerateAudioClipAsync(VoiceGenerationRequest request, string assetPath, CancellationToken token = default)
        {
            Assets.CheckNewPath(assetPath);
            var result = await GenerateAsync(request, token);
            return await Assets.SaveAsync(result, assetPath, token);
        }

        public static VoiceServerRegistry Servers { get; } = new VoiceServerRegistry();
        public static VoiceStudioClient CreateClient(string serverId = null) => Servers.CreateClient(serverId);
        public static Task<VoiceGenerationResult> GenerateAsync(VoiceGenerationRequest request, CancellationToken token = default) =>
            CreateClient().GenerateAsync(request, token);
    }

    // Access the registry on Unity's editor thread. Clients can be used independently.
    public sealed class VoiceServerRegistry
    {
        readonly string key = "Kokoro.VoiceStudio.v1." + Hash128.Compute(Application.dataPath);
        readonly Dictionary<string, string> tokens = new Dictionary<string, string>();
        readonly List<VoiceServer> servers;
        public IReadOnlyList<VoiceServer> All => servers.AsReadOnly();
        public VoiceServer Active { get; private set; }
        public event Action Changed;

        internal VoiceServerRegistry()
        {
            try
            {
                servers = JsonConvert.DeserializeObject<List<VoiceServer>>(EditorPrefs.GetString(key, "[]"));
            }
            catch (Exception)
            {
                Debug.LogWarning("VoiceStudio could not load saved servers. Using loopback.");
            }
            if (servers == null || servers.Count == 0 || servers.Any(x => x == null)
                || servers.Select(x => x.Id).Distinct().Count() != servers.Count)
            {
                servers = new List<VoiceServer> { new VoiceServer("Local Machine", new Uri("http://127.0.0.1:3900"), id: "local") };
            }
            var id = EditorPrefs.GetString(key + ".active");
            Active = servers.FirstOrDefault(x => x.Id == id) ?? servers[0];
        }

        VoiceServer Find(string id) => servers.FirstOrDefault(x => x.Id == id)
            ?? throw new ArgumentException("Unknown VoiceStudio server.");

        public void Save(VoiceServer server, string bearer = null)
        {
            {
                if (server == null)
                {
                    throw new ArgumentNullException(nameof(server));
                }
                if (servers.Any(x => x.Id != server.Id && string.Equals(x.Name, server.Name, StringComparison.OrdinalIgnoreCase)))
                {
                    throw new ArgumentException("Choose a unique server name.");
                }
                _ = new VoiceStudioClient(server, bearer);
            }//Validation
            int index = servers.FindIndex(x => x.Id == server.Id);
            if (index < 0)
            {
                servers.Add(server);
            }
            else
            {
                if (servers[index].BaseUri != server.BaseUri)
                {
                    tokens.Remove(server.Id);
                }
                servers[index] = server;
            }
            if (bearer != null)
            {
                tokens[server.Id] = bearer.Trim();
            }
            if (Active.Id == server.Id)
            {
                Active = server;
            }
            Persist();
        }

        public void SetActive(string id)
        {
            Active = Find(id);
            Persist();
        }

        public void Remove(string id)
        {
            {
                if (servers.Count == 1)
                {
                    throw new InvalidOperationException("Keep at least one server.");
                }
            }//Validation
            servers.Remove(Find(id));
            tokens.Remove(id);
            if (Active.Id == id)
            {
                Active = servers[0];
            }
            Persist();
        }

        public VoiceStudioClient CreateClient(string id = null)
        {
            var server = id == null ? Active : Find(id);
            tokens.TryGetValue(server.Id, out var token);
            return new VoiceStudioClient(server, token);
        }

        public Task<VoiceHealth> TestConnectionAsync(string id, CancellationToken token = default) =>
            CreateClient(id).CheckHealthAsync(token);

        void Persist()
        {
            EditorPrefs.SetString(key, JsonConvert.SerializeObject(servers));
            EditorPrefs.SetString(key + ".active", Active.Id);
            Changed?.Invoke();
        }
    }
}
