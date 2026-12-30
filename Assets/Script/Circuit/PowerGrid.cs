using System.Collections.Generic;
using UnityEngine;

namespace CircuitGame
{
    /// <summary>
    /// 电力网络：保存所有已确认的电线，并负责"每移动一格 → 从电源开始
    /// 按接电顺序依次推进一格通电"的模拟。
    ///
    /// 关键规则（对应玩法需求）：
    /// - 起始状态：只有真正的电源带电，电线全部没电；
    /// - 主角每移动一格，每个带电的电源/电器向它的出线推进 1 格；
    /// - 一条线从电源一直推到终点装置那一格，终点装置才被点亮，
    ///   之后它才能继续往下送电（接力）；
    /// - 所以玩家必须在电线追上来之前走到出口。
    ///
    /// 每一次移动都从所有电源重新算一遍，保证行为确定、可重复。
    /// </summary>
    public class PowerGrid : MonoBehaviour
    {
        private readonly List<CircuitWire> wires = new List<CircuitWire>();
        private readonly Dictionary<CircuitDevice, int> wireIds = new Dictionary<CircuitDevice, int>();
        private readonly List<CircuitDevice> devices = new List<CircuitDevice>();

        private readonly HashSet<CircuitDevice> poweredDevices = new HashSet<CircuitDevice>();
        private readonly Queue<CircuitWire> frontier = new Queue<CircuitWire>();
        private GridLevel level;
        private int nextWireId;

        public IReadOnlyList<CircuitWire> Wires { get { return wires; } }
        public IReadOnlyList<CircuitDevice> Devices { get { return devices; } }
        public GridLevel Level { get { return level; } }

        /// <summary>
        /// 拖线过程中的临时工作区。松手前所有改动（新增 / 删除）都只在这里，
        /// 松手才提交，中途取消就整体丢弃。
        /// </summary>
        public DragWorkspace Drag { get; private set; }

        /// <summary>
        /// 当前"实际存在"的电线（正式的电线 - 临时删掉的 + 临时新增的）。
        /// 松手前所有校验、渲染、通电计算都以这个为准。
        /// </summary>
        public IReadOnlyList<CircuitWire> EffectiveWires
        {
            get { return Drag != null ? Drag.Effective : wires; }
        }

        /// <summary>某格被哪根电线占着（没有则为 null）。</summary>
        public CircuitWire WireAt(Vector2Int cell)
        {
            return FindWireAt(EffectiveWires, cell);
        }

        /// <summary>
        /// 某格被哪根电线占着 —— **但排除拖线过程中被临时收回的那根**。
        /// 拖线时判断"这格能不能进"必须用这个，否则被收回的格子会误判成"已有电线"。
        /// </summary>
        public CircuitWire WireAtForDrag(Vector2Int cell)
        {
            if (Drag == null) return WireAt(cell);

            IReadOnlyList<CircuitWire> effective = Drag.Effective;
            for (int i = 0; i < effective.Count; i++)
            {
                CircuitWire w = effective[i];
                if (w == null) continue;
                if (w.IndexOfCell(cell) >= 0) return w;
            }
            return null;
        }

        private static CircuitWire FindWireAt(IReadOnlyList<CircuitWire> list, Vector2Int cell)
        {
            for (int i = 0; i < list.Count; i++)
            {
                CircuitWire w = list[i];
                if (w == null) continue;
                if (w.IndexOfCell(cell) >= 0) return w;
            }
            return null;
        }

        /// <summary>清空所有正式电线（重开一局 / 重新进入接电阶段时用）。</summary>
        public void ClearAllWires()
        {
            for (int i = 0; i < wires.Count; i++)
            {
                if (wires[i] != null && WireRemoved != null) WireRemoved(wires[i]);
            }

            wires.Clear();
            if (Drag != null) EndDrag(false);
        }

