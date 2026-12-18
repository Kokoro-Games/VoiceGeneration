using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

namespace Kokoro.VoiceStudio.Tests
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
                catch (VoiceStudioException)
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
                catch (VoiceStudioException)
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
