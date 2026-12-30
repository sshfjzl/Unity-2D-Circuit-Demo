using System.Collections.Generic;
using UnityEngine;

namespace CircuitGame
{
    /// <summary>
    /// 建线阶段的鼠标拖线操作。核心是**事务式**的：
    ///
    /// 松手之前的一切都不算数 ——
    /// - 拖过的路径、连上的继电器，全部只是"临时"状态；
    /// - 鼠标划回去（回到路径上已经走过的格子），后面的路径连同那些临时连接一起消失；
    /// - 划回**已经确认的电线**，那条电线后面的部分暂时消失，继电器也暂时失去电源属性；
    /// - 划开之后（不再和已有电线重合）原来的电线会恢复；
    /// - 只有**松手**才把临时状态落实成正式电线，中途接不上的尾巴直接丢弃。
    ///
    /// 另外：**一个格子只能有一根电线**。
    /// 新的一段电线如果第一步没有和已有电线重合，那么它不能再划进任何已有电线的格子。
    /// </summary>
    [DisallowMultipleComponent]
    public class WireInteraction : MonoBehaviour
    {
        [Header("引用")]
        public GridLevel level;
        public PowerGrid powerGrid;

        [Tooltip("关卡总控。留空会自动在场景里找。\n" +
                 "只认它的阶段：**只有接电阶段能画线**，点了「接电完成」之后一律不响应鼠标。")]
        public GameSession session;

        [Header("输入")]
        public int mouseButton = 0;

        [Header("外观")]
        [Tooltip("留空会自动找场景里的 WireStyle。")]
        public WireStyle wireStyle;

        [Header("行为")]
        [Tooltip("允许从已经通电的电器继续拖线（接力）。")]
        public bool allowRelayFromPoweredDevices = true;

        [Tooltip("路径末尾至少要有一格电线，不能把两个装置直接贴在一起。")]
        public bool requireAtLeastOneWireCell = false;

        [Tooltip("勾上后，每一步拖线判定都会打到 Console。排查接不上时打开。")]
        public bool verboseSteps = false;

        /// <summary>松手、临时改动落实之后触发。</summary>
        public event System.Action<CircuitWire> WireCreated;
        /// <summary>玩家操作失败，附带一句可以显示给玩家的原因。</summary>
        public event System.Action<string> BuildFailed;

        public bool IsDragging { get { return dragging; } }
        public CircuitDevice ActiveSource { get { return source; } }

        /// <summary>本次拖动累计走过的整条路径（包含中间经过的电器格）。</summary>
        public IReadOnlyList<Vector2Int> ActivePath { get { return path; } }

        /// <summary>当前临时状态里"新接上"的电线段数。</summary>
        public int ProvisionalCount
        {
            get { return powerGrid != null && powerGrid.Drag != null ? powerGrid.Drag.Provisional.Count : 0; }
        }

        private enum DragMode
        {
            /// <summary>正常往外画。</summary>
            Drawing = 0,
            /// <summary>
            /// "收电线"模式：从继电器往回划，把已有电线的尾巴一格一格收回来。
            /// 松手时如果不重新接上电器，这根线就真的没了。
            /// </summary>
            Truncating = 1
        }

        private readonly List<Vector2Int> path = new List<Vector2Int>();
        private readonly Dictionary<CircuitWire, WireRenderer> renderers =
            new Dictionary<CircuitWire, WireRenderer>();

        private Camera cam;
        private WirePreview preview;
        private CircuitDevice source;

        private bool dragging;
        private DragMode mode = DragMode.Drawing;
        private bool firstStepDone;

        /// <summary>正在被"收回来"的电线。</summary>
        private CircuitWire editingWire;

        /// <summary>本次操作刚进入收电线模式（用来只在进入时裁掉原线）。</summary>
        private bool enteringTruncate;

        /// <summary>
        /// 这条路线的起点电器。正常绘制时就是按下的那个装置；
        /// 收电线时是**那根电线的起点电器**（不是继电器）。
        /// 显式记下来，免得 path[0] 变成电线中间格之后起点算错。
        /// </summary>
        private CircuitDevice routeSource;

        private Transform wireRoot;
        private Vector2Int lastMouseCell;

        /// <summary>本次拖线最多能拉到几格（含起点格）。</summary>
        private int dragBudget = 99;

        private SimpleHud hud;