        /// <summary>
        /// 把工作区确认后的电线列表写回正式数据。
        /// </summary>
        public void ApplyCommittedWires(List<CircuitWire> committed)
        {
            wires.Clear();
            if (committed == null) return;

            for (int i = 0; i < committed.Count; i++)
            {
                CircuitWire w = committed[i];
                if (w == null) continue;
                // 临时线的格数恢复成完整路径
                w.CellCount = w.Cells.Count;
                wires.Add(w);
            }
        }

        /// <summary>电线被移除时触发（用来收掉可视化）。</summary>
        public event System.Action<CircuitWire> WireRemoved;

        /// <summary>开一个临时工作区（松手前的一切改动都在里面）。</summary>
        public void BeginDrag()
        {
            if (Drag != null) EndDrag(false);
            Drag = new DragWorkspace(this, wires);
        }

        /// <summary>确认本次拖动：把临时改动落实到正式电线里。</summary>
        public void EndDrag(bool commit)
        {
            if (Drag == null) return;

            if (commit)
                Drag.Commit();
            else
                Drag.Revert();

            Drag = null;
        }

        /// <summary>电线被加入时触发。</summary>
        public event System.Action<CircuitWire, int> WireAdded;

        public void Initialize(GridLevel gridLevel)
        {
            level = gridLevel;
            ScanDevices();
        }

        private void ScanDevices()
        {
            devices.Clear();
            wireIds.Clear();
            nextWireId = 0;

            CircuitDevice[] found = Object.FindObjectsByType<CircuitDevice>(FindObjectsSortMode.None);
            for (int i = 0; i < found.Length; i++)
            {
                if (found[i] == null) continue;
                devices.Add(found[i]);
                wireIds[found[i]] = nextWireId++;
            }
        }

        // ------------------------------------------------------------------
        // 建线阶段
        // ------------------------------------------------------------------

        /// <summary>
        /// 只校验并**构造**一条电线，不写进正式数据。
        /// 拖线阶段用它生成临时电线。
        /// </summary>
        public CircuitWire BuildWire(
            CircuitDevice source, List<Vector2Int> path, out string reason,
            CircuitWire ignoreWire = null, int maxCells = 0)
        {
            reason = null;
            CircuitDevice target;
            Direction endDirection;

            IReadOnlyList<CircuitWire> existing = EffectiveWires;

            if (!WirePathBuilder.TryValidate(
                    level, source, path, existing, false,
                    out target, out endDirection, out reason, ignoreWire))
                return null;

            Direction startDir;
            if (!DirectionUtil.TryGetDirection(path[0], path[1], out startDir)) startDir = Direction.Up;

            var wire = new CircuitWire(source, target, startDir, endDirection, path);
            if (maxCells > 0) wire.MaxCells = maxCells;
            return wire;
        }

        /// <summary>
        /// 找出"接进某个装置"的那根线（用它来算剩余接线长度）。
        /// </summary>
        public CircuitWire FindIncomingWire(CircuitDevice device, CircuitWire ignoreWire = null)
        {
            if (device == null) return null;

            IReadOnlyList<CircuitWire> list = EffectiveWires;
            for (int i = 0; i < list.Count; i++)
            {
                CircuitWire w = list[i];
                if (w == null || w == ignoreWire) continue;
                if (w.Target == device) return w;
            }
            return null;
        }

        /// <summary>临时电线转正（提交时调用）。</summary>
        public void RegisterCommittedWire(CircuitWire wire)
        {
            if (wire == null) return;
            wire.CellCount = wire.Cells.Count;
            if (!wires.Contains(wire)) wires.Add(wire);
            if (WireAdded != null) WireAdded(wire, wires.Count - 1);
        }

        /// <summary>
        /// 尝试把一条拖出来的路径确认成正式电线。
        /// 成功返回 wire，失败返回 null 并给出原因（路径应当被清空）。
        /// </summary>
        public CircuitWire TryCreateWire(
            CircuitDevice source,
            List<Vector2Int> path,
            out string reason)
        {
            reason = null;
            CircuitDevice target;
            Direction endDirection;

            if (!WirePathBuilder.TryValidate(
                    level, source, path, wires, false, out target, out endDirection, out reason))
                return null;

            var wire = new CircuitWire(
                source, target, GetStartDirection(path), endDirection, path);

            wires.Add(wire);
            if (WireAdded != null)
                WireAdded(wire, wires.Count - 1);

            return wire;
        }

