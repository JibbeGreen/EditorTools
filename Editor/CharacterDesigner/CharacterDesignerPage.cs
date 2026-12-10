using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace Greeny.Editor.CharacterDesigning
{
    /// <summary>
    /// One tab of the Character Designer (Identity, Appearance, Loadout...). Register an instance from an
    /// [InitializeOnLoad] static constructor with <see cref="Register"/>; pages are shown on the rail by <see cref="Order"/>.
    /// The page's UI is rebuilt whenever the character, or its structure, changes.
    /// </summary>
    public abstract class CharacterDesignerPage
    {
        private static readonly List<CharacterDesignerPage> s_pages = new();

        public static IReadOnlyList<CharacterDesignerPage> All => s_pages;

        public static void Register(CharacterDesignerPage p_page)
        {
            if (p_page == null || s_pages.Any(p => p.Id == p_page.Id)) return;
            s_pages.Add(p_page);
            s_pages.Sort((a, b) => a.Order.CompareTo(b.Order));
        }

        /// <summary>Unique key (also used to remember the last open page).</summary>
        public abstract string Id { get; }
        public abstract string Title { get; }
        /// <summary>One line under the title.</summary>
        public virtual string Subtitle => null;
        /// <summary>Editor icon name for the rail (EditorGUIUtility.IconContent).</summary>
        public virtual string IconName => "d_Prefab Icon";
        public virtual int Order => 100;

        /// <summary>Camera focus preset (by name, from the profile) the preview moves to when the page opens.</summary>
        public virtual string FocusPreset => null;

        /// <summary>False hides the page for this character (e.g. a component it lacks).</summary>
        public virtual bool Supports(CharacterDesignerContext p_ctx) => true;

        /// <summary>Builds the page's panel for the current character.</summary>
        public abstract VisualElement Build(CharacterDesignerContext p_ctx);

        /// <summary>Called when the page is hidden (another page opened, or the character closed).</summary>
        public virtual void OnHide(CharacterDesignerContext p_ctx) { }

        /// <summary>IMGUI Handles in the preview's camera while this page is open (gizmos, drag handles).</summary>
        public virtual void DrawPreviewHandles(CharacterDesignerContext p_ctx) { }
    }

    /// <summary>
    /// Project or package hooks that are not pages: naming, portraits, what happens when a character is created, and
    /// dressing the preview copy (held weapon, worn cosmetics...). Register from an [InitializeOnLoad] static constructor.
    /// </summary>
    public abstract class CharacterDesignerExtension
    {
        private static readonly List<CharacterDesignerExtension> s_extensions = new();

        public static IReadOnlyList<CharacterDesignerExtension> All => s_extensions;

        public static void Register(CharacterDesignerExtension p_extension)
        {
            if (p_extension != null && !s_extensions.Contains(p_extension)) s_extensions.Add(p_extension);
        }

        /// <summary>The name shown for a character prefab, or null to leave it to others (falls back to the asset name).</summary>
        public virtual string GetDisplayName(GameObject p_prefab) => null;

        /// <summary>A portrait for the roster, or null.</summary>
        public virtual Texture GetPortrait(GameObject p_prefab) => null;

        /// <summary>
        /// A new character's prefab instance, before it is saved as a variant: copy its data assets into
        /// <see cref="CharacterCreation.Folder"/> and point the instance at them.
        /// </summary>
        public virtual void OnCreating(CharacterCreation p_creation) { }

        /// <summary>After the new prefab is saved (and after a duplicate): register it with spawn libraries etc.</summary>
        public virtual void OnCreated(CharacterCreation p_creation) { }

        /// <summary>
        /// Dress the preview copy, which keeps only transforms, renderers and the Animator (so no scripts run in it).
        /// Read the settings from <see cref="CharacterDesignerContext.Session"/> and use
        /// <see cref="CharacterPreview.ToPreview"/> to find the matching preview transform.
        /// </summary>
        public virtual void DecoratePreview(CharacterDesignerContext p_ctx, CharacterPreview p_preview) { }

        // ------------------------------------------------------------------ dispatch

        internal static string DisplayName(GameObject p_prefab)
        {
            foreach (CharacterDesignerExtension e in s_extensions)
            {
                string name = e.GetDisplayName(p_prefab);
                if (!string.IsNullOrEmpty(name)) return name;
            }
            return p_prefab != null ? p_prefab.name : "";
        }

        internal static Texture Portrait(GameObject p_prefab)
        {
            foreach (CharacterDesignerExtension e in s_extensions)
            {
                Texture tex = e.GetPortrait(p_prefab);
                if (tex != null) return tex;
            }
            return null;
        }
    }

    /// <summary>A character being created by the New Character wizard or duplicated.</summary>
    public sealed class CharacterCreation
    {
        /// <summary>Name shown in game (may contain spaces and titles).</summary>
        public string DisplayName;
        /// <summary>File-safe name used for the folder and assets.</summary>
        public string AssetName;
        /// <summary>Folder the character's assets go into (created already).</summary>
        public string Folder;
        /// <summary>The class template, or for a duplicate the character it was copied from.</summary>
        public GameObject Source;
        public bool IsDuplicate;
        /// <summary>The instance being set up (OnCreating) or the saved prefab (OnCreated).</summary>
        public GameObject Root;

        /// <summary>Path for a new asset of the character: Folder/prefix + AssetName + suffix + extension.</summary>
        public string AssetPath(string p_prefix, string p_suffix, string p_extension) =>
            $"{Folder}/{p_prefix}{AssetName}{p_suffix}{p_extension}";
    }
}
