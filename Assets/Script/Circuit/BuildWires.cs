using System.Collections.Generic;
using UnityEngine;

namespace CircuitGame
{
    /// <summary>通电模拟里的一步推进记录。</summary>
    public struct WireStep
    {
        public CircuitWire wire;
        public int cellsAdvanced;
    }

    /// <summary>
    /// 一条已经确认的电线：从装置上的 A 接到装置 B，
    /// cells 按"电源 → 电器"的接电顺序排列。
    ///
    /// 约定：cells[0] = 起点装置所在格，cells[最后一个] = 终点装置所在格，
    /// 中间全部是普通电线格。所以"整条线通电完成"= progress &gt;= cells.Count。
    /// </summary>
    public sealed class CircuitWire
    {
        public readonly CircuitDevice Source;

        /// <summary>
        /// 终点电器。拖线"把电线尾巴收回来"的过程中会暂时变成 null，
        /// 表示这根线目前是**半截**的（没接到任何电器）。
        /// </summary>
        public CircuitDevice Target;

        public readonly Direction StartDirection;
        public readonly Direction EndDirection;
        public readonly IReadOnlyList<Vector2Int> Cells;

        /// <summary>这根线现在是不是"半截"（没接到电器）。</summary>
        public bool IsDangling { get { return Target == null; } }

        /// <summary>已经通电到第几格，范围 0 ~ Cells.Count。</summary>
        public int Progress;

        /// <summary>
        /// 当前要画 / 要算几格。
        /// 平时等于 Cells.Count；拖线"收回尾巴"时会临时变短，
        /// 松手确认后才真正生效，取消就恢复。
        /// </summary>
        public int CellCount;

        /// <summary>
        /// 这根线最多能占几格（含起点装置那一格）。
        /// 由电源的"电线长度上限"或"上一根线的剩余 + 继电器的追加长度"决定。
        /// int.MaxValue = 不限。
        /// </summary>
        public int MaxCells = int.MaxValue;

        private readonly List<Vector2Int> cellList;

        public CircuitWire(
            CircuitDevice source,
            CircuitDevice target,
            Direction startDirection,
            Direction endDirection,
            List<Vector2Int> cells)
        {
            Source = source;
            Target = target;
            StartDirection = startDirection;
            EndDirection = endDirection;
            cellList = new List<Vector2Int>(cells);
            Cells = cellList;
            Progress = 0;
            CellCount = cellList.Count;
        }

        /// <summary>当前生效的格数（可能因为拖线回退而临时变短）。</summary>
        public int ActiveCount { get { return Mathf.Clamp(CellCount, 0, cellList.Count); } }

        /// <summary>这一格在电线里的下标，没有则返回 -1。</summary>
        public int IndexOfCell(Vector2Int cell)
        {
            for (int i = 0; i < cellList.Count; i++)
                if (cellList[i] == cell) return i;
            return -1;
        }

        /// <summary>
        /// 取前 keepCells 格做成一根"半截电线"（Target 为空）。
        /// 用来实现"从继电器往回划、把尾巴一格一格收回来"。
        /// </summary>
        public CircuitWire TruncateTo(int keepCells)
        {
            keepCells = Mathf.Clamp(keepCells, 0, cellList.Count);

            var cells = new List<Vector2Int>(keepCells);
            for (int i = 0; i < keepCells; i++) cells.Add(cellList[i]);

            var truncated = new CircuitWire(
                Source, null, StartDirection, EndDirection, cells);
            truncated.CellCount = cells.Count;
            return truncated;
        }

        /// <summary>是否为普通电线格（不含两端装置所在的格）。</summary>
        public bool IsIntermediateIndex(int index)
        {
            return index > 0 && index < cellList.Count - 1;
        }

        /// <summary>这条线是否已经全线通电（终点电器因此获得电源）。</summary>
        public bool IsFullyCharged { get { return Progress >= cellList.Count; } }

        public bool HasStarted { get { return Progress > 0; } }
    }

    /// <summary>
    /// 拖线过程中随时可能落下的一段电线：
    /// 从当前起点装置，到路径上遇到的第一个真正能接上的电器。
    /// </summary>
    public sealed class WireSegment
    {
        public CircuitDevice Source;
        public CircuitDevice Target;
        public List<Vector2Int> Path;
    }

    /// <summary>
    /// 拖线路径的构建与合法性判定（纯逻辑，不碰渲染）。
    ///
    /// 规则：
    /// 1. 只能在四邻接格子之间一格一格延伸，不能走斜角；
    /// 2. 路径不能自己穿过自己；
    /// 3. 只能从"能接出"的装置起手；
    /// 4. 终点必须落在"能接进"的装置上，而且是接入侧的方向要对得上；
    /// 5. 终点装置已经有线从另一个方向接进来时，拒绝（避免一个入口接两条线）。
    ///
    /// 注意：拖动过程中会用 <see cref="TryBuildSegment"/> 边拖边连，
    /// 所以一次拖动可以串起多个电器，每串一个当场生效。
    /// </summary>
    public static class WirePathBuilder
    {
        /// <summary>从某个装置起手，创建一条只含起点格的路径。</summary>
        public static List<Vector2Int> BeginPath(CircuitDevice source)
        {
            var path = new List<Vector2Int>(16);
            if (source == null) return path;
            if (!source.HasAnyOutput()) return path;
            path.Add(source.Cell);
            return path;
        }

