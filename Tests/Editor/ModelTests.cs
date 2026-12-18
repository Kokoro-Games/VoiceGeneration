using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

namespace Kokoro.VoiceGeneration.Tests
{
    public sealed class ModelTests
    {
        sealed class Server : HttpMessageHandler
        {
            internal bool Loading;
            internal int Posts;
            internal bool Installed;
            internal bool Mismatch;
            internal bool Ready;

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                string json;
                switch (request.Method + " " + request.RequestUri.AbsolutePath)
                {
                    case "GET /models":
                        if (Installed)
                        {
                            json = @"{""models"":[{""role"":""TTS"",""repo_id"":""k2-fsa/OmniVoice"",""engines"":[""omnivoice""],""installed"":true,""incomplete"":false}]}";
                            break;
                        }
                        json = @"{""models"":[{""repo_id"":""ready"",""installed"":true,""incomplete"":false},
                            {""repo_id"":""partial"",""installed"":true,""incomplete"":true},
                            {""repo_id"":""unknown"",""installed"":true},
                            {""repo_id"":""missing"",""installed"":false,""incomplete"":false}]}";
                        break;
                    case "GET /model/loaded":
                        json = @"{""models"":[{""id"":""tts"",""unloadable"":true},{""id"":""asr"",""unloadable"":false}]}";
                        break;
                    case "GET /model/status":
                        if (Ready)
                        {
                            json = @"{""status"":""ready"",""loaded"":true,""loading"":false,""checkpoint"":""k2-fsa/OmniVoice""}";
                            break;
                        }
                        json = Loading ? @"{""status"":""loading"",""loaded"":false,""loading"":true,""progress"":73}"
                            : @"{""status"":""idle"",""loaded"":false,""loading"":false}";
                        break;
                    case "GET /system/info":
                        json = Mismatch ? @"{""model_checkpoint"":""other""}" : @"{""model_checkpoint"":""k2-fsa/OmniVoice""}";
                        break;
                    case "POST /generate":
                        var wav = Convert.FromBase64String("UklGRiYAAABXQVZFZm10IBAAAAABAAEAgD4AAAB9AAACABAAZGF0YQIAAAAAAA==");
                        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(wav) });
                    case "POST /setup/warmup":
                        Posts++;
                        Ready = true;
                        json = @"{""status"":""warmup_started""}";
                        break;
                    case "POST /model/unload/tts":
                        Posts++;
                        json = @"{""unloaded"":""tts"",""success"":true}";
                        break;
                    default:
                        throw new AssertionException("Unexpected route " + request.RequestUri.AbsolutePath);
                }
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) });
            }
        }

        sealed class StageRecorder : IProgress<VoiceGenerationProgress>
        {
            internal readonly System.Collections.Generic.List<VoiceGenerationStage> Stages = new();
            internal CancellationTokenSource CancelBeforeSubmission;

            public void Report(VoiceGenerationProgress value)
            {
                Stages.Add(value.Stage);
                if (value.Stage == VoiceGenerationStage.Generating)
                {
                    CancelBeforeSubmission?.Cancel();
                }
            }
        }

        [Test]
        public async Task ProgressStopsOnCancellationBeforeSubmission()
        {
            using var http = new HttpClient(new Server { Installed = true, Ready = true });
            var client = new VoiceStudioClient(new VoiceServer("Test", new Uri("https://example.org")), transport: http);
            var request = new VoiceGenerationRequest { Text = "Hello", Engine = "omnivoice" };
            var progress = new StageRecorder();
            await client.GenerateAsync(request, progress);
            CollectionAssert.AreEqual(new[]
            {
                VoiceGenerationStage.Validating,
                VoiceGenerationStage.LoadingModel,
                VoiceGenerationStage.Generating,
                VoiceGenerationStage.ProcessingAudio,
                VoiceGenerationStage.Completed
            }, progress.Stages);

            using var cancellation = new CancellationTokenSource();
            progress.Stages.Clear();
            progress.CancelBeforeSubmission = cancellation;
            try
            {
                await client.GenerateAsync(request, progress, cancellation.Token);
                Assert.Fail("Expected cancellation.");
            }
            catch (OperationCanceledException)
            {
                Assert.AreEqual(VoiceGenerationStage.Generating, progress.Stages[progress.Stages.Count - 1]);
            }
        }

        [Test]
        public void PublicApiValidatesLocally()
        {
            var server = new VoiceServer("Test", new Uri("https://example.org"));
            var request = new VoiceGenerationRequest { Text = "Hello", ServerId = server.Id };
            Assert.IsTrue(VoiceGeneration.Validate(request, server).IsValid);
            request.ServerId = "other";
            Assert.AreEqual(VoiceGenerationErrorCode.ServerMismatch, VoiceGeneration.Validate(request, server).ErrorCode);
            Assert.IsFalse(VoiceGeneration.Validate(request, server).IsValid);
            request.ServerId = server.Id;
            request.ReferenceWav = new byte[5];
            Assert.IsFalse(VoiceGeneration.Validate(request, server).IsValid);
            request.ReferenceWav = null;
            request.Endpoint = SpeechEndpoint.OpenAICompatible;
            request.WavBits = 24;
            Assert.IsFalse(VoiceGeneration.Validate(request, server).IsValid);
            request.WavBits = null;
            request.Engine = "unsupported";
            Assert.IsFalse(VoiceGeneration.Validate(request, server).IsValid);
        }

        [Test]
        public async Task PublicApiProfileAndTransientClip()
        {
            var active = VoiceGeneration.Servers.Active;
            using var http = new HttpClient(new Server { Installed = true, Ready = true });
            var client = new VoiceStudioClient(new VoiceServer("Test", new Uri("https://example.org")), transport: http);
            var profile = ScriptableObject.CreateInstance<VoiceProfileSO>();
            var preset = ScriptableObject.CreateInstance<VoiceGenerationPresetSO>();
            AudioClip clip = null;
            try
            {
                profile.Capture(new VoiceGenerationRequest { Language = "fr", ServerId = client.Server.Id, ProfileId = "voice" }, null);
                preset.Capture(new VoiceGenerationRequest { Speed = 1.25f });
                var request = VoiceGeneration.CreateRequest("Bonjour", profile, preset);
                Assert.AreEqual("fr", request.Language);
                Assert.AreEqual(1.25f, request.Speed);
                Assert.AreEqual(client.Server.Id, (await client.GenerateAsync("Bonjour", profile, preset)).ServerId);
                clip = await client.GenerateClipAsync(request);
                Assert.AreEqual(16000, clip.frequency);
                Assert.IsFalse(UnityEditor.AssetDatabase.Contains(clip));
                Assert.AreSame(active, VoiceGeneration.Servers.Active);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(clip);
                UnityEngine.Object.DestroyImmediate(profile);
                UnityEngine.Object.DestroyImmediate(preset);
            }
        }

        [Test]
        public async Task WarmUpOnlyMatchingInstalledCheckpointOnce()
        {
            var server = new Server();
            using var http = new HttpClient(server);
            var client = new VoiceStudioClient(new VoiceServer("Test", new Uri("https://example.org")), transport: http);
            const string repo = "k2-fsa/OmniVoice";
            foreach (bool installed in new[] { false, true })
            {
                server.Installed = installed;
                server.Mismatch = installed;
                try
                {
                    await client.LoadModelAsync(repo);
                    Assert.Fail();
                }
                catch (VoiceGenerationException)
                {
                    Assert.AreEqual(0, server.Posts);
                }
            }
            server.Mismatch = false;
            Assert.IsTrue((await client.LoadModelAsync(repo)).Loaded);
            Assert.IsTrue((await client.LoadModelAsync(repo)).Loaded);
            Assert.AreEqual(1, server.Posts);
        }

        [Test]
        public async Task OnlyCompleteModelsAndNoImplicitLoad()
        {
            var server = new Server();
            using var http = new HttpClient(server);
            var client = new VoiceStudioClient(new VoiceServer("Test", new Uri("https://example.org")), transport: http);
            var models = await client.GetInstalledModelsAsync();
            Assert.AreEqual(1, models.Count);
            Assert.AreEqual("ready", models[0].Repository);
            Assert.AreEqual("idle", (await client.WaitForModelAsync()).State);
            Assert.AreEqual(0, server.Posts);
        }

        [Test]
        public async Task ReleaseRequiresResidentUnloadableModelAndNoLoadInProgress()
        {
            var server = new Server();
            using var http = new HttpClient(server);
            var client = new VoiceStudioClient(new VoiceServer("Test", new Uri("https://example.org")), transport: http);
            foreach (string id in new[] { "asr", "missing", "tts" })
            {
                server.Loading = id == "tts";
                try
                {
                    await client.UnloadModelAsync(id);
                    Assert.Fail();
                }
                catch (VoiceGenerationException)
                {
                    Assert.AreEqual(0, server.Posts);
                }
            }
            server.Loading = false;
            await client.UnloadModelAsync("tts");
            Assert.AreEqual(1, server.Posts);
        }
    }
}
