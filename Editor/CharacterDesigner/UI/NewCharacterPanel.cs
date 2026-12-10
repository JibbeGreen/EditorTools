using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Greeny.Editor.CharacterDesigning
{
    /// <summary>
    /// The "New Character" / "Duplicate" sheet laid over the window: pick a class (or keep the copied character's),
    /// name it, pick its group folder, create.
    /// </summary>
    internal sealed class NewCharacterPanel : VisualElement
    {
        private readonly Action<string> _onCreated;
        private readonly string _duplicateOf;
        private readonly TextField _displayName;
        private readonly TextField _assetName;
        private readonly DropdownField _group;
        private readonly Label _error;
        private readonly Label _folderLabel;
        private readonly Button _create;
        private readonly List<VisualElement> _classCards = new();
        private CharacterDesignerProfile.CharacterClass _class;
        private bool _assetNameEdited;

        /// <param name="p_duplicateOf">Path of the character to copy, or null for a new one.</param>
        public NewCharacterPanel(string p_duplicateOf, Action<string> p_onCreated)
        {
            _duplicateOf = p_duplicateOf;
            _onCreated = p_onCreated;
            CharacterDesignerProfile profile = CharacterDesignerProfile.Active;
            var source = p_duplicateOf != null ? AssetDatabase.LoadAssetAtPath<GameObject>(p_duplicateOf) : null;

            AddToClassList("cd-sheet-backdrop");
            RegisterCallback<ClickEvent>(e => { if (e.target == this) Close(); });

            var sheet = new VisualElement();
            sheet.AddToClassList("cd-sheet");
            Add(sheet);

            sheet.Add(DesignerUI.Label(source != null ? $"Duplicate {CharacterDesignerExtension.DisplayName(source)}" : "New Character", "cd-sheet-title"));
            sheet.Add(DesignerUI.Hint(source != null
                ? "Copies the character, its config and the other assets in its folder into a new folder."
                : "Creates a prefab variant of the class in its own folder, with its own copy of the class data."));

            // ---- class
            if (source == null)
            {
                sheet.Add(DesignerUI.Label("Class", "cd-sheet-section"));
                var classes = new VisualElement();
                classes.AddToClassList("cd-class-grid");
                foreach (CharacterDesignerProfile.CharacterClass cls in profile.classes.Where(c => c.prefab != null))
                {
                    var card = new VisualElement { userData = cls };
                    card.AddToClassList("cd-class-card");
                    var image = new Image { scaleMode = ScaleMode.ScaleAndCrop };
                    image.AddToClassList("cd-class-portrait");
                    card.Add(image);
                    image.schedule.Execute(() =>
                    {
                        CharacterThumbnails.BeginPass();
                        image.image = CharacterThumbnails.Get(cls.prefab);
                    }).Every(60).Until(() => image.image != null);
                    card.Add(DesignerUI.Label(cls.name, "cd-class-name"));
                    var strip = new VisualElement();
                    strip.AddToClassList("cd-roster-class");
                    strip.style.backgroundColor = cls.color;
                    card.Add(strip);
                    card.RegisterCallback<ClickEvent>(_ => PickClass(cls));
                    classes.Add(card);
                    _classCards.Add(card);
                }
                sheet.Add(classes);
                if (_classCards.Count == 0)
                    sheet.Add(DesignerUI.Notice("The Character Designer profile lists no classes. Add class prefabs to it first."));
            }

            // ---- name
            sheet.Add(DesignerUI.Label("Name", "cd-sheet-section"));
            _displayName = new TextField("Display Name") { value = "" };
            _displayName.RegisterValueChangedCallback(e =>
            {
                if (!_assetNameEdited) _assetName.SetValueWithoutNotify(CharacterFactory.SuggestAssetName(e.newValue));
                Validate();
            });
            sheet.Add(_displayName);
            _assetName = new TextField("Asset Name");
            _assetName.RegisterValueChangedCallback(_ => { _assetNameEdited = true; Validate(); });
            sheet.Add(_assetName);

            // ---- group
            List<string> groups = ExistingGroups(profile);
            _group = new DropdownField("Group", groups, 0);
            _group.RegisterValueChangedCallback(_ => Validate());
            sheet.Add(_group);
            if (source != null)
            {
                string sourceGroup = Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(p_duplicateOf)));
                CharacterDesignerProfile.CharacterClass cls = profile.ClassOf(source);
                SelectGroup(profile.IsClassPrefab(source) ? cls?.group : sourceGroup);
                _class = cls;
            }

            _folderLabel = DesignerUI.Label("", "cd-hint");
            sheet.Add(_folderLabel);
            _error = DesignerUI.Label("", "cd-error");
            sheet.Add(_error);

            var buttons = new VisualElement();
            buttons.AddToClassList("cd-sheet-buttons");
            buttons.Add(DesignerUI.Button("Cancel", Close));
            _create = DesignerUI.Button(source != null ? "Duplicate" : "Create", Create, "cd-btn-primary");
            buttons.Add(_create);
            sheet.Add(buttons);

            if (source == null && _classCards.Count > 0) PickClass((CharacterDesignerProfile.CharacterClass)_classCards[0].userData);
            Validate();
            schedule.Execute(() => _displayName.Q("unity-text-input")?.Focus());
        }

        private static List<string> ExistingGroups(CharacterDesignerProfile p_profile)
        {
            var groups = new List<string>();
            string root = p_profile.charactersFolder.TrimEnd('/');
            if (AssetDatabase.IsValidFolder(root))
                groups.AddRange(AssetDatabase.GetSubFolders(root).Select(Path.GetFileName));
            foreach (CharacterDesignerProfile.CharacterClass c in p_profile.classes)
                if (!string.IsNullOrEmpty(c.group) && !groups.Contains(c.group)) groups.Add(c.group);
            if (groups.Count == 0) groups.Add("Characters");
            return groups;
        }

        private void SelectGroup(string p_group)
        {
            if (string.IsNullOrEmpty(p_group)) return;
            if (!_group.choices.Contains(p_group)) _group.choices.Add(p_group);
            _group.SetValueWithoutNotify(p_group);
        }

        private void PickClass(CharacterDesignerProfile.CharacterClass p_class)
        {
            _class = p_class;
            foreach (VisualElement card in _classCards) card.EnableInClassList("cd-selected", card.userData == p_class);
            SelectGroup(p_class.group);
            Validate();
        }

        private void Validate()
        {
            string error = _duplicateOf == null && _class == null ? "Pick a class."
                : CharacterFactory.Validate(_group.value, _assetName.value);
            if (error == null && string.IsNullOrWhiteSpace(_displayName.value)) error = "Enter a display name.";
            _error.text = error ?? "";
            _folderLabel.text = string.IsNullOrEmpty(_assetName.value) ? ""
                : $"→ {CharacterFactory.FolderFor(_group.value, _assetName.value)}/";
            _create.SetEnabled(error == null);
        }

        private void Create()
        {
            string path = _duplicateOf != null
                ? CharacterFactory.Duplicate(_duplicateOf, _displayName.value.Trim(), _assetName.value, _group.value)
                : CharacterFactory.Create(_class.prefab, _displayName.value.Trim(), _assetName.value, _group.value);
            if (path == null)
            {
                _error.text = "Creation failed: see the Console.";
                return;
            }
            Close();
            _onCreated?.Invoke(path);
        }

        private void Close() => RemoveFromHierarchy();
    }
}
