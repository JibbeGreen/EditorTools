using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Greeny.Editor.CharacterDesigning
{
    /// <summary>
    /// Editor for a [SerializeReference] list (effects, conditions...): each entry with its settings, reorder and remove
    /// buttons, and a dropdown with every class that fits. A plain PropertyField can't choose a class.
    /// </summary>
    public sealed class ManagedReferenceList : VisualElement
    {
        private readonly CharacterDesignerContext _ctx;
        private readonly Object _target;
        private readonly string _path;

        public ManagedReferenceList(CharacterDesignerContext p_ctx, SerializedProperty p_list, Type p_elementType)
        {
            _ctx = p_ctx;
            _target = p_list.serializedObject.targetObject;
            _path = p_list.propertyPath;

            AddToClassList("cd-ref-list");
            Add(DesignerUI.Label(p_list.displayName, "cd-ref-title"));
            for (int i = 0; i < p_list.arraySize; i++) Add(Entry(p_list.GetArrayElementAtIndex(i), i, p_list.arraySize));
            if (p_list.arraySize == 0) Add(DesignerUI.Hint("None."));
            Add(AddDropdown(p_elementType));
        }

        /// <summary>True for a list or array of managed references.</summary>
        public static bool Supports(SerializedProperty p_property) =>
            p_property.isArray && p_property.propertyType == SerializedPropertyType.Generic &&
            p_property.arrayElementType.StartsWith("managedReference");

        /// <summary>The classes that can go into a list of <paramref name="p_type"/>.</summary>
        public static List<Type> Choices(Type p_type) => TypeCache.GetTypesDerivedFrom(p_type)
            .Where(t => !t.IsAbstract && !t.IsGenericType && !t.IsNestedPrivate && !typeof(Object).IsAssignableFrom(t) && t.GetConstructor(Type.EmptyTypes) != null)
            .OrderBy(t => t.Name).ToList();

        private VisualElement Entry(SerializedProperty p_entry, int p_index, int p_count)
        {
            Type type = p_entry.managedReferenceValue?.GetType();
            var entry = new VisualElement();
            entry.AddToClassList("cd-ref-entry");

            var head = new VisualElement();
            head.AddToClassList("cd-ref-head");
            head.Add(DesignerUI.Label(type != null ? ObjectNames.NicifyVariableName(type.Name) : "(missing class)", "cd-ref-name"));
            if (p_index > 0) head.Add(DesignerUI.Button("▲", () => Edit(l => l.MoveArrayElement(p_index, p_index - 1)), "cd-ref-btn"));
            if (p_index < p_count - 1) head.Add(DesignerUI.Button("▼", () => Edit(l => l.MoveArrayElement(p_index, p_index + 1)), "cd-ref-btn"));
            head.Add(DesignerUI.IconButton("d_Toolbar Minus", "Remove", () => Edit(l => l.DeleteArrayElementAtIndex(p_index)), "cd-stat-remove"));
            entry.Add(head);

            if (type != null) DesignerFields.AddChildren(_ctx, entry, p_entry, type);
            return entry;
        }

        private VisualElement AddDropdown(Type p_elementType)
        {
            List<Type> types = Choices(p_elementType);
            // The namespace only where two classes share a name.
            List<string> names = types.Select(t => ObjectNames.NicifyVariableName(t.Name) +
                                                   (types.Count(o => o.Name == t.Name) > 1 ? $" ({t.Namespace})" : "")).ToList();
            var add = new DropdownField(names, -1);
            add.AddToClassList("cd-add-dropdown");
            add.SetValueWithoutNotify("+ Add…");
            add.RegisterValueChangedCallback(e =>
            {
                int index = names.IndexOf(e.newValue);
                if (index < 0) return;
                Edit(l =>
                {
                    l.InsertArrayElementAtIndex(l.arraySize);
                    l.GetArrayElementAtIndex(l.arraySize - 1).managedReferenceValue = Activator.CreateInstance(types[index]);
                });
            });
            return add;
        }

        private void Edit(Action<SerializedProperty> p_edit) => _ctx.Set(_target, _path, p_edit, ChangeKind.Structure);
    }
}
