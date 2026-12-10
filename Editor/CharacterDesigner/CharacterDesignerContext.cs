using System;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Greeny.Editor.CharacterDesigning
{
    /// <summary>What pages and extensions get: the open character, the preview and helpers to edit through.</summary>
    public sealed class CharacterDesignerContext
    {
        private readonly Action<string> _setStatus;
        private readonly Action _rebuildPage;

        internal CharacterDesignerContext(CharacterDesignerSession p_session, CharacterPreview p_preview,
                                          Action<string> p_setStatus, Action p_rebuildPage)
        {
            Session = p_session;
            Preview = p_preview;
            _setStatus = p_setStatus;
            _rebuildPage = p_rebuildPage;
        }

        public CharacterDesignerSession Session { get; }
        public CharacterPreview Preview { get; }
        public CharacterDesignerProfile Profile => CharacterDesignerProfile.Active;
        public CharacterDesignerProfile.CharacterClass Class => Profile.ClassOf(Session.Asset);

        /// <summary>Short message in the window's status line.</summary>
        public string Status { set => _setStatus?.Invoke(value); }

        /// <summary>Rebuilds the open page (after it changed something its layout depends on).</summary>
        public void RebuildPage() => _rebuildPage?.Invoke();

        public void MarkChanged(ChangeKind p_kind) => Session.MarkChanged(p_kind);

        public T Find<T>() where T : Component => Session.Find<T>();

        /// <summary>
        /// A SerializedObject for a component of the character or an asset it uses. Assets are snapshotted first
        /// (<see cref="CharacterDesignerSession.Touch"/>) so Revert can undo them.
        /// </summary>
        public SerializedObject Serialize(Object p_target)
        {
            if (p_target == null) return null;
            Session.Touch(p_target);
            return new SerializedObject(p_target);
        }

        /// <summary>
        /// Binds <paramref name="p_element"/> (and its children's bindingPaths) to <paramref name="p_target"/>, and
        /// reports every value change as <paramref name="p_kind"/>.
        /// </summary>
        public SerializedObject Bind(VisualElement p_element, Object p_target, ChangeKind p_kind = ChangeKind.Data)
        {
            SerializedObject so = Serialize(p_target);
            if (so == null) return null;
            p_element.Bind(so);
            p_element.TrackSerializedObjectValue(so, _ => MarkChanged(p_kind));
            return so;
        }

        /// <summary>A bound PropertyField for one property, reporting changes as <paramref name="p_kind"/>.</summary>
        public PropertyField Field(SerializedObject p_so, string p_path, string p_label = null,
                                   ChangeKind p_kind = ChangeKind.Data)
        {
            SerializedProperty prop = p_so?.FindProperty(p_path);
            if (prop == null) return null;
            var field = new PropertyField(prop, p_label);
            field.BindProperty(prop);
            field.TrackPropertyValue(prop, _ => MarkChanged(p_kind));
            return field;
        }

        /// <summary>
        /// Copies a shared asset into the character's folder as <paramref name="p_fileName"/> (extension kept), or
        /// returns the copy made earlier. Revert deletes a copy made in this session.
        /// </summary>
        public T Fork<T>(T p_asset, string p_fileName) where T : Object
        {
            string path = $"{Session.Folder}/{p_fileName}{System.IO.Path.GetExtension(AssetDatabase.GetAssetPath(p_asset))}";
            bool existed = AssetDatabase.LoadMainAssetAtPath(path) != null;
            T copy = CharacterFactory.Fork(p_asset, Session.Folder, p_fileName);
            if (copy != null && !existed) Session.TrackCreated(path);
            return copy;
        }

        /// <summary>True when the asset lives in the character's own folder (editing it touches only them).</summary>
        public bool Owns(Object p_asset) =>
            p_asset != null && AssetDatabase.GetAssetPath(p_asset).StartsWith(Session.Folder + "/");

        /// <summary>True when the open prefab is one of the profile's class templates.</summary>
        public bool IsTemplate => Profile.IsClassPrefab(Session.Asset);

        /// <summary>
        /// Sets a property and applies it, outside the binding system (for custom widgets). Returns false when the
        /// property was not found.
        /// </summary>
        public bool Set(Object p_target, string p_path, Action<SerializedProperty> p_set, ChangeKind p_kind)
        {
            SerializedObject so = Serialize(p_target);
            SerializedProperty prop = so?.FindProperty(p_path);
            if (prop == null) return false;
            p_set(prop);
            so.ApplyModifiedProperties();
            MarkChanged(p_kind);
            return true;
        }
    }
}
