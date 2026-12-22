using System;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kokoro.VoiceGeneration
{
    internal sealed partial class SpeechForm
    {
        readonly ObjectField localProfile = new ObjectField("Voice profile") { objectType = typeof(VoiceProfileSO), allowSceneObjects = false };
        readonly ObjectField localPreset = new ObjectField("Preset") { objectType = typeof(VoiceGenerationPresetSO), allowSceneObjects = false };
        readonly Label assetMessage = new Label();
        string configuredServer;

        void AddAssetControls()
        {
            var section = VoiceGenerationUI.CreateSection("Profiles and presets", true, this);
            AddAssetRow(section, localProfile, "Apply the asset's voice and optional default preset. Speech text stays unchanged.");
            AddAssetRow(section, localPreset, "Apply synthesis settings only. Save a preset first to link it to a new profile.");
            assetMessage.AddToClassList("speech-note");
            section.Add(assetMessage);
        }

        void AddAssetRow(Foldout section, ObjectField field, string hint)
        {
            var row = Row();
            row.AddToClassList("speech-asset-row");
            field.AddToClassList("speech-grow");
            Field(row, field, hint);
            var apply = new Button(() => ApplySelection(field)) { text = "Apply", tooltip = hint };
            apply.SetEnabled(false);
            field.RegisterValueChangedCallback(e =>
            {
                apply.SetEnabled(e.newValue != null);
                assetMessage.text = "";
            });
            row.Add(apply);
            row.Add(new Button(() => SaveAs(field))
            {
                text = "Save as…",
                tooltip = field == localProfile ? "Save the current voice, language and selected preset as a new asset." :
                    "Save current speed and advanced settings as a new preset."
            });
            section.Add(row);
        }

        void ApplySelection(ObjectField field)
        {
            try
            {
                if (field.value is VoiceProfileSO profile)
                {
                    ApplyProfile(profile);
                }
                else if (field.value is VoiceGenerationPresetSO preset)
                {
                    ApplyPreset(preset);
                }
                assetMessage.text = "";
            }
            catch (Exception e)
            {
                assetMessage.text = e.Message;
            }
        }

        internal void ApplyProfile(VoiceProfileSO profile)
        {
            var mode = profile._source switch
            {
                VoiceSource.ServerProfile => Profile,
                VoiceSource.ReferenceAudio => Reference,
                VoiceSource.VoiceDesign => Design,
                _ => Default
            };
            string voice = ids.FirstOrDefault(x => x.Value == profile._profileId).Key;
            {
                if (mode == Profile && (profile._providerId != providerId || (profile._serverId ?? string.Empty) != (configuredServer ?? string.Empty) || voice == null))
                {
                    throw new InvalidOperationException("This voice is unavailable. Select its original server and refresh.");
                }
                if (!source.choices.Contains(mode))
                {
                    throw new InvalidOperationException("Connect to a server supporting this voice source first.");
                }
            }//Validation
            source.value = mode;
            profiles.SetValueWithoutNotify(voice ?? "Select profile…");
            language.value = profile._language ?? "";
            instructions.value = mode == Design ? profile._instructions ?? "" : "";
            SetFile(null);
            clip.value = mode == Reference ? profile._referenceAudio : null;
            transcript.value = mode == Reference ? profile._referenceText ?? "" : "";
            localProfile.value = profile;
            if (profile._defaultPreset != null)
            {
                ApplyPreset(profile._defaultPreset);
            }
            Changed?.Invoke();
        }

        internal void ApplyPreset(VoiceGenerationPresetSO preset)
        {
            stability.value = preset._stability;
            similarity.value = preset._similarityBoost;
            styleAmount.value = preset._style;
            speakerBoost.value = preset._speakerBoost;
            speed.value = preset._speed;
            duration.value = preset._durationSeconds;
            seed.value = preset._seed;
            steps.value = preset._steps;
            guidance.value = preset._guidanceScale;
            gap.value = preset._paragraphGapMilliseconds;
            denoise.value = preset._denoise;
            bits.value = ((int)preset._bitDepth).ToString();
            localPreset.value = preset;
            Changed?.Invoke();
        }

        void SaveAs(ObjectField field)
        {
            ScriptableObject asset = null;
            try
            {
                bool voice = field == localProfile;
                {
                    if (voice && source.value == Reference && (external != null || !EditorUtility.IsPersistent(clip.value)))
                    {
                        throw new InvalidOperationException("Import the recording into Assets and assign its AudioClip first.");
                    }
                    if (voice && ValidationError(false) is string error)
                    {
                        throw new InvalidOperationException(error);
                    }
                    if (seed.value < -1 || duration.value < 0 || steps.value < 0 || gap.value is < 0 or > 5000)
                    {
                        throw new InvalidOperationException("Check the advanced settings first.");
                    }
                }//Validation
                string path = EditorUtility.SaveFilePanelInProject("Save new asset", voice ? "Voice Profile" : "Generation Preset",
                    "asset", "Choose a new asset path.");
                {
                    if (string.IsNullOrEmpty(path))
                    {
                        return;
                    }
                    if (System.IO.File.Exists(path) || System.IO.File.Exists(path + ".meta"))
                    {
                        throw new InvalidOperationException("Choose a new filename. Edit existing assets in the Inspector.");
                    }
                }//Validation
                var settings = CurrentSettings();
                asset = ScriptableObject.CreateInstance(field.objectType);
                if (asset is VoiceProfileSO profile)
                {
                    profile.Capture(settings, localPreset.value as VoiceGenerationPresetSO);
                }
                else
                {
                    ((VoiceGenerationPresetSO)asset).Capture(settings);
                }
                AssetDatabase.CreateAsset(asset, path);
                field.value = asset;
                EditorGUIUtility.PingObject(asset);
                assetMessage.text = "Saved " + path;
            }
            catch (Exception e)
            {
                assetMessage.text = e.Message;
            }
            finally
            {
                if (asset != null && !EditorUtility.IsPersistent(asset))
                {
                    UnityEngine.Object.DestroyImmediate(asset);
                }
            }
        }
    }
}
