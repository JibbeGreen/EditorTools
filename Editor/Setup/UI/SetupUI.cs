using System;
using UnityEngine.UIElements;

namespace Greeny.EditorTools.Setup
{
    /// <summary>Building blocks for the setup window's pages, styled by GreenySetup.uss (gs- classes).</summary>
    static class SetupUI
    {
        public enum Tone { Neutral, Good, Warning, Bad }

        public static VisualElement Box(string className)
        {
            var box = new VisualElement();
            box.AddToClassList(className);
            return box;
        }

        public static Label Text(string text, string className)
        {
            var label = new Label(text);
            label.AddToClassList(className);
            return label;
        }

        public static Button Button(string text, Action onClick, bool primary = false)
        {
            var button = new Button(onClick) { text = text };
            button.AddToClassList("gs-btn");
            if (primary) button.AddToClassList("gs-btn-primary");
            return button;
        }

        public static Label Badge(string text, Tone tone)
        {
            var badge = Text(text, "gs-badge");
            badge.AddToClassList("gs-badge-" + tone.ToString().ToLowerInvariant());
            return badge;
        }

        public static void Heading(VisualElement root, string title, string description = null)
        {
            root.Add(Text(title, "gs-heading"));
            if (description != null) root.Add(Text(description, "gs-description"));
        }

        /// <summary>A card with a title and description on the left; add controls to the result to put them on the right.</summary>
        public static VisualElement Row(VisualElement root, VisualElement title, string description)
        {
            var row = Box("gs-row");
            var texts = Box("gs-row-texts");
            texts.Add(title);
            texts.Add(Text(description, "gs-row-description"));
            row.Add(texts);
            root.Add(row);
            return row;
        }

        public static VisualElement Row(VisualElement root, string title, string description) =>
            Row(root, Text(title, "gs-row-title"), description);

        public static void Notice(VisualElement root, string text, Tone tone)
        {
            var notice = Text(text, "gs-notice");
            notice.AddToClassList("gs-notice-" + tone.ToString().ToLowerInvariant());
            root.Add(notice);
        }
    }
}
