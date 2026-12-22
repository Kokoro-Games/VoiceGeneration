using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

namespace Kokoro.VoiceGeneration.Tests
{
    public sealed class ElevenLabsTests
    {
#if UNITY_EDITOR_WIN
        [Test]
        public void LocalKeySurvivesNewStoreAndCanBeRemoved()
        {
            string target = "Kokoro.VoiceGeneration/Test/" + System.Guid.NewGuid();
            var store = new ElevenLabsCredentials(target);
            try
            {
                store.Save("dummy");
                var reopened = new ElevenLabsCredentials(target);
                Assert.AreEqual("dummy", reopened.Read());
                reopened.Save("replacement");
                Assert.AreEqual("replacement", store.Read());
                reopened.Clear();
                Assert.IsNull(store.Read());
            }
            finally
            {
                store.Clear();
            }
        }
#endif

        sealed class CloneHandler : HttpMessageHandler
        {
            internal int Uploads;
            internal int Generations;
            internal bool Verification;
            string name;

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                string path = request.RequestUri.AbsolutePath;
                if (path == "/v2/voices")
                {
                    string json = name == null ? @"{""voices"":[]}" :
                        @"{""voices"":[{""name"":""" + name + @""",""voice_id"":""clone""}]}";
                    return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) };
                }
                if (path == "/v1/voices/add")
                {
                    Uploads++;
                    var form = (MultipartFormDataContent)request.Content;
                    foreach (var part in form)
                    {
                        if (part is StringContent)
                        {
                            name = await part.ReadAsStringAsync();
                        }
                        else
                        {
                            StringAssert.Contains("files", part.Headers.ContentDisposition.Name);
                            Assert.AreEqual(24000, WaveData.Inspect(await part.ReadAsByteArrayAsync()).rate);
                        }
                    }
                    string json = Verification ? @"{""voice_id"":""clone"",""requires_verification"":true}" : @"{""voice_id"":""clone""}";
                    return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) };
                }
                Assert.AreEqual("/v1/text-to-speech/clone", path);
                Generations++;
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[480]) };
            }
        }

        [Test]
        public async Task ClipAndEquivalentWavReuseAccountVoice()
        {
            var handler = new CloneHandler();
            using var client = new HttpClient(handler);
            var provider = new ElevenLabsProvider(client, () => "mock");
            var clip = AudioClip.Create("Reference", 24000, 1, 24000, false);
            try
            {
                var request = new VoiceGenerationRequest { Text = "First", ReferenceAudio = clip };
                Assert.IsFalse(provider.Validate(request).IsValid);
                request.AllowElevenLabsCloning = true;
                await provider.GenerateAsync(request);
                request.ReferenceAudio = null;
                request.ReferenceWav = WaveData.Encode(clip);
                request.Text = "Second";
                await provider.GenerateAsync(request);
                Assert.AreEqual(1, handler.Uploads);
                Assert.AreEqual(2, handler.Generations);
            }
            finally
            {
                Object.DestroyImmediate(clip);
            }
        }

        [Test]
        public async Task VerificationStopsBeforeSpeech()
        {
            var handler = new CloneHandler { Verification = true };
            using var client = new HttpClient(handler);
            var provider = new ElevenLabsProvider(client, () => "mock");
            var clip = AudioClip.Create("Reference", 24000, 1, 24000, false);
            try
            {
                var request = new VoiceGenerationRequest { Text = "Test", ReferenceAudio = clip, AllowElevenLabsCloning = true };
                try
                {
                    await provider.GenerateAsync(request);
                    Assert.Fail("Expected verification.");
                }
                catch (VoiceGenerationException ex)
                {
                    StringAssert.Contains("Verify", ex.Message);
                }
                Assert.AreEqual(0, handler.Generations);
            }
            finally
            {
                Object.DestroyImmediate(clip);
            }
        }

        [Test]
        public async Task SettingsLoadOnlySpeechModels()
        {
            var handler = new Handler();
            using var client = new HttpClient(handler);
            var provider = new ElevenLabsProvider(client, () => "mock");
            var data = await provider.DiscoverAsync(true, CancellationToken.None);
            Assert.AreEqual("sample", data.Engine);
            Assert.AreEqual(1, handler.Requests);
        }

        sealed class Handler : HttpMessageHandler
        {
            internal int Requests;
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                Requests++;
                Assert.AreEqual("api.elevenlabs.io", request.RequestUri.Host);
                Assert.IsTrue(request.Headers.Contains("xi-api-key"));
                if (request.Method == HttpMethod.Post)
                {
                    Assert.AreEqual("/v1/text-to-speech/test?output_format=pcm_24000", request.RequestUri.PathAndQuery);
                    StringAssert.Contains("similarity_boost", await request.Content.ReadAsStringAsync());
                    return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[480]) };
                }
                string json = request.RequestUri.AbsolutePath == "/v1/models"
                    ? @"[{""model_id"":""sample"",""can_do_text_to_speech"":true,""languages"":[{""language_id"":""en""}]}]"
                    : @"{""voices"":[{""voice_id"":""test"",""name"":""Sample""}]}";
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) };
            }
        }

        [Test]
        public async Task SavedVoiceGeneratesPcmWaveWithoutServer()
        {
            using var client = new HttpClient(new Handler());
            var provider = new ElevenLabsProvider(client, () => "mock");
            var data = await provider.DiscoverAsync();
            Assert.AreEqual("en", data.Languages[0]);
            var profile = ScriptableObject.CreateInstance<VoiceProfileSO>();
            var preset = ScriptableObject.CreateInstance<VoiceGenerationPresetSO>();
            try
            {
                profile.Capture(new VoiceGenerationRequest { ProviderId = provider.Id, ProfileId = data.Voices[0].Id }, preset);
                var form = new SpeechForm("English");
                form.Configure(provider, data);
                form.ApplyProfile(profile);
                form.Speech.value = "Test";
                Assert.IsNull(form.ValidationError());
                var request = await form.SnapshotAsync(CancellationToken.None);
                Assert.AreEqual(profile.CreateRequest("Test").ProfileId, request.ProfileId);
                Assert.AreEqual(provider.Id, request.ProviderId);
                Assert.AreEqual("sample", request.Engine);
                var result = await provider.GenerateAsync(request);
                Assert.AreEqual(24000, result.SampleRate);
                Assert.AreEqual(16, result.BitsPerSample);
                Assert.AreEqual(0.01, result.DurationSeconds, 0.00001);
            }
            finally
            {
                Object.DestroyImmediate(profile);
                Object.DestroyImmediate(preset);
            }
        }

        [Test]
        public void SwitchingProvidersRejectsForeignVoices()
        {
            var registry = VoiceGeneration.Providers;
            var previous = registry.Active;
            try
            {
                registry.SetActive(ElevenLabsProvider.ProviderId);
                var request = new VoiceGenerationRequest { ProviderId = registry.Active.Id, ProfileId = "test", Text = "Test" };
                registry.SetActive(VoiceStudioProvider.ProviderId);
                Assert.AreEqual(VoiceGenerationErrorCode.ServerMismatch, VoiceGeneration.Validate(request).ErrorCode);
            }
            finally
            {
                registry.SetActive(previous.Id);
            }
        }
    }
}