        private void Awake()
        {
            if (level == null) level = Object.FindFirstObjectByType<GridLevel>();
            if (powerGrid == null) powerGrid = GetComponent<PowerGrid>();
            if (wireStyle == null) wireStyle = WireStyle.Find();
            if (session == null) session = Object.FindFirstObjectByType<GameSession>();
            cam = Camera.main;
        }

        private void Start()
        {
            EnsureWireRoot();
            if (wireStyle == null) wireStyle = WireStyle.Find();

            if (level != null && preview == null)
                preview = WirePreview.Create(level, transform, wireStyle);
        }

        private void LateUpdate()
        {
            if (cam == null) cam = Camera.main;
        }

        private void EnsureWireRoot()
        {
            if (wireRoot != null) return;

            GameObject root = new GameObject("Wires");
            root.transform.SetParent(transform, false);
            wireRoot = root.transform;
        }

        // ------------------------------------------------------------------
        // 输入
        // ------------------------------------------------------------------

        private void Update()
        {
            // 阶段闸门：只有「接电阶段」能画线。
            //
            // 以前这里没有任何阶段判断 —— 点了「接电完成」之后，鼠标按下照样走 BeginDrag，
            // 于是长按电源 / 继电器还能继续往外接线，接出来的线还会真的生效。
            // 现在阶段由 GameSession 统一管：接电完成 / 通关 / 失败 / 读档回到行动阶段，
            // 都会在这里被挡住；重开本关回到接电阶段时又会自动放开。
            if (session == null) session = Object.FindFirstObjectByType<GameSession>();
            if (session != null && session.Phase != GameSession.SessionPhase.WiringPhase)
            {
                if (dragging) CancelDrag();
                return;
            }

            if (level == null || !level.IsBuilt) return;
            if (cam == null) { cam = Camera.main; if (cam == null) return; }

            if (Input.GetMouseButtonDown(mouseButton))
                BeginDrag();

            if (dragging && Input.GetMouseButton(mouseButton))
                UpdateDrag();

            if (dragging && Input.GetMouseButtonUp(mouseButton))
                EndDrag();
        }

        private Vector2Int MouseCell()
        {
            Vector3 world = cam.ScreenToWorldPoint(Input.mousePosition);
            return level.WorldToCell(new Vector2(world.x, world.y));
        }

        private CircuitDevice DeviceUnderMouse()
        {
            if (cam == null) return null;
            Vector3 world = cam.ScreenToWorldPoint(Input.mousePosition);

            RaycastHit2D hit = Physics2D.Raycast(new Vector2(world.x, world.y), Vector2.zero);
            if (hit.collider != null)
            {
                CircuitDevice d = hit.collider.GetComponentInParent<CircuitDevice>();
                if (d != null) return d;
            }

            return level.GetDevice(level.WorldToCell(new Vector2(world.x, world.y)));
        }

        // ------------------------------------------------------------------
        // 开始拖动
        // ------------------------------------------------------------------

        private void BeginDrag()
        {
            // 双保险：不在接电阶段就一次都不许起头（Update 里已经挡过，这里再挡一次）
            if (session != null && session.Phase != GameSession.SessionPhase.WiringPhase) return;

            CircuitDevice device = DeviceUnderMouse();
            if (device == null) return;

            if (!device.HasAnyOutput())
            {
                Report(device.name + " 不能接出电线（例如电力门只能接入）");
                return;
            }

            if (device.IsPowered && !device.IsSource && !allowRelayFromPoweredDevices)
            {
                Report("这个电器还没通电，无法从它继续接线");
                return;
            }

            if (IsOutgoingFull(device))
            {
                Report(device.name + " 的出线已经满了");
                return;
            }

            if (powerGrid == null) return;

            // 开一个临时工作区：松手前的变化只发生在里面
            powerGrid.BeginDrag();

            EnsureWireRoot();
            routeSource = device;
            source = device;
            path.Clear();
            path.Add(source.Cell);
            lastMouseCell = source.Cell;

            mode = DragMode.Drawing;
            firstStepDone = false;
            dragging = true;

            // 算这次能拉多长（从电源起头 = 电源上限；从继电器起头 = 剩余 + 追加）
            dragBudget = ComputeDragBudget();
            UpdateBudgetHud();

            // 先把已有电线都画出来
            RebuildVisuals();

            UpdatePreview();
        }

