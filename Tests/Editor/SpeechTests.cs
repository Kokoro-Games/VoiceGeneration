using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

namespace Kokoro.VoiceGeneration.Tests
{
    public sealed class SpeechTests
    {
        sealed class Handler : HttpMessageHandler
        {
            public string Path;
            public string Body;
            public byte[] Bytes = Convert.FromBase64String("UklGRiYAAABXQVZFZm10IBAAAAABAAEAgD4AAAB9AAACABAAZGF0YQIAAAAAAA==");
            public HttpStatusCode Code = HttpStatusCode.OK;
            public string Catalog = @"{""models"":[{""repo_id"":""demo"",""role"":""TTS"",""installed"":true,""incomplete"":false,""engines"":[""omnivoice""]}]}";

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                Assert.AreEqual(HttpMethod.Get, request.Method);
                Assert.IsNull(request.Content);
                Path = request.RequestUri.AbsolutePath;
                Assert.AreEqual("/api/models", Path);
                return Task.FromResult(new HttpResponseMessage(Code) { Content = new StringContent(Catalog) });
            }
        }

        Handler handler;
        HttpClient http;
        VoiceStudioClient client;

        [SetUp]
        public void Setup()
        {
            handler = new Handler();
            http = new HttpClient(handler);
            client = new VoiceStudioClient(new VoiceServer("Test", new Uri("https://example.org/api")), transport: http);
        }

        [TearDown]
        public void Cleanup()
        {
            http.Dispose();
        }

        [Test]
        public async Task RichTextSpeechForm()
        {
            var form = new SpeechForm("");
            form.Speech.value = "<b></b>";
            Assert.IsTrue(form.StripRichText.value);
            Assert.IsNotNull(form.ValidationError());
            form.StripRichText.value = false;
            var request = await form.SnapshotAsync(CancellationToken.None);
            Assert.IsFalse(request.StripRichText);
            Assert.AreEqual("<b></b>", request.Text);
        }

        [TestCase(SpeechEndpoint.Native)]
        [TestCase(SpeechEndpoint.OpenAICompatible)]
        public async Task RichTextPayload(SpeechEndpoint endpoint)
        {
            const string source = "<color=red><b>[sigh] Hi</b></color><BR/>Hello";
            var request = new VoiceGenerationRequest { Text = source, Endpoint = endpoint };
            using var content = VoiceStudioClient.BuildContent(request);
            string body = await content.ReadAsStringAsync();
            StringAssert.Contains(endpoint == SpeechEndpoint.Native ? "[sigh] Hi\nHello" : "[sigh] Hi\\nHello", body);
            StringAssert.DoesNotContain("<color", body);
            Assert.AreEqual(source, request.Text);
            request.StripRichText = false;
            using var raw = VoiceStudioClient.BuildContent(request);
            StringAssert.Contains(source, await raw.ReadAsStringAsync());
        }

        [Test]
        public void RichTextPreservesLiteralText()
        {
            const string text = "<#fff>2 < 3</color> [laugh] <unknown> <noparse><i>literal</i></noparse>";
            Assert.AreEqual("2 < 3 [laugh] <unknown> <i>literal</i>", SpeechMarkup.Strip(text));
            var request = new VoiceGenerationRequest { Text = "<size=18> </size>" };
            Assert.IsFalse(VoiceGeneration.Validate(request, client.Server).IsValid);
        }

        [Test]
        public async Task NativeReferenceAndMetadata()
        {
            using var content = VoiceStudioClient.BuildContent(new VoiceGenerationRequest
            {
                Text = "[sigh] سلام",
                Language = "moroccan arabic",
                ReferenceWav = handler.Bytes,
                ReferenceText = "original",
                Speed = 1.25f
            });
            handler.Body = Encoding.UTF8.GetString(await content.ReadAsByteArrayAsync());
            var result = new VoiceGenerationResult(handler.Bytes, client.Server.Id, "demo", 123, TimeSpan.Zero);
            foreach (string value in new[] { "[sigh] سلام", "moroccan arabic", "ref_audio", "reference.wav", "original", "1.25" })
            {
                StringAssert.Contains(value, handler.Body);
            }
            Assert.AreEqual(16000, result.SampleRate);
            Assert.AreEqual(16, result.BitsPerSample);
            Assert.AreEqual(1, result.Channels);
            Assert.AreEqual(123, result.Seed);
            Assert.AreEqual(1d / 16000, result.DurationSeconds);
            Assert.AreEqual(client.Server.Id, result.ServerId);
        }

