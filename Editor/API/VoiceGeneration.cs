using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace Kokoro.VoiceStudio
{
    public enum SpeechEndpoint
    {
        Native,
        OpenAICompatible
    }

    [Serializable]
    public sealed class VoiceGenerationRequest
    {
        public SpeechEndpoint Endpoint;
        // Include engine-supported reaction tags inline, for example [sigh].
        public string Text;
        public string ProfileId;
        public string PresetVoice;
        public AudioClip ReferenceAudio;
        public byte[] ReferenceWav;
        public string ReferenceText;
        public string Engine;
        public string Language;
        public string Instructions;
        public float? Speed;
        public float? DurationSeconds;
        public int? Seed;
        public int? Steps;
        public float? GuidanceScale;
        public bool? Denoise;
        public bool? PostProcess;
        public int? WavBits;
        public string EffectPreset;
        public int? MaxChunkCharacters;
        public int? CrossfadeMilliseconds;
        public int? ParagraphGapMilliseconds;
        public bool? TrimSilence;
        public bool? Pronounce;
        public float? TimeShift;
        public float? LayerPenalty;
        public float? PositionTemperature;
        public float? ClassTemperature;
        public string Emotion;
    }

    public sealed class VoiceGenerationResult
    {
        public byte[] AudioBytes { get; }
        public string ServerId { get; }
        public string RequestedEngine { get; }
        public int? Seed { get; }
        public int SampleRate { get; }
        public int Channels { get; }
        public int BitsPerSample { get; }
        public double DurationSeconds { get; }
        public TimeSpan Elapsed { get; }

        internal VoiceGenerationResult(byte[] bytes, string serverId, string engine, int? seed, TimeSpan elapsed)
        {
            var wave = WaveData.Inspect(bytes);
            AudioBytes = bytes;
            ServerId = serverId;
            RequestedEngine = engine;
            Seed = seed;
            Elapsed = elapsed;
            SampleRate = wave.rate;
            Channels = wave.channels;
            BitsPerSample = wave.bits;
            DurationSeconds = wave.duration;
        }
    }

    internal static class WaveData
    {
        internal static (int rate, int channels, int bits, double duration, int offset, int length, bool floating) Inspect(byte[] bytes)
        {
            using var reader = new BinaryReader(new MemoryStream(bytes, false));
            var stream = reader.BaseStream;
            int rate = 0, channels = 0, bits = 0, alignment = 0, length = 0;
            int offset = 0;
            bool floating = false;
            {
                if (bytes.Length < 44 || reader.ReadUInt32() != 0x46464952 ||
                    reader.ReadUInt32() != bytes.Length - 8 || reader.ReadUInt32() != 0x45564157)
                {
                    throw new VoiceStudioException("Expected a complete RIFF/WAVE file.");
                }
                while (stream.Position < stream.Length)
                {
                    if (stream.Length - stream.Position < 8)
                    {
                        throw new VoiceStudioException("Incomplete WAV chunk header.");
                    }
                    uint id = reader.ReadUInt32();
                    uint size = reader.ReadUInt32();
                    long end = stream.Position + size;
                    if (end > stream.Length)
                    {
                        throw new VoiceStudioException("Truncated WAV chunk.");
                    }
                    if (id == 0x20746D66)
                    {
                        if (size < 16 || rate != 0)
                        {
                            throw new VoiceStudioException("Invalid WAV format chunk.");
                        }
                        int format = reader.ReadUInt16();
                        channels = reader.ReadUInt16();
                        rate = reader.ReadInt32();
                        uint byteRate = reader.ReadUInt32();
                        alignment = reader.ReadUInt16();
                        bits = reader.ReadUInt16();
                        if (format == 65534 && size >= 40)
                        {
                            stream.Position += 8;
                            var subtype = new Guid(reader.ReadBytes(16));
                            format = subtype == new Guid("00000001-0000-0010-8000-00aa00389b71") ? 1 :
                                subtype == new Guid("00000003-0000-0010-8000-00aa00389b71") ? 3 : 0;
                        }
                        floating = format == 3;
                        if (!(format == 1 && bits is 8 or 16 or 24 or 32 || floating && bits == 32)
                            || rate <= 0 || channels == 0 || alignment != channels * bits / 8 || byteRate != (long)rate * alignment)
                        {
                            throw new VoiceStudioException("Invalid or unsupported WAV. Use PCM or 32-bit float.");
                        }
                    }
                    else if (id == 0x61746164)
                    {
                        if (offset != 0)
                        {
                            throw new VoiceStudioException("Multiple WAV data chunks are unsupported.");
                        }
                        offset = (int)stream.Position;
                        length = (int)size;
                    }
                    stream.Position = end + (size & 1);
                }
                if (length == 0 || alignment == 0 || length % alignment != 0)
                {
                    throw new VoiceStudioException("Missing or incomplete WAV audio frames.");
                }
            }//Validation
            return (rate, channels, bits, (double)length / alignment / rate, offset, length, floating);
        }

        internal static byte[] Encode(AudioClip clip)
        {
            var samples = new float[checked(clip.samples * clip.channels)];
            {
                if (samples.Length == 0 || !clip.GetData(samples, 0))
                {
                    throw new ArgumentException("Load the reference clip with Decompress On Load or supply WAV bytes.");
                }
            }//Validation
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            writer.Write(Encoding.ASCII.GetBytes("RIFF"));
            writer.Write(36 + samples.Length * 2);
            writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)clip.channels);
            writer.Write(clip.frequency);
            writer.Write(clip.frequency * clip.channels * 2);
            writer.Write((short)(clip.channels * 2));
            writer.Write((short)16);
            writer.Write(Encoding.ASCII.GetBytes("data"));
            writer.Write(samples.Length * 2);
            foreach (float sample in samples)
            {
                writer.Write((short)(Mathf.Clamp(sample, -1f, 1f) * 32767));
            }
            return stream.ToArray();
        }
    }
}