        private bool IsOutgoingFull(CircuitDevice device)
        {
            if (device == null || powerGrid == null) return false;
            if (device.MaxOutgoingWires >= 99) return false;
            int count = 0;
            IReadOnlyList<CircuitWire> list = powerGrid.EffectiveWires;
            for (int i = 0; i < list.Count; i++)
            {
                CircuitWire w = list[i];
                if (w != null && w.Source == device) count++;
            }
            return count >= device.MaxOutgoingWires;
        }

        /// <summary>
        /// 装置 <paramref name="side"/> 这一侧的口，是不是已经被别的电线占了。
        ///
        /// 一个口只接一根线：
        /// - 从右边接进来的线，占的是装置的**右侧**口（它自己那根线走的是左边那一格）；
        /// - 从装置接出去的线，占的是它出发的那一侧。
        ///
        /// 所以「横向继电器右边接入」之后，右边那个口就没了 —— 再接线只能往左出。
        /// </summary>
        private bool IsPortOccupied(CircuitDevice device, Direction side)
        {
            if (device == null || powerGrid == null) return false;

            IReadOnlyList<CircuitWire> list = powerGrid.EffectiveWires;
            for (int i = 0; i < list.Count; i++)
            {
                CircuitWire w = list[i];
                if (w == null) continue;

                // 从本装置接出去的线：出发方向就是占用的那一侧
                if (w.Source == device && w.StartDirection == side) return true;

                // 接进本装置的线：EndDirection 是"移动方向"，反过来才是它占的那一侧
                if (w.Target == device && w.EndDirection.Opposite() == side) return true;
            }
            return false;
        }

        // ------------------------------------------------------------------
        // 拖动中
        // ------------------------------------------------------------------

        private void UpdateDrag()
        {
            if (!dragging || source == null) return;

            Vector2Int mouseCell = MouseCell();
            if (mouseCell == lastMouseCell) return;

            if (!TryStepTo(mouseCell))
                return;

            RebuildVisuals();
            UpdatePreview();
        }

