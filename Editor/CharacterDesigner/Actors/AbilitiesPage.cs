using System;
using System.Collections.Generic;
using System.Linq;
using Greeny.Actors;
using Greeny.Actors.Abilities;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Greeny.Editor.CharacterDesigning.Actors
{
    /// <summary>
    /// The character's abilities (AbilityHolder.abilities), in hotbar order: each with its AbilityData's settings inline.
    /// Add an existing ability, or make a new one in the character's folder.
    /// </summary>
    [InitializeOnLoad]
    internal sealed class AbilitiesPage : CharacterDesignerPage
    {
        private const string List = nameof(AbilityHolder.abilities);

        static AbilitiesPage() => Register(new AbilitiesPage());

        public override string Id => "abilities";
        public override string Title => "Abilities";
        public override string Subtitle => "Active abilities with a cooldown, in the order of the hotbar.";
        public override string IconName => "d_Favorite Icon";
        public override int Order => 35;

        public override bool Supports(CharacterDesignerContext p_ctx) => p_ctx.Find<Actor>() != null;

        public override VisualElement Build(CharacterDesignerContext p_ctx)
        {
            var root = new VisualElement();
            var holder = p_ctx.Find<AbilityHolder>();
            if (holder != null)
            {
                for (int i = 0; i < holder.abilities.Count; i++)
                    root.Add(AbilityCard(p_ctx, holder, i));
            }
            if (holder == null || holder.abilities.Count == 0) root.Add(DesignerUI.Hint("No abilities yet."));

            root.Add(AddExisting(p_ctx, holder));
            root.Add(CreateNew(p_ctx));
            return root;
        }

        #region CARD
        private static VisualElement AbilityCard(CharacterDesignerContext p_ctx, AbilityHolder p_holder, int p_index)
        {
            AbilityData data = p_holder.abilities[p_index];
            var card = new DesignerCard(data != null ? data.DisplayName : "(missing ability)", data != null ? Nice(data.GetType()) : null);
            card.AddToClassList("cd-ability");
            if (p_index > 0) card.AddHeaderItem(DesignerUI.Button("▲", () => Move(p_ctx, p_holder, p_index, p_index - 1), "cd-ref-btn"));
            if (p_index < p_holder.abilities.Count - 1)
                card.AddHeaderItem(DesignerUI.Button("▼", () => Move(p_ctx, p_holder, p_index, p_index + 1), "cd-ref-btn"));
            card.AddHeaderItem(DesignerUI.IconButton("d_Toolbar Minus", "Remove this ability from the character", () => Edit(p_ctx, p_holder, list =>
            {
                list.GetArrayElementAtIndex(p_index).objectReferenceValue = null; // older Unity versions only clear a filled entry
                list.DeleteArrayElementAtIndex(p_index);
            }), "cd-stat-remove"));
            if (data == null) return card;

            VisualElement shared = ActorDesign.SharedNotice(p_ctx, data, "ability", () => MakeUnique(p_ctx, p_holder, p_index));
            if (shared != null) card.Add(shared);

            SerializedObject so = p_ctx.Serialize(data);
            var head = new VisualElement();
            head.AddToClassList("cd-ability-head");
            var icon = new Image { sprite = data.Icon, scaleMode = ScaleMode.ScaleToFit };
            icon.AddToClassList("cd-ability-icon");
            head.Add(icon);
            head.Add(DesignerUI.Label(data.CooldownTime > 0f ? $"Cooldown {data.CooldownTime:0.##} s" : "No cooldown", "cd-hint"));
            card.Add(head);
            head.TrackSerializedObjectValue(so, _ =>
            {
                icon.sprite = data.Icon;
                head.Q<Label>().text = data.CooldownTime > 0f ? $"Cooldown {data.CooldownTime:0.##} s" : "No cooldown";
            });

            DesignerFields.AddAll(p_ctx, card, so);
            return card;
        }

        private static string Nice(Type p_type) => ObjectNames.NicifyVariableName(p_type.Name.Replace("AbilityData", ""));
        #endregion

        #region ADD
        private static VisualElement AddExisting(CharacterDesignerContext p_ctx, AbilityHolder p_holder)
        {
            List<AbilityData> available = AssetDatabase.FindAssets("t:" + nameof(AbilityData))
                .Select(g => AssetDatabase.LoadAssetAtPath<AbilityData>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(a => a != null && (p_holder == null || !p_holder.abilities.Contains(a)))
                .OrderBy(a => a.DisplayName).ToList();
            return Dropdown("+ Add an ability…", available.Select(a => $"{a.DisplayName}  ({a.name})").ToList(),
                            i => Add(p_ctx, available[i]));
        }

        private static VisualElement CreateNew(CharacterDesignerContext p_ctx)
        {
            List<Type> types = TypeCache.GetTypesDerivedFrom<AbilityData>().Where(t => !t.IsAbstract && !t.IsGenericType).OrderBy(t => t.Name).ToList();
            return Dropdown("+ Create a new ability…", types.Select(Nice).ToList(), i => Create(p_ctx, types[i]));
        }

        private static VisualElement Dropdown(string p_text, List<string> p_choices, Action<int> p_onPick)
        {
            if (p_choices.Count == 0) return new VisualElement();
            var row = new VisualElement();
            row.AddToClassList("cd-add-row");
            var dropdown = new DropdownField(p_choices, -1);
            dropdown.AddToClassList("cd-add-dropdown");
            dropdown.SetValueWithoutNotify(p_text);
            dropdown.RegisterValueChangedCallback(e =>
            {
                int index = p_choices.IndexOf(e.newValue);
                if (index >= 0) p_onPick(index);
            });
            row.Add(dropdown);
            return row;
        }

        /// <summary>A new asset in the character's folder. Revert deletes it again.</summary>
        private static void Create(CharacterDesignerContext p_ctx, Type p_type)
        {
            var data = (AbilityData)ScriptableObject.CreateInstance(p_type);
            string path = AssetDatabase.GenerateUniqueAssetPath($"{p_ctx.Session.Folder}/{p_ctx.Session.Name}{p_type.Name.Replace("AbilityData", "")}Ability.asset");
            AssetDatabase.CreateAsset(data, path);
            p_ctx.Session.TrackCreated(path);
            Add(p_ctx, data);
        }

        private static void Add(CharacterDesignerContext p_ctx, AbilityData p_data)
        {
            var holder = p_ctx.Find<AbilityHolder>();
            if (holder == null) holder = p_ctx.Find<Actor>().gameObject.AddComponent<AbilityHolder>();
            Edit(p_ctx, holder, list =>
            {
                list.InsertArrayElementAtIndex(list.arraySize);
                list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = p_data;
            });
        }
        #endregion

        #region EDITS
        private static void MakeUnique(CharacterDesignerContext p_ctx, AbilityHolder p_holder, int p_index)
        {
            AbilityData data = p_holder.abilities[p_index];
            AbilityData copy = p_ctx.Fork(data, p_ctx.Session.Name + data.name);
            if (copy == null) return;
            Edit(p_ctx, p_holder, list => list.GetArrayElementAtIndex(p_index).objectReferenceValue = copy);
            p_ctx.Status = $"Made {copy.name}";
        }

        private static void Move(CharacterDesignerContext p_ctx, AbilityHolder p_holder, int p_from, int p_to) =>
            Edit(p_ctx, p_holder, list => list.MoveArrayElement(p_from, p_to));

        private static void Edit(CharacterDesignerContext p_ctx, AbilityHolder p_holder, Action<SerializedProperty> p_edit) =>
            p_ctx.Set(p_holder, List, p_edit, ChangeKind.Structure);
        #endregion
    }
}
