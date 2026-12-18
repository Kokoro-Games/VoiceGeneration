using System;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kokoro.VoiceGeneration.Tests
{
    public sealed class VoiceAssetTests
    {
        VoiceProfileSO profile;
        VoiceGenerationPresetSO preset;

        [SetUp]
        public void Create()
        {
            profile = ScriptableObject.CreateInstance<VoiceProfileSO>();
            preset = ScriptableObject.CreateInstance<VoiceGenerationPresetSO>();
        }

        [TearDown]
        public void Cleanup()
        {
            UnityEngine.Object.DestroyImmediate(profile);
            UnityEngine.Object.DestroyImmediate(preset);
        }

        [Test]
        public void PresetOverrideAndNewRequestsPreserveVoice()
        {
            preset.Capture(new VoiceGenerationRequest { Seed = 71, DurationSeconds = 2, WavBits = 24, Denoise = false });
            profile.Capture(new VoiceGenerationRequest { Instructions = "low pitch", Language = "english" }, preset);
            var first = profile.CreateRequest("One");
            Assert.AreEqual(71, first.Seed);
            Assert.AreEqual(24, first.WavBits);
            Assert.IsFalse(first.Denoise.Value);
            Assert.IsNull(first.Speed);
            Assert.AreEqual(2, first.DurationSeconds);
            first.Instructions = "edited";
            var other = ScriptableObject.CreateInstance<VoiceGenerationPresetSO>();
            try
            {
                var next = profile.CreateRequest("Two", other);
                Assert.AreEqual("Two", next.Text);
                Assert.AreEqual("low pitch", next.Instructions);
                Assert.AreEqual("english", next.Language);
                Assert.IsNull(next.Seed);
                Assert.IsNull(next.DurationSeconds);
                Assert.AreEqual(1, next.Speed);
                Assert.AreEqual(71, profile.CreateRequest("Three").Seed);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(other);
            }
        }

        [Test]
        public async Task WrongServerIsRejectedBeforeDispatch()
        {
            profile.Capture(new VoiceGenerationRequest { ProfileId = "voice", ServerId = "original" }, null);
            var client = new VoiceStudioClient(new VoiceServer("Other", new Uri("https://example.invalid")));
            try
            {
                await client.GenerateAsync(profile.CreateRequest("Hello"));
                Assert.Fail();
            }
            catch (VoiceGenerationException e)
            {
                StringAssert.Contains("another server", e.Message);
            }
        }

        [Test]
        public void ReferenceRoundTripAndMissingClip()
        {
            var clip = AudioClip.Create("Voice", 1024, 1, 24000, false);
            try
            {
                profile.Capture(new VoiceGenerationRequest { ReferenceAudio = clip, ReferenceText = "Original" }, null);
                var result = profile.CreateRequest("New");
                Assert.AreSame(clip, result.ReferenceAudio);
                Assert.AreEqual("Original", result.ReferenceText);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(clip);
            }
            Assert.Throws<InvalidOperationException>(() => profile.CreateRequest("Missing"));
        }

        [Test]
        public void InspectorsUseNativeBoundFields()
        {
            foreach (var asset in new ScriptableObject[] { profile, preset })
            {
                var inspector = UnityEditor.Editor.CreateEditor(asset);
                try
                {
                    var root = inspector.CreateInspectorGUI();
                    Assert.NotNull(root);
                    Assert.IsNotEmpty(root.Query<Foldout>().ToList());
                    Assert.IsTrue(root.Query<Button>().ToList().Any(x => x.text == "Apply in Voice Generation"));
                    Assert.IsTrue(root.Query<VisualElement>().ToList().OfType<IBindable>()
                        .Any(x => x.bindingPath == (asset == profile ? "source" : "speed")));
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(inspector);
                }
            }
        }

        [Test]
        public async Task ApplyingLinkedPresetPreservesDialogue()
        {
            var form = new SpeechForm("");
            form.Configure(VoiceGeneration.Providers.Active, new VoiceProviderCapabilities { SupportsSpeed = true, SupportsAdvancedSettings = true });
            form.Speech.value = "Keep this line";
            preset.Capture(new VoiceGenerationRequest { Speed = 1.5f, Seed = 55 });
            profile.Capture(new VoiceGenerationRequest(), preset);
            form.ApplyProfile(profile);
            var result = await form.SnapshotAsync(default);
            Assert.AreEqual("Keep this line", result.Text);
            Assert.AreEqual(1.5f, result.Speed);
            Assert.AreEqual(55, result.Seed);
        }

        [Test]
        public async Task PlainTextCapabilitiesOmitHiddenPresetValues()
        {
            var form = new SpeechForm("english");
            form.Configure(VoiceGeneration.Providers.Active, new VoiceProviderCapabilities());
            form.Speech.value = "Line";
            form.ApplyPreset(preset);
            Assert.IsNull(form.ValidationError());
            var request = await form.SnapshotAsync(default);
            Assert.IsNull(request.Speed);
            Assert.IsNull(request.Language);
            Assert.IsNull(request.Engine);
            Assert.IsNull(request.WavBits);
            Assert.IsNull(request.GuidanceScale);
        }

        [Test]
        public void PersistLinkedProfile()
        {
            string prefix = "Assets/VoiceStudio_" + Guid.NewGuid().ToString("N");
            string settings = prefix + "_preset.asset";
            string voice = prefix + "_profile.asset";
            try
            {
                preset.Capture(new VoiceGenerationRequest { Steps = 22 });
                AssetDatabase.CreateAsset(preset, settings);
                profile.Capture(new VoiceGenerationRequest { Instructions = "young adult" }, preset);
                AssetDatabase.CreateAsset(profile, voice);
                AssetDatabase.ImportAsset(voice, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                var restored = AssetDatabase.LoadAssetAtPath<VoiceProfileSO>(voice);
                Assert.AreEqual(preset, restored._defaultPreset);
                Assert.AreEqual(22, restored.CreateRequest("Saved").Steps);
                Assert.AreEqual("young adult", restored._instructions);
            }
            finally
            {
                AssetDatabase.DeleteAsset(voice);
                AssetDatabase.DeleteAsset(settings);
            }
        }
    }
}