        /// <summary>尝试把路径往前推一格（或回退）。返回是否发生了变化。</summary>
        private bool TryStepTo(Vector2Int cell)
        {
            if (!level.Contains(cell)) return false;

            // 1) 回到自己这次已经走过的格子 -> 直接截断到那一格
            for (int i = 0; i < path.Count; i++)
            {
                if (path[i] != cell) continue;
                path.RemoveRange(i + 1, path.Count - i - 1);
                lastMouseCell = cell;
                RevalidateChain();
                return true;
            }

            // 2) 墙体碰撞体挡路：电线也不能进去
            //
            // 放在"回到自己走过的格子"之后，这样已经画出去的电线仍然收得回来。
            // 装置格子这里先放行，方向判断放到 5.5)（收线逻辑之后），
            // 否则沿着已有电线往回划时会被挡。

            // 3) 新的一格必须和线头四邻接
            Vector2Int head = path[path.Count - 1];
            Direction dir;
            if (!DirectionUtil.TryGetDirection(head, cell, out dir)) return false;

            // 3.5) 接线长度用完了就不能再往外接
            //      （接上继电器会中途增加长度，所以在 RevalidateChain 里会重算）
            if (path.Count + 1 > dragBudget)
            {
                Report("接线长度用完了（剩余 0 格）。接上继电器可以增加长度。");
                UpdateBudgetHud();
                return false;
            }

            // 判断"这格能不能进"必须用拖线视角的占用查询：
            // 被临时收回的那根电线不能再挡住玩家划回去。
            CircuitWire occupied = powerGrid.WireAtForDrag(cell);

            if (verboseSteps)
            {
                Debug.Log("[拖线] 尝试进入 " + cell +
                          " | occupied=" + (occupied == null ? "空" :
                              occupied.Source.name + "→" +
                              (occupied.Target != null ? occupied.Target.name : "<半截>")) +
                          " | 模式=" + mode +
                          " | firstStep=" + firstStepDone +
                          " | path=" + path.Count +
                          " | editing=" + (editingWire != null ? editingWire.Source.name + "→" +
                              (editingWire.Target != null ? editingWire.Target.name : "<半截>") : "无"));
            }

            // 3) 第一次移动就压到"终点正是当前起点"的那根电线 -> 进入"收电线"模式
            if (!firstStepDone && occupied != null && !occupied.IsDangling &&
                occupied.Target == source && path.Count == 1)
            {
                int index = occupied.IndexOfCell(cell);
                if (index > 0)
                {
                    enteringTruncate = true;
                    editingWire = occupied;
                    routeSource = occupied.Source;   // 起点是这根电线的起点电器

                    // 只保留到被抓住的这一格（含），后面的收回去
                    path.Clear();
                    for (int i = 0; i <= index; i++) path.Add(occupied.Cells[i]);

                    lastMouseCell = cell;
                    firstStepDone = true;
                    RevalidateChain();
                    return true;
                }
            }

            // 4) 收电线过程中：**沿着原电线一格一格往回走**才继续收
            //
            // 关键：必须判断"是不是真的在沿原电线后退"。
            // 如果玩家已经划离了原电线（比如往上绕了一圈），再回到原电线的某一格，
            // 那是在"从新方向接入这个电器"，不是"继续收线"。
            // 之前这里只判断 index > 0，导致绕回来时被误判成继续收线、把路径剪断。
            if (mode == DragMode.Truncating && editingWire != null)
            {
                int index = editingWire.IndexOfCell(cell);
                int headIndex = editingWire.IndexOfCell(head);

                // 只有"线头正好在 cell 的下一格"时才算后退一步
                bool steppingBackAlongWire = index > 0 && headIndex == index + 1;

                if (steppingBackAlongWire && index < path.Count)
                {
                    path.RemoveRange(index + 1, path.Count - index - 1);
                    lastMouseCell = cell;
                    RevalidateChain();
                    return true;
                }

                if (index < 0 && occupied != null && occupied != editingWire)
                {
                    // 压到别的电线：不能重叠
                    Report("这里已经有电线了，不能重叠");
                    return false;
                }
            }

            // 5) 正常绘制时，已确认的电线挡路
            if (occupied != null && occupied != editingWire)
            {
                if (!firstStepDone)
                {
                    Report("这里已经有电线了，不能重叠");
                    return false;
                }

                if (mode != DragMode.Truncating)
                {
                    Report("这里已经有电线了，不能重叠");
                    return false;
                }
            }

            // 5.5) 碰撞体挡路：墙挡，装置也挡 —— 只有装置的接线口方向进得去。
            //
            // 和"挡角色"用同一套碰撞体：继电器 / 电源 / 门身上的碰撞体一样挡电线。
            // 例外是接线口：横向继电器只认左右 —— 电线从上下进会被挡，左右进就没事。
            // 放在收线逻辑之后，这样沿着已有电线往回划永远不会被挡。
            CircuitDevice targetDevice = level.GetDevice(cell);

            if (targetDevice != null)
            {
                if (!targetDevice.CanAcceptFrom(dir))
                {
                    Report(targetDevice.name + " 这个方向接不进电线");
                    return false;
                }
            }
            else if (level.IsBlockedForWire(cell))
            {
                Report("这里被墙挡住了，电线过不去");
                return false;
            }

            // 5.6) 从装置接出去：出口方向必须是它能接出的方向，而且那个口还没被占。
            //
            // 判的是**线头所在的那个装置**，不是本次拖线的起点 ——
            // 一次拖线可以连着接好几个继电器，每离开一个装置都要按它自己的接口判。
            // 例：横向继电器从左边接进来，这一笔画到它上面之后，
            //     只能继续往右出；往上 / 往下 / 原路往左都不行。
            CircuitDevice exitDevice = level.GetDevice(head);

            if (exitDevice != null)
            {
                if (!exitDevice.CanOutputTo(dir))
                {
                    Report(exitDevice.name + " 这个方向接不出电线");
                    return false;
                }

                if (IsPortOccupied(exitDevice, dir))
                {
                    Report(exitDevice.name + " 这个方向的口已经被占用了，换个方向接");
                    return false;
                }
            }

            // 6) 正常延伸。
            //
            // 注意：这里**不能**恢复被收掉的原电线。
            // 一旦本次操作把电线尾巴收回来了，这个决定要一直保持到松手为止 ——
            // 中途往别的方向划只是"换个方向接下去"，不是"反悔"。
            // （之前这里调了 ExitTruncateMode()，导致一拐弯原线就复活，正是那个 bug。）
            path.Add(cell);
            lastMouseCell = cell;
            firstStepDone = true;
            RevalidateChain();
            return true;
        }

