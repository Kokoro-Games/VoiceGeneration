using System;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Kokoro.VoiceGeneration
{
    internal sealed partial class ElevenLabsProvider
    {
        static readonly SemaphoreSlim CloneLock = new(1, 1);

        async Task<string> ResolveCloneAsync(byte[] wav, string credential, CancellationToken token)
        {
            using var hash = SHA256.Create();
            string name = "VoiceStudio-" + BitConverter.ToString(hash.ComputeHash(wav), 0, 12).Replace("-", "");
            await CloneLock.WaitAsync(token);
            try
            {
                var search = await Send("v2/voices?category=cloned&search=" + name, token, credential: credential);
                var voices = JObject.Parse(Encoding.UTF8.GetString(search))["voices"] as JArray ?? throw new JsonException();
                var match = voices.FirstOrDefault(v => (string)v["name"] == name);
                if (match != null)
                {
                    return ReadCloneId(match);
                }

                token.ThrowIfCancellationRequested();
                // The HTTP request owns the multipart content. Unity cannot dispose it twice.
                var form = new MultipartFormDataContent();
                form.Add(new StringContent(name), "name");
                var file = new ByteArrayContent(wav);
                file.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
                form.Add(file, "files", "reference.wav");
                var response = await Send("v1/voices/add", token, upload: form, credential: credential);
                return ReadCloneId(JObject.Parse(Encoding.UTF8.GetString(response)));
            }
            catch (Exception ex) when (ex is JsonException or InvalidCastException or FormatException or ArgumentException)
            {
                throw new VoiceGenerationException("Invalid clone response. Check your ElevenLabs voices before retrying.", code: VoiceGenerationErrorCode.InvalidResponse);
            }
            finally
            {
                CloneLock.Release();
            }
        }

        static string ReadCloneId(JToken voice)
        {
            string id = (string)voice["voice_id"];
            {
                if ((bool?)voice["requires_verification"] == true)
                {
                    throw new VoiceGenerationException("Verify the new voice in ElevenLabs before generating speech.", code: VoiceGenerationErrorCode.AuthenticationFailed);
                }
                if (string.IsNullOrWhiteSpace(id))
                {
                    throw new JsonException();
                }
            }//Validation
            return id;
        }
    }
}
