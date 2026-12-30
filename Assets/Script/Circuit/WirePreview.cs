using System.Collections.Generic;
using UnityEngine;

namespace CircuitGame
{

    /// <summary>
    /// 拖线过程中的预览。用的是同一套格子贴图，所以预览和最终结果长得一样。
    /// </summary>
    [DisallowMultipleComponent]
    public class WirePreview : MonoBehaviour
    {
        public Color validTint = new Color(0.55f, 1f, 0.65f, 0.85f);
        public Color invalidTint = new Color(1f, 0.5f, 0.45f, 0.85f);

        private GridLevel level;
        private WireStyle style;
        private readonly List<WireTile> tiles = new List<WireTile>();
        private readonly List<SpriteRenderer> renderers = new List<SpriteRenderer>();
        private bool visible;
        private bool lastValid;
        private int lastCount = -1;

        public static WirePreview Create(GridLevel gridLevel, Transform parent, WireStyle wireStyle)
        {
            GameObject go = new GameObject("WirePreview");
            go.transform.SetParent(parent, false);

            WirePreview preview = go.AddComponent<WirePreview>();
            preview.level = gridLevel;
            preview.style = wireStyle;
            preview.Hide();
            return preview;
        }

        public void SetStyle(WireStyle wireStyle)
        {
            style = wireStyle;
        }

        public void Show(List<Vector2Int> path, bool valid)
        {
            if (level == null || path == null || path.Count == 0)
            {
                Hide();
                return;
            }

            if (visible && valid == lastValid && path.Count == lastCount)
            {
                // 只是位置变了，重建一次贴图布局即可
                Rebuild(path, valid);
                return;
            }

            lastValid = valid;
            lastCount = path.Count;
            Rebuild(path, valid);
            visible = true;
        }

        private void Rebuild(List<Vector2Int> path, bool valid)
        {
            WireTileBuilder.BuildForPath(path, tiles);
            EnsureRenderers(tiles.Count);

            Color tint = valid ? validTint : invalidTint;

            for (int i = 0; i < tiles.Count; i++)
            {
                WireTile tile = tiles[i];
                SpriteRenderer sr = renderers[i];

                Vector2 center = level.CellCenter(tile.cell);
                sr.transform.position = new Vector3(center.x, center.y, 0f);

                Vector2 size = level.CellSize;
                sr.transform.localScale = new Vector3(size.x, size.y, 1f);

                sr.sprite = style != null
                    ? style.GetSprite(tile.shape, false)
                    : WirePlaceholderFactory.CreateTile(tile.shape, false);

                // 终点那一格高亮一下，方便对准
                sr.color = (i == tiles.Count - 1)
                    ? new Color(tint.r, tint.g, tint.b, 1f)
                    : tint;

                // 预览比正式电线高 2 层，不然拖线时看不见
                if (style != null) style.ApplySorting(sr, 2);
                else sr.sortingOrder = 3;
            }
        }

        private void EnsureRenderers(int count)
        {
            while (renderers.Count < count)
            {
                GameObject go = new GameObject("Tile");
                go.transform.SetParent(transform, false);
                renderers.Add(go.AddComponent<SpriteRenderer>());
            }

            for (int i = 0; i < renderers.Count; i++)
                renderers[i].gameObject.SetActive(i < count);
        }

        public void Hide()
        {
            for (int i = 0; i < renderers.Count; i++)
                if (renderers[i] != null) renderers[i].gameObject.SetActive(false);

            visible = false;
            lastCount = -1;
        }

        public bool IsVisible { get { return visible; } }
    }
}