        /// <summary>
        /// 把鼠标指向的格子加进路径。
        /// 返回 true 表示路径发生了变化（调用方需要重画预览）。
        /// </summary>
        public static bool ExtendPath(
            GridLevel level,
            List<Vector2Int> path,
            Vector2Int target,
            out bool truncated)
        {
            truncated = false;
            if (level == null || path == null || path.Count == 0) return false;

            Vector2Int head = path[path.Count - 1];
            if (target == head) return false;
            if (!level.Contains(target)) return false;

            // 路径自己不能重复经过同一格
            for (int i = 0; i < path.Count; i++)
            {
                if (path[i] != target) continue;

                // 鼠标退回到路径上的某一格 —— 把后面的一段剪掉
                if (i == path.Count - 1) return false;
                path.RemoveRange(i + 1, path.Count - i - 1);
                truncated = true;
                return true;
            }

            // 必须和当前线头四邻接，否则忽略（鼠标可能跳格）
            Direction dir;
            if (!DirectionUtil.TryGetDirection(head, target, out dir)) return false;

            path.Add(target);
            return true;
        }

        /// <summary>路径长度（不含两端装置格）。</summary>
        public static int IntermediateCount(List<Vector2Int> path)
        {
            if (path == null) return 0;
            return Mathf.Max(0, path.Count - 2);
        }

        /// <summary>起点装置朝某个方向能不能接出。</summary>
        public static bool CanSourceOutputTowards(CircuitDevice source, Direction dir)
        {
            return source != null && source.CanOutputTo(dir);
        }

        /// <summary>
        /// 从路径的起点装置出发，找出"路径上第一个真正能接上的电器"。
        ///
        /// 规则：
        /// - 一路顺着路径走，遇到电器就试着接；
        /// - 第一个能接上的就是这一段的终点（**所以一次只会连上一个电器**）；
        /// - 接不上这个电器（方向不对 / 入口已被占 / 已经是终点了）就跳过它继续往后走，
        ///   因为它只是被"路过"，不能把电线强行接到它身上。
        ///
        /// 返回 null 表示当前这一段还没有可以落地的连接。
        /// </summary>
        public static WireSegment TryBuildSegment(
            GridLevel level,
            CircuitDevice source,
            List<Vector2Int> path,
            IReadOnlyList<CircuitWire> existingWires,
            CircuitWire ignoreWire = null)
        {
            if (level == null || source == null || path == null) return null;
            if (path.Count < 2) return null;

            Vector2Int sourceCell = path[0];
            Direction sourceDir;
            if (!DirectionUtil.TryGetDirection(sourceCell, path[1], out sourceDir)) return null;
            if (!source.CanOutputTo(sourceDir)) return null;

            for (int i = 1; i < path.Count; i++)
            {
                CircuitDevice device = level.GetDevice(path[i]);
                if (device == null || device == source) continue;

                Direction incoming;
                if (!DirectionUtil.TryGetDirection(path[i - 1], path[i], out incoming))
                    continue;

                if (!CanAttach(source, device, incoming, existingWires, out string why, ignoreWire))
                    continue;

                var segmentPath = new List<Vector2Int>(i + 1);
                for (int k = 0; k <= i; k++) segmentPath.Add(path[k]);

                return new WireSegment
                {
                    Source = source,
                    Target = device,
                    Path = segmentPath
                };
            }

            return null;
        }

        /// <summary>能不能把电线从这个方向接到 device 上（不含"是否已通电"的要求）。</summary>
        public static bool CanAttach(
            CircuitDevice source,
            CircuitDevice device,
            Direction incoming,
            IReadOnlyList<CircuitWire> existingWires,
            out string reason,
            CircuitWire ignoreWire = null)
        {
            reason = null;
            if (device == null || source == null) return false;
            if (device == source)
            {
                reason = "不能接回自己";
                return false;
            }

            if (!device.CanAcceptFrom(incoming))
            {
                reason = device.name + " 这个方向不能接入电线";
                return false;
            }

            if (existingWires != null)
            {
                for (int i = 0; i < existingWires.Count; i++)
                {
                    CircuitWire w = existingWires[i];
                    if (w == null || w == ignoreWire || w.Target != device) continue;

                    if (w.Source != source)
                    {
                        reason = device.name + " 已经被另一条线接入了";
                        return false;
                    }
                }

                // 起点装置的出线数量上限（电源只有 1）。
                //
                // 这里要跳过两类线：
                // - ignoreWire：正在被收回 / 即将被替换的那根；
                // - 半截线（IsDangling）：它只是"收回来还没接上"的中间状态，
                //   本质就是同一根线的残段，不能算一条独立的出线，
                //   否则收线之后就再也接不回去了。
                if (source.MaxOutgoingWires < 99)
                {
                    int outgoing = 0;
                    for (int i = 0; i < existingWires.Count; i++)
                    {
                        CircuitWire w = existingWires[i];
                        if (w == null || w == ignoreWire || w.IsDangling) continue;
                        if (w.Source == source) outgoing++;
                    }
                    if (outgoing >= source.MaxOutgoingWires)
                    {
                        reason = source.name + " 最多只能接出 " + source.MaxOutgoingWires +
                                 " 条电线，已经满了";
                        return false;
                    }
                }
            }

            return true;
        }

