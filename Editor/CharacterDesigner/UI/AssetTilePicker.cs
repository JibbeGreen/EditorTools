using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Greeny.Editor.CharacterDesigning
{
    /// <summary>
    /// A wrapping grid of picture tiles for choosing an asset (a weapon, an item, a cosmetic...), with an optional
    /// "None" tile. Thumbnails that are not ready yet are asked for again until they arrive.
    /// </summary>
    public sealed class AssetTilePicker : VisualElement
    {
        private readonly Func<Object, Texture> _thumbnail;
        private readonly List<(Object Asset, Image Image)> _pending = new();
        private readonly List<VisualElement> _tiles = new();

        /// <summary>Raised when a tile is clicked (null for the None tile).</summary>
        public event Action<Object> Picked;
        /// <summary>Raised when the mouse enters (asset) or leaves (null) a tile: for hover previews.</summary>
        public event Action<Object> Hovered;

        /// <param name="p_thumbnail">The tile picture, or null when not ready yet.</param>
        /// <param name="p_label">Tile caption.</param>
        /// <param name="p_badge">Optional small tag on the tile (e.g. "tool"), or null.</param>
        public AssetTilePicker(IEnumerable<Object> p_assets, Object p_selected, Func<Object, Texture> p_thumbnail,
                               Func<Object, string> p_label, bool p_allowNone = true, Func<Object, string> p_badge = null,
                               int p_tileSize = 68)
        {
            _thumbnail = p_thumbnail;
            AddToClassList("cd-tiles");
            if (p_allowNone) Add(Tile(null, "None", null, p_selected == null, p_tileSize));
            foreach (Object asset in p_assets)
                Add(Tile(asset, p_label(asset), p_badge?.Invoke(asset), asset == p_selected, p_tileSize));
            schedule.Execute(Pump).Every(80).Until(() => _pending.Count == 0);
        }

        /// <summary>
        /// Multi-select: clicking a tile toggles it (several can be lit) and raises <see cref="Picked"/> with that
        /// tile's asset. Use <see cref="SetSelection"/> to light the starting set.
        /// </summary>
        public bool Multi { get; set; }

        public void Select(Object p_asset)
        {
            foreach (VisualElement tile in _tiles) tile.EnableInClassList("cd-selected", (Object)tile.userData == p_asset);
        }

        /// <summary>Lights exactly the tiles of <paramref name="p_assets"/> (for multi-select pickers).</summary>
        public void SetSelection(ICollection<Object> p_assets)
        {
            foreach (VisualElement tile in _tiles)
                tile.EnableInClassList("cd-selected", tile.userData != null && p_assets.Contains((Object)tile.userData));
        }

        private VisualElement Tile(Object p_asset, string p_label, string p_badge, bool p_selected, int p_size)
        {
            var tile = new VisualElement { userData = p_asset, tooltip = p_label };
            tile.AddToClassList("cd-tile");
            tile.EnableInClassList("cd-selected", p_selected);
            tile.style.width = p_size + 8;

            var image = new Image { scaleMode = ScaleMode.ScaleAndCrop };
            image.AddToClassList("cd-tile-image");
            image.style.width = image.style.height = p_size;
            if (p_asset == null) image.AddToClassList("cd-tile-none");
            else
            {
                Texture tex = _thumbnail?.Invoke(p_asset);
                if (tex != null) image.image = tex;
                else _pending.Add((p_asset, image));
            }
            tile.Add(image);
            if (!string.IsNullOrEmpty(p_badge)) tile.Add(DesignerUI.Label(p_badge, "cd-tile-badge"));
            tile.Add(DesignerUI.Label(p_label, "cd-tile-label"));

            tile.RegisterCallback<ClickEvent>(_ =>
            {
                if (Multi) tile.ToggleInClassList("cd-selected");
                else Select(p_asset);
                Picked?.Invoke(p_asset);
            });
            tile.RegisterCallback<MouseEnterEvent>(_ => Hovered?.Invoke(p_asset));
            tile.RegisterCallback<MouseLeaveEvent>(_ => Hovered?.Invoke(null));
            _tiles.Add(tile);
            return tile;
        }

        private void Pump()
        {
            CharacterThumbnails.BeginPass();
            for (int i = 0; i < _pending.Count; i++)
            {
                (Object asset, Image image) = _pending[i];
                Texture tex = _thumbnail?.Invoke(asset);
                if (tex == null) continue;
                image.image = tex;
                _pending.RemoveAt(i--);
            }
        }
    }
}
