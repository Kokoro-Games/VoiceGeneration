using System;
using System.Threading;
using System.Threading.Tasks;
using Kokoro.VoiceGeneration;
using NUnit.Framework;
using UnityEngine;
using Generation = Kokoro.VoiceGeneration.VoiceGeneration;

namespace VoiceGenerationIntegration.Tests
{
    // Keep this assembly outside InternalsVisibleTo so it exercises the consumer contract.
    public sealed class PublicApiTests
    {
        [Test]
        public void ProfileAndPresetBuildAnIndependentRequest()
        {
            var profile = ScriptableObject.CreateInstance<VoiceProfileSO>();
            var preset = ScriptableObject.CreateInstance<VoiceGenerationPresetSO>();
            try
            {
                var request = Generation.CreateRequest("Hello", profile, preset);
                request.Speed = 1.25f;
                var client = Generation.CreateClient();
                var validation = Generation.Validate(request, client.Server);
                Assert.IsTrue(validation.IsValid, validation.Message);
                Assert.AreEqual(preset._speed, profile.CreateRequest("Again", preset).Speed);
                Assert.AreEqual("k2-fsa/OmniVoice", VoiceStudioClient.OmniVoiceRepository);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(profile);
                UnityEngine.Object.DestroyImmediate(preset);
            }
        }

        [Test]
        public void ClientInterfacesKeepBothGenerationSignatures()
        {
            var active = Generation.Servers.Active;
            var target = new VoiceServer("Test", new Uri("https://example.org"));
            var transport = new VoiceStudioClient(target);
            IVoiceStudioClient original = transport;
            IVoiceGenerationProvider client = new VoiceStudioProvider(transport);
            var request = new VoiceGenerationRequest { Text = "Hello", ServerId = target.Id };
            Assert.IsTrue(Generation.Validate(request, target).IsValid);
            Assert.AreEqual(VoiceGenerationErrorCode.ServerMismatch, Generation.Validate(request).ErrorCode);
            Assert.AreSame(active, Generation.Servers.Active);

            var cancelled = new CancellationToken(true);
            Assert.CatchAsync<OperationCanceledException>(async () =>
            {
                await original.GenerateAsync(request, cancelled);
            });
            Assert.CatchAsync<OperationCanceledException>(async () =>
            {
                await client.GenerateAsync(request, new Progress<VoiceGenerationProgress>(), cancelled);
            });
        }

        sealed class OfflineProvider : IVoiceGenerationProvider
        {
            public string Id => "test-offline";
            public string DisplayName => "Offline test";
            public int Calls { get; private set; }
            public string LastText { get; private set; }

            public VoiceValidationResult Validate(VoiceGenerationRequest request) =>
                new VoiceValidationResult(request.Text == "Test", "Expected test text");

            public Task<VoiceGenerationResult> GenerateAsync(VoiceGenerationRequest request,
                IProgress<VoiceGenerationProgress> progress = null, CancellationToken token = default)
            {
                token.ThrowIfCancellationRequested();
                Calls++;
                LastText = request.Text;
                var bytes = Convert.FromBase64String("UklGRiYAAABXQVZFZm10IBAAAAABAAEAgD4AAAB9AAACABAAZGF0YQIAAAAAAA==");
                progress?.Report(new VoiceGenerationProgress(VoiceGenerationStage.Completed, "Ready"));
                return Task.FromResult(new VoiceGenerationResult(bytes, null, "offline", null, TimeSpan.Zero, Id));
            }
        }

        [Test]
        public async Task ExternalProviderDispatchAndProfileIsolation()
        {
            var registry = Generation.Providers;
            var original = registry.Active;
            var offline = new OfflineProvider();
            registry.Register(offline);
            try
            {
                Assert.AreSame(original, registry.Active);
                Assert.Throws<ArgumentException>(() => registry.Register(offline));
                registry.SetActive(offline.Id);
                var request = Generation.CreateRequest("<b>Test</b>");
                Assert.IsTrue(request.StripRichText);
                Assert.IsTrue(Generation.Validate(request).IsValid);
                Assert.AreEqual(offline.Id, (await Generation.GenerateAsync(request)).ProviderId);
                Assert.AreEqual("Test", offline.LastText);
                Assert.AreEqual("<b>Test</b>", request.Text);
                request.StripRichText = false;
                Assert.IsFalse(Generation.Validate(request).IsValid);
                request.StripRichText = true;
                var clip = await Generation.GenerateClipAsync(request);
                UnityEngine.Object.DestroyImmediate(clip);
                request.ServerId = Generation.Servers.Active.Id;
                Assert.IsFalse(Generation.Validate(request).IsValid);
                request.ServerId = null;
                request.ProviderId = VoiceStudioProvider.ProviderId;
                Assert.IsFalse(Generation.Validate(request).IsValid);
                Assert.ThrowsAsync<VoiceGenerationException>(async () =>
                {
                    await Generation.GenerateAsync(request);
                });
                Assert.AreEqual(2, offline.Calls);
            }
            finally
            {
                registry.SetActive(original.Id);
                registry.Unregister(offline.Id);
            }
            Assert.AreSame(original, registry.Active);
        }

        [Test]
        public async Task DecodeCreatesAnUnimportedClip()
        {
            var wav = Convert.FromBase64String("UklGRiYAAABXQVZFZm10IBAAAAABAAEAgD4AAAB9AAACABAAZGF0YQIAAAAAAA==");
            var audio = await VoiceAudio.DecodeAsync(wav);
            var clip = audio.CreateClip();
            try
            {
                Assert.AreEqual(16000, clip.frequency);
                Assert.IsFalse(UnityEditor.AssetDatabase.Contains(clip));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(clip);
            }
        }
    }
}