        [Test]
        public async Task ClipEncodesAsWav()
        {
            var clip = AudioClip.Create("Reference", 256, 1, 24000, false);
            try
            {
                using var content = VoiceStudioClient.BuildContent(new VoiceGenerationRequest { Text = "Hello", ReferenceAudio = clip });
                handler.Body = Encoding.UTF8.GetString(await content.ReadAsByteArrayAsync());
                StringAssert.Contains("RIFF", handler.Body);
                StringAssert.Contains("WAVEfmt", handler.Body);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(clip);
            }
        }

        [Test]
        public async Task CompatibleProfileRequestsWav()
        {
            using var content = VoiceStudioClient.BuildContent(new VoiceGenerationRequest
            {
                Endpoint = SpeechEndpoint.OpenAICompatible,
                Text = "Hello",
                Engine = "omnivoice",
                ProfileId = "profile-1",
                Instructions = "calm",
                Seed = 42
            });
            handler.Body = await content.ReadAsStringAsync();
            StringAssert.Contains("\"voice\":\"profile-1\"", handler.Body);
            StringAssert.Contains("\"input\":\"Hello\"", handler.Body);
            StringAssert.Contains("\"response_format\":\"wav\"", handler.Body);
            StringAssert.Contains("\"model\":\"omnivoice\"", handler.Body);
            StringAssert.Contains("\"instructions\":\"calm\"", handler.Body);
            StringAssert.Contains("\"seed\":42", handler.Body);
            StringAssert.DoesNotContain("language", handler.Body);
        }

        [Test]
        public async Task InvalidRequestsDoNotUpload()
        {
            foreach (var request in new[]
            {
                new VoiceGenerationRequest(),
                new VoiceGenerationRequest { Text = "x", Speed = float.NaN },
                new VoiceGenerationRequest { Text = "x", ReferenceWav = handler.Bytes, ProfileId = "id" },
                new VoiceGenerationRequest { Text = "x", ReferenceText = "missing" },
                new VoiceGenerationRequest { Text = "x", Endpoint = SpeechEndpoint.OpenAICompatible, ReferenceWav = handler.Bytes }
            })
            {
                try
                {
                    await client.GenerateAsync(request);
                    Assert.Fail();
                }
                catch (ArgumentException)
                {
                    Assert.IsNull(handler.Path);
                }
            }
        }

        [Test]
        public async Task CancelBeforeUpload()
        {
            try
            {
                await client.GenerateAsync(new VoiceGenerationRequest { Text = "Hi" }, new CancellationToken(true));
                Assert.Fail();
            }
            catch (OperationCanceledException)
            {
                Assert.IsNull(handler.Path);
            }
        }

        [TestCase(SpeechEndpoint.Native)]
        [TestCase(SpeechEndpoint.OpenAICompatible)]
        public async Task DifferentRepositoryWithSameEngineCannotTriggerDownload(SpeechEndpoint endpoint)
        {
            try
            {
                await client.GenerateAsync(new VoiceGenerationRequest { Endpoint = endpoint, Text = "سلام", Engine = "omnivoice" });
                Assert.Fail();
            }
            catch (VoiceGenerationException e)
            {
                Assert.AreEqual(VoiceGenerationErrorCode.ModelNotInstalled, e.ErrorCode);
                StringAssert.Contains("No complete", e.Message);
                Assert.AreEqual("/api/models", handler.Path);
            }
        }

        [Test]
        public void RejectTruncatedAudio()
        {
            handler.Bytes[40] = 100;
            try
            {
                WaveData.Inspect(handler.Bytes);
                Assert.Fail();
            }
            catch (VoiceGenerationException error)
            {
                Assert.AreEqual(VoiceGenerationErrorCode.InvalidAudio, error.ErrorCode);
                StringAssert.Contains("WAV", error.Message);
            }
        }

        [Test]
        public async Task LicenseFailureIsActionable()
        {
            handler.Code = HttpStatusCode.Forbidden;
            handler.Catalog = @"{""detail"":{""code"":""model_licence_required""}}";
            try
            {
                await client.GenerateAsync(new VoiceGenerationRequest { Text = "Hi", Engine = "omnivoice" });
                Assert.Fail();
            }
            catch (VoiceGenerationException error)
            {
                Assert.AreEqual(VoiceGenerationErrorCode.LicenseRequired, error.ErrorCode);
                Assert.AreEqual(HttpStatusCode.Forbidden, error.StatusCode);
                StringAssert.Contains("license", error.Message);
            }
        }
    }
}
