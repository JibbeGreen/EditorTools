using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Greeny.Editor.LevelEditing
{
    /// <summary>Search field and category list. Lives in the Level Editor window.</summary>
    internal sealed class CatalogView : VisualElement
    {
        private readonly ToolbarSearchField _search;
        private readonly ScrollView _list;
        private readonly Label _hint;
        private string _signature;

        public CatalogView()
        {
            LevelEditorUI.AddStyle(this);
            AddToClassList("le-root");
            AddToClassList("le-catalog");

            _search = new ToolbarSearchField { value = LevelEditor.Instance.Search };
            _search.AddToClassList("le-search");
            _search.RegisterValueChangedCallback(e =>
            {
                if (e.newValue != LevelEditor.Instance.Search) LevelEditor.Instance.Search = e.newValue;
            });
            _list = new ScrollView(ScrollViewMode.Vertical);
            _list.AddToClassList("le-cats");
            _hint = new Label("No pieces. Create a Level Editor Profile (Assets > Create > Greeny) and list the folders to scan, or type them under Settings > Grid & Target.");
            _hint.AddToClassList("le-hint");

            Add(_search);
            Add(_list);
            Add(_hint);

            RegisterCallback<AttachToPanelEvent>(_ =>
            {
                LevelEditor.Changed += Refresh;
                _signature = null;
                Refresh();
            });
            RegisterCallback<DetachFromPanelEvent>(_ => LevelEditor.Changed -= Refresh);
        }

        private void Refresh()
        {
            LevelEditor editor = LevelEditor.Instance;
            string[] categories = editor.Categories;
            int current = editor.CategoryIndex;

            string signature = string.Join("|", categories.Select((c, i) => c + ":" + editor.CategoryCount(i))) + "#" + current;
            if (signature != _signature)
            {
                _signature = signature;
                _list.contentContainer.Clear();
                for (int i = 0; i < categories.Length; i++)
                {
                    int index = i;
                    var row = new VisualElement();
                    row.AddToClassList("le-cat");
                    row.EnableInClassList("le-active", i == current);
                    row.Add(new Image { image = LevelEditorUI.FolderIcon(i == 0), scaleMode = ScaleMode.ScaleToFit });
                    var name = new Label(categories[i]);
                    name.AddToClassList("le-cat-name");
                    var count = new Label(editor.CategoryCount(i).ToString());
                    count.AddToClassList("le-cat-count");
                    row.Add(name);
                    row.Add(count);
                    row.RegisterCallback<ClickEvent>(_ => LevelEditor.Instance.CategoryIndex = index);
                    _list.Add(row);
                    if (i == current) _list.schedule.Execute(() => _list.ScrollTo(row));
                }
            }

            _hint.style.display = editor.CategoryCount(0) == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            if (_search.value != editor.Search) _search.SetValueWithoutNotify(editor.Search);
        }
    }

    /// <summary>Thumbnail grid of the pieces in the chosen category. Lives in the Level Editor window.</summary>
    internal sealed class PaletteView : VisualElement
    {
        private readonly Label _title;
        private readonly SliderInt _size;
        private readonly ScrollView _scroll;
        private int _generation = -1;
        private int _builtThumb;
        private List<GameObject> _shown = new();
        private readonly Dictionary<GameObject, VisualElement> _tiles = new();
        private readonly List<(GameObject Prefab, Image Image)> _pending = new();

        public PaletteView()
        {
            LevelEditorUI.AddStyle(this);
            AddToClassList("le-root");
            AddToClassList("le-palette");

            var header = new VisualElement();
            header.AddToClassList("le-palette-header");
            _title = new Label("Pieces");
            _title.AddToClassList("le-palette-title");
            _size = new SliderInt(36, 128) { value = LevelEditor.Instance.ThumbSize, tooltip = "Thumbnail size" };
            _size.AddToClassList("le-palette-size");
            _size.RegisterValueChangedCallback(e => LevelEditor.Instance.ThumbSize = e.newValue);
            var refresh = new Button(() => LevelEditor.Instance.RefreshCatalog())
            {
                tooltip = "Refresh palette and thumbnails",
                text = "↻",
            };
            header.Add(_title);
            header.Add(_size);
            header.Add(refresh);

            _scroll = new ScrollView(ScrollViewMode.Vertical);
            _scroll.AddToClassList("le-palette-scroll");

            Add(header);
            Add(_scroll);

            _scroll.schedule.Execute(PumpThumbnails).Every(80);
            RegisterCallback<AttachToPanelEvent>(_ =>
            {
                LevelEditor.Changed += Refresh;
                _generation = -1;
                Refresh();
            });
            RegisterCallback<DetachFromPanelEvent>(_ => LevelEditor.Changed -= Refresh);
        }

        private void Refresh()
        {
            LevelEditor editor = LevelEditor.Instance;

            List<GameObject> visible = editor.VisiblePieces();
            if (_generation != LevelEditor.Generation || !_shown.SequenceEqual(visible))
            {
                _generation = LevelEditor.Generation;
                _shown = visible;
                Rebuild();
            }

            int thumb = editor.ThumbSize;
            if (thumb != _builtThumb) ApplyThumbSize(thumb);
            if (_size.value != thumb) _size.SetValueWithoutNotify(thumb);

            GameObject current = editor.CurrentPiece;
            foreach (KeyValuePair<GameObject, VisualElement> pair in _tiles) pair.Value.EnableInClassList("le-selected", pair.Key == current);

            string category = editor.Categories[editor.CategoryIndex];
            _title.text = $"{category} · {visible.Count}";

            if (editor.TakeScrollRequest() && current != null && _tiles.TryGetValue(current, out VisualElement tile))
                _scroll.schedule.Execute(() => _scroll.ScrollTo(tile));
        }

        private void Rebuild()
        {
            _scroll.contentContainer.Clear();
            _tiles.Clear();
            _pending.Clear();
            foreach (GameObject prefab in _shown)
            {
                if (prefab == null) continue;
                var tile = new VisualElement { tooltip = prefab.name + "\n" + AssetDatabase.GetAssetPath(prefab) };
                tile.AddToClassList("le-tile");
                var image = new Image { image = AssetPreview.GetMiniThumbnail(prefab), scaleMode = ScaleMode.ScaleToFit };
                var label = new Label(LevelEditor.ShortName(prefab.name));
                label.AddToClassList("le-tile-label");
                tile.Add(image);
                tile.Add(label);
                GameObject captured = prefab;
                tile.RegisterCallback<PointerDownEvent>(e =>
                {
                    if (e.button == 1) EditorGUIUtility.PingObject(captured);
                    else if (e.button == 0)
                    {
                        if (!LevelEditor.Painting) LevelEditor.SetPainting(true);
                        LevelEditor.Instance.PaletteClick(captured);
                    }
                    e.StopPropagation();
                });
                _scroll.Add(tile);
                _tiles[prefab] = tile;
                _pending.Add((prefab, image));
            }
            ApplyThumbSize(LevelEditor.Instance.ThumbSize);
        }

        private void ApplyThumbSize(int p_size)
        {
            _builtThumb = p_size;
            foreach (KeyValuePair<GameObject, VisualElement> pair in _tiles)
            {
                VisualElement tile = pair.Value;
                tile.style.width = p_size + 8f;
                var image = (Image)tile[0];
                image.style.width = p_size;
                image.style.height = p_size;
                ((Label)tile[1]).style.width = p_size;
            }
        }

        /// <summary>Renders a few thumbnails per tick, in palette order.</summary>
        private void PumpThumbnails()
        {
            if (_pending.Count == 0) return;
            PieceThumbnails.BeginPass();
            int keep = 0;
            for (int i = 0; i < _pending.Count; i++)
            {
                (GameObject prefab, Image image) = _pending[i];
                if (prefab == null || PieceInfo.Get(prefab).Meshes.Count == 0) continue; // nothing to render: keep the icon
                Texture2D texture = PieceThumbnails.Get(prefab);
                if (texture != null) image.image = texture;
                else _pending[keep++] = _pending[i];
            }
            _pending.RemoveRange(keep, _pending.Count - keep);
        }
    }
}
