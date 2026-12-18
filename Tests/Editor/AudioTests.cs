using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Kokoro.VoiceGeneration.Tests
{
    public sealed class AudioTests
    {
        static byte[] Wave(int frames)
        {
            var clip = AudioClip.Create("Silent test", frames, 1, 24000, false);
            try
            {
                return WaveData.Encode(clip);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(clip);
            }
        }

        [Test]
        public async Task DecodeAndPreserveExtremes()
        {
            var data = Wave(4);
            data[45] = 128;
            data[47] = 64;
            data[51] = 32;
            var audio = await VoiceAudio.DecodeAsync(data);
            Assert.AreEqual(4, audio.Frames);
            var peaks = audio.GetWaveform(2);
            Assert.AreEqual(new Vector2(-1, 0.5f), peaks[0]);
            Assert.AreEqual(new Vector2(0, 0.25f), peaks[1]);
            Assert.AreEqual(4, audio.GetWaveform(99).Length);
            Assert.Throws<ArgumentOutOfRangeException>(() => audio.GetWaveform(0));
        }

        [TestCase("Assets/../bad.wav")]
        [TestCase("Packages/bad.wav")]
        [TestCase("Assets/.hidden/bad.wav")]
        [TestCase("Assets/Editor/bad.wav")]
        [TestCase("Assets/Audio/bad.mp3")]
        public void RejectUnsafePaths(string path)
        {
            Assert.Throws<ArgumentException>(() => VoiceAssetService.ValidatePath(path));
        }

        [Test]
        public async Task ExternalExportAndCollision()
        {
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".wav");
            var wav = Wave(2400);
            try
            {
                await VoiceGeneration.Assets.ExportAsync(wav, path);
                try
                {
                    await VoiceGeneration.Assets.ExportAsync(Wave(4800), path);
                    Assert.Fail("Unexpected overwrite.");
                }
                catch (IOException)
                {
                    CollectionAssert.AreEqual(wav, File.ReadAllBytes(path));
                }
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Test]
        public async Task ImportReplaceCancelAndRollback()
        {
            var assets = VoiceGeneration.Assets;
            string path = "Assets/VoiceStudioTest_" + Guid.NewGuid().ToString("N") + ".wav";
            byte[] first = Wave(12000);
            byte[] second = Wave(24000);
            try
            {
                var clip = await assets.SaveAsync(first, path);
                string guid = AssetDatabase.AssetPathToGUID(path);
                Assert.IsNotEmpty(guid);
                Assert.Throws<IOException>(() => assets.CheckNewPath(path));
                var replacement = await assets.ReplaceAsync(second, clip);
                Assert.AreEqual(guid, AssetDatabase.AssetPathToGUID(path));
                Assert.AreEqual(1f, replacement.length, 0.01f);
                CollectionAssert.AreEqual(second, File.ReadAllBytes(path));
                try
                {
                    await assets.ReplaceAsync(first, replacement, new CancellationToken(true));
                    Assert.Fail("Expected cancellation.");
                }
                catch (OperationCanceledException)
                {
                    CollectionAssert.AreEqual(second, File.ReadAllBytes(path));
                }
                bool reachedImport = false;
                try
                {
                    await assets.WriteAsync(first, path, guid, default, _ =>
                    {
                        reachedImport = true;
                        CollectionAssert.AreEqual(first, File.ReadAllBytes(path));
                        return null;
                    });
                    Assert.Fail("Expected import failure.");
                }
                catch (IOException)
                {
                    Assert.IsTrue(reachedImport);
                    CollectionAssert.AreEqual(second, File.ReadAllBytes(path));
                    Assert.AreEqual(guid, AssetDatabase.AssetPathToGUID(path));
                    Assert.AreEqual(1f, AssetDatabase.LoadAssetAtPath<AudioClip>(path).length, 0.01f);
                }
                var importer = AssetImporter.GetAtPath(path);
                importer.userData = "";
                importer.SaveAndReimport();
                try
                {
                    await assets.ReplaceAsync(first, AssetDatabase.LoadAssetAtPath<AudioClip>(path));
                    Assert.Fail("Expected unowned asset rejection.");
                }
                catch (IOException)
                {
                    CollectionAssert.AreEqual(second, File.ReadAllBytes(path));
                }
            }
            finally
            {
                AssetDatabase.DeleteAsset(path);
            }
        }
    }
}