        /// <summary>
        /// 路径变了以后，重新算出"当前这一整条连到哪"。
        ///
        /// 注意：起点装置不能总是取 path[0] ——
        /// 收电线之后 path[0] 可能只是电线中间的一格，真正该往上接电的是这根电线的**起点电器**。
        /// </summary>
        private void RevalidateChain()
        {
            CircuitDevice startDevice = ResolveRouteSource();
            source = startDevice ?? source;
            RebuildProvisional(startDevice, path);

            // 路径可能刚接上了继电器 -> 重新算可用长度
            dragBudget = ComputeDragBudget();
            UpdateBudgetHud();
        }

        // ------------------------------------------------------------------
        // 接线长度预算
        // ------------------------------------------------------------------

        /// <summary>
        /// 本次拖线最多能拉到几格（含起点那一格）。
        ///
        /// 规则：
        /// - 从电源起头：上限 = 电源的电线长度；
        /// - 从继电器起头：上一根线**剩下的长度** + 这个继电器给的长度；
        /// - 中途每接上一个装置，都把它给的长度加进来。
        /// </summary>
        private int ComputeDragBudget()
        {
            CircuitDevice start = ResolveRouteSource();
            if (start == null || powerGrid == null) return 99;

            int budget;

            if (start.IsSource)
            {
                budget = start.WireLengthLimit > 0 ? start.WireLengthLimit : 99;
            }
            else
            {
                CircuitWire incoming = powerGrid.FindIncomingWire(start, editingWire);
                int remaining = incoming != null
                    ? Mathf.Max(0, incoming.MaxCells - incoming.Cells.Count)
                    : 0;

                // +1：继电器自己那一格也是新电线的第一格。
                // 这样"还能再拉的格数"正好等于 剩余 + 追加。
                budget = remaining + Mathf.Max(0, start.WireLengthGrant) + 1;
            }

            // 路径上经过的其它装置，各给一份追加长度
            for (int i = 1; i < path.Count; i++)
            {
                CircuitDevice d = level.GetDevice(path[i]);
                if (d == null || d == start) continue;
                budget += Mathf.Max(0, d.WireLengthGrant);
            }

            return budget;
        }

        /// <summary>剩余可接格数。</summary>
        public int RemainingWireCells
        {
            get { return Mathf.Max(0, dragBudget - path.Count); }
        }

        private void UpdateBudgetHud()
        {
            if (hud == null) hud = Object.FindFirstObjectByType<SimpleHud>();
            if (hud == null) return;

            hud.SetWireBudget(dragging ? RemainingWireCells : -1, dragBudget);
        }

        /// <summary>这条路线的起点电器是谁。</summary>
        private CircuitDevice ResolveRouteSource()
        {
            if (routeSource != null) return routeSource;

            // 没在收电线：路径第一个格子就是起点装置
            CircuitDevice first = level.GetDevice(path[0]);
            if (first != null) return first;

            // 收电线但又没记住起点：沿路径往前找最近的装置
            for (int i = 0; i < path.Count; i++)
            {
                CircuitDevice d = level.GetDevice(path[i]);
                if (d != null) return d;
            }

            return editingWire != null ? editingWire.Source : null;
        }

