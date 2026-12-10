using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Greeny.Editor.CharacterDesigning
{
    /// <summary>
    /// Creates characters: a prefab variant of a class template in its own folder, or a copy of an existing character
    /// (its folder's assets copied too, with the copy's references pointed at the copies). Extensions then make the
    /// character's data its own (<see cref="CharacterDesignerExtension.OnCreating"/>).
    /// </summary>
    public static class CharacterFactory
    {
        /// <summary>A file-safe asset name from a display name ("Dr. Ada Vale" → "AdaVale").</summary>
        public static string SuggestAssetName(string p_displayName)
        {
            if (string.IsNullOrWhiteSpace(p_displayName)) return "";
            string[] words = Regex.Split(p_displayName.Trim(), @"\s+")
                .Where(w => !Regex.IsMatch(w, @"^(dr|mr|mrs|ms|prof|sgt|officer|sergeant|agent)\.?$", RegexOptions.IgnoreCase))
                .ToArray();
            if (words.Length == 0) words = new[] { p_displayName };
            return Regex.Replace(string.Concat(words.Select(Capitalise)), @"[^A-Za-z0-9_]", "");
        }

        private static string Capitalise(string p_word) =>
            p_word.Length == 0 ? p_word : char.ToUpperInvariant(p_word[0]) + p_word.Substring(1);

        /// <summary>Folder a new character would get.</summary>
        public static string FolderFor(string p_group, string p_assetName) =>
            $"{CharacterDesignerProfile.Active.charactersFolder.TrimEnd('/')}/{p_group}/{p_assetName}";

        /// <summary>Why the name can't be used, or null.</summary>
        public static string Validate(string p_group, string p_assetName)
        {
            if (string.IsNullOrEmpty(p_assetName)) return "Enter a name.";
            if (!Regex.IsMatch(p_assetName, @"^[A-Za-z0-9_]+$")) return "The asset name may only use letters, digits and _.";
            if (string.IsNullOrWhiteSpace(p_group)) return "Pick a group.";
            string folder = FolderFor(p_group, p_assetName);
            if (AssetDatabase.IsValidFolder(folder) || File.Exists($"{folder}/{p_assetName}.prefab"))
                return $"{folder} already exists.";
            return null;
        }

        /// <summary>Makes a new variant of a class template. Returns the prefab path, or null on failure.</summary>
        public static string Create(GameObject p_template, string p_displayName, string p_assetName, string p_group)
        {
            string error = Validate(p_group, p_assetName);
            if (error != null) { Debug.LogError($"[Character Designer] {error}"); return null; }

            string folder = FolderFor(p_group, p_assetName);
            EnsureFolder(folder);
            string path = $"{folder}/{p_assetName}.prefab";

            var creation = new CharacterCreation
            {
                DisplayName = p_displayName, AssetName = p_assetName, Folder = folder, Source = p_template,
            };

            Scene scene = EditorSceneManager.NewPreviewScene();
            GameObject saved;
            try
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(p_template, scene);
                instance.name = p_assetName;
                creation.Root = instance;
                RunCreating(creation);
                saved = PrefabUtility.SaveAsPrefabAsset(instance, path, out bool ok);
                if (!ok) saved = null;
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
            if (saved == null) { Debug.LogError($"[Character Designer] Could not save {path}."); return null; }

            creation.Root = saved;
            RunCreated(creation);
            AssetDatabase.SaveAssets();
            return path;
        }

        /// <summary>
        /// Copies a character into a sibling folder: the prefab (still a variant of the same class) and the other
        /// assets in its folder, names that contain the old asset name renamed, references remapped to the copies.
        /// </summary>
        public static string Duplicate(string p_sourcePath, string p_displayName, string p_assetName, string p_group)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(p_sourcePath);
            if (source == null) return null;
            if (CharacterDesignerProfile.Active.IsClassPrefab(source))
                return Create(source, p_displayName, p_assetName, p_group); // a template: a fresh variant instead

            string error = Validate(p_group, p_assetName);
            if (error != null) { Debug.LogError($"[Character Designer] {error}"); return null; }

            string oldName = source.name;
            string sourceFolder = Path.GetDirectoryName(p_sourcePath)!.Replace('\\', '/');
            string folder = FolderFor(p_group, p_assetName);
            EnsureFolder(folder);
            string path = $"{folder}/{p_assetName}.prefab";

            // Copy every asset of the source folder (not sub-folders) and remember old → new objects.
            var map = new Dictionary<Object, Object>();
            var copies = new List<(string Original, string Copy)>();
            foreach (string file in Directory.GetFiles(sourceFolder).Select(f => f.Replace('\\', '/')))
            {
                if (file.EndsWith(".meta")) continue;
                string target = file == p_sourcePath ? path
                    : $"{folder}/{Path.GetFileName(file).Replace(oldName, p_assetName)}";
                if (AssetDatabase.CopyAsset(file, target)) copies.Add((file, target));
            }
            AssetDatabase.Refresh();
            foreach ((string original, string copy) in copies) MapAssets(original, copy, map);

            // Point the copies at each other.
            foreach (string copy in copies.Select(c => c.Copy).Where(c => c != path))
                foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(copy))
                    if (asset != null && Remap(asset, map)) EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();

            var creation = new CharacterCreation
            {
                DisplayName = p_displayName, AssetName = p_assetName, Folder = folder, Source = source, IsDuplicate = true,
            };
            GameObject contents = PrefabUtility.LoadPrefabContents(path);
            try
            {
                foreach (Component c in contents.GetComponentsInChildren<Component>(true))
                    if (c != null) Remap(c, map);
                contents.name = p_assetName;
                creation.Root = contents;
                RunCreating(creation);
                PrefabUtility.SaveAsPrefabAsset(contents, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }

            creation.Root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            RunCreated(creation);
            AssetDatabase.SaveAssets();
            return path;
        }

        /// <summary>
        /// Copies an asset the character shares (a class material, a shared config...) into its folder as
        /// <c>prefix + AssetName + suffix</c> and returns the copy (or the existing copy).
        /// </summary>
        public static T Fork<T>(T p_asset, string p_folder, string p_fileName) where T : Object
        {
            if (p_asset == null) return null;
            string from = AssetDatabase.GetAssetPath(p_asset);
            string to = $"{p_folder}/{p_fileName}{Path.GetExtension(from)}";
            var existing = AssetDatabase.LoadAssetAtPath<T>(to);
            if (existing != null) return existing;
            if (!AssetDatabase.CopyAsset(from, to)) return null;
            return AssetDatabase.LoadAssetAtPath<T>(to);
        }

        public static void EnsureFolder(string p_folder)
        {
            if (AssetDatabase.IsValidFolder(p_folder)) return;
            string parent = Path.GetDirectoryName(p_folder)!.Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(p_folder));
        }

        private static void MapAssets(string p_from, string p_to, Dictionary<Object, Object> p_map)
        {
            Object[] from = AssetDatabase.LoadAllAssetsAtPath(p_from);
            Object[] to = AssetDatabase.LoadAllAssetsAtPath(p_to);
            Object mainFrom = AssetDatabase.LoadMainAssetAtPath(p_from);
            Object mainTo = AssetDatabase.LoadMainAssetAtPath(p_to);
            if (mainFrom != null && mainTo != null) p_map[mainFrom] = mainTo;
            foreach (Object f in from)
            {
                if (f == null || f == mainFrom) continue;
                Object match = to.FirstOrDefault(t => t != null && t != mainTo && t.GetType() == f.GetType() && t.name == f.name);
                if (match != null) p_map[f] = match;
            }
        }

        /// <summary>Replaces mapped object references in a serialized object. True if anything changed.</summary>
        private static bool Remap(Object p_target, Dictionary<Object, Object> p_map)
        {
            var so = new SerializedObject(p_target);
            SerializedProperty prop = so.GetIterator();
            bool changed = false;
            while (prop.Next(true))
            {
                if (prop.propertyType != SerializedPropertyType.ObjectReference || prop.objectReferenceValue == null) continue;
                if (!p_map.TryGetValue(prop.objectReferenceValue, out Object replacement)) continue;
                prop.objectReferenceValue = replacement;
                changed = true;
            }
            if (changed) so.ApplyModifiedPropertiesWithoutUndo();
            return changed;
        }

        private static void RunCreating(CharacterCreation p_creation)
        {
            foreach (CharacterDesignerExtension e in CharacterDesignerExtension.All)
            {
                try { e.OnCreating(p_creation); }
                catch (Exception ex) { Debug.LogException(ex); }
            }
        }

        private static void RunCreated(CharacterCreation p_creation)
        {
            foreach (CharacterDesignerExtension e in CharacterDesignerExtension.All)
            {
                try { e.OnCreated(p_creation); }
                catch (Exception ex) { Debug.LogException(ex); }
            }
        }
    }
}