        private static Direction GetStartDirection(List<Vector2Int> path)
        {
            Direction d;
            if (path != null && path.Count >= 2 &&
                DirectionUtil.TryGetDirection(path[0], path[1], out d))
                return d;
            return Direction.Up;
        }

        // ------------------------------------------------------------------
        // 通电模拟
        // ------------------------------------------------------------------

        /// <summary>
        /// 清空所有电线的通电进度，并把状态恢复到"只有真电源带电"。
        /// 建线阶段和重新开始时调用。
        /// </summary>
        public void ResetPowerState(bool clearWires)
        {
            for (int i = 0; i < wires.Count; i++)
                wires[i].Progress = 0;

            for (int i = 0; i < devices.Count; i++)
            {
                CircuitDevice d = devices[i];
                if (d != null) d.SetPowered(false);
            }

            if (clearWires)
            {
                wires.Clear();
                frontier.Clear();
                poweredDevices.Clear();
            }

            MarkSourcesPowered();
        }

        /// <summary>
        /// 按当前电线的 Progress 重新推一遍「哪些装置带电」。
        ///
        /// 恢复存档时用：存档里只记了每根线通到第几格，
        /// 装置带电是它的结果，所以这里沿电线接力反推一遍，
        /// 保证"读档后电停在哪儿"和"退出时电停在哪儿"完全一致。
        /// </summary>
        public void RecomputePoweredDevices()
        {
            // 先全部复位：只有真电源天然带电
            for (int i = 0; i < devices.Count; i++)
            {
                CircuitDevice d = devices[i];
                if (d != null) d.SetPowered(d.IsSource);
            }

            // 沿电线接力：一根线整根亮着 → 终点装置带电 → 它的出线才能继续送电。
            // 反复扫到没有变化为止（电线数量很少，几轮就收敛）。
            bool changed = true;
            int guard = 0;
            while (changed && guard++ < 64)
            {
                changed = false;
                for (int i = 0; i < wires.Count; i++)
                {
                    CircuitWire w = wires[i];
                    if (w == null || w.Target == null) continue;
                    if (!w.IsFullyCharged) continue;
                    if (w.Target.IsPowered) continue;

                    w.Target.SetPowered(true);
                    changed = true;
                }
            }

            frontier.Clear();
            poweredDevices.Clear();
        }

        /// <summary>把真电源标记为带电（建线阶段也保持这个状态，方便看哪边能接出）。</summary>
        private void MarkSourcesPowered()
        {
            for (int i = 0; i < devices.Count; i++)
            {
                CircuitDevice d = devices[i];
                if (d != null && d.IsSource) d.SetPowered(true);
            }
        }