        /// <summary>
        /// 把路径上依次经过的电器串成临时电线。
        /// 每次都从头重算，所以"划回去"天然会把后面的临时连接去掉。
        ///
        /// 如果最后一段没接到电器，就把它做成一根"半截电线"放进临时列表，
        /// 这样画面上能看到它变短了（而不是整根消失）。
        /// </summary>
        private void RebuildProvisional(CircuitDevice startDevice, List<Vector2Int> fullPath)
        {
            DragWorkspace ws = powerGrid.Drag;
            if (ws == null) return;

            // 刚进入收电线模式：把原电线（和下游）下线。**只做一次**，
            // 之后无论往哪边划都不再恢复它 —— 直到松手或取消。
            if (enteringTruncate && editingWire != null)
            {
                enteringTruncate = false;
                mode = DragMode.Truncating;
                ws.RemoveConfirmed(editingWire);
            }

            // 只重算"临时新增"；临时删除（收电线）是独立状态
            ws.ClearProvisional();

            if (startDevice == null || fullPath.Count < 2)
                return;

            CircuitDevice current = startDevice;
            int cursor = 0;

            while (cursor < fullPath.Count - 1)
            {
                var sub = new List<Vector2Int>();
                sub.Add(fullPath[cursor]);

                WireSegment segment = null;
                for (int i = cursor + 1; i < fullPath.Count; i++)
                {
                    sub.Add(fullPath[i]);

                    segment = WirePathBuilder.TryBuildSegment(
                        level, current, sub, ws.Effective, editingWire);
                    if (segment != null) break;
                }

                if (segment == null) break;

                CircuitWire wire = powerGrid.BuildWire(
                    current, segment.Path, out string reason, editingWire, dragBudget);

                if (wire == null)
                {
                    if (verboseSteps)
                    {
                        Debug.Log("[拖线] 线段构建失败：" + current.name +
                                  " → " + segment.Target.name + "，原因：" + reason);
                    }
                    break;
                }

                ws.AddProvisional(wire);
                current = segment.Target;
                cursor += segment.Path.Count - 1;
            }

            source = current;

            // 收电线模式：如果这条路线还没接到新电器，就把"半截线"画出来。
            // 接到了就说明已经生成了完整电线，不需要半截线。
            if (mode == DragMode.Truncating && editingWire != null)
            {
                if (cursor >= fullPath.Count - 1)
                {
                    // 绕了一圈又接回电器了 —— 收线这件事已经"被撤销"，回到普通绘制。
                    // 原电线仍然在 removed 里，提交时会被新电线替换掉。
                    mode = DragMode.Drawing;
                    editingWire = null;
                }
                else
                {
                    // 半截线必须从**起点装置格**开始，和正式电线的约定保持一致
                    var cells = new List<Vector2Int>();
                    for (int i = 0; i < fullPath.Count; i++) cells.Add(fullPath[i]);

                    if (cells.Count >= 2)
                    {
                        var dangling = new CircuitWire(
                            startDevice, null, Direction.Up, Direction.Up, cells);
                        ws.AddProvisional(dangling);
                    }
                }
            }
        }

        // ------------------------------------------------------------------
        // 预览
        // ------------------------------------------------------------------

        private void UpdatePreview()
        {
            if (preview == null) return;

            List<Vector2Int> tail = BuildTailPath();
            if (tail == null || tail.Count < 2)
            {
                preview.Hide();
                return;
            }

            preview.Show(tail, IsTailLanded(tail));
        }

        /// <summary>从当前起点装置到鼠标所在格那一段"还没接上尾巴"。</summary>
        private List<Vector2Int> BuildTailPath()
        {
            if (source == null) return null;

            int index = -1;
            for (int i = path.Count - 1; i >= 0; i--)
            {
                if (path[i] == source.Cell) { index = i; break; }
            }

            if (index < 0) return null;

            var tail = new List<Vector2Int>();
            for (int i = index; i < path.Count; i++) tail.Add(path[i]);
            return tail;
        }

        private bool IsTailLanded(List<Vector2Int> tail)
        {
            if (powerGrid == null || source == null) return false;
            if (requireAtLeastOneWireCell && WirePathBuilder.IntermediateCount(tail) < 1) return false;

            return WirePathBuilder.IsPathLanded(level, source, tail, powerGrid.EffectiveWires);
        }

        // ------------------------------------------------------------------
        // 松手
        // ------------------------------------------------------------------

        /// <summary>松手：确认本次操作。</summary>
        private void EndDrag()
        {
            if (!dragging)
            {
                CancelDrag();
                return;
            }

            // 收电线模式下，如果最后没重新接到电器，就在提示里说清楚
            bool wasTruncating = mode == DragMode.Truncating;

            // 松手时，如果最后这段尾巴正好落在电器上，一起转正
            List<Vector2Int> tail = BuildTailPath();
            if (tail != null && tail.Count >= 2 && IsTailLanded(tail) && powerGrid.Drag != null)
            {
                CircuitWire last = powerGrid.BuildWire(
                    source, tail, out string reason, editingWire, dragBudget);
                if (last != null) powerGrid.Drag.AddProvisional(last);
            }

            List<CircuitWire> created = new List<CircuitWire>();
            IReadOnlyList<CircuitWire> prov =
                powerGrid.Drag != null ? powerGrid.Drag.Provisional : null;
            if (prov != null)
            {
                for (int i = 0; i < prov.Count; i++)
                    if (prov[i] != null && !prov[i].IsDangling) created.Add(prov[i]);
            }

            // 交卷：临时状态落实成正式电线（半截线会被丢弃 = 真的被收掉了）
            powerGrid.EndDrag(true);

            ClearVisuals();
            RebuildVisuals();

            if (wasTruncating && created.Count == 0)
                Report("电线尾部已收回，这根线被移除");
            else if (created.Count > 0)
                Report("已接好 " + created.Count + " 段电线");
            else
                Report("没有接到电器，本次操作已撤销");

            if (created.Count > 0 && WireCreated != null)
            {
                for (int i = 0; i < created.Count; i++) WireCreated(created[i]);
            }

            ResetDragState();
        }

