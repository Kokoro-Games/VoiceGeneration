using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kokoro.VoiceGeneration
{
    internal sealed class VoiceAssetTree : TreeView
    {
        const int Profiles = 1;
        const int Presets = 2;
        readonly Action<ScriptableObject> apply;
        readonly Dictionary<string, int> keys = new Dictionary<string, int>();
        bool hadProfiles;
        bool hadPresets;
        bool rebuilding;

        sealed class Row
        {
            internal string Title;
            internal ScriptableObject Asset;
        }

        internal VoiceAssetTree(Action<ScriptableObject> apply)
        {
            this.apply = apply;
            name = "voice-asset-tree";
            selectionType = SelectionType.Single;
            fixedItemHeight = 21;
            makeItem = () => new Label { enableRichText = false };
            bindItem = Bind;
            selectionChanged += SelectAsset;
            RegisterCallback<AttachToPanelEvent>(_ =>
            {
                EditorApplication.projectChanged += RefreshAssets;
                RefreshAssets();
            });
            RegisterCallback<DetachFromPanelEvent>(_ => EditorApplication.projectChanged -= RefreshAssets);
        }

        void Bind(VisualElement element, int index)
        {
            var row = GetItemDataForIndex<Row>(index);
            var label = (Label)element;
            label.text = row.Title;
            label.tooltip = row.Asset != null ? AssetDatabase.GetAssetPath(row.Asset) : row.Title;
            label.EnableInClassList("voice-tree-heading", row.Asset == null);
        }

        void SelectAsset(IEnumerable<object> selection)
        {
            var row = selection.FirstOrDefault() as Row;
            {
                if (rebuilding || row?.Asset == null)
                {
                    return;
                }
            }//Validation
            apply(row.Asset);
        }

        TreeViewItemData<Row> Group<T>(int id, string title) where T : ScriptableObject
        {
            var children = new List<TreeViewItemData<Row>>();
            var assets = AssetDatabase.FindAssets("t:" + typeof(T).Name, new[] { "Assets" })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Distinct()
                .SelectMany(AssetDatabase.LoadAllAssetsAtPath)
                .OfType<T>()
                .OrderBy(asset => asset.name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(asset => AssetDatabase.GetAssetPath(asset));
            foreach (var asset in assets)
            {
                string guid;
                long fileId;
                {
                    if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out guid, out fileId))
                    {
                        continue;
                    }
                }//Validation
                string key = guid + ":" + fileId;
                if (!keys.TryGetValue(key, out int itemId))
                {
                    itemId = keys.Count + 3;
                    keys.Add(key, itemId);
                }
                children.Add(new TreeViewItemData<Row>(itemId, new Row { Title = asset.name, Asset = asset }));
            }
            return new TreeViewItemData<Row>(id, new Row { Title = $"{title} ({children.Count})" }, children);
        }

        void RefreshAssets()
        {
            rebuilding = true;
            try
            {
                bool profilesOpen = !hadProfiles || IsExpanded(Profiles);
                bool presetsOpen = !hadPresets || IsExpanded(Presets);
                var profiles = Group<VoiceProfileSO>(Profiles, "Voice Profiles");
                var presets = Group<VoiceGenerationPresetSO>(Presets, "Presets");
                SetRootItems(new List<TreeViewItemData<Row>>
                {
                    profiles,
                    presets
                });
                Rebuild();
                if (profilesOpen)
                {
                    ExpandItem(Profiles);
                }
                if (presetsOpen)
                {
                    ExpandItem(Presets);
                }
                hadProfiles = profiles.hasChildren;
                hadPresets = presets.hasChildren;
            }
            finally
            {
                rebuilding = false;
            }
        }
    }
}