        /// <summary>
        /// 推进一次通电。stepBudget 是这一步总共有几格配额
        /// （普通移动 1 格，穿过通电的电力门时 1 + passBonusSteps）。
        ///
        /// 装置的通电状态是长期保留的（第 4 步亮的继电器，第 5 步依然是电源），
        /// 所以每一轮把所有"已经带电的装置"的出线都放回队列，
        /// 电就能沿着 电源 → 继电器 → 继电器 → 电力门 一路接力下去。
        /// </summary>
        public List<WireStep> Advance(int stepBudget)
        {
            var steps = new List<WireStep>();
            int budget = Mathf.Max(0, stepBudget);
            if (budget == 0) return steps;

            frontier.Clear();

            // 已经带电的装置（真电源 + 之前已经点亮的电器）都能往外送电
            for (int i = 0; i < devices.Count; i++)
            {
                CircuitDevice d = devices[i];
                if (d == null || !d.IsPowered) continue;
                EnqueueOutgoing(d);
            }

            while (budget > 0 && frontier.Count > 0)
            {
                CircuitWire wire = frontier.Dequeue();

                // 已经全亮的线直接跳过，否则它会一直占着队头，把下游的线饿死
                if (wire == null) continue;
                if (wire.Progress >= wire.Cells.Count) continue;

                int remaining = wire.Cells.Count - wire.Progress;
                int spend = Mathf.Min(budget, remaining);
                wire.Progress += spend;
                budget -= spend;

                if (steps.Count == 0 || steps[steps.Count - 1].wire != wire)
                    steps.Add(new WireStep { wire = wire, cellsAdvanced = spend });
                else
                {
                    WireStep s = steps[steps.Count - 1];
                    s.cellsAdvanced += spend;
                    steps[steps.Count - 1] = s;
                }

                // 整条线推完 → 终点电器获得电源，它可以继续往下送电
                if (wire.IsFullyCharged && wire.Target != null)
                {
                    if (!wire.Target.IsPowered)
                    {
                        wire.Target.SetPowered(true);
                        // 接力：同一步里剩余的配额继续往这个电器下游推
                        EnqueueOutgoing(wire.Target);
                    }
                }
                else
                {
                    // 这条线没推完（说明配额已经用光），留到下一步继续
                    frontier.Enqueue(wire);
                    break;
                }

                if (budget <= 0) break;
            }

            return steps;
        }

        private void EnqueueOutgoing(CircuitDevice device)
        {
            for (int i = 0; i < wires.Count; i++)
            {
                CircuitWire w = wires[i];
                if (w == null || w.Source != device) continue;
                // 已经全亮的线不再入队
                if (w.Progress >= w.Cells.Count) continue;
                frontier.Enqueue(w);
            }
        }

        // ------------------------------------------------------------------
        // 查询
        // ------------------------------------------------------------------

        /// <summary>某个格子是否已经通电（电线格）。</summary>
        public bool IsCellPowered(Vector2Int cell)
        {
            for (int i = 0; i < wires.Count; i++)
            {
                CircuitWire w = wires[i];
                if (w == null || w.Progress <= 0) continue;

                // 起点格是电源/电器本身所在的格，不算"电线格"
                int limit = Mathf.Min(w.Progress, w.Cells.Count);
                for (int c = 1; c < limit; c++)
                {
                    if (w.Cells[c] == cell) return true;
                }
            }
            return false;
        }

        /// <summary>该装置是否带电。</summary>
        public bool IsDevicePowered(CircuitDevice device)
        {
            return device != null && device.IsPowered;
        }

        /// <summary>某个格子对主角是否致命。</summary>
        public bool IsCellLethal(Vector2Int cell)
        {
            CircuitDevice device = level != null ? level.GetDevice(cell) : null;
            if (device != null)
                return device.IsPowered && device.IsLethalWhenPowered;

            return IsCellPowered(cell);
        }

        /// <summary>整张网上已经通电的电线格数量（给 UI 做提示用）。</summary>
        public int PoweredCellCount()
        {
            int total = 0;
            for (int i = 0; i < wires.Count; i++)
            {
                CircuitWire w = wires[i];
                if (w == null) continue;
                int limit = Mathf.Min(w.Progress, w.Cells.Count);
                total += Mathf.Max(0, limit - 1);
            }
            return total;
        }
    }

    /// <summary>
    /// 拖线过程中的临时工作区。
    ///
    /// 松手前的一切操作都只发生在这里：
    /// - 临时新增的电线（<see cref="AddProvisional"/>）
    /// - 临时删掉的电线（<see cref="RemoveConfirmed"/>）
    /// 全部可以从当前路径重新算出来，所以"划回去"天然就能回滚。
    /// 松手时才 <see cref="Commit"/> 落到正式电线里，取消就 <see cref="Revert"/>。
    /// </summary>
    public sealed class DragWorkspace
    {
        private readonly PowerGrid grid;
        private readonly List<CircuitWire> confirmed;
        private readonly List<CircuitWire> provisional = new List<CircuitWire>();
        private readonly List<CircuitWire> removed = new List<CircuitWire>();
        private readonly List<CircuitWire> effective = new List<CircuitWire>();

