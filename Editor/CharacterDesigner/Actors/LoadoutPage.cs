using System.Collections.Generic;
using System.Linq;
using Greeny.Actors;
using Greeny.Combat.Weapons;
using Greeny.Inventory;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Greeny.Editor.CharacterDesigning.Actors
{
    /// <summary>
    /// What the character carries from the start: the weapon (or tool) in hand, picked from tiles, and the starting
    /// inventory. The stage shows the weapon on the carry socket.
    /// </summary>
    [InitializeOnLoad]
    internal sealed class LoadoutPage : CharacterDesignerPage
    {
        static LoadoutPage() => Register(new LoadoutPage());

        public override string Id => "loadout";
        public override string Title => "Loadout";
        public override string Subtitle => "Weapon in hand and starting inventory.";
        public override string IconName => "d_Prefab Icon";
        public override int Order => 40;
        public override string FocusPreset => "Hands";

        public override bool Supports(CharacterDesignerContext p_ctx) =>
            p_ctx.Find<WeaponHolder>() != null || p_ctx.Find<InventoryHolder>() != null;

        public override VisualElement Build(CharacterDesignerContext p_ctx)
        {
            var root = new VisualElement();
            WeaponHolder holder = p_ctx.Find<WeaponHolder>();
            if (holder != null) root.Add(WeaponCard(p_ctx, holder));
            InventoryHolder inventory = p_ctx.Find<InventoryHolder>();
            if (inventory != null) root.Add(InventoryCard(p_ctx, inventory));
            return root;
        }

        // ------------------------------------------------------------------ weapon

        private static VisualElement WeaponCard(CharacterDesignerContext p_ctx, WeaponHolder p_holder)
        {
            SerializedObject so = p_ctx.Serialize(p_holder);
            SerializedProperty prop = so.FindProperty("_startingWeapon");
            var current = prop.objectReferenceValue as WeaponConfig;

            var card = new DesignerCard("In hand", current != null ? current.DisplayName : "Empty-handed", "d_Prefab Icon");
            List<WeaponConfig> weapons = AssetDatabase.FindAssets("t:" + nameof(WeaponConfig))
                .Select(g => AssetDatabase.LoadAssetAtPath<WeaponConfig>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(w => w != null)
                .OrderBy(w => w.isTool).ThenBy(w => w.DisplayName).ToList();

            var picker = new AssetTilePicker(weapons, current, WeaponThumb, a => ((WeaponConfig)a).DisplayName,
                                             true, a => ((WeaponConfig)a).isTool ? "tool" : null);
            picker.Picked += asset =>
            {
                p_ctx.Set(p_holder, "_startingWeapon", p => p.objectReferenceValue = asset, ChangeKind.Visual);
                p_ctx.RebuildPage();
            };
            card.Add(picker);
            return card;
        }

        private static Texture WeaponThumb(Object p_asset)
        {
            var weapon = (WeaponConfig)p_asset;
            if (weapon.Icon != null) return weapon.Icon.texture;
            return weapon.prefab != null ? CharacterThumbnails.Get(weapon.prefab, true) : null;
        }

        // ------------------------------------------------------------------ inventory

        private static VisualElement InventoryCard(CharacterDesignerContext p_ctx, InventoryHolder p_inventory)
        {
            SerializedObject so = p_ctx.Serialize(p_inventory);
            var card = new DesignerCard("Starting inventory", "Items the character spawns with (keycards, ammo, tools…).", "d_Folder Icon");

            VisualElement slots = p_ctx.Field(so, "_slotCount", "Slots");
            if (slots != null) card.Add(slots);

            SerializedProperty items = so.FindProperty("_startingItems");
            var owned = new HashSet<Object>();
            for (int i = 0; i < items.arraySize; i++)
            {
                var held = items.GetArrayElementAtIndex(i).FindPropertyRelative("_item").objectReferenceValue;
                if (held != null) owned.Add(held);
            }

            // Same tile view as "In hand", but every carried item stays lit.
            List<Item> all = AssetDatabase.FindAssets("t:" + nameof(Item))
                .Select(g => AssetDatabase.LoadAssetAtPath<Item>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(it => it != null)
                .OrderBy(it => it.DisplayName).ToList();
            var picker = new AssetTilePicker(all, null, ItemThumb, a => ((Item)a).DisplayName, false) { Multi = true };
            picker.SetSelection(owned);
            picker.Picked += asset =>
            {
                if (asset == null) return;
                ToggleItem(p_ctx, p_inventory, (Item)asset);
                p_ctx.RebuildPage();
            };
            card.Add(picker);

            for (int i = 0; i < items.arraySize; i++) card.Add(ItemRow(p_ctx, p_inventory, items.GetArrayElementAtIndex(i), i));
            if (items.arraySize == 0) card.Add(DesignerUI.Hint("Nothing yet. Click an item to give it."));
            return card;
        }

        private static Texture ItemThumb(Object p_asset)
        {
            if (p_asset is WeaponConfig) return WeaponThumb(p_asset); // same picture as "In hand"
            var item = (Item)p_asset;
            return item.Icon != null ? item.Icon.texture : AssetPreview.GetMiniThumbnail(item);
        }

        private static void ToggleItem(CharacterDesignerContext p_ctx, InventoryHolder p_inventory, Item p_item)
        {
            SerializedObject so = p_ctx.Serialize(p_inventory);
            SerializedProperty list = so.FindProperty("_startingItems");
            for (int i = list.arraySize - 1; i >= 0; i--)
                if (list.GetArrayElementAtIndex(i).FindPropertyRelative("_item").objectReferenceValue == p_item)
                {
                    list.DeleteArrayElementAtIndex(i);
                    so.ApplyModifiedProperties();
                    p_ctx.MarkChanged(ChangeKind.Structure);
                    return;
                }
            list.InsertArrayElementAtIndex(list.arraySize);
            SerializedProperty entry = list.GetArrayElementAtIndex(list.arraySize - 1);
            entry.FindPropertyRelative("_item").objectReferenceValue = p_item;
            entry.FindPropertyRelative("_count").intValue = 1;
            so.ApplyModifiedProperties();
            p_ctx.MarkChanged(ChangeKind.Structure);
        }

        private static VisualElement ItemRow(CharacterDesignerContext p_ctx, InventoryHolder p_inventory, SerializedProperty p_entry, int p_index)
        {
            SerializedProperty itemProp = p_entry.FindPropertyRelative("_item");
            SerializedProperty countProp = p_entry.FindPropertyRelative("_count");
            var item = itemProp.objectReferenceValue as Item;

            var row = new VisualElement();
            row.AddToClassList("cd-item-row");
            var icon = new Image { scaleMode = ScaleMode.ScaleToFit };
            icon.AddToClassList("cd-item-icon");
            if (item != null && item.Icon != null) icon.sprite = item.Icon;
            row.Add(icon);

            var field = new ObjectField { objectType = typeof(Item), allowSceneObjects = false };
            field.AddToClassList("cd-item-field");
            field.BindProperty(itemProp);
            field.TrackPropertyValue(itemProp, _ => p_ctx.MarkChanged(ChangeKind.Structure));
            row.Add(field);

            var count = new IntegerField { tooltip = "Count" };
            count.AddToClassList("cd-item-count");
            count.BindProperty(countProp);
            count.TrackPropertyValue(countProp, _ => p_ctx.MarkChanged(ChangeKind.Data));
            row.Add(count);

            row.Add(DesignerUI.IconButton("d_Toolbar Minus", "Remove", () =>
            {
                SerializedObject s = p_ctx.Serialize(p_inventory);
                s.FindProperty("_startingItems").DeleteArrayElementAtIndex(p_index);
                s.ApplyModifiedProperties();
                p_ctx.MarkChanged(ChangeKind.Structure);
            }, "cd-stat-remove"));
            return row;
        }
    }

    /// <summary>Puts the starting weapon on the carry socket of the stage copy.</summary>
    [InitializeOnLoad]
    internal sealed class LoadoutPreview : CharacterDesignerExtension
    {
        static LoadoutPreview() => Register(new LoadoutPreview());

        public override void DecoratePreview(CharacterDesignerContext p_ctx, CharacterPreview p_preview)
        {
            WeaponHolder holder = p_ctx.Find<WeaponHolder>();
            if (holder == null) return;
            var so = new SerializedObject(holder);
            var weapon = so.FindProperty("_startingWeapon").objectReferenceValue as WeaponConfig;
            var socket = so.FindProperty("weaponSocket").objectReferenceValue as Transform;
            if (weapon == null || weapon.prefab == null || socket == null) return;
            Transform target = p_preview.ToPreview(socket);
            if (target == null) return;
            // The stage copy is never run, so mirror the carry socket here like WeaponHolder.SetLeftHanded does.
            if (ActorDesign.Config(p_ctx)?.Handedness == Handedness.Left)
            {
                Vector3 pos = target.localPosition;
                target.localPosition = new Vector3(-pos.x, pos.y, pos.z);
                Quaternion rot = target.localRotation;
                target.localRotation = new Quaternion(rot.x, -rot.y, -rot.z, rot.w);
            }
            GameObject copy = PreviewCopy.Create(weapon.prefab, target);
            // WeaponHolder parents with SetParent(socket), which keeps the weapon's world scale.
            Vector3 world = weapon.prefab.transform.localScale, parent = target.lossyScale;
            copy.transform.localScale = new Vector3(world.x / parent.x, world.y / parent.y, world.z / parent.z);
        }
    }
}
