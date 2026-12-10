using Greeny.Actors;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Greeny.Editor.CharacterDesigning.Actors
{
    /// <summary>Shared helpers for the Greeny actor pages: the controller, its CharacterConfig and making it unique.</summary>
    public static class ActorDesign
    {
        public const string ConfigField = "_config";

        public static ActorController Controller(CharacterDesignerContext p_ctx) => p_ctx.Find<ActorController>();

        public static CharacterConfig Config(CharacterDesignerContext p_ctx) => Controller(p_ctx)?.Config;

        public static CharacterConfig Config(GameObject p_prefab) =>
            p_prefab != null && p_prefab.TryGetComponent(out ActorController c) ? c.Config : null;

        /// <summary>True when the open prefab is one of the profile's class templates.</summary>
        public static bool IsTemplate(CharacterDesignerContext p_ctx) => p_ctx.IsTemplate;

        /// <summary>True when the config lives in the character's own folder (so editing it touches only them).</summary>
        public static bool OwnsAsset(CharacterDesignerContext p_ctx, Object p_asset) => p_ctx.Owns(p_asset);

        /// <summary>
        /// A notice for assets shared with other characters (class config, class material...), with a button that
        /// forks it into the character's folder. Null when the asset is already the character's own, or on templates.
        /// </summary>
        public static VisualElement SharedNotice(CharacterDesignerContext p_ctx, Object p_asset, string p_what,
                                                 System.Action p_makeUnique)
        {
            if (p_asset == null || OwnsAsset(p_ctx, p_asset)) return null;
            if (IsTemplate(p_ctx))
                return DesignerUI.Notice($"Class template: this {p_what} is shared by every character of the class " +
                                         "that has not made its own copy.");
            return DesignerUI.Notice($"This {p_what} ({p_asset.name}) is shared with other characters. Edits change them too.",
                                     "Make unique", p_makeUnique);
        }

        /// <summary>Copies the config into the character's folder as &lt;Name&gt;Config and points the controller at it.</summary>
        public static CharacterConfig MakeConfigUnique(CharacterDesignerContext p_ctx)
        {
            ActorController controller = Controller(p_ctx);
            CharacterConfig config = controller != null ? controller.Config : null;
            if (config == null) return null;
            CharacterConfig copy = p_ctx.Fork(config, p_ctx.Session.Name + "Config");
            if (copy == null) return null;
            p_ctx.Set(controller, ConfigField, p => p.objectReferenceValue = copy, ChangeKind.Structure);
            p_ctx.Status = $"Made {copy.name}";
            return copy;
        }

        /// <summary>The name to show: the config's display name, else the prefab name (never the config asset's name).</summary>
        public static string DisplayName(GameObject p_prefab)
        {
            CharacterConfig config = Config(p_prefab);
            if (config == null) return null;
            string name = new SerializedObject(config).FindProperty("displayName")?.stringValue;
            return string.IsNullOrWhiteSpace(name) ? null : name;
        }
    }
}
