using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

namespace Kokoro.VoiceGeneration.Tests
{
    public class DiscoveryTests
    {
        sealed class Handler : HttpMessageHandler
        {
            public string Json = "{}";
            public HttpStatusCode Status = HttpStatusCode.OK;
            public string Path;
            public string Auth;

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                Path = request.RequestUri.AbsolutePath;
                Auth = request.Headers.Authorization?.ToString();
                return Task.FromResult(new HttpResponseMessage(Status) { Content = new StringContent(Json) });
            }
        }

        static VoiceServer Remote() => new VoiceServer("Remote", new Uri("https://example.org/voice"));

        [Test]
        public void RejectUnsafeUrls()
        {
            Assert.Throws<ArgumentException>(() => new VoiceServer("Remote", new Uri("http://example.org")));
            Assert.Throws<ArgumentException>(() => new VoiceServer("Remote", new Uri("https://user@example.org")));
            Assert.Throws<ArgumentException>(() => new VoiceServer("Remote", new Uri("https://example.org/?key=secret")));
        }

        [Test]
        public async Task PreservePathAndUnknownCapabilities()
        {
            var handler = new Handler { Json = @"{""backends"":[{""id"":""demo"",""supports_cloning"":false}]}" };
            using var http = new HttpClient(handler);
            var engines = await new VoiceStudioClient(Remote(), "demo", http).GetEnginesAsync();
            Assert.AreEqual("/voice/engines/tts", handler.Path);
            Assert.AreEqual("Bearer demo", handler.Auth);
            Assert.AreEqual(false, engines.Backends[0].SupportsCloning);
            Assert.IsNull(engines.Backends[0].SupportsEmotion);
        }

        [Test]
        public async Task ErrorsDoNotExposeResponseOrToken()
        {
            var handler = new Handler { Json = "private", Status = HttpStatusCode.Unauthorized };
            using var http = new HttpClient(handler);
            try
            {
                await new VoiceStudioClient(Remote(), "secret", http).CheckHealthAsync();
                Assert.Fail();
            }
            catch (VoiceGenerationException e)
            {
                Assert.AreEqual(HttpStatusCode.Unauthorized, e.StatusCode);
                StringAssert.DoesNotContain("private", e.Message);
                StringAssert.DoesNotContain("secret", e.Message);
            }
        }

        [Test]
        public async Task RejectMalformedVoiceList()
        {
            using var http = new HttpClient(new Handler());
            try
            {
                await new VoiceStudioClient(Remote(), transport: http).GetVoicesAsync();
                Assert.Fail();
            }
            catch (VoiceGenerationException)
            {
            }
        }

        [Test]
        public async Task CancellationStopsBeforeDispatch()
        {
            var handler = new Handler();
            using var http = new HttpClient(handler);
            try
            {
                await new VoiceStudioClient(Remote(), transport: http).CheckHealthAsync(new CancellationToken(true));
                Assert.Fail();
            }
            catch (OperationCanceledException)
            {
                Assert.IsNull(handler.Path);
            }
        }

        [Test, Explicit("Requires a running local VoiceStudio server")]
        public async Task LocalDiscovery()
        {
            var client = new VoiceStudioClient(new VoiceServer("Local", new Uri("http://127.0.0.1:3900")));
            Assert.AreEqual("ok", (await client.CheckHealthAsync()).Status);
            Assert.IsNotEmpty((await client.GetCapabilitiesAsync()).Protocol);
            Assert.IsNotEmpty((await client.GetEnginesAsync()).Backends);
            Assert.IsNotNull(await client.GetVoicesAsync());
        }
    }
}
