using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace Greeny.EditorTools.Setup.GameStructure
{
    /// <summary>Shared helpers for steps that connect sample prefabs, scenes and private serialized fields.</summary>
    static class AssetWiring
    {
        /// <summary>Assigns a serialized field. Throws when the field was renamed, so a step can't quietly half-finish.</summary>
        public static void Assign(Object target, string field, Object value)
        {
            if (value == null) throw new InvalidOperationException($"Nothing to assign to {target.GetType().Name}.{field}.");
            using var serialized = new SerializedObject(target);
            var property = Property(serialized, field);
            property.objectReferenceValue = value;
            if (property.objectReferenceValue != value)
                throw new InvalidOperationException($"{target.GetType().Name}.{field} doesn't accept a {value.GetType().Name}.");
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void AssignArray(Object target, string field, params Object[] values)
        {
            using var serialized = new SerializedObject(target);
            var property = Property(serialized, field);
            property.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        static SerializedProperty Property(SerializedObject serialized, string field) =>
            serialized.FindProperty(field)
            ?? throw new InvalidOperationException($"{serialized.targetObject.GetType().Name} has no serialized field '{field}'.");

        /// <summary>Where a package's sample file ended up in the project, wherever it was moved to. Null when not imported.</summary>
        /// <param name="file">Path inside the package's Samples~ folder.</param>
        public static string FindSampleFile(string package, string file)
        {
            var info = PackageInfo.FindForPackageName(package);
            if (info == null) return null;
            string path = PathOfMeta(Path.Combine(info.resolvedPath, "Samples~", file + ".meta"));
            return path != null && path.StartsWith("Assets/") ? path : null;
        }

        /// <summary>Path of the project asset that has the GUID in this .meta file, or null.</summary>
        public static string PathOfMeta(string metaFile)
        {
            if (!File.Exists(metaFile)) return null;
            var guid = Regex.Match(File.ReadAllText(metaFile), @"^guid: (\w{32})", RegexOptions.Multiline);
            if (!guid.Success) return null;
            string path = AssetDatabase.GUIDToAssetPath(guid.Groups[1].Value);
            return SetupContext.AssetExists(path) ? path : null;
        }

        public static GameObject LoadSamplePrefab(string package, string file)
        {
            string path = FindSampleFile(package, file);
            var prefab = path == null ? null : AssetDatabase.LoadAssetAtPath<GameObject>(path);
            return prefab != null ? prefab : throw new InvalidOperationException($"Sample prefab '{file}' of {package} isn't imported.");
        }

        /// <summary>Saves a variant of a prefab, so the original (a package sample) stays untouched.</summary>
        public static GameObject CreateVariant(GameObject original, string path, Action<GameObject> modify)
        {
            var preview = EditorSceneManager.NewPreviewScene();
            try
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(original, preview);
                modify(instance);
                var variant = PrefabUtility.SaveAsPrefabAsset(instance, path);
                return variant != null ? variant : throw new InvalidOperationException($"Couldn't save {path}.");
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(preview);
            }
        }

        /// <summary>
        /// True when the scene uses the script, directly or through its prefabs. Doesn't open the scene. Only looks inside
        /// prefabs: listing every model and texture of a big level takes seconds.
        /// </summary>
        public static bool SceneUses(string scenePath, Type script)
        {
            if (!SetupContext.AssetExists(scenePath)) return false;
            string scriptPath = ScriptPath(script);
            var seen = new HashSet<string> { scenePath };
            var open = new Queue<string>(seen);
            while (open.Count > 0)
            {
                foreach (string path in AssetDatabase.GetDependencies(open.Dequeue(), false))
                {
                    if (path == scriptPath) return true;
                    if (path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase) && seen.Add(path)) open.Enqueue(path);
                }
            }
            return false;
        }

        static string ScriptPath(Type type) =>
            AssetDatabase.FindAssets($"t:MonoScript {type.Name}")
                .Select(AssetDatabase.GUIDToAssetPath)
                .FirstOrDefault(p => AssetDatabase.LoadAssetAtPath<MonoScript>(p)?.GetClass() == type)
            ?? throw new InvalidOperationException($"No script file found for {type.FullName}.");
    }
}