        /// <summary>取消整次拖动（例如按 Enter / 切换阶段）。</summary>
        public void CancelDrag()
        {
            if (powerGrid != null && powerGrid.Drag != null)
                powerGrid.EndDrag(false);

            ResetDragState();
            ClearVisuals();
            RebuildVisuals();

            if (preview != null) preview.Hide();
        }

        private void ResetDragState()
        {
            dragging = false;
            source = null;
            routeSource = null;
            mode = DragMode.Drawing;
            firstStepDone = false;
            editingWire = null;
            enteringTruncate = false;
            path.Clear();
            dragBudget = 99;

            if (hud == null) hud = Object.FindFirstObjectByType<SimpleHud>();
            if (hud != null) hud.SetWireBudget(-1, 0);

            if (preview != null) preview.Hide();

            // 临时电线可能被丢弃，把 CellCount 复位
            if (powerGrid != null)
            {
                IReadOnlyList<CircuitWire> list = powerGrid.Wires;
                for (int i = 0; i < list.Count; i++)
                    if (list[i] != null) list[i].CellCount = list[i].Cells.Count;
            }
        }

        // ------------------------------------------------------------------
        // 视觉
        // ------------------------------------------------------------------

        private void ClearVisuals()
        {
            foreach (KeyValuePair<CircuitWire, WireRenderer> pair in renderers)
            {
                if (pair.Value != null) Destroy(pair.Value.gameObject);
            }
            renderers.Clear();
        }

        private void RebuildVisuals()
        {
            if (powerGrid == null) return;
            EnsureWireRoot();

            IReadOnlyList<CircuitWire> list = powerGrid.EffectiveWires;
            var seen = new HashSet<CircuitWire>();

            for (int i = 0; i < list.Count; i++)
            {
                CircuitWire wire = list[i];
                if (wire == null || seen.Contains(wire)) continue;
                seen.Add(wire);

                WireRenderer renderer;
                if (renderers.TryGetValue(wire, out renderer) && renderer != null)
                {
                    renderer.Refresh(true);
                    continue;
                }

                renderer = WireRenderer.Create(level, wire, wireRoot, wireStyle);
                renderers[wire] = renderer;
            }

            // 收掉已经不在生效列表里的
            var dead = new List<CircuitWire>();
            foreach (KeyValuePair<CircuitWire, WireRenderer> pair in renderers)
            {
                if (pair.Key == null || !seen.Contains(pair.Key)) dead.Add(pair.Key);
            }

            for (int i = 0; i < dead.Count; i++)
            {
                WireRenderer r = renderers[dead[i]];
                if (r != null) Destroy(r.gameObject);
                renderers.Remove(dead[i]);
            }
        }

        // ------------------------------------------------------------------
        // 其它
        // ------------------------------------------------------------------

        private void Report(string message)
        {
            if (!string.IsNullOrEmpty(message))
                Debug.Log("[接电线] " + message);
            if (BuildFailed != null) BuildFailed(message);
        }

        public void ClearPath()
        {
            CancelDrag();
        }

        /// <summary>
        /// 按当前正式电线重画一遍。
        /// 恢复存档（直接往 PowerGrid 里塞电线）之后必须调一次，否则屏幕上还是空的。
        /// </summary>
        public void RefreshVisuals()
        {
            if (!Application.isPlaying) return;

            EnsureWireRoot();
            ClearVisuals();
            RebuildVisuals();
        }

        /// <summary>清掉所有电线（可视化和数据）。</summary>
        public void ClearAllWires()
        {
            ResetDragState();
            ClearVisuals();

            if (powerGrid != null)
            {
                if (powerGrid.Drag != null) powerGrid.EndDrag(false);
                powerGrid.ClearAllWires();
            }

            if (wireRoot != null)
            {
                for (int i = wireRoot.childCount - 1; i >= 0; i--)
                    Destroy(wireRoot.GetChild(i).gameObject);
            }
        }
    }
}
