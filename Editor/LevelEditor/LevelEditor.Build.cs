using System.Collections.Generic;
using System.Linq;
using Greeny.Utilities.Modifiers;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Greeny.Editor.LevelEditing
{
    internal sealed partial class LevelEditor
    {
        private static string EnvironmentRoot => Profile.environmentRoot;
        private const string EditorRootName = "Level Editor";
        private const string FallbackRootName = "=== LEVEL EDITOR ===";

        private const StaticEditorFlags LayoutFlags = StaticEditorFlags.ContributeGI | StaticEditorFlags.BatchingStatic |
                                                      StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic |
                                                      StaticEditorFlags.ReflectionProbeStatic;

        private static readonly string[] ArraySettings =
        {
            "_prefab", "_fitType", "_fitLength", "_useRelativeOffset", "_relativeOffset",
            "_useConstantOffset", "_constantOffset", "_merge", "_autoUpdate", "_hideGeneratedObjects",
        };

        // ------------------------------------------------------------------
        // Where things go
        // ------------------------------------------------------------------

        private Transform GetRoot() => _parentOverride != null ? _parentOverride : GetRoot(SceneManager.GetActiveScene());

        /// <summary>
        /// Where new pieces go in <paramref name="p_scene"/>: the Parent override when it lives in that scene, else
        /// '<see cref="EnvironmentRoot"/>/<see cref="EditorRootName"/>', else a fallback root (created on demand).
        /// </summary>
        private Transform GetRoot(Scene p_scene)
        {
            Scene scene = p_scene.IsValid() && p_scene.isLoaded ? p_scene : SceneManager.GetActiveScene();
            if (_parentOverride != null && _parentOverride.gameObject.scene == scene) return _parentOverride;

            GameObject env = scene.GetRootGameObjects().FirstOrDefault(g => g.name == EnvironmentRoot);
            if (env != null)
            {
                Transform existing = env.transform.Find(EditorRootName);
                if (existing != null) return existing;
                var go = new GameObject(EditorRootName);
                Undo.RegisterCreatedObjectUndo(go, "Create " + EditorRootName);
                Undo.SetTransformParent(go.transform, env.transform, "Create " + EditorRootName);
                go.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                GameObjectUtility.SetStaticEditorFlags(go, LayoutFlags);
                return go.transform;
            }

            GameObject root = scene.GetRootGameObjects().FirstOrDefault(g => g.name == FallbackRootName);
            if (root == null)
            {
                root = new GameObject(FallbackRootName);
                Undo.RegisterCreatedObjectUndo(root, "Create " + FallbackRootName);
                SceneManager.MoveGameObjectToScene(root, scene);
                GameObjectUtility.SetStaticEditorFlags(root, LayoutFlags);
            }
            return root.transform;
        }

        private string TargetDescription()
        {
            if (_parentOverride != null) return _parentOverride.gameObject.scene.name + " / " + _parentOverride.name;
            Scene scene = SceneManager.GetActiveScene();
            bool env = scene.GetRootGameObjects().Any(g => g.name == EnvironmentRoot);
            return scene.name + (env ? $" / {EnvironmentRoot} / {EditorRootName}" : " / " + FallbackRootName);
        }

        /// <summary>
        /// Scene root of the piece's palette group (e.g. '=== ACTORS ===' for characters) in the target scene, created
        /// when missing; null when the piece has no group root (it goes under the Level Editor root).
        /// </summary>
        private Transform GroupSceneRoot(GameObject p_prefab)
        {
            PaletteGroup group = GroupOf(p_prefab);
            if (group == null || string.IsNullOrWhiteSpace(group.sceneRoot)) return null;
            string name = group.sceneRoot.Trim();
            Scene scene = _parentOverride != null ? _parentOverride.gameObject.scene : SceneManager.GetActiveScene();
            GameObject root = scene.GetRootGameObjects().FirstOrDefault(g => g.name == name);
            if (root != null) return root.transform;

            root = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(root, "Create " + name);
            SceneManager.MoveGameObjectToScene(root, scene);
            return root.transform;
        }

        private static Transform FindOrCreateChild(Transform p_parent, string p_name, int p_layer)
        {
            Transform child = p_parent.Find(p_name);
            if (child != null) return child;

            var go = new GameObject(p_name);
            Undo.RegisterCreatedObjectUndo(go, "Create " + p_name);
            go.transform.SetParent(p_parent, false);
            go.layer = p_layer >= 0 ? p_layer : p_parent.gameObject.layer;
            GameObjectUtility.SetStaticEditorFlags(go, GameObjectUtility.GetStaticEditorFlags(p_parent.gameObject));
            return go.transform;
        }

        // ------------------------------------------------------------------
        // Creating
        // ------------------------------------------------------------------

        private void Commit(List<Spec> p_specs, string p_undoName, string p_category, string p_rootName = null)
        {
            if (p_specs.Count == 0) return;
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName(p_undoName);
            int group = Undo.GetCurrentGroup();

            Transform parent = GroupSceneRoot(p_specs[0].Prefab)
                               ?? FindOrCreateChild(GetRoot(), p_category, p_specs[0].Group == null ? p_specs[0].Layer : -1);
            if (p_rootName != null)
            {
                var root = new GameObject(p_rootName);
                Undo.RegisterCreatedObjectUndo(root, p_rootName);
                root.transform.SetParent(parent, false);
                GameObjectUtility.SetStaticEditorFlags(root, GameObjectUtility.GetStaticEditorFlags(parent.gameObject));
                parent = root.transform;
            }

            GameObject last = null;
            foreach (Spec spec in p_specs)
            {
                Transform target = spec.Group != null ? FindOrCreateChild(parent, spec.Group, spec.Layer) : parent;
                last = Create(spec, target);
            }

            Undo.CollapseUndoOperations(group);
            Selection.activeGameObject = p_rootName != null ? parent.gameObject : last;
        }

        private static GameObject Create(Spec p_spec, Transform p_parent)
        {
            if (!p_spec.Array)
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(p_spec.Prefab, p_parent);
                Undo.RegisterCreatedObjectUndo(instance, "Place " + p_spec.Prefab.name);
                instance.transform.SetPositionAndRotation(p_spec.Position, p_spec.Rotation);
                instance.transform.localScale = Vector3.Scale(instance.transform.localScale, p_spec.Scale);
                if (p_spec.Name != null && p_spec.Name != p_spec.Prefab.name) instance.name = p_spec.Name;
                if (p_spec.Layer >= 0 && instance.layer == 0) SetLayer(instance, p_spec.Layer); // e.g. corners ship on Default
                return instance;
            }

            var go = new GameObject(p_spec.Name);
            Undo.RegisterCreatedObjectUndo(go, "Create " + p_spec.Name);
            go.transform.SetParent(p_parent, false);
            go.transform.SetPositionAndRotation(p_spec.Position, p_spec.Rotation);
            go.transform.localScale = p_spec.Scale;
            go.layer = p_spec.Layer >= 0 ? p_spec.Layer : p_parent.gameObject.layer;
            GameObjectUtility.SetStaticEditorFlags(go, GameObjectUtility.GetStaticEditorFlags(p_parent.gameObject));

            ArrayModifier first = AddArray(go, p_spec.Prefab, p_spec.Count1, p_spec.Offset1);
            if (p_spec.Count2 > 0) AddArray(go, null, p_spec.Count2, p_spec.Offset2);
            first.Rebuild();
            return go;
        }

        private static ArrayModifier AddArray(GameObject p_go, GameObject p_prefab, int p_count, Vector3 p_offset)
        {
            var array = Undo.AddComponent<ArrayModifier>(p_go);
            var so = new SerializedObject(array);
            so.FindProperty("_prefab").objectReferenceValue = p_prefab;
            so.FindProperty("_fitType").enumValueIndex = (int)ArrayModifier.FitType.FixedCount;
            so.FindProperty("_count").intValue = Mathf.Max(1, p_count);
            so.FindProperty("_useRelativeOffset").boolValue = false;
            so.FindProperty("_useConstantOffset").boolValue = true;
            so.FindProperty("_constantOffset").vector3Value = p_offset;
            so.FindProperty("_autoUpdate").boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();
            return array;
        }

        /// <summary>New modifier on <paramref name="p_go"/> with <paramref name="p_source"/>'s settings but its own count.</summary>
        internal static ArrayModifier CloneArray(GameObject p_go, ArrayModifier p_source, int p_count)
        {
            var array = Undo.AddComponent<ArrayModifier>(p_go);
            var from = new SerializedObject(p_source);
            var to = new SerializedObject(array);
            foreach (string field in ArraySettings)
            {
                SerializedProperty property = from.FindProperty(field);
                if (property != null) to.CopyFromSerializedProperty(property);
            }
            to.FindProperty("_count").intValue = Mathf.Max(1, p_count);
            to.ApplyModifiedPropertiesWithoutUndo();
            return array;
        }

        private static void SetLayer(GameObject p_go, int p_layer)
        {
            foreach (Transform t in p_go.GetComponentsInChildren<Transform>(true))
            {
                Undo.RecordObject(t.gameObject, "Set Layer");
                t.gameObject.layer = p_layer;
            }
        }

        // ------------------------------------------------------------------
        // Insert: split a run around a door / window / vent piece
        // ------------------------------------------------------------------

        private void CommitInsert(InsertPlan p_plan)
        {
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName($"Insert {p_plan.Piece.name}");
            int group = Undo.GetCurrentGroup();

            Transform run = p_plan.Run;
            Transform parent = run.parent;
            Quaternion rotation = run.rotation;
            Vector3 scale = run.localScale;
            PieceInfo piece = PieceInfo.Get(p_plan.Piece);
            float left = p_plan.S, right = p_plan.Total - p_plan.S - p_plan.W;

            // The inserted piece.
            Vector3 opening = p_plan.Start + p_plan.Dir * p_plan.S;
            var inserted = (GameObject)PrefabUtility.InstantiatePrefab(p_plan.Piece, parent);
            Undo.RegisterCreatedObjectUndo(inserted, "Insert " + p_plan.Piece.name);
            inserted.transform.SetPositionAndRotation(InsertPivot(p_plan, piece), rotation);
            if (inserted.layer == 0 && run.gameObject.layer != 0) SetLayer(inserted, run.gameObject.layer);
            // The run root may be on Default while its generated pieces carry the real layer (e.g. Wall): copy theirs.
            var firstPiece = run.GetComponentInChildren<ArrayModifierElement>();
            if (inserted.layer == 0 && firstPiece != null && firstPiece.gameObject.layer != 0) SetLayer(inserted, firstPiece.gameObject.layer);

            // Sliding door (yaw 0 on walls along x, 90 on walls along z - see Level02ModularBuilder).
            if (_addDoors && p_plan.Piece.name.Contains("Door"))
            {
                GameObject doorPrefab = p_plan.Piece.name.Contains("4m") && _kitDoorLong != null ? _kitDoorLong : _kitDoor;
                if (doorPrefab != null)
                {
                    var door = (GameObject)PrefabUtility.InstantiatePrefab(doorPrefab, parent);
                    Undo.RegisterCreatedObjectUndo(door, "Place Door");
                    bool alongX = Mathf.Abs(p_plan.Dir.x) > Mathf.Abs(p_plan.Dir.z);
                    door.transform.SetPositionAndRotation(opening + p_plan.Dir * (p_plan.W * 0.5f), Quaternion.Euler(0f, alongX ? 0f : 90f, 0f));
                }
            }

            // Run after the opening.
            if (right > 0.05f)
            {
                int count = Mathf.Max(1, Mathf.RoundToInt(right / p_plan.StepLocal));
                float sx = right / (count * p_plan.StepLocal);
                var go = new GameObject(run.name + " (B)");
                Undo.RegisterCreatedObjectUndo(go, "Split Run");
                go.transform.SetParent(parent, false);
                go.transform.SetPositionAndRotation(opening + p_plan.Dir * (p_plan.W - p_plan.SourceMinX * sx), rotation);
                go.transform.localScale = new Vector3(sx, scale.y, scale.z);
                go.layer = run.gameObject.layer;
                GameObjectUtility.SetStaticEditorFlags(go, GameObjectUtility.GetStaticEditorFlags(run.gameObject));
                CloneArray(go, p_plan.Modifier, count).Rebuild();
                go.transform.SetSiblingIndex(run.GetSiblingIndex() + 1);
            }

            // Run before the opening (the original object), or nothing left.
            if (left > 0.05f)
            {
                int count = Mathf.Max(1, Mathf.RoundToInt(left / p_plan.StepLocal));
                float sx = left / (count * p_plan.StepLocal);
                Undo.RecordObject(run, "Split Run");
                run.localScale = new Vector3(sx, scale.y, scale.z);
                run.position = p_plan.Start - p_plan.Dir * (p_plan.SourceMinX * sx);
                var so = new SerializedObject(p_plan.Modifier);
                so.FindProperty("_count").intValue = count;
                so.ApplyModifiedProperties();
                p_plan.Modifier.Rebuild();
            }
            else
            {
                Undo.DestroyObjectImmediate(run.gameObject);
            }

            Undo.CollapseUndoOperations(group);
            Selection.activeGameObject = inserted;
        }

        // ------------------------------------------------------------------
        // Erase / pick
        // ------------------------------------------------------------------

        private static void Erase(Transform p_target)
        {
            if (p_target == null) return;
            if (p_target.name.StartsWith("===") || p_target.parent == null)
            {
                Debug.LogWarning($"[Level Editor] Not erasing scene root '{p_target.name}'.");
                return;
            }
            Undo.IncrementCurrentGroup();
            Undo.DestroyObjectImmediate(p_target.gameObject);
            Undo.SetCurrentGroupName("Erase " + p_target.name);
        }

        /// <summary>Picks the piece under the cursor: its prefab, rotation and level height.</summary>
        internal void Eyedrop()
        {
            Transform target = ResolveTarget(_hoverObject);
            if (target == null) return;

            GameObject prefab = null;
            ArrayModifier[] mods = target.GetComponents<ArrayModifier>();
            if (mods.Length > 0) prefab = mods[0].Prefab;
            else
            {
                GameObject instanceRoot = PrefabUtility.GetOutermostPrefabInstanceRoot(target.gameObject);
                if (instanceRoot != null) prefab = PrefabUtility.GetCorrespondingObjectFromSource(instanceRoot);
            }
            if (prefab == null) return;

            SelectPiece(prefab);
            _yaw = Mathf.Repeat(Mathf.Round(target.eulerAngles.y / 90f) * 90f, 360f);
            _levelY = Mathf.Round((target.position.y - PieceY(prefab)) * 100f) / 100f;
            SaveSettings();
            RepaintAll();
        }
    }
}
