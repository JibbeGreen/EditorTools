using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Greeny.Editor.CharacterDesigning
{
    /// <summary>Adds bound fields for everything visible in an object, with <see cref="ManagedReferenceList"/> for its [SerializeReference] lists.</summary>
    public static class DesignerFields
    {
        /// <summary>The fields inside one property (a capability, an effect...). False when it has none.</summary>
        public static bool AddChildren(CharacterDesignerContext p_ctx, VisualElement p_into, SerializedProperty p_parent, Type p_type)
        {
            SerializedProperty child = p_parent.Copy();
            SerializedProperty end = p_parent.GetEndProperty();
            bool any = false;
            if (!child.NextVisible(true)) return false;
            do
            {
                if (SerializedProperty.EqualContents(child, end)) break;
                p_into.Add(Field(p_ctx, child.Copy(), p_type));
                any = true;
            } while (child.NextVisible(false));
            return any;
        }

        /// <summary>All fields of an asset or component, except its script and those in <paramref name="p_skip"/>.</summary>
        public static void AddAll(CharacterDesignerContext p_ctx, VisualElement p_into, SerializedObject p_so, params string[] p_skip)
        {
            SerializedProperty property = p_so.GetIterator();
            if (!property.NextVisible(true)) return;
            do
            {
                if (property.name == "m_Script" || Array.IndexOf(p_skip, property.name) >= 0) continue;
                p_into.Add(Field(p_ctx, property.Copy(), p_so.targetObject.GetType()));
            } while (property.NextVisible(false));
        }

        private static VisualElement Field(CharacterDesignerContext p_ctx, SerializedProperty p_property, Type p_owner)
        {
            if (ManagedReferenceList.Supports(p_property) && ElementType(p_owner, p_property.name) is { } element)
                return new ManagedReferenceList(p_ctx, p_property, element);

            var field = new PropertyField(p_property);
            field.BindProperty(p_property);
            field.TrackPropertyValue(p_property, _ => { p_ctx.MarkChanged(ChangeKind.Data); p_ctx.Preview?.Repaint(); });
            return field;
        }

        /// <summary>T of a List&lt;T&gt; or T[] field, searched up the base classes (private ones included).</summary>
        internal static Type ElementType(Type p_owner, string p_field)
        {
            for (Type type = p_owner; type != null; type = type.BaseType)
            {
                FieldInfo field = type.GetField(p_field, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (field == null) continue;
                if (field.FieldType.IsArray) return field.FieldType.GetElementType();
                return typeof(IList).IsAssignableFrom(field.FieldType) && field.FieldType.IsGenericType ? field.FieldType.GetGenericArguments()[0] : null;
            }
            return null;
        }
    }
}
