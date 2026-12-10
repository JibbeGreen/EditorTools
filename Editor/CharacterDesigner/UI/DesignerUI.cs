using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Greeny.Editor.CharacterDesigning
{
    /// <summary>Building blocks for Character Designer pages, styled by CharacterDesigner.uss (cd- classes).</summary>
    public static class DesignerUI
    {
        private const string StylePath = "Packages/com.greeny.editortools/Editor/CharacterDesigner/UI/CharacterDesigner.uss";

        public static void AddStyle(VisualElement p_element)
        {
            var sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(StylePath);
            if (sheet != null) p_element.styleSheets.Add(sheet);
        }

        public static Texture Icon(string p_name)
        {
            if (string.IsNullOrEmpty(p_name)) return null;
            GUIContent content = EditorGUIUtility.IconContent(p_name);
            return content?.image;
        }

        public static Label Label(string p_text, params string[] p_classes)
        {
            var label = new Label(p_text);
            foreach (string c in p_classes) label.AddToClassList(c);
            return label;
        }

        /// <summary>Grey explanatory text that wraps.</summary>
        public static Label Hint(string p_text) => Label(p_text, "cd-hint");

        /// <summary>A coloured warning strip with an optional action.</summary>
        public static VisualElement Notice(string p_text, string p_action = null, Action p_onAction = null)
        {
            var row = new VisualElement();
            row.AddToClassList("cd-notice");
            row.Add(Label(p_text, "cd-notice-text"));
            if (p_action != null) row.Add(Button(p_action, p_onAction, "cd-notice-btn"));
            return row;
        }

        public static Button Button(string p_text, Action p_onClick, params string[] p_classes)
        {
            var button = new Button(p_onClick) { text = p_text };
            button.AddToClassList("cd-btn");
            foreach (string c in p_classes) button.AddToClassList(c);
            return button;
        }

        public static Button IconButton(string p_icon, string p_tooltip, Action p_onClick, params string[] p_classes)
        {
            var button = new Button(p_onClick) { tooltip = p_tooltip };
            button.AddToClassList("cd-icon-btn");
            foreach (string c in p_classes) button.AddToClassList(c);
            button.Add(new Image { image = Icon(p_icon), scaleMode = ScaleMode.ScaleToFit });
            return button;
        }

        /// <summary>A small rounded tag (class badge, "shared", counts...).</summary>
        public static Label Badge(string p_text, Color p_color)
        {
            Label badge = Label(p_text, "cd-badge");
            badge.style.backgroundColor = new Color(p_color.r, p_color.g, p_color.b, 0.22f);
            badge.style.borderTopColor = badge.style.borderBottomColor =
                badge.style.borderLeftColor = badge.style.borderRightColor = p_color;
            badge.style.color = Color.Lerp(p_color, Color.white, 0.45f);
            return badge;
        }

        /// <summary>A label + content row inside a card.</summary>
        public static VisualElement Row(string p_label, VisualElement p_content)
        {
            var row = new VisualElement();
            row.AddToClassList("cd-row");
            row.Add(Label(p_label, "cd-row-label"));
            p_content.AddToClassList("cd-row-content");
            row.Add(p_content);
            return row;
        }
    }

    /// <summary>A titled, rounded panel. Children added to it go into its body.</summary>
    public sealed class DesignerCard : VisualElement
    {
        private readonly VisualElement _body;
        private readonly VisualElement _header;

        public DesignerCard(string p_title, string p_subtitle = null, string p_icon = null)
        {
            AddToClassList("cd-card");
            _header = new VisualElement();
            _header.AddToClassList("cd-card-header");
            if (p_icon != null)
                _header.Add(new Image { image = DesignerUI.Icon(p_icon), scaleMode = ScaleMode.ScaleToFit, name = "icon" });
            var titles = new VisualElement();
            titles.AddToClassList("cd-card-titles");
            titles.Add(DesignerUI.Label(p_title, "cd-card-title"));
            if (!string.IsNullOrEmpty(p_subtitle)) titles.Add(DesignerUI.Label(p_subtitle, "cd-card-subtitle"));
            _header.Add(titles);
            hierarchy.Add(_header);

            _body = new VisualElement();
            _body.AddToClassList("cd-card-body");
            hierarchy.Add(_body);
        }

        public override VisualElement contentContainer => _body;

        /// <summary>Adds an element to the right side of the header (a toggle, a button...).</summary>
        public void AddHeaderItem(VisualElement p_element)
        {
            p_element.AddToClassList("cd-card-header-item");
            _header.Add(p_element);
        }
    }
}
