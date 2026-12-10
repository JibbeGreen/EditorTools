using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Greeny.Editor.CharacterDesigning
{
    /// <summary>What an edit touched, so the window only rebuilds what it must.</summary>
    public enum ChangeKind
    {
        /// <summary>Data only (names, numbers): nothing to redraw in the preview.</summary>
        Data = 0,
        /// <summary>Looks (materials, offsets, attachments): the preview copy is rebuilt.</summary>
        Visual = 1,
        /// <summary>Components or hierarchy changed: the preview and the page are rebuilt.</summary>
        Structure = 2,
    }

    /// <summary>
    /// The character being edited: the prefab's contents loaded in isolation (PrefabUtility.LoadPrefabContents), plus
    /// the assets edited alongside it (its config, materials...). Nothing reaches disk until <see cref="Save"/>;
    /// <see cref="Revert"/> reloads the prefab and restores the touched assets from snapshots.
    /// </summary>
    public sealed class CharacterDesignerSession : IDisposable
    {
        private readonly Dictionary<Object, string> _assetSnapshots = new();
        private readonly List<string> _createdAssets = new();

        public string Path { get; }
        /// <summary>The prefab asset on disk.</summary>
        public GameObject Asset { get; private set; }
        /// <summary>The editable copy of the prefab's contents. Edit this, not <see cref="Asset"/>.</summary>
        public GameObject Root { get; private set; }
        public bool Dirty { get; private set; }

        /// <summary>Raised after every edit, save or revert.</summary>
        public event Action<ChangeKind> Changed;

        private CharacterDesignerSession(string p_path)
        {
            Path = p_path;
            Load();
        }

        /// <summary>Opens a prefab for editing; null when the path is not a prefab.</summary>
        public static CharacterDesignerSession Open(string p_path)
        {
            if (string.IsNullOrEmpty(p_path) || AssetDatabase.LoadAssetAtPath<GameObject>(p_path) == null) return null;
            return new CharacterDesignerSession(p_path);
        }

        private void Load()
        {
            Asset = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            Root = PrefabUtility.LoadPrefabContents(Path);
        }

        private void Unload()
        {
            if (Root != null) PrefabUtility.UnloadPrefabContents(Root);
            Root = null;
        }

        public string Name => Asset != null ? Asset.name : System.IO.Path.GetFileNameWithoutExtension(Path);
        public string Folder => System.IO.Path.GetDirectoryName(Path)?.Replace('\\', '/');
        public bool IsValid => Root != null && Asset != null;

        /// <summary>
        /// Call before editing an asset that is not part of the prefab (a config, a material...) so Revert can
        /// restore it and Save writes it.
        /// </summary>
        public void Touch(Object p_asset)
        {
            if (p_asset == null || !EditorUtility.IsPersistent(p_asset) || _assetSnapshots.ContainsKey(p_asset)) return;
            _assetSnapshots[p_asset] = EditorJsonUtility.ToJson(p_asset);
        }

        /// <summary>
        /// Records an asset made for this character during the session (a forked material, a captured portrait...):
        /// Revert deletes it, Save keeps it.
        /// </summary>
        public void TrackCreated(string p_path)
        {
            if (!string.IsNullOrEmpty(p_path) && !_createdAssets.Contains(p_path)) _createdAssets.Add(p_path);
        }

        /// <summary>Marks the character as edited and notifies the window.</summary>
        public void MarkChanged(ChangeKind p_kind)
        {
            Dirty = true;
            Changed?.Invoke(p_kind);
        }

        /// <summary>Notifies the window without marking anything unsaved (e.g. after undo).</summary>
        public void NotifyChanged(ChangeKind p_kind) => Changed?.Invoke(p_kind);

        public void Save()
        {
            if (!IsValid) return;
            PrefabUtility.SaveAsPrefabAsset(Root, Path, out bool success);
            if (!success) Debug.LogError($"[Character Designer] Could not save {Path}.");
            foreach (Object asset in _assetSnapshots.Keys)
                if (asset != null) AssetDatabase.SaveAssetIfDirty(asset);
            _assetSnapshots.Clear();
            _createdAssets.Clear();
            Asset = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            Dirty = false;
            Changed?.Invoke(ChangeKind.Data);
        }

        public void Revert()
        {
            foreach ((Object asset, string json) in _assetSnapshots)
            {
                if (asset == null) continue;
                EditorJsonUtility.FromJsonOverwrite(json, asset);
                EditorUtility.SetDirty(asset);
                AssetDatabase.SaveAssetIfDirty(asset);
            }
            _assetSnapshots.Clear();
            Unload();
            foreach (string created in _createdAssets) AssetDatabase.DeleteAsset(created);
            _createdAssets.Clear();
            Load();
            Dirty = false;
            Changed?.Invoke(ChangeKind.Structure);
        }

        /// <summary>Reloads the prefab from disk, keeping unsaved asset edits (after the file changed elsewhere).</summary>
        public void Reload()
        {
            Unload();
            Load();
            Changed?.Invoke(ChangeKind.Structure);
        }

        public void Dispose()
        {
            Unload();
            _assetSnapshots.Clear();
        }

        /// <summary>The first component of a type on the editable root or its children.</summary>
        public T Find<T>() where T : Component => Root != null ? Root.GetComponentInChildren<T>(true) : null;

        /// <summary>A transform under the editable root by name (depth-first), or null.</summary>
        public Transform FindTransform(string p_name) => Root != null ? FindDeep(Root.transform, p_name) : null;

        internal static Transform FindDeep(Transform p_parent, string p_name)
        {
            if (p_parent.name == p_name) return p_parent;
            foreach (Transform child in p_parent)
            {
                Transform found = FindDeep(child, p_name);
                if (found != null) return found;
            }
            return null;
        }
    }
}
