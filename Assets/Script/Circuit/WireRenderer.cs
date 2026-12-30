using System.Collections.Generic;
using UnityEngine;

namespace CircuitGame
{

    /// <summary>
    /// 已确认电线的渲染：**每个格子一个 SpriteRenderer**，按格子贴图。
    ///
    /// 这样做的两个好处：
    /// 1. 你可以直接给 WireStyle 配自己的电线贴图，不再是代码画的黑线；
    /// 2. 整条线始终完整显示，通电的那几格换成"已通电"贴图，
    ///    没通电的格子用"未通电"贴图 —— 一眼能看出电爬到哪了。
    /// </summary>
    [DisallowMultipleComponent]
    public class WireRenderer : MonoBehaviour
    {
        public CircuitWire Wire { get; private set; }

        private GridLevel level;
        private WireStyle style;
        private readonly List<WireTile> tiles = new List<WireTile>();
        private readonly List<SpriteRenderer> renderers = new List<SpriteRenderer>();

        private int lastProgress = -1;
        private int lastTileCount = -1;
        private int lastActiveCount = -1;
        private Color lastOffColor;
        private Color lastOnColor;

        public static WireRenderer Create(
            GridLevel gridLevel, CircuitWire wire, Transform parent, WireStyle wireStyle,
            int cellCount = -1)
        {
            GameObject go = new GameObject("Wire");
            go.transform.SetParent(parent, false);

            WireRenderer renderer = go.AddComponent<WireRenderer>();
            renderer.Init(gridLevel, wire, wireStyle, cellCount);
            return renderer;
        }

        public void Init(GridLevel gridLevel, CircuitWire wire, WireStyle wireStyle, int cellCount = -1)
        {
            level = gridLevel;
            Wire = wire;
            style = wireStyle;

            ApplyTiles(cellCount >= 0 ? cellCount : (wire != null ? wire.ActiveCount : 0), true);
        }

        /// <summary>按当前生效格数重建贴图（松手前可能被临时截短）。</summary>
        private void ApplyTiles(int count, bool force)
        {
            WireTileBuilder.BuildForWire(Wire, count, tiles);
            EnsureRenderers(tiles.Count);
            Refresh(true);
        }

        private void EnsureRenderers(int count)
        {
            while (renderers.Count < count)
            {
                GameObject go = new GameObject("Tile");
                go.transform.SetParent(transform, false);

                SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
                ApplySorting(sr);

                renderers.Add(sr);
            }

            for (int i = 0; i < renderers.Count; i++)
                renderers[i].gameObject.SetActive(i < count);
        }

        /// <summary>
        /// 电线格子的排序值来自 <see cref="WireStyle"/>（你在 Inspector 里设的那个）。
        /// 只写这个运行时生成的渲染器，场景里任何 SpriteRenderer 都不碰。
        /// </summary>
        private void ApplySorting(SpriteRenderer sr)
        {
            if (sr == null) return;

            if (style != null) style.ApplySorting(sr, 0);
            else sr.sortingOrder = 1;
        }

        private void LateUpdate()
        {
            Refresh(false);
        }

        public void Refresh(bool force)
        {
            if (level == null || Wire == null) return;

            // 生效格数可能因为"划回已有电线"而临时变短，变了就重建贴图布局
            int activeCount = Wire.ActiveCount;
            if (activeCount != lastActiveCount)
            {
                lastActiveCount = activeCount;
                ApplyTiles(activeCount, true);
                force = true;
            }

            int progress = Mathf.Clamp(Wire.Progress, 0, Wire.Cells.Count);

            // 颜色也算进"需要重绘"的条件里，
            // 这样在 Play 中改 WireStyle 的两个颜色能立刻看到效果。
            Color offNow = style != null ? style.offColor : DefaultOffColor;
            Color onNow = style != null ? style.onColor : DefaultOnColor;

            if (!force && progress == lastProgress && tiles.Count == lastTileCount &&
                offNow == lastOffColor && onNow == lastOnColor)
                return;

            lastProgress = progress;
            lastTileCount = tiles.Count;
            lastOffColor = offNow;
            lastOnColor = onNow;

            if (tiles.Count != renderers.Count)
                EnsureRenderers(tiles.Count);

            for (int i = 0; i < tiles.Count; i++)
            {
                WireTile tile = tiles[i];
                SpriteRenderer sr = renderers[i];

                Vector2 center = level.CellCenter(tile.cell);
                sr.transform.position = new Vector3(center.x, center.y, 0f);

                // 整格铺满：贴图是世界单位 1x1，所以缩放到格子大小
                Vector2 size = level.CellSize;
                sr.transform.localScale = new Vector3(size.x, size.y, 1f);

                // 这一格通电了吗？（cells[i] 在 progress 之内就算通电）
                bool powered = tile.order < progress;

                sr.sprite = style != null
                    ? style.GetSprite(tile.shape, powered)
                    : WirePlaceholderFactory.CreateTile(tile.shape, powered);

                sr.color = ResolveColor(tile.shape, powered);

                ApplySorting(sr);
            }
        }

        /// <summary>
        /// 这一格该染什么色。
        ///
        /// - 用代码生成的占位线条时：**永远**用配置的 未通电/已通电 色
        ///   （占位贴图本身是纯白，所以染出来就是你调的颜色）；
        /// - 用你自己的贴图时：看 Tint Sprites 开关，
        ///   勾上染色、取消则保留原图颜色。
        /// </summary>
        private Color ResolveColor(WireShape shape, bool powered)
        {
            if (style == null)
                return powered ? DefaultOnColor : DefaultOffColor;

            bool generated = style.IsGeneratedSprite(shape, powered);
            bool apply = generated || style.tintSprites;
            return apply ? style.ColorFor(powered) : Color.white;
        }

        private static readonly Color DefaultOffColor = new Color(0.32f, 0.35f, 0.42f, 1f);
        private static readonly Color DefaultOnColor = new Color(1f, 0.78f, 0.25f, 1f);
    }

}
