using System.Collections.Generic;
using UnityEngine;

namespace CircuitGame
{
    /// <summary>一个格子上的电线视觉。</summary>
    public struct WireTile
    {
        public Vector2Int cell;
        /// <summary>上=1, 右=2, 下=4, 左=8 的位掩码。</summary>
        public int mask;
        public WireShape shape;
        /// <summary>按接电顺序，这是第几格（0 起）。</summary>
        public int order;
    }

    /// <summary>
    /// 把一条格子路径翻译成"每个格子该用哪种贴图"。
    /// 电线渲染和拖线预览都用这一套，保证两边长得一样。
    /// </summary>
    public static class WireTileBuilder
    {
        public const int BitUp = 1;
        public const int BitRight = 2;
        public const int BitDown = 4;
        public const int BitLeft = 8;

        private static readonly int[] MaskToShape = new int[16];

        static WireTileBuilder()
        {
            for (int i = 0; i < 16; i++) MaskToShape[i] = (int)WireShape.Vertical;

            MaskToShape[0] = (int)WireShape.Vertical;
            MaskToShape[BitUp | BitDown] = (int)WireShape.Vertical;
            MaskToShape[BitLeft | BitRight] = (int)WireShape.Horizontal;
            MaskToShape[BitUp | BitRight] = (int)WireShape.CornerUR;
            MaskToShape[BitDown | BitRight] = (int)WireShape.CornerDR;
            MaskToShape[BitDown | BitLeft] = (int)WireShape.CornerDL;
            MaskToShape[BitUp | BitLeft] = (int)WireShape.CornerUL;

            MaskToShape[BitUp] = (int)WireShape.EndUp;
            MaskToShape[BitRight] = (int)WireShape.EndRight;
            MaskToShape[BitDown] = (int)WireShape.EndDown;
            MaskToShape[BitLeft] = (int)WireShape.EndLeft;

            MaskToShape[BitUp | BitLeft | BitRight] = (int)WireShape.TeeUp;
            MaskToShape[BitUp | BitDown | BitRight] = (int)WireShape.TeeRight;
            MaskToShape[BitDown | BitLeft | BitRight] = (int)WireShape.TeeDown;
            MaskToShape[BitUp | BitDown | BitLeft] = (int)WireShape.TeeLeft;
        }

        public static WireShape ShapeForMask(int mask)
        {
            if (mask < 0 || mask > 15) return WireShape.Vertical;
            return (WireShape)MaskToShape[mask];
        }

        public static int BitForDirection(Direction d)
        {
            switch (d)
            {
                case Direction.Up: return BitUp;
                case Direction.Right: return BitRight;
                case Direction.Down: return BitDown;
                default: return BitLeft;
            }
        }

        /// <summary>
        /// 一条已经接好的电线：cells[0] 是起点装置格，最后一个是终点装置格。
        ///
        /// 每一格的贴图方向 = 它和前后相邻格相连的方向。
        /// 两端的装置格因此只朝内连一个方向，看起来就是一个接进装置的线头。
        /// </summary>
        public static void BuildForWire(CircuitWire wire, List<WireTile> result)
        {
            result.Clear();
            if (wire == null || wire.Cells == null) return;

            BuildForWire(wire, wire.Cells.Count, result);
        }

        /// <summary>只画前 count 格（拖线回退时用来画"被删掉之前"的样子）。</summary>
        public static void BuildForWire(CircuitWire wire, int count, List<WireTile> result)
        {
            result.Clear();
            if (wire == null || wire.Cells == null) return;

            count = Mathf.Clamp(count, 0, wire.Cells.Count);
            for (int i = 0; i < count; i++)
            {
                int mask = NeighbourMask(wire.Cells, i, count);
                result.Add(new WireTile
                {
                    cell = wire.Cells[i],
                    mask = mask,
                    shape = ShapeForMask(mask),
                    order = i
                });
            }
        }

        /// <summary>拖线预览：只有一个路径，两端的格子自然只朝内连一个方向。</summary>
        public static void BuildForPath(IReadOnlyList<Vector2Int> path, List<WireTile> result)
        {
            result.Clear();
            if (path == null || path.Count == 0) return;

            int count = path.Count;
            for (int i = 0; i < count; i++)
            {
                int mask = NeighbourMask(path, i, count);

                // 只有一个格子时给个小接线头，不然什么都看不见
                if (count == 1) mask = BitUp;

                result.Add(new WireTile
                {
                    cell = path[i],
                    mask = mask,
                    shape = ShapeForMask(mask),
                    order = i
                });
            }
        }

        /// <summary>这一格朝前后邻居相连的方向掩码。</summary>
        private static int NeighbourMask(IReadOnlyList<Vector2Int> path, int index, int count)
        {
            int mask = 0;

            if (index > 0)
            {
                Direction d;
                if (DirectionUtil.TryGetDirection(path[index], path[index - 1], out d))
                    mask |= BitForDirection(d);
            }

            if (index < count - 1)
            {
                Direction d;
                if (DirectionUtil.TryGetDirection(path[index], path[index + 1], out d))
                    mask |= BitForDirection(d);
            }

            return mask;
        }
    }

}
