using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Greeny.Editor.CharacterDesigning
{
    /// <summary>
    /// Looks: one card per body renderer (from the profile), each with a visibility toggle and, per material slot,
    /// a material picker and colour swatches. Recolouring a material the character shares with others first copies it
    /// into the character's folder (M_&lt;Name&gt;_&lt;Renderer&gt;[slot]); class templates edit their class materials
    /// in place.
    /// </summary>
    [InitializeOnLoad]
    internal sealed class AppearancePage : CharacterDesignerPage
    {
        static AppearancePage() => Register(new AppearancePage());

        public override string Id => "appearance";
        public override string Title => "Appearance";
        public override string Subtitle => "Body parts, materials and colours.";
        public override string IconName => "d_Material Icon";
        public override int Order => 10;
        public override string FocusPreset => "Full";

        public override bool Supports(CharacterDesignerContext p_ctx) => Renderers(p_ctx).Count > 0;

        public override VisualElement Build(CharacterDesignerContext p_ctx)
        {
            var root = new VisualElement();
            if (p_ctx.IsTemplate)
                root.Add(DesignerUI.Notice("Class template: recolouring edits the class materials, which every character " +
                                           "of the class without its own copy uses."));
            foreach (Renderer renderer in Renderers(p_ctx)) root.Add(RendererCard(p_ctx, renderer));
            return root;
        }

        private static List<Renderer> Renderers(CharacterDesignerContext p_ctx)
        {
            GameObject root = p_ctx.Session.Root;
            if (root == null) return new List<Renderer>();
            CharacterDesignerProfile profile = p_ctx.Profile;
            Transform model = root.transform.Find(profile.modelName) ?? root.transform;
            Renderer[] all = model.GetComponentsInChildren<Renderer>(true)
                .Where(r => r is SkinnedMeshRenderer || r is MeshRenderer).ToArray();
            if (profile.appearanceRenderers == null || profile.appearanceRenderers.Length == 0) return all.ToList();
            return profile.appearanceRenderers
                .Select(n => all.FirstOrDefault(r => r.name == n))
                .Where(r => r != null).ToList();
        }

        private static VisualElement RendererCard(CharacterDesignerContext p_ctx, Renderer p_renderer)
        {
            var card = new DesignerCard(ObjectNames.NicifyVariableName(p_renderer.name), null, "d_SkinnedMeshRenderer Icon");

            var visible = new Toggle { value = p_renderer.enabled, tooltip = "Show this part" };
            visible.AddToClassList("cd-toggle");
            visible.RegisterValueChangedCallback(e =>
                p_ctx.Set(p_renderer, "m_Enabled", p => p.boolValue = e.newValue, ChangeKind.Visual));
            card.AddHeaderItem(visible);
            card.EnableInClassList("cd-card-off", !p_renderer.enabled);

            Material[] materials = p_renderer.sharedMaterials;
            for (int slot = 0; slot < materials.Length; slot++)
                card.Add(SlotRow(p_ctx, p_renderer, slot, materials[slot], materials.Length > 1));
            return card;
        }

        private static VisualElement SlotRow(CharacterDesignerContext p_ctx, Renderer p_renderer, int p_slot,
                                             Material p_material, bool p_numbered)
        {
            var block = new VisualElement();
            block.AddToClassList("cd-slot");

            var head = new VisualElement();
            head.AddToClassList("cd-slot-head");
            var thumb = new Image { scaleMode = ScaleMode.ScaleAndCrop };
            thumb.AddToClassList("cd-slot-thumb");
            ShowThumb(p_ctx, thumb, p_material);
            head.Add(thumb);

            var right = new VisualElement { style = { flexGrow = 1f, flexShrink = 1f } };
            var picker = new ObjectField { objectType = typeof(Material), allowSceneObjects = false, value = p_material };
            picker.label = p_numbered ? $"Slot {p_slot}" : "Material";
            picker.RegisterValueChangedCallback(e => Assign(p_ctx, p_renderer, p_slot, e.newValue as Material, ChangeKind.Structure));
            right.Add(picker);

            if (p_material != null)
            {
                bool own = p_ctx.Owns(p_material);
                string tag = own ? "own copy" : p_ctx.IsTemplate ? "class material" : "shared";
                var tags = new VisualElement { style = { flexDirection = FlexDirection.Row } };
                tags.Add(DesignerUI.Badge(tag, own ? new Color(0.45f, 0.78f, 0.45f) : new Color(0.75f, 0.75f, 0.78f)));
                right.Add(tags);
            }
            head.Add(right);
            block.Add(head);

            string colorProp = ColorProperty(p_ctx, p_material);
            if (colorProp != null)
            {
                block.Add(new ColorSwatchGrid(p_material.GetColor(colorProp), p_ctx.Profile.palette, (color, final) =>
                {
                    Recolour(p_ctx, p_renderer, p_slot, colorProp, color, final);
                    ShowThumb(p_ctx, thumb, p_renderer.sharedMaterials[p_slot]);
                }));
            }
            else if (p_material != null)
            {
                block.Add(DesignerUI.Hint("This material's shader has no colour property to tint."));
            }
            return block;
        }

        /// <summary>
        /// Material previews come out flat grey for URP materials, so the swatch shows the albedo texture tinted by
        /// the material colour instead.
        /// </summary>
        private static void ShowThumb(CharacterDesignerContext p_ctx, Image p_thumb, Material p_material)
        {
            string colorProp = ColorProperty(p_ctx, p_material);
            Color color = colorProp != null ? p_material.GetColor(colorProp) : Color.gray;
            Texture texture = p_material == null ? null
                : p_material.HasTexture("_BaseMap") ? p_material.GetTexture("_BaseMap")
                : p_material.HasTexture("_MainTex") ? p_material.GetTexture("_MainTex") : null;
            p_thumb.image = texture;
            p_thumb.tintColor = texture != null ? color : Color.white;
            p_thumb.style.backgroundColor = color;
        }

        private static string ColorProperty(CharacterDesignerContext p_ctx, Material p_material) =>
            p_material == null ? null : p_ctx.Profile.colorProperties.FirstOrDefault(p_material.HasColor);

        /// <summary>"M_Guard_Skin" → "Skin", "M_GuardClothes" → "GuardClothes".</summary>
        private static string ShortName(Material p_material)
        {
            string name = p_material.name.StartsWith("M_") ? p_material.name.Substring(2) : p_material.name;
            int underscore = name.LastIndexOf('_');
            return underscore >= 0 && underscore < name.Length - 1 ? name.Substring(underscore + 1) : name;
        }

        private static void ReplaceEverywhere(CharacterDesignerContext p_ctx, Material p_from, Material p_to)
        {
            foreach (Renderer renderer in p_ctx.Session.Root.GetComponentsInChildren<Renderer>(true))
            {
                Material[] materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                    if (materials[i] == p_from) Assign(p_ctx, renderer, i, p_to, ChangeKind.Visual);
            }
        }

        private static void Assign(CharacterDesignerContext p_ctx, Renderer p_renderer, int p_slot, Material p_material, ChangeKind p_kind) =>
            p_ctx.Set(p_renderer, $"m_Materials.Array.data[{p_slot}]", p => p.objectReferenceValue = p_material, p_kind);

        private static void Recolour(CharacterDesignerContext p_ctx, Renderer p_renderer, int p_slot, string p_property,
                                     Color p_color, bool p_final)
        {
            Material material = p_renderer.sharedMaterials[p_slot];
            if (material == null) return;

            // A shared material is copied once, on the first recolour, and the copy replaces it on every renderer of
            // the character (skin is usually shared by body and head). Later edits go to the copy.
            if (!p_ctx.IsTemplate && !p_ctx.Owns(material))
            {
                Material copy = p_ctx.Fork(material, $"M_{p_ctx.Session.Name}_{ShortName(material)}");
                if (copy == null) { p_ctx.Status = "Could not copy the material"; return; }
                ReplaceEverywhere(p_ctx, material, copy);
                material = copy;
                p_ctx.Status = $"Made {copy.name}";
                p_ctx.RebuildPage(); // the slots now show the copy
            }

            p_ctx.Session.Touch(material);
            material.SetColor(p_property, p_color);
            EditorUtility.SetDirty(material);
            p_ctx.MarkChanged(ChangeKind.Data); // the preview copy shares the material: a repaint is enough
            p_ctx.Preview.Repaint();
        }
    }
}
