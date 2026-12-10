using System;
using System.Collections.Generic;
using System.Linq;
using Greeny.Actors;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Greeny.Editor.CharacterDesigning.Actors
{
    /// <summary>
    /// What the character can do: every IActorCapability type as a card with an on/off toggle. Enabled ones (in the
    /// pawn's list order) expand to show their settings; the rest are listed greyed below to switch on.
    /// </summary>
    [InitializeOnLoad]
    internal sealed class AbilitiesPage : CharacterDesignerPage
    {
        private const string List = "_capabilities._list";

        static AbilitiesPage() => Register(new AbilitiesPage());

        public override string Id => "abilities";
        public override string Title => "Abilities";
        public override string Subtitle => "Capabilities of the body: move, crouch, jump, grab…";
        public override string IconName => "d_PreMatCube";
        public override int Order => 30;

        public override bool Supports(CharacterDesignerContext p_ctx) => p_ctx.Find<Pawn>() != null;

        public override VisualElement Build(CharacterDesignerContext p_ctx)
        {
            var root = new VisualElement();
            Pawn pawn = p_ctx.Find<Pawn>();
            SerializedObject so = p_ctx.Serialize(pawn);
            SerializedProperty list = so.FindProperty(List);
            if (list == null)
            {
                root.Add(DesignerUI.Notice("This pawn has no capability list."));
                return root;
            }

            var present = new List<Type>();
            for (int i = 0; i < list.arraySize; i++)
            {
                SerializedProperty element = list.GetArrayElementAtIndex(i);
                Type type = element.managedReferenceValue?.GetType();
                if (type == null) continue;
                present.Add(type);
                root.Add(EnabledCard(p_ctx, so, element, i, type, pawn.gameObject));
            }

            List<Type> available = TypeCache.GetTypesDerivedFrom<IActorCapability>()
                .Where(t => !t.IsAbstract && !t.IsGenericType && t.GetConstructor(Type.EmptyTypes) != null && !present.Contains(t))
                .OrderBy(t => t.Name).ToList();
            if (available.Count > 0)
            {
                root.Add(DesignerUI.Label("AVAILABLE", "cd-section-label"));
                foreach (Type type in available) root.Add(DisabledCard(p_ctx, pawn, type));
            }
            return root;
        }

        private static string Nice(Type p_type) =>
            ObjectNames.NicifyVariableName(p_type.Name.Replace("Component", "").Replace("Capability", ""));

        private static VisualElement EnabledCard(CharacterDesignerContext p_ctx, SerializedObject p_so, SerializedProperty p_element,
                                                 int p_index, Type p_type, GameObject p_body)
        {
            var card = new DesignerCard(Nice(p_type), p_type.Namespace);
            card.AddToClassList("cd-ability");
            card.AddHeaderItem(Toggle(true, on => { if (!on) Remove(p_ctx, p_so.targetObject, p_index); }));

            Type missing = RequiresBodyAttribute.Missing((IActorCapability)p_element.managedReferenceValue, p_body);
            if (missing != null)
                card.Add(DesignerUI.Notice($"Needs a {missing.Name} on the character; it is skipped at runtime."));

            bool anyField = false;
            SerializedProperty child = p_element.Copy();
            SerializedProperty end = p_element.GetEndProperty();
            if (child.NextVisible(true))
            {
                do
                {
                    if (SerializedProperty.EqualContents(child, end)) break;
                    var field = new PropertyField(child.Copy());
                    field.BindProperty(child.Copy());
                    field.TrackPropertyValue(child.Copy(), _ => p_ctx.MarkChanged(ChangeKind.Data));
                    card.Add(field);
                    anyField = true;
                } while (child.NextVisible(false));
            }
            if (!anyField) card.Add(DesignerUI.Hint("No settings."));
            return card;
        }

        private static VisualElement DisabledCard(CharacterDesignerContext p_ctx, Pawn p_pawn, Type p_type)
        {
            var card = new DesignerCard(Nice(p_type), p_type.Namespace);
            card.AddToClassList("cd-ability");
            card.AddToClassList("cd-card-off");
            card.AddHeaderItem(Toggle(false, on => { if (on) Add(p_ctx, p_pawn, p_type); }));
            foreach (RequiresBodyAttribute req in (RequiresBodyAttribute[])Attribute.GetCustomAttributes(p_type, typeof(RequiresBodyAttribute)))
                if (req.Component != null && p_pawn.GetComponent(req.Component) == null)
                    card.Add(DesignerUI.Hint($"Needs a {req.Component.Name}."));
            return card;
        }

        private static Toggle Toggle(bool p_value, Action<bool> p_onChange)
        {
            var toggle = new Toggle { value = p_value };
            toggle.AddToClassList("cd-toggle");
            toggle.RegisterValueChangedCallback(e => p_onChange(e.newValue));
            return toggle;
        }

        private static void Add(CharacterDesignerContext p_ctx, Pawn p_pawn, Type p_type)
        {
            SerializedObject so = p_ctx.Serialize(p_pawn);
            SerializedProperty list = so.FindProperty(List);
            list.InsertArrayElementAtIndex(list.arraySize);
            list.GetArrayElementAtIndex(list.arraySize - 1).managedReferenceValue = Activator.CreateInstance(p_type);
            so.ApplyModifiedProperties();
            p_ctx.MarkChanged(ChangeKind.Structure);
        }

        private static void Remove(CharacterDesignerContext p_ctx, UnityEngine.Object p_pawn, int p_index)
        {
            SerializedObject so = p_ctx.Serialize(p_pawn);
            so.FindProperty(List).DeleteArrayElementAtIndex(p_index);
            so.ApplyModifiedProperties();
            p_ctx.MarkChanged(ChangeKind.Structure);
        }
    }
}
