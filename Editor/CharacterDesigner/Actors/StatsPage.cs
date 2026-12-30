using System.Collections.Generic;
using System.Linq;
using Greeny.Actors;
using Greeny.Stats;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Greeny.Editor.CharacterDesigning.Actors
{
    /// <summary>
    /// The character's stat sheet (CharacterConfig.stats): a bar per stat with its base value, random range and the
    /// class default, plus the movement tuning. Stats can be added (any StatDefinition) or removed.
    /// </summary>
    [InitializeOnLoad]
    internal sealed class StatsPage : CharacterDesignerPage
    {
        private const string Entries = "stats.entries";

        static StatsPage() => Register(new StatsPage());

        public override string Id => "stats";
        public override string Title => "Stats";
        public override string Subtitle => "Base values roll within their range each time the character spawns.";
        public override string IconName => "d_UnityEditor.ProfilerWindow";
        public override int Order => 20;

        public override bool Supports(CharacterDesignerContext p_ctx) => ActorDesign.Config(p_ctx) != null;

        public override VisualElement Build(CharacterDesignerContext p_ctx)
        {
            var root = new VisualElement();
            CharacterConfig config = ActorDesign.Config(p_ctx);
            VisualElement shared = ActorDesign.SharedNotice(p_ctx, config, "config", () => ActorDesign.MakeConfigUnique(p_ctx));
            if (shared != null) root.Add(shared);

            SerializedObject so = p_ctx.Serialize(config);
            CharacterConfig classConfig = ClassConfig(p_ctx, config);

            var sheet = new DesignerCard("Attributes", classConfig != null ? $"Blue ticks mark the {p_ctx.Class?.name} default." : null, "d_UnityEditor.ProfilerWindow");
            SerializedProperty entries = so.FindProperty(Entries);
            for (int i = 0; i < entries.arraySize; i++)
                sheet.Add(StatRow(p_ctx, so, i, classConfig));
            if (entries.arraySize == 0) sheet.Add(DesignerUI.Hint("No stats yet."));
            sheet.Add(AddStatRow(p_ctx, so, config));
            root.Add(sheet);

            var movement = new DesignerCard("Movement", "Feel of walking, crouching and jumping.", "d_MoveTool");
            foreach (string field in new[] { "crouchMultiplier", "crouchSizeMultiplier", "jumpForce", "jumpDuration",
                                             "airControlRate", "airFriction", "groundFriction", "slopeLimit", "slideOnSteepSlopes", "slideGravity",
                                             "slideFriction" })
            {
                VisualElement f = p_ctx.Field(so, field);
                if (f != null) movement.Add(f);
            }
            root.Add(movement);
            return root;
        }

        /// <summary>The class template's config when it differs from this character's (for the default ticks).</summary>
        private static CharacterConfig ClassConfig(CharacterDesignerContext p_ctx, CharacterConfig p_config)
        {
            GameObject template = p_ctx.Class?.prefab;
            CharacterConfig classConfig = ActorDesign.Config(template);
            return classConfig != null && classConfig != p_config ? classConfig : null;
        }

        private static VisualElement StatRow(CharacterDesignerContext p_ctx, SerializedObject p_so, int p_index, CharacterConfig p_classConfig)
        {
            SerializedProperty entry = p_so.FindProperty(Entries).GetArrayElementAtIndex(p_index);
            SerializedProperty statProp = entry.FindPropertyRelative("stat");
            SerializedProperty baseProp = entry.FindPropertyRelative("value.baseValue");
            SerializedProperty varProp = entry.FindPropertyRelative("value.variance");
            var stat = statProp.objectReferenceValue as StatDefinition;

            var row = new VisualElement();
            row.AddToClassList("cd-stat");

            var head = new VisualElement();
            head.AddToClassList("cd-stat-head");
            if (stat != null && stat.Icon != null)
                head.Add(new Image { sprite = stat.Icon, scaleMode = ScaleMode.ScaleToFit, name = "icon" });
            head.Add(DesignerUI.Label(stat != null ? stat.DisplayName : "(missing stat)", "cd-stat-name"));
            var valueLabel = DesignerUI.Label("", "cd-stat-value");
            head.Add(valueLabel);
            int index = p_index;
            head.Add(DesignerUI.IconButton("d_Toolbar Minus", "Remove this stat", () =>
            {
                SerializedObject so = p_ctx.Serialize(p_so.targetObject);
                so.FindProperty(Entries).DeleteArrayElementAtIndex(index);
                so.ApplyModifiedProperties();
                p_ctx.MarkChanged(ChangeKind.Structure);
            }, "cd-stat-remove"));
            row.Add(head);

            var bar = new StatBar();
            row.Add(bar);

            float classValue = float.NaN;
            if (p_classConfig != null && stat != null)
            {
                foreach (StatEntry classEntry in p_classConfig.Stats.Entries)
                {
                    if (classEntry.stat != stat) continue;
                    classValue = classEntry.value.BaseValue;
                    break;
                }
            }

            (float min, float max) = Range(stat, baseProp.floatValue, classValue);
            var fields = new VisualElement();
            fields.AddToClassList("cd-stat-fields");
            var baseField = new Slider("Base", min, max) { showInputField = true };
            baseField.BindProperty(baseProp);
            fields.Add(baseField);
            var varField = new Vector2Field("Random ±") { tooltip = "Added to the base on spawn: a random value between x and y." };
            varField.BindProperty(varProp);
            fields.Add(varField);
            row.Add(fields);

            void Refresh()
            {
                float b = baseProp.floatValue;
                Vector2 v = varProp.vector2Value;
                bar.Set(b, b + v.x, b + v.y, min, max, classValue);
                string range = v == Vector2.zero ? "" : $"  ({b + v.x:0.##}–{b + v.y:0.##})";
                string delta = float.IsNaN(classValue) || Mathf.Approximately(classValue, b) ? ""
                    : $"  {(b > classValue ? "+" : "")}{b - classValue:0.##}";
                valueLabel.text = $"{b:0.##}{range}{delta}";
            }
            Refresh();
            row.TrackPropertyValue(baseProp, _ => { Refresh(); p_ctx.MarkChanged(ChangeKind.Data); });
            row.TrackPropertyValue(varProp, _ => { Refresh(); p_ctx.MarkChanged(ChangeKind.Data); });
            return row;
        }

        /// <summary>The bar's range: the definition's, else something around the value.</summary>
        private static (float, float) Range(StatDefinition p_stat, float p_value, float p_classValue)
        {
            if (p_stat != null && p_stat.MaxValue > p_stat.MinValue) return (p_stat.MinValue, p_stat.MaxValue);
            float top = Mathf.Max(p_value, float.IsNaN(p_classValue) ? 0f : p_classValue);
            if (top <= 0f) top = 1f;
            // A round-ish ceiling about twice the value.
            float magnitude = Mathf.Pow(10f, Mathf.Floor(Mathf.Log10(top * 2f)));
            return (0f, Mathf.Ceil(top * 2f / magnitude) * magnitude);
        }

        private static VisualElement AddStatRow(CharacterDesignerContext p_ctx, SerializedObject p_so, CharacterConfig p_config)
        {
            var present = new HashSet<StatDefinition>(p_config.Stats.Entries.Select(e => e.stat).Where(s => s != null));
            List<StatDefinition> available = AssetDatabase.FindAssets("t:" + nameof(StatDefinition))
                .Select(g => AssetDatabase.LoadAssetAtPath<StatDefinition>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(s => s != null && !present.Contains(s))
                .OrderBy(s => s.DisplayName).ToList();
            if (available.Count == 0) return new VisualElement();

            var row = new VisualElement();
            row.AddToClassList("cd-add-row");
            var choices = available.Select(s => $"{s.DisplayName}  ({s.name})").ToList();
            var dropdown = new DropdownField(choices, -1) { tooltip = "Give this character another stat" };
            dropdown.AddToClassList("cd-add-dropdown");
            dropdown.SetValueWithoutNotify("+ Add stat…");
            dropdown.RegisterValueChangedCallback(e =>
            {
                StatDefinition stat = available[choices.IndexOf(e.newValue)];
                SerializedObject so = p_ctx.Serialize(p_so.targetObject);
                SerializedProperty entries = so.FindProperty(Entries);
                entries.InsertArrayElementAtIndex(entries.arraySize);
                SerializedProperty entry = entries.GetArrayElementAtIndex(entries.arraySize - 1);
                entry.FindPropertyRelative("stat").objectReferenceValue = stat;
                entry.FindPropertyRelative("value.baseValue").floatValue = stat.MaxValue > stat.MinValue ? (stat.MinValue + stat.MaxValue) * 0.5f : 1f;
                entry.FindPropertyRelative("value.variance").vector2Value = Vector2.zero;
                so.ApplyModifiedProperties();
                p_ctx.MarkChanged(ChangeKind.Structure);
            });
            row.Add(dropdown);
            return row;
        }
    }
}
