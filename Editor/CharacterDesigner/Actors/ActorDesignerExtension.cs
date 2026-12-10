using Greeny.Actors;
using UnityEditor;
using UnityEngine;

namespace Greeny.Editor.CharacterDesigning.Actors
{
    /// <summary>
    /// Greeny actor hooks: roster names and portraits from the CharacterConfig, and a new character gets its own copy
    /// of the class config (named &lt;AssetName&gt;Config, display name set).
    /// </summary>
    [InitializeOnLoad]
    internal sealed class ActorDesignerExtension : CharacterDesignerExtension
    {
        static ActorDesignerExtension() => Register(new ActorDesignerExtension());

        public override string GetDisplayName(GameObject p_prefab) => ActorDesign.DisplayName(p_prefab);

        public override Texture GetPortrait(GameObject p_prefab)
        {
            Sprite portrait = ActorDesign.Config(p_prefab)?.Portrait;
            return portrait != null ? portrait.texture : null;
        }

        public override void OnCreating(CharacterCreation p_creation)
        {
            if (!p_creation.Root.TryGetComponent(out ActorController controller) || controller.Config == null) return;

            CharacterConfig config = controller.Config;
            bool own = AssetDatabase.GetAssetPath(config).StartsWith(p_creation.Folder + "/");
            if (!own)
            {
                config = CharacterFactory.Fork(config, p_creation.Folder, p_creation.AssetName + "Config");
                if (config == null) return;
                var so = new SerializedObject(controller);
                so.FindProperty(ActorDesign.ConfigField).objectReferenceValue = config;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            var configSo = new SerializedObject(config);
            configSo.FindProperty("displayName").stringValue = p_creation.DisplayName;
            if (!p_creation.IsDuplicate) configSo.FindProperty("portrait").objectReferenceValue = null;
            configSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(config);
        }
    }
}