        public DragWorkspace(PowerGrid owner, List<CircuitWire> baseWires)
        {
            grid = owner;
            confirmed = new List<CircuitWire>(baseWires);
            RefreshEffective();
        }

        /// <summary>当前实际存在的电线。</summary>
        public IReadOnlyList<CircuitWire> Effective { get { return effective; } }

        /// <summary>临时新增的电线。</summary>
        public IReadOnlyList<CircuitWire> Provisional { get { return provisional; } }

        /// <summary>被临时删掉的正式电线。</summary>
        public IReadOnlyList<CircuitWire> Removed { get { return removed; } }

        /// <summary>
        /// 只清掉"临时新增"的电线（每次都从当前路径重新算）。
        /// **不会**动"临时删除"——那是回退模式的独立状态。
        /// </summary>
        public void ClearProvisional()
        {
            provisional.Clear();
            RefreshEffective();
        }

        /// <summary>同时清掉临时新增和临时删除（回到开始时状态）。</summary>
        public void ClearChanges()
        {
            provisional.Clear();
            removed.Clear();
            RefreshEffective();
        }

        /// <summary>临时加一条电线（松手才会真正生效）。</summary>
        public void AddProvisional(CircuitWire wire)
        {
            if (wire == null) return;
            provisional.Add(wire);
            RefreshEffective();
        }

        /// <summary>临时删掉一根正式电线（连同它的下游）。</summary>
        public void RemoveConfirmed(CircuitWire wire)
        {
            if (wire == null || !confirmed.Contains(wire)) return;

            // 找出这一支上的全部下游电线
            var toRemove = new List<CircuitWire>();
            CollectChain(wire, toRemove);

            for (int i = 0; i < toRemove.Count; i++)
            {
                CircuitWire w = toRemove[i];
                if (!removed.Contains(w)) removed.Add(w);
                provisional.Remove(w);
            }

            RefreshEffective();
        }

        private void CollectChain(CircuitWire root, List<CircuitWire> output)
        {
            var queue = new Queue<CircuitWire>();
            var visited = new HashSet<CircuitWire>();
            queue.Enqueue(root);
            visited.Add(root);

            while (queue.Count > 0)
            {
                CircuitWire w = queue.Dequeue();
                output.Add(w);

                for (int i = 0; i < confirmed.Count; i++)
                {
                    CircuitWire child = confirmed[i];
                    if (child == null || visited.Contains(child)) continue;
                    if (child.Source == w.Target)
                    {
                        visited.Add(child);
                        queue.Enqueue(child);
                    }
                }
            }
        }

        private void RefreshEffective()
        {
            effective.Clear();

            // 先放还活着的正式电线（同一条线如果被临时新增覆盖，就不重复算）
            for (int i = 0; i < confirmed.Count; i++)
            {
                CircuitWire w = confirmed[i];
                if (w == null || removed.Contains(w)) continue;
                effective.Add(w);
            }

            // 再叠临时新增的
            for (int i = 0; i < provisional.Count; i++)
            {
                CircuitWire w = provisional[i];
                if (w != null) effective.Add(w);
            }
        }

        /// <summary>松手：把临时改动写回正式电线。</summary>
        public void Commit()
        {
            for (int i = 0; i < removed.Count; i++)
                confirmed.Remove(removed[i]);

            for (int i = 0; i < provisional.Count; i++)
            {
                CircuitWire w = provisional[i];

                // 半截电线（没接到电器）不提交 —— 相当于"这段确实被收掉了"
                if (w == null || w.IsDangling) continue;
                if (confirmed.Contains(w)) continue;

                confirmed.Add(w);
            }

            // 把结果写回 PowerGrid
            grid.ApplyCommittedWires(confirmed);
            RefreshEffective();
        }

        /// <summary>取消：什么都不写。</summary>
        public void Revert()
        {
            provisional.Clear();
            removed.Clear();
            RefreshEffective();
        }
    }
}
