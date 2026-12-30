using System;
using System.Collections.Generic;
using System.Linq;
using Greeny.Actors;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Greeny.Editor.CharacterDesigning.Actors
{
    /// <summary>
    /// What the body can do: every IActorCapability class as a card with an on/off toggle, grouped by category. Enabled
    /// ones show their settings, including the values in the CharacterConfig that tune them; clicking one with stage
    /// handles (<see cref="CapabilityHandles"/>) shows them in the preview. The rest are listed greyed, to switch on.
    /// </summary>
    [InitializeOnLoad]
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    internal sealed class CapabilitiesPage : CharacterDesignerPage
    {
        private const string List = "_capabilities._list";

        /// <summary>The card whose handles are on the stage.</summary>
        private static Type s_selected;

        static CapabilitiesPage() => Register(new CapabilitiesPage());

        public override string Id => "capabilities";
        public override string Title => "Capabilities";
        public override string Subtitle => "What the body can do: move, crouch, jump, grab…";
        public override string IconName => "d_PreMatCube";
        public override int Order => 30;

        public override bool Supports(CharacterDesignerContext p_ctx) => p_ctx.Find<Pawn>() != null;

        public override void OnHide(CharacterDesignerContext p_ctx) => s_selected = null;

        #region PAGE
        public override VisualElement Build(CharacterDesignerContext p_ctx)
        {
            var root = new VisualElement();
            Pawn pawn = p_ctx.Find<Pawn>();
            SerializedProperty list = p_ctx.Serialize(pawn).FindProperty(List);
            if (list == null)
            {
                root.Add(DesignerUI.Notice("This pawn has no capability list."));
                return root;
            }

            CharacterConfig config = ActorDesign.Config(p_ctx);
            VisualElement shared = ActorDesign.SharedNotice(p_ctx, config, "config", () => ActorDesign.MakeConfigUnique(p_ctx));
            if (shared != null) root.Add(shared);
            SerializedObject configObject = p_ctx.Serialize(config);

            var cards = new List<(Type Type, VisualElement Card)>();
            List<IActorCapability> present = Present(list);
            for (int i = 0; i < list.arraySize; i++)
            {
                SerializedProperty element = list.GetArrayElementAtIndex(i);
                if (element.managedReferenceValue is not IActorCapability capability) continue;
                cards.Add((capability.GetType(), EnabledCard(p_ctx, pawn, element, i, capability, present, configObject)));
            }
            AddGrouped(root, cards, "");

            AddGrouped(root, ManagedReferenceList.Choices(typeof(IActorCapability))
                .Where(t => present.All(c => c.GetType() != t))
                .Select(t => (t, DisabledCard(p_ctx, pawn, t))).ToList(), "AVAILABLE · ");
            return root;
        }

        private static List<IActorCapability> Present(SerializedProperty p_list)
        {
            var present = new List<IActorCapability>();
            for (int i = 0; i < p_list.arraySize; i++)
                if (p_list.GetArrayElementAtIndex(i).managedReferenceValue is IActorCapability capability) present.Add(capability);
            return present;
        }

        private static void AddGrouped(VisualElement p_root, List<(Type Type, VisualElement Card)> p_cards, string p_prefix)
        {
            foreach (var group in p_cards.GroupBy(c => Info(c.Type).Category).OrderBy(g => g.Key == CapabilityAttribute.DefaultCategory).ThenBy(g => g.Key))
            {
                p_root.Add(DesignerUI.Label(p_prefix + group.Key.ToUpperInvariant(), "cd-section-label"));
                foreach ((Type _, VisualElement card) in group) p_root.Add(card);
            }
        }

        private static CapabilityAttribute Info(Type p_type) =>
            (CapabilityAttribute)Attribute.GetCustomAttribute(p_type, typeof(CapabilityAttribute), false) ??
            new CapabilityAttribute(ObjectNames.NicifyVariableName(p_type.Name.Replace("Component", "").Replace("Capability", "")), p_type.Namespace);
        #endregion

        #region CARDS
        private static VisualElement EnabledCard(CharacterDesignerContext p_ctx, Pawn p_pawn, SerializedProperty p_element, int p_index,
                                                 IActorCapability p_capability, List<IActorCapability> p_present, SerializedObject p_config)
        {
            Type type = p_capability.GetType();
            DesignerCard card = Card(type, true, _ => Remove(p_ctx, p_pawn, p_index));

            if (RequiresBodyAttribute.Missing(p_capability, p_pawn.gameObject) is { } body)
                card.Add(DesignerUI.Notice($"Needs a {body.Name} on the character: it does nothing here.", "Remove", () => Remove(p_ctx, p_pawn, p_index)));
            if (RequiresCapabilityAttribute.Missing(p_capability, p_present) is { } other)
                card.Add(DesignerUI.Notice($"Needs {Info(other).Name} to work.", $"Add {Info(other).Name}", () => Add(p_ctx, p_pawn, other)));

            bool any = DesignerFields.AddChildren(p_ctx, card, p_element, type);
            any |= AddConfigFields(p_ctx, card, type, p_config);
            if (!any) card.Add(DesignerUI.Hint("No settings."));

            if (CapabilityHandles.For(type) != null) MakeSelectable(p_ctx, card, type);
            return card;
        }

        /// <summary>The CharacterConfig values that tune this capability (see <see cref="CapabilityConfigAttribute"/>).</summary>
        private static bool AddConfigFields(CharacterDesignerContext p_ctx, VisualElement p_card, Type p_type, SerializedObject p_config)
        {
            var attribute = (CapabilityConfigAttribute)Attribute.GetCustomAttribute(p_type, typeof(CapabilityConfigAttribute));
            if (attribute == null || p_config == null) return false;

            p_card.Add(DesignerUI.Label($"From {p_config.targetObject.name}", "cd-config-label"));
            foreach (string field in attribute.Fields)
                if (p_ctx.Field(p_config, field) is { } element) p_card.Add(element);
            return true;
        }

        private static VisualElement DisabledCard(CharacterDesignerContext p_ctx, Pawn p_pawn, Type p_type)
        {
            DesignerCard card = Card(p_type, false, _ => Add(p_ctx, p_pawn, p_type));
            card.AddToClassList("cd-card-off");
            foreach (RequiresBodyAttribute need in (RequiresBodyAttribute[])Attribute.GetCustomAttributes(p_type, typeof(RequiresBodyAttribute)))
                if (need.Component != null && p_pawn.GetComponent(need.Component) == null)
                    card.Add(DesignerUI.Hint($"Needs a {need.Component.Name}."));
            return card;
        }

        private static DesignerCard Card(Type p_type, bool p_on, Action<bool> p_onToggle)
        {
            CapabilityAttribute info = Info(p_type);
            var card = new DesignerCard(info.Name, info.Description, info.Icon);
            card.AddToClassList("cd-ability");
            var toggle = new Toggle { value = p_on };
            toggle.AddToClassList("cd-toggle");
            toggle.RegisterValueChangedCallback(e => p_onToggle(e.newValue));
            card.AddHeaderItem(toggle);
            return card;
        }

        /// <summary>Clicking the card's header shows or hides its handles on the stage.</summary>
        private static void MakeSelectable(CharacterDesignerContext p_ctx, DesignerCard p_card, Type p_type)
        {
            p_card.AddToClassList("cd-ability-stage");
            p_card.tooltip = "Click the title to edit this on the stage.";
            p_card.EnableInClassList("cd-selected", s_selected == p_type);
            p_card.Q(className: "cd-card-titles").RegisterCallback<ClickEvent>(_ =>
            {
                s_selected = s_selected == p_type ? null : p_type;
                p_card.parent?.Query(className: "cd-ability").ForEach(c => c.RemoveFromClassList("cd-selected"));
                p_card.EnableInClassList("cd-selected", s_selected == p_type);
                p_ctx.Preview.Repaint();
            });
        }
        #endregion

        #region EDITS
        private static void Add(CharacterDesignerContext p_ctx, Pawn p_pawn, Type p_type) => p_ctx.Set(p_pawn, List, list =>
        {
            list.InsertArrayElementAtIndex(list.arraySize);
            list.GetArrayElementAtIndex(list.arraySize - 1).managedReferenceValue = Activator.CreateInstance(p_type);
        }, ChangeKind.Structure);

        private static void Remove(CharacterDesignerContext p_ctx, Pawn p_pawn, int p_index) =>
            p_ctx.Set(p_pawn, List, list => list.DeleteArrayElementAtIndex(p_index), ChangeKind.Structure);
        #endregion

        public override void DrawPreviewHandles(CharacterDesignerContext p_ctx)
        {
            if (s_selected == null || p_ctx.Preview.Instance == null || CapabilityHandles.For(s_selected) is not { } draw) return;
            Pawn pawn = p_ctx.Find<Pawn>();
            if (pawn == null) return;

            SerializedObject so = p_ctx.Serialize(pawn);
            SerializedProperty list = so.FindProperty(List);
            for (int i = 0; i < list.arraySize; i++)
            {
                SerializedProperty element = list.GetArrayElementAtIndex(i);
                if (element.managedReferenceValue?.GetType() != s_selected) continue;

                Transform body = p_ctx.Preview.ToPreview(pawn.transform);
                if (body == null) body = p_ctx.Preview.Instance.transform;
                ActorController controller = ActorDesign.Controller(p_ctx);
                Transform facing = controller != null && controller.Model != null ? p_ctx.Preview.ToPreview(controller.Model) : null;

                CapabilityHandles.Draw(draw, new CapabilityStage(element, body, facing != null ? facing : body, p_ctx.Preview));
                if (!so.ApplyModifiedProperties()) return;
                p_ctx.MarkChanged(ChangeKind.Data);
                p_ctx.Preview.Repaint();
                return;
            }
        }
    }
}