        /// <summary>
        /// 松手时判断"这段尾巴能不能留下来"。
        /// 只有真正落在某个电器上才算数，否则整段清空。
        /// </summary>
        public static bool IsPathLanded(
            GridLevel level, CircuitDevice source, List<Vector2Int> path,
            IReadOnlyList<CircuitWire> existingWires)
        {
            WireSegment seg = TryBuildSegment(level, source, path, existingWires);
            return seg != null && seg.Path.Count == path.Count;
        }

        /// <summary>
        /// 判定当前路径能否落成一条正式电线。失败原因通过 reason 返回。
        /// </summary>
        public static bool TryValidate(
            GridLevel level,
            CircuitDevice source,
            List<Vector2Int> path,
            IReadOnlyList<CircuitWire> existingWires,
            bool allowWireIntoPoweredDevice,
            out CircuitDevice target,
            out Direction endDirection,
            out string reason,
            CircuitWire ignoreWire = null)
        {
            target = null;
            endDirection = Direction.Up;
            reason = null;

            if (level == null || source == null || path == null) return false;
            if (path.Count < 2)
            {
                reason = "路径太短";
                return false;
            }

            // 路径不能穿过被墙体碰撞体挡住的格子。
            // 装置所在的格子例外：那是合法端点，不能让墙把它判死。
            for (int i = 0; i < path.Count; i++)
            {
                if (level.GetDevice(path[i]) != null) continue;
                if (!level.IsBlockedForWire(path[i])) continue;
                reason = "电线不能穿过墙体（" + path[i] + "）";
                return false;
            }

            Vector2Int last = path[path.Count - 1];
            Vector2Int beforeLast = path[path.Count - 2];
            if (!DirectionUtil.TryGetDirection(beforeLast, last, out endDirection))
            {
                reason = "路径最后一段不是四邻接";
                return false;
            }

            target = level.GetDevice(last);
            if (target == null)
            {
                reason = "终点没有接上电器";
                return false;
            }
            if (target == source)
            {
                reason = "不能接回自己";
                return false;
            }

            // 终点装置的接入方向必须包含"线从哪个方向进来"
            // 例：横向继电器只有左侧能进，那么 endDirection 必须是 Left
            if (!target.CanAcceptFrom(endDirection))
            {
                reason = target.name + " 这个方向不能接入电线";
                return false;
            }

            // 起点装置朝第一段的方向必须能接出
            // 例：横向继电器只有右侧能出，那么第一段必须是向右（或向上/下走线）
            Direction startDir;
            if (DirectionUtil.TryGetDirection(path[0], path[1], out startDir))
            {
                if (!source.CanOutputTo(startDir))
                {
                    reason = source.name + " 朝这个方向不能接出电线";
                    return false;
                }
            }
            else
            {
                reason = "路径第一段不是四邻接";
                return false;
            }

            // 起点装置最多能接出几条线（电源只能拉一根）
            if (existingWires != null && source.MaxOutgoingWires < 99)
            {
                int outgoing = 0;
                for (int i = 0; i < existingWires.Count; i++)
                {
                    CircuitWire w = existingWires[i];
                    // 同 CanAttach：跳过被收回的线，以及"半截线"残段
                    if (w == null || w == ignoreWire || w.IsDangling) continue;
                    if (w.Source == source) outgoing++;
                }

                if (outgoing >= source.MaxOutgoingWires)
                {
                    reason = source.name + " 最多只能接出 " + source.MaxOutgoingWires +
                             " 条电线，已经满了";
                    return false;
                }
            }

            // 一个入口只能接一条线
            if (existingWires != null)
            {
                for (int i = 0; i < existingWires.Count; i++)
                {
                    CircuitWire w = existingWires[i];

                    // 关键：正在被收回 / 即将被替换的那根线不算。
                    // 否则"收掉再换个方向接回去"会被判成"已经有线从别的位置接入了"。
                    if (w == null || w == ignoreWire || w.IsDangling) continue;
                    if (w.Target != target) continue;

                    // 已经有别的线接进这个装置了
                    if (w.Source != source)
                    {
                        reason = target.name + " 已经被另一条线接入了";
                        return false;
                    }

                    // 同一个电源接同一个装置，但走了不同的入口方向，也拒绝
                    if (w.EndDirection != endDirection)
                    {
                        reason = target.name + " 已经有线从别的位置接入了";
                        return false;
                    }
                }
            }

            // 目标带电源属性的装置：要么是电源，要么已经被点亮
            if (!allowWireIntoPoweredDevice && target.IsPowered)
            {
                reason = target.name + " 已经有电了";
                return false;
            }

            return true;
        }
    }
}
