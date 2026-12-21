using System;
using System.Collections.Generic;
using System.Linq;
using Greeny.Actors;
using Greeny.AI;
using Greeny.AI.Agents;
using Greeny.AI.GOAP;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Greeny.Editor.CharacterDesigning.AI
{
    /// <summary>
    /// How the character thinks when nobody possesses it: allegiance, the GOAP domain and behaviour switches, the
    /// shared jobs it volunteers for, and its senses. Selecting a sense draws its range (and field of view) on the stage.
    /// </summary>
    [InitializeOnLoad]
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    internal sealed class MindPage : CharacterDesignerPage
    {
        private const string Sensors = "sensors";
        private static int s_selectedSensor = -1;

        static MindPage() => Register(new MindPage());

        public override string Id => "mind";
        public override string Title => "Mind";
        public override string Subtitle => "Allegiance, behaviour and senses of the AI.";
        public override string IconName => "d_NavMeshAgent Icon";
        public override int Order => 60;

        public override bool Supports(CharacterDesignerContext p_ctx) =>
            p_ctx.Find<Agent>() != null || p_ctx.Find<GOAPMotor>() != null || p_ctx.Find<DetectionModule>() != null;

        public override void OnHide(CharacterDesignerContext p_ctx) => s_selectedSensor = -1;

        public override VisualElement Build(CharacterDesignerContext p_ctx)
        {
            var root = new VisualElement();

            Actor actor = p_ctx.Find<Actor>();
            Agent agent = p_ctx.Find<Agent>();
            if (actor != null || agent != null)
            {
                var allegiance = new DesignerCard("Allegiance", "Who they side with, and how they react when hurt.", "d_FilterByType");
                if (actor != null)
                {
                    VisualElement f = p_ctx.Field(p_ctx.Serialize(actor), "affiliation", "Affiliation");
                    if (f != null) allegiance.Add(f);
                }
                if (agent != null) AddAllFields(p_ctx, allegiance, agent, "_detection", "_taskKinds", "deathVfxSpawnPoint");
                root.Add(allegiance);
            }

            GOAPMotor motor = p_ctx.Find<GOAPMotor>();
            if (motor != null) root.Add(BrainCard(p_ctx, motor));
            if (agent != null) root.Add(JobsCard(p_ctx, agent));

            DetectionModule detection = p_ctx.Find<DetectionModule>();
            if (detection != null) root.Add(SensesCard(p_ctx, detection));
            return root;
        }

        /// <summary>Every visible serialized field of <paramref name="p_target"/> except the excluded ones.</summary>
        private static void AddAllFields(CharacterDesignerContext p_ctx, VisualElement p_parent, UnityEngine.Object p_target,
                                         params string[] p_exclude)
        {
            SerializedObject so = p_ctx.Serialize(p_target);
            SerializedProperty prop = so.GetIterator();
            bool enter = true;
            while (prop.NextVisible(enter))
            {
                enter = false;
                if (prop.name == "m_Script" || p_exclude.Contains(prop.name)) continue;
                VisualElement f = p_ctx.Field(so, prop.propertyPath);
                if (f != null) p_parent.Add(f);
            }
        }

        // ------------------------------------------------------------------ brain

        private static VisualElement BrainCard(CharacterDesignerContext p_ctx, GOAPMotor p_motor)
        {
            var card = new DesignerCard("Behaviour", "The GOAP domain (beliefs, actions, goals) and how they react.", "d_NavMeshAgent Icon");
            SerializedObject so = p_ctx.Serialize(p_motor);
            SerializedProperty domainProp = so.FindProperty("domain");

            var row = new VisualElement { style = { flexDirection = FlexDirection.Row } };
            var domain = new ObjectField("Domain") { objectType = typeof(GoapDomainSO), allowSceneObjects = false };
            domain.style.flexGrow = 1f;
            domain.BindProperty(domainProp);
            domain.TrackPropertyValue(domainProp, _ => p_ctx.MarkChanged(ChangeKind.Data));
            row.Add(domain);
            row.Add(DesignerUI.Button("Open", () =>
            {
                if (domainProp.objectReferenceValue != null) AssetDatabase.OpenAsset(domainProp.objectReferenceValue);
            }));
            card.Add(row);

            AddAllFields(p_ctx, card, p_motor, "domain", "patrolPath");
            return card;
        }

        // ------------------------------------------------------------------ jobs

        private static VisualElement JobsCard(CharacterDesignerContext p_ctx, Agent p_agent)
        {
            var card = new DesignerCard("Shared jobs", "Agent tasks they volunteer for (e.g. RestorePower).", "d_UnityEditor.AnimationWindow");
            SerializedObject so = p_ctx.Serialize(p_agent);
            SerializedProperty kinds = so.FindProperty("_taskKinds");
            if (kinds == null) return card;

            var chips = new VisualElement();
            chips.AddToClassList("cd-chip-row");
            for (int i = 0; i < kinds.arraySize; i++)
            {
                int index = i;
                var chip = new VisualElement();
                chip.AddToClassList("cd-tag");
                chip.Add(DesignerUI.Label(kinds.GetArrayElementAtIndex(i).stringValue, "cd-tag-text"));
                chip.Add(DesignerUI.Button("×", () =>
                {
                    SerializedObject s = p_ctx.Serialize(p_agent);
                    s.FindProperty("_taskKinds").DeleteArrayElementAtIndex(index);
                    s.ApplyModifiedProperties();
                    p_ctx.MarkChanged(ChangeKind.Structure);
                }, "cd-tag-x"));
                chips.Add(chip);
            }
            if (kinds.arraySize == 0) chips.Add(DesignerUI.Hint("None."));
            card.Add(chips);

            List<string> known = KnownTaskKinds().Except(Enumerable.Range(0, kinds.arraySize)
                .Select(i => kinds.GetArrayElementAtIndex(i).stringValue)).ToList();
            var add = new TextField("+ Add job") { tooltip = "Type a task kind and press Enter" };
            add.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode != KeyCode.Return && e.keyCode != KeyCode.KeypadEnter) return;
                AddKind(p_ctx, p_agent, add.value);
            }, TrickleDown.TrickleDown);
            card.Add(add);
            if (known.Count > 0)
            {
                var suggestions = new VisualElement();
                suggestions.AddToClassList("cd-chip-row");
                foreach (string kind in known)
                    suggestions.Add(DesignerUI.Button("+ " + kind, () => AddKind(p_ctx, p_agent, kind), "cd-suggest"));
                card.Add(suggestions);
            }
            return card;
        }

        private static void AddKind(CharacterDesignerContext p_ctx, Agent p_agent, string p_kind)
        {
            p_kind = p_kind?.Trim();
            if (string.IsNullOrEmpty(p_kind)) return;
            SerializedObject so = p_ctx.Serialize(p_agent);
            SerializedProperty kinds = so.FindProperty("_taskKinds");
            for (int i = 0; i < kinds.arraySize; i++)
                if (kinds.GetArrayElementAtIndex(i).stringValue == p_kind) return;
            kinds.InsertArrayElementAtIndex(kinds.arraySize);
            kinds.GetArrayElementAtIndex(kinds.arraySize - 1).stringValue = p_kind;
            so.ApplyModifiedProperties();
            p_ctx.MarkChanged(ChangeKind.Structure);
        }

        /// <summary>Task kinds other characters use, as one-click suggestions.</summary>
        private static IEnumerable<string> KnownTaskKinds()
        {
            var kinds = new SortedSet<string>();
            string folder = CharacterDesignerProfile.Active.charactersFolder;
            var folders = new List<string>();
            if (AssetDatabase.IsValidFolder(folder)) folders.Add(folder);
            foreach (CharacterDesignerProfile.CharacterClass cls in CharacterDesignerProfile.Active.classes)
                if (cls.prefab != null && cls.prefab.TryGetComponent(out Agent a)) Collect(a, kinds);
            if (folders.Count > 0)
                foreach (string guid in AssetDatabase.FindAssets("t:Prefab", folders.ToArray()))
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                    if (prefab != null && prefab.TryGetComponent(out Agent agent)) Collect(agent, kinds);
                }
            return kinds;
        }

        private static void Collect(Agent p_agent, ISet<string> p_into)
        {
            SerializedProperty kinds = new SerializedObject(p_agent).FindProperty("_taskKinds");
            for (int i = 0; kinds != null && i < kinds.arraySize; i++)
            {
                string kind = kinds.GetArrayElementAtIndex(i).stringValue;
                if (!string.IsNullOrEmpty(kind)) p_into.Add(kind);
            }
        }

        // ------------------------------------------------------------------ senses

        private static VisualElement SensesCard(CharacterDesignerContext p_ctx, DetectionModule p_detection)
        {
            var root = new VisualElement();
            var card = new DesignerCard("Senses", "Click a sense to see its range on the stage.", "d_ViewToolOrbit");
            SerializedObject so = p_ctx.Serialize(p_detection);
            VisualElement eye = p_ctx.Field(so, "eyeHeight", "Eye height");
            if (eye != null) card.Add(eye);
            root.Add(card);

            SerializedProperty sensors = so.FindProperty(Sensors);
            for (int i = 0; i < sensors.arraySize; i++)
                root.Add(SensorCard(p_ctx, p_detection, sensors.GetArrayElementAtIndex(i), i));

            List<Type> types = TypeCache.GetTypesDerivedFrom<Sensor>()
                .Where(t => !t.IsAbstract && t.GetConstructor(Type.EmptyTypes) != null).OrderBy(t => t.Name).ToList();
            var choices = types.Select(t => ObjectNames.NicifyVariableName(t.Name)).ToList();
            var add = new DropdownField(choices, -1);
            add.AddToClassList("cd-add-dropdown");
            add.SetValueWithoutNotify("+ Add sense…");
            add.RegisterValueChangedCallback(e =>
            {
                Type type = types[choices.IndexOf(e.newValue)];
                SerializedObject s = p_ctx.Serialize(p_detection);
                SerializedProperty list = s.FindProperty(Sensors);
                list.InsertArrayElementAtIndex(list.arraySize);
                list.GetArrayElementAtIndex(list.arraySize - 1).managedReferenceValue = Activator.CreateInstance(type);
                s.ApplyModifiedProperties();
                p_ctx.MarkChanged(ChangeKind.Structure);
            });
            root.Add(add);
            return root;
        }

        private static VisualElement SensorCard(CharacterDesignerContext p_ctx, DetectionModule p_detection,
                                                SerializedProperty p_sensor, int p_index)
        {
            Type type = p_sensor.managedReferenceValue?.GetType();
            string title = type != null ? ObjectNames.NicifyVariableName(type.Name.Replace("Sensor", "")) : "(missing)";
            var card = new DesignerCard(title, null, "d_ViewToolOrbit");
            card.AddToClassList("cd-sensor");
            card.EnableInClassList("cd-selected", s_selectedSensor == p_index);
            card.AddHeaderItem(DesignerUI.IconButton("d_Toolbar Minus", "Remove this sense", () =>
            {
                SerializedObject s = p_ctx.Serialize(p_detection);
                s.FindProperty(Sensors).DeleteArrayElementAtIndex(p_index);
                s.ApplyModifiedProperties();
                s_selectedSensor = -1;
                p_ctx.MarkChanged(ChangeKind.Structure);
            }, "cd-stat-remove"));

            card.RegisterCallback<ClickEvent>(e =>
            {
                if (e.target is VisualElement ve && (ve is Foldout || ve.GetFirstAncestorOfType<Foldout>() != null)) return;
                s_selectedSensor = s_selectedSensor == p_index ? -1 : p_index;
                card.parent?.Query(className: "cd-sensor").ForEach(c => c.RemoveFromClassList("cd-selected"));
                card.EnableInClassList("cd-selected", s_selectedSensor == p_index);
                if (s_selectedSensor == p_index && p_ctx.Preview.Instance != null)
                {
                    float range = p_sensor.FindPropertyRelative("range")?.floatValue ?? 5f;
                    Bounds b = p_ctx.Preview.Bounds;
                    p_ctx.Preview.SetAngles(-25f, 58f); // from above and behind: the cone points away from the camera
                    p_ctx.Preview.Focus(new Vector3(b.center.x, b.min.y, b.center.z) + p_ctx.Preview.Instance.transform.forward * range * 0.4f,
                                        Mathf.Max(1f, range * 0.65f));
                }
                p_ctx.Preview.Repaint();
            });

            var fields = new Foldout { text = "Settings", value = false };
            SerializedProperty child = p_sensor.Copy();
            SerializedProperty end = p_sensor.GetEndProperty();
            if (child.NextVisible(true))
            {
                do
                {
                    if (SerializedProperty.EqualContents(child, end)) break;
                    if (child.name == "gizmoColor") continue;
                    var f = new PropertyField(child.Copy());
                    f.BindProperty(child.Copy());
                    f.TrackPropertyValue(child.Copy(), _ => { p_ctx.MarkChanged(ChangeKind.Data); p_ctx.Preview.Repaint(); });
                    fields.Add(f);
                } while (child.NextVisible(false));
            }
            card.Add(fields);
            return card;
        }

        private static Vector3 Origin(CharacterDesignerContext p_ctx)
        {
            Bounds b = p_ctx.Preview.Bounds;
            return new Vector3(b.center.x, b.min.y + b.size.y * 0.85f, b.center.z);
        }

        // ------------------------------------------------------------------ stage gizmos

        public override void DrawPreviewHandles(CharacterDesignerContext p_ctx)
        {
            if (s_selectedSensor < 0 || Event.current.type != EventType.Repaint) return;
            DetectionModule detection = p_ctx.Find<DetectionModule>();
            GameObject instance = p_ctx.Preview.Instance;
            if (detection == null || instance == null) return;
            SerializedProperty sensors = new SerializedObject(detection).FindProperty(Sensors);
            if (sensors == null || s_selectedSensor >= sensors.arraySize) return;
            SerializedProperty sensor = sensors.GetArrayElementAtIndex(s_selectedSensor);

            float range = sensor.FindPropertyRelative("range")?.floatValue ?? 0f;
            SerializedProperty angleProp = sensor.FindPropertyRelative("visionAngle");
            Vector3 origin = Origin(p_ctx);
            Vector3 ground = new(origin.x, p_ctx.Preview.Bounds.min.y + 0.01f, origin.z);
            Vector3 forward = instance.transform.forward;

            Color color = new(0.95f, 0.75f, 0.35f, 1f);
            Handles.zTest = UnityEngine.Rendering.CompareFunction.Always;
            if (angleProp != null && angleProp.floatValue < 359f)
            {
                float half = angleProp.floatValue * 0.5f;
                Vector3 from = Quaternion.AngleAxis(-half, Vector3.up) * forward;
                Handles.color = new Color(color.r, color.g, color.b, 0.07f);
                Handles.DrawSolidArc(ground, Vector3.up, from, angleProp.floatValue, range);
                Handles.color = color;
                Handles.DrawWireArc(ground, Vector3.up, from, angleProp.floatValue, range, 2f);
                Handles.DrawLine(ground, ground + from * range, 2f);
                Handles.DrawLine(ground, ground + Quaternion.AngleAxis(half, Vector3.up) * forward * range, 2f);
            }
            else
            {
                Handles.color = new Color(color.r, color.g, color.b, 0.08f);
                Handles.DrawSolidDisc(ground, Vector3.up, range);
                Handles.color = color;
                Handles.DrawWireDisc(ground, Vector3.up, range, 2f);
            }
        }
    }
}
