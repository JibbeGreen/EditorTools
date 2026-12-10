using System.IO;
using Greeny.Actors;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Greeny.Editor.CharacterDesigning.Actors
{
    /// <summary>Who the character is: name, type, bio, portrait, handedness and which config holds it all.</summary>
    [InitializeOnLoad]
    internal sealed class IdentityPage : CharacterDesignerPage
    {
        static IdentityPage() => Register(new IdentityPage());

        public override string Id => "identity";
        public override string Title => "Identity";
        public override string Subtitle => "Name, bio and portrait: how the game introduces this character.";
        public override string IconName => "d_UnityEditor.InspectorWindow";
        public override int Order => 0;
        public override string FocusPreset => "Full";

        public override bool Supports(CharacterDesignerContext p_ctx) => ActorDesign.Controller(p_ctx) != null;

        public override VisualElement Build(CharacterDesignerContext p_ctx)
        {
            var root = new VisualElement();
            ActorController controller = ActorDesign.Controller(p_ctx);
            CharacterConfig config = controller.Config;

            if (config == null)
            {
                root.Add(DesignerUI.Notice("This character has no CharacterConfig. Assign one below."));
                root.Add(ConfigCard(p_ctx, controller, null));
                return root;
            }

            VisualElement shared = ActorDesign.SharedNotice(p_ctx, config, "config",
                                                            () => ActorDesign.MakeConfigUnique(p_ctx));
            if (shared != null) root.Add(shared);

            SerializedObject so = p_ctx.Serialize(config);

            // ---- who
            var who = new DesignerCard("Character", "Shown in the host UI, the subject file and saves.", "d_FilterByLabel");
            who.Add(p_ctx.Field(so, "displayName", "Display Name"));
            who.Add(p_ctx.Field(so, "type", "Type"));
            var bio = new TextField("Bio") { multiline = true };
            bio.AddToClassList("cd-bio");
            bio.style.minHeight = 70f;
            bio.style.whiteSpace = WhiteSpace.Normal;
            bio.BindProperty(so.FindProperty("description"));
            bio.TrackPropertyValue(so.FindProperty("description"), _ => p_ctx.MarkChanged(ChangeKind.Data));
            who.Add(bio);
            root.Add(who);

            // ---- portrait
            root.Add(PortraitCard(p_ctx, config, so));

            // ---- body
            var body = new DesignerCard("Body", "Which hand holds the weapon.", "d_AvatarSelector");
            body.Add(HandednessToggle(p_ctx, so.FindProperty("handedness")));
            root.Add(body);

            root.Add(ConfigCard(p_ctx, controller, config));
            return root;
        }

        /// <summary>Two-segment Right / Left switch for the handedness enum.</summary>
        private static VisualElement HandednessToggle(CharacterDesignerContext p_ctx, SerializedProperty p_prop)
        {
            var row = new VisualElement();
            row.AddToClassList("cd-row");
            row.Add(DesignerUI.Label("Handedness", "cd-row-label"));
            var segments = new VisualElement();
            segments.AddToClassList("cd-segments");
            segments.AddToClassList("cd-row-content");
            var buttons = new Button[2];
            void Refresh()
            {
                for (int i = 0; i < buttons.Length; i++)
                    buttons[i].EnableInClassList("cd-selected", p_prop.enumValueIndex == i);
            }
            string[] names = { "Right", "Left" };
            for (int i = 0; i < names.Length; i++)
            {
                int value = i;
                buttons[i] = new Button(() =>
                {
                    if (p_prop.enumValueIndex == value) return;
                    p_prop.enumValueIndex = value;
                    p_prop.serializedObject.ApplyModifiedProperties();
                    Refresh();
                    p_ctx.MarkChanged(ChangeKind.Visual);
                }) { text = names[i] };
                buttons[i].AddToClassList("cd-segment");
                segments.Add(buttons[i]);
            }
            Refresh();
            row.Add(segments);
            return row;
        }

        private static VisualElement PortraitCard(CharacterDesignerContext p_ctx, CharacterConfig p_config, SerializedObject p_so)
        {
            var card = new DesignerCard("Portrait", "Used by UI. Capture one from the stage, or pick a sprite.", "d_RawImage Icon");
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;

            var image = new Image { scaleMode = ScaleMode.ScaleAndCrop };
            image.style.width = 84f;
            image.style.height = 84f;
            image.style.marginRight = 8f;
            image.style.backgroundColor = new Color(0.1f, 0.1f, 0.12f);
            SetBorder(image, 6f);
            SerializedProperty prop = p_so.FindProperty("portrait");
            void Show() => image.image = prop.objectReferenceValue is Sprite s ? s.texture : null;
            Show();
            row.Add(image);

            var column = new VisualElement { style = { flexGrow = 1f } };
            var field = new ObjectField { objectType = typeof(Sprite), allowSceneObjects = false };
            field.BindProperty(prop);
            field.TrackPropertyValue(prop, _ => { Show(); p_ctx.MarkChanged(ChangeKind.Data); });
            column.Add(field);
            column.Add(DesignerUI.Button("Capture from stage", () => Capture(p_ctx, p_config), "cd-btn-accent"));
            column.Add(DesignerUI.Hint("Frames the head with the current pose and saves T_<Name>_Portrait next to the prefab."));
            row.Add(column);
            card.Add(row);
            return card;
        }

        private static void SetBorder(VisualElement p_element, float p_radius)
        {
            p_element.style.borderTopLeftRadius = p_element.style.borderTopRightRadius =
                p_element.style.borderBottomLeftRadius = p_element.style.borderBottomRightRadius = p_radius;
        }

        private static void Capture(CharacterDesignerContext p_ctx, CharacterConfig p_config)
        {
            Texture2D tex = p_ctx.Preview.Capture(256, "Head");
            if (tex == null) { p_ctx.Status = "Nothing to capture"; return; }
            string path = $"{p_ctx.Session.Folder}/T_{p_ctx.Session.Name}_Portrait.png";
            try
            {
                File.WriteAllBytes(path, tex.EncodeToPNG());
            }
            finally
            {
                Object.DestroyImmediate(tex);
            }
            bool existed = AssetDatabase.LoadMainAssetAtPath(path) != null;
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            if (!existed) p_ctx.Session.TrackCreated(path);
            if (AssetImporter.GetAtPath(path) is TextureImporter importer)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = false;
                importer.SaveAndReimport();
            }
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            p_ctx.Set(p_config, "portrait", p => p.objectReferenceValue = sprite, ChangeKind.Structure);
            p_ctx.Status = $"Portrait saved to {path}";
        }

        private static VisualElement ConfigCard(CharacterDesignerContext p_ctx, ActorController p_controller, CharacterConfig p_config)
        {
            var card = new DesignerCard("Config asset", "The CharacterConfig the pages edit (stats, voice and movement live there too).", "d_ScriptableObject Icon");
            var field = new ObjectField { objectType = typeof(CharacterConfig), allowSceneObjects = false, value = p_config };
            field.RegisterValueChangedCallback(e =>
                p_ctx.Set(p_controller, ActorDesign.ConfigField, p => p.objectReferenceValue = e.newValue, ChangeKind.Structure));
            card.Add(field);
            if (p_config != null)
                card.Add(DesignerUI.Button("Select asset", () => { Selection.activeObject = p_config; EditorGUIUtility.PingObject(p_config); }));
            return card;
        }
    }
}
