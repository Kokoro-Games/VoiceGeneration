using UnityEditor;
using UnityEngine.UIElements;

namespace Kokoro.VoiceGeneration
{
    internal static class VoiceGenerationUI
    {
        internal const string Common = "064f0fbad97d4fa694ad539d072a3653";
        internal const string Settings = "9982eb537f5c408c92d7bd049c136024";
        internal const string Window = "4a93346a50ed433cb683f52c70cbadc7";
        internal const string Preview = "c6d4772d08924f299be93e0f443560fb";

        internal static void AddStyles(VisualElement root, params string[] guids)
        {
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(path);
                if (sheet != null && !root.styleSheets.Contains(sheet))
                {
                    root.styleSheets.Add(sheet);
                }
            }
        }

        internal static Foldout CreateSection(string title, bool expanded, VisualElement parent, string preference = null)
        {
            string key = "Kokoro.VoiceGeneration.Foldout." + (preference ?? title);
            var wrapper = new VisualElement();
            wrapper.AddToClassList("voice-studio-section");
            var section = new Foldout { text = title };
            section.SetValueWithoutNotify(EditorPrefs.GetBool(key, expanded));
            section.RegisterValueChangedCallback(change =>
            {
                if (change.target == section)
                {
                    EditorPrefs.SetBool(key, change.newValue);
                }
            });
            wrapper.Add(section);
            parent.Add(wrapper);
            return section;
        }
    }
}
