using System.Collections.Generic;
using UnityEngine;

namespace CircuitGame
{
    /// <summary>
    /// 四方向。索引顺序固定为 上=0, 右=1, 下=2, 左=3，
    /// 所有端口数组都按这个顺序序列化，不要调整。
    /// </summary>
    public enum Direction
    {
        Up = 0,
        Right = 1,
        Down = 2,
        Left = 3
    }

    public static class DirectionUtil
    {
        public static readonly Direction[] All =
        {
            Direction.Up, Direction.Right, Direction.Down, Direction.Left
        };

        /// <summary>方向对应的格子偏移。</summary>
        public static Vector2Int ToOffset(this Direction d)
        {
            switch (d)
            {
                case Direction.Up: return new Vector2Int(0, 1);
                case Direction.Down: return new Vector2Int(0, -1);
                case Direction.Left: return new Vector2Int(-1, 0);
                default: return new Vector2Int(1, 0);
            }
        }

        /// <summary>格子 a 相对格子 b 的方向，不是四邻接时返回 false。</summary>
        public static bool TryGetDirection(Vector2Int from, Vector2Int to, out Direction dir)
        {
            Vector2Int delta = to - from;
            if (delta == new Vector2Int(0, 1)) { dir = Direction.Up; return true; }
            if (delta == new Vector2Int(1, 0)) { dir = Direction.Right; return true; }
            if (delta == new Vector2Int(0, -1)) { dir = Direction.Down; return true; }
            if (delta == new Vector2Int(-1, 0)) { dir = Direction.Left; return true; }
            dir = Direction.Down;
            return false;
        }

        /// <summary>相反方向。</summary>
        public static Direction Opposite(this Direction d)
        {
            switch (d)
            {
                case Direction.Up: return Direction.Down;
                case Direction.Down: return Direction.Up;
                case Direction.Left: return Direction.Right;
                default: return Direction.Left;
            }
        }
    }

    /// <summary>格子类型。</summary>
    public enum CellType
    {
        /// <summary>房间外的虚空，不能站。</summary>
        Void = 0,
        /// <summary>可站立的地面。</summary>
        Floor = 1,
        /// <summary>被障碍/墙体覆盖，不能站。</summary>
        Blocked = 2
    }

    /// <summary>
    /// 一个格子的静态数据。动态数据（电线、通电）不放在这里，
    /// 而是由 PowerGrid 统一管理，避免状态同步出问题。
    /// </summary>
    public sealed class GridCell
    {
        public readonly Vector2Int Coord;
        public CellType Type;
        /// <summary>占用该格的装置，没有则为 null。</summary>
        public CircuitDevice Device;

        public GridCell(Vector2Int coord, CellType type)
        {
            Coord = coord;
            Type = type;
        }

        public bool IsInsideRoom { get { return Type != CellType.Void; } }
        public bool HasDevice { get { return Device != null; } }
    }

    /// <summary>
    /// 整张关卡网格。负责：网格坐标系换算、房间范围、格子类型统计。
    /// 它不认识电线，也不认识通电进度。
    /// </summary>
    [DisallowMultipleComponent]
    // 必须最早初始化：装置在 Awake 里要拿格子尺寸算占位大小，
    // 而 Unity 不保证 Awake 顺序。加上这个顺序值，打包后也一样稳定。
    [DefaultExecutionOrder(-200)]
    public class GridLevel : MonoBehaviour
    {
        /// <summary>网格范围从哪里取。</summary>
        public enum BoundsSource
        {
            /// <summary>用背景精灵的包围盒（最常用）。</summary>
            BackgroundSprite = 0,
            /// <summary>手工填写房间范围，背景比可行走区域大时用这个。</summary>
            ManualRect = 1
        }

        public enum SizingMode
        {
            /// <summary>
            /// 按"我想要横向几格"来切（推荐）。
            /// 列数固定，单格边长由房间宽度除出来，行数按剩余高度自动算。
            /// </summary>
            TargetColumns = 0,
            /// <summary>按目标单格边长反推行列数。</summary>
            TargetCellSize = 1,
            /// <summary>直接指定列数和行数（单格强制正方形，右下可能留空）。</summary>
            ExplicitCells = 2
        }

        [Header("房间（留空则用本物体自身的 SpriteRenderer）")]
        [Tooltip("用来确定房间范围的精灵，通常就是关卡的背景图。")]
        public SpriteRenderer roomSprite;

        [Header("网格范围")]
        public BoundsSource boundsSource = BoundsSource.BackgroundSprite;

        [Tooltip("BoundsSource = ManualRect 时使用：房间左下角与大小（世界坐标）。")]
        public Vector2 manualOrigin = new Vector2(-1.88f, -2.99f);
        public Vector2 manualSize = new Vector2(4.1f, 4.94f);

        [Header("尺寸模式")]
        public SizingMode sizingMode = SizingMode.TargetColumns;

        [Tooltip("TargetColumns 模式：希望横向有多少格。13 表示横排 13 格。")]
        public int targetColumns = 13;

        [Tooltip("TargetColumns 模式：行数算完之后，把单格高度拉伸一点，" +
                 "让网格正好铺满背景高度（横向格子数不变）。")]
        public bool stretchRowsToFillRoom = true;

        [Tooltip("TargetCellSize 模式：一个格子在世界里多大。")]
        public float targetCellSize = 0.32f;

        [Tooltip("ExplicitCells 模式：列数。")]
        public int explicitColumns = 13;

        [Tooltip("ExplicitCells 模式：行数。")]
        public int explicitRows = 15;

        [Header("障碍")]
        [Tooltip("标记为障碍的格子不能走。留空即可，墙体由物理碰撞兜底。")]
        public List<Vector2Int> blockedCells = new List<Vector2Int>();

        [Header("起点与出口")]
        [Tooltip("主角固定生成点（格子坐标）。")]
        public Vector2Int spawnCell = new Vector2Int(1, 1);

        [Tooltip("关卡出口所在的格子，主角走到这里即胜利。")]
        public Vector2Int exitCell = new Vector2Int(10, 1);

        // ---- 只读状态 ----
        private readonly Dictionary<Vector2Int, GridCell> cells = new Dictionary<Vector2Int, GridCell>();
        private readonly List<GridCell> allCells = new List<GridCell>();
        private Vector2 origin;
        private int columns;
        private int rows;
        private Vector2 cellSize;
        private bool built;

        // ---- 电线阻挡（用真实碰撞体算出来的） ----
        private bool[] wireBlocked;

        [Header("电线阻挡（跟着碰撞体走）")]
        [Tooltip("勾上后，凡是和下面这些 Layer 的碰撞体重叠的格子，电线都不能进入、也不能经过。\n" +
                 "这样你用碰撞盒围出来的范围，电线也进不去。")]
        public bool blockWireByColliders = true;

        [Tooltip("哪些 Layer 的碰撞体算阻挡。\n" +
                 "用默认的 Everything 最省事；如果你的背景本身带一个大碰撞盒，记得改成只勾墙体那一层。")]
        public LayerMask wireBlockerLayers = ~0;

        [Tooltip("判定框相对格子收缩多少。1 = 整格；0.8 = 缩到 80%，避免只蹭到一点边就算被挡。")]
        [Range(0.3f, 1f)]
        public float wireBlockerShrink = 0.8f;

        [Tooltip("勾上后在 Console 打印阻挡统计，用来确认有没有算错。")]
        public bool logWireBlockers = true;

        public bool IsBuilt { get { return built; } }
        public int Columns { get { return columns; } }
        public int Rows { get { return rows; } }
        public Vector2Int Size { get { return new Vector2Int(columns, rows); } }
        public Vector2 CellSize { get { return cellSize; } }
        public Vector2 Origin { get { return origin; } }
        public IReadOnlyList<GridCell> AllCells { get { return allCells; } }
        public Vector2Int SpawnCell { get { return spawnCell; } }
        public Vector2Int ExitCell { get { return exitCell; } }

        /// <summary>
        /// 房间的世界包围盒。
        /// 默认取背景精灵；也可以切成手工填写，用来把背景里不可走的边缘排除掉。
        /// </summary>
        public Bounds RoomBounds
        {
            get
            {
                if (boundsSource == BoundsSource.ManualRect)
                {
                    Vector2 size = new Vector2(
                        Mathf.Max(0.01f, manualSize.x), Mathf.Max(0.01f, manualSize.y));
                    return new Bounds(
                        new Vector3(manualOrigin.x + size.x * 0.5f, manualOrigin.y + size.y * 0.5f, 0f),
                        new Vector3(size.x, size.y, 0f));
                }

                if (roomSprite == null || roomSprite.sprite == null)
                    return new Bounds(transform.position, new Vector3(4f, 4f, 0f));

                return roomSprite.bounds;
            }
        }

        private void Awake()
        {
            Build();
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            targetCellSize = Mathf.Max(0.01f, targetCellSize);
            targetColumns = Mathf.Max(1, targetColumns);
            explicitColumns = Mathf.Max(1, explicitColumns);
            explicitRows = Mathf.Max(1, explicitRows);
        }
#endif

        // ------------------------------------------------------------------
        // 构建
        // ------------------------------------------------------------------

        public void Build()
        {
            if (roomSprite == null)
                roomSprite = GetComponent<SpriteRenderer>();

            Bounds room = RoomBounds;
            Vector2 roomMin = new Vector2(room.min.x, room.min.y);

            ComputeGrid(room, out columns, out rows, out cellSize);

            // 网格变了，旧的阻挡缓存作废，下次查询时重算
            wireBlocked = null;

            if (columns < 1 || rows < 1 ||
                cellSize.x <= 0.0001f || cellSize.y <= 0.0001f)
            {
                Debug.LogError("[GridLevel] 房间尺寸无效，请检查背景精灵 / 手工范围设置。", this);
                return;
            }

            // 网格左下角第一格的外边框对齐房间左下角
            origin = roomMin;

            cells.Clear();
            allCells.Clear();

            for (int y = 0; y < rows; y++)
            {
                for (int x = 0; x < columns; x++)
                {
                    Vector2Int coord = new Vector2Int(x, y);
                    GridCell cell = new GridCell(coord, CellType.Floor);
                    cells.Add(coord, cell);
                    allCells.Add(cell);
                }
            }

            MarkBlockedCells();

            built = true;

            // 保证起点/出口在房间内
            spawnCell = ClampToRoom(spawnCell);
            exitCell = ClampToRoom(exitCell);
        }

        /// <summary>
        /// 核心：根据模式和房间大小算出 列数 / 行数 / 单格尺寸。
        /// 抽成独立方法，编辑器窗口可以直接拿来预览结果（运行时算出来一定一致）。
        /// </summary>
        public void ComputeGrid(Bounds room, out int outColumns, out int outRows, out Vector2 outCellSize)
        {
            float roomW = Mathf.Max(0.0001f, room.size.x);
            float roomH = Mathf.Max(0.0001f, room.size.y);

            switch (sizingMode)
            {
                case SizingMode.TargetColumns:
                {
                    // 列数固定成你要的格数，单格宽度 = 房间宽 / 列数
                    outColumns = Mathf.Max(1, targetColumns);
                    float unit = roomW / outColumns;
                    float exactRows = roomH / unit;

                    if (stretchRowsToFillRoom)
                    {
                        // 拉伸模式：纵向格数取最接近的值（15.66 就取 16，浪费更少、
                        // 格子也更方），再用剩下的那点高度把格子拉一下，正好铺满背景。
                        // 上限 1.2 是防止房间比例很怪时把格子拉成长条。
                        int rounded = Mathf.Max(1, Mathf.RoundToInt(exactRows));
                        int floored = Mathf.Max(1, Mathf.FloorToInt(exactRows));
                        outRows = rounded * unit > roomH * 1.2f ? floored : rounded;
                        outCellSize = new Vector2(unit, roomH / outRows);
                    }
                    else
                    {
                        // 不拉伸模式：格子保持正方形，纵向放得下几格就几格，
                        // 剩下的余量留在房间顶部（不会超出背景）。
                        outRows = Mathf.Max(1, Mathf.FloorToInt(exactRows));
                        outCellSize = new Vector2(unit, unit);
                    }
                    break;
                }

                case SizingMode.ExplicitCells:
                {
                    outColumns = Mathf.Max(1, explicitColumns);
                    outRows = Mathf.Max(1, explicitRows);
                    // 单格强制正方形，取两轴较小的尺寸，右下角可能留一点空
                    float unit = Mathf.Min(roomW / outColumns, roomH / outRows);
                    outCellSize = new Vector2(unit, unit);
                    break;
                }

                default: // TargetCellSize
                {
                    float unit = Mathf.Max(0.0001f, targetCellSize);
                    outColumns = Mathf.Max(1, Mathf.FloorToInt(roomW / unit));
                    outRows = Mathf.Max(1, Mathf.FloorToInt(roomH / unit));
                    // 用实际行列数反推，保证网格严格铺满房间
                    outCellSize = new Vector2(roomW / outColumns, roomH / outRows);
                    break;
                }
            }
        }

        /// <summary>按当前设置算出来的网格会不会比房间矮/窄（用来看有没有留空）。</summary>
        public Vector2 GridWorldSize
        {
            get { return new Vector2(columns * cellSize.x, rows * cellSize.y); }
        }

        /// <summary>把手工列出的障碍格标记掉。</summary>
        private void MarkBlockedCells()
        {
            if (blockedCells == null) return;
            for (int i = 0; i < blockedCells.Count; i++)
            {
                GridCell c = GetCell(blockedCells[i]);
                if (c != null) c.Type = CellType.Blocked;
            }
        }

        /// <summary>运行时把某个格子设为障碍 / 取消障碍，方便做关卡变化。</summary>
        public void SetBlocked(Vector2Int coord, bool blocked)
        {
            GridCell c = GetCell(coord);
            if (c == null) return;
            c.Type = blocked ? CellType.Blocked : CellType.Floor;
        }

        private Vector2Int ClampToRoom(Vector2Int c)
        {
            return new Vector2Int(
                Mathf.Clamp(c.x, 0, Mathf.Max(0, columns - 1)),
                Mathf.Clamp(c.y, 0, Mathf.Max(0, rows - 1)));
        }

        // ------------------------------------------------------------------
        // 坐标换算
        // ------------------------------------------------------------------

        /// <summary>格子中心的世界坐标。</summary>
        public Vector2 CellCenter(Vector2Int coord)
        {
            return new Vector2(
                origin.x + (coord.x + 0.5f) * cellSize.x,
                origin.y + (coord.y + 0.5f) * cellSize.y);
        }

        public Vector3 CellCenter3(Vector2Int coord)
        {
            Vector2 p = CellCenter(coord);
            return new Vector3(p.x, p.y, 0f);
        }

        /// <summary>把世界坐标转换成格子坐标（可能越界，请用 Contains 判断）。</summary>
        public Vector2Int WorldToCell(Vector2 world)
        {
            float fx = (world.x - origin.x) / cellSize.x;
            float fy = (world.y - origin.y) / cellSize.y;
            return new Vector2Int(Mathf.FloorToInt(fx), Mathf.FloorToInt(fy));
        }

        /// <summary>把世界坐标吸附到最近的格子中心。</summary>
        public Vector2 SnapToCell(Vector2 world)
        {
            return CellCenter(WorldToCell(world));
        }

        public bool Contains(Vector2Int coord)
        {
            return built && coord.x >= 0 && coord.y >= 0 && coord.x < columns && coord.y < rows;
        }

        /// <summary>越界返回 null。</summary>
        public GridCell GetCell(Vector2Int coord)
        {
            GridCell cell;
            return cells.TryGetValue(coord, out cell) ? cell : null;
        }

        // ------------------------------------------------------------------
        // 查询
        // ------------------------------------------------------------------

        /// <summary>格子是否在房间内（不是虚空）。</summary>
        public bool IsInsideRoom(Vector2Int coord)
        {
            GridCell cell = GetCell(coord);
            return cell != null && cell.IsInsideRoom;
        }

        /// <summary>
        /// 重新用真实碰撞体算一遍"哪些格子被挡住"。
        ///
        /// 只在运行时做（碰撞体要等场景加载完才可靠），算一次缓存起来。
        /// 电线拖动时查 <see cref="IsBlockedForWire"/> 就行，不用每帧做物理查询。
        /// </summary>
        public void RebuildWireBlockers()
        {
            if (columns <= 0 || rows <= 0) return;

            wireBlocked = new bool[columns * rows];

            if (!blockWireByColliders)
            {
                if (logWireBlockers) Debug.Log("[电线阻挡] 已关闭，电线不受碰撞体限制。");
                return;
            }

            Physics2D.SyncTransforms();

            int blocked = 0;
            Vector2 size = cellSize * Mathf.Clamp(wireBlockerShrink, 0.3f, 1f);

            for (int y = 0; y < rows; y++)
            {
                for (int x = 0; x < columns; x++)
                {
                    Vector2Int coord = new Vector2Int(x, y);
                    Vector2 center = CellCenter(coord);

                    Collider2D[] hits = Physics2D.OverlapBoxAll(center, size, 0f, wireBlockerLayers);
                    bool isBlocked = false;

                    for (int i = 0; i < hits.Length; i++)
                    {
                        Collider2D hit = hits[i];
                        if (hit == null) continue;

                        // 主角自己不算墙 —— 它站在格子里，不该把电线挡掉。
                        //
                        // 电路装置的碰撞体**要算墙**：继电器、电源、门和墙一样挡电线。
                        // 唯一例外在 WireInteraction 里处理 —— 从装置的接线口方向进去不算挡。
                        if (hit.GetComponentInParent<StepPlayer>() != null) continue;

                        isBlocked = true;
                        break;
                    }

                    wireBlocked[y * columns + x] = isBlocked;
                    if (isBlocked) blocked++;
                }
            }

            totalCells = columns * rows;

            if (logWireBlockers)
            {
                float ratio = totalCells > 0 ? (float)blocked / totalCells : 0f;

                if (ratio > 0.9f)
                {
                    Debug.LogWarning("[电线阻挡] 有 " + blocked + " / " + totalCells +
                        " 格被判定为阻挡（" + (ratio * 100f).ToString("0") + "%），几乎所有格子都放不了电线。\n" +
                        "多半是背景本身那个大碰撞盒也被算进来了 —— " +
                        "请把 GridLevel 的 Wire Blocker Layers 改成只勾墙体所在的层。");
                }
                else
                {
                    Debug.Log("[电线阻挡] " + blocked + " / " + totalCells + " 格被碰撞体挡住。\n" +
                              "（# = 电线进不去，. = 可以走；上面是第 0 行，下面是最高行）\n" +
                              DumpWireBlockers());
                }
            }
        }

        private int totalCells;

        /// <summary>把阻挡情况画成字符表格，方便对着墙看对不对。</summary>
        private string DumpWireBlockers()
        {
            if (wireBlocked == null) return "";

            var sb = new System.Text.StringBuilder();
            for (int y = rows - 1; y >= 0; y--)
            {
                for (int x = 0; x < columns; x++)
                    sb.Append(wireBlocked[y * columns + x] ? '#' : '.');
                sb.Append('\n');
            }
            return sb.ToString();
        }

        /// <summary>
        /// 这一格电线能不能进。
        ///
        /// - 超出网格：不能；
        /// - 和碰撞体重叠：不能（墙、以及继电器/电源/门这些装置身上的碰撞体都算）。
        ///
        /// 装置的接线口方向是例外，由 <see cref="WireInteraction"/> 判断 ——
        /// 那一格虽然这里返回 true，但从能接入的方向进去是允许的。
        /// </summary>
        public bool IsBlockedForWire(Vector2Int coord)
        {
            if (!Contains(coord)) return true;

            if (wireBlocked == null) RebuildWireBlockers();
            if (wireBlocked == null) return false;

            int index = coord.y * columns + coord.x;
            if (index < 0 || index >= wireBlocked.Length) return true;

            return wireBlocked[index];
        }

        /// <summary>该格是否被障碍标记为不可通行。</summary>
        public bool IsObstacle(Vector2Int coord)
        {
            GridCell cell = GetCell(coord);
            return cell == null || cell.Type == CellType.Blocked;
        }

        /// <summary>该格是否允许主角站立（仅看网格数据，实际墙体由物理碰撞兜底）。</summary>
        public bool IsWalkable(Vector2Int coord)
        {
            GridCell cell = GetCell(coord);
            if (cell == null) return false;
            return cell.Type == CellType.Floor;
        }

        // ------------------------------------------------------------------
        // 装置登记
        // ------------------------------------------------------------------

        public void RegisterDevice(CircuitDevice device)
        {
            if (device == null || !built) return;
            GridCell cell = GetCell(device.Cell);
            if (cell == null)
            {
                Debug.LogWarning(
                    "[GridLevel] 装置 " + device.name + " 的格子 " + device.Cell + " 超出网格范围。", device);
                return;
            }

            if (cell.Device != null && cell.Device != device)
                Debug.LogWarning("[GridLevel] 格子 " + device.Cell + " 上已经有一个装置了。", device);

            cell.Device = device;
        }

        public void UnregisterDevice(CircuitDevice device)
        {
            if (device == null || !built) return;
            GridCell cell = GetCell(device.Cell);
            if (cell != null && cell.Device == device)
                cell.Device = null;

            UnregisterFootprint(device);
        }

        public CircuitDevice GetDevice(Vector2Int coord)
        {
            GridCell cell = GetCell(coord);
            return cell != null ? cell.Device : null;
        }

        // ------------------------------------------------------------------
        // 多格装置（电力门占好几格）
        // ------------------------------------------------------------------

        private readonly Dictionary<Vector2Int, CircuitDevice> footprintOwner =
            new Dictionary<Vector2Int, CircuitDevice>();

        /// <summary>
        /// 登记一个装置"额外占用的格子"（不含它自己的锚点格）。
        /// 锚点格仍然由 RegisterDevice 负责，电线也只在锚点格接得上。
        /// </summary>
        public void RegisterFootprint(CircuitDevice device, IReadOnlyList<Vector2Int> cells)
        {
            if (device == null || !built) return;

            UnregisterFootprint(device);
            if (cells == null) return;

            for (int i = 0; i < cells.Count; i++)
            {
                Vector2Int c = cells[i];

                // 锚点格自己已经登记过，跳过
                if (c == device.Cell) continue;

                // 已经有别的装置占着就不动（不要互相覆盖）
                if (footprintOwner.ContainsKey(c)) continue;

                footprintOwner[c] = device;
            }
        }

        public void UnregisterFootprint(CircuitDevice device)
        {
            if (device == null) return;

            var toRemove = new List<Vector2Int>();
            foreach (var pair in footprintOwner)
            {
                if (pair.Value == device) toRemove.Add(pair.Key);
            }

            for (int i = 0; i < toRemove.Count; i++)
                footprintOwner.Remove(toRemove[i]);
        }

        /// <summary>
        /// 这一格"属于哪个装置"—— 包括多格装置占用的格子。
        /// 移动判定要用这个；接电线要用 GetDevice（只在锚点格）。
        /// </summary>
        public CircuitDevice GetDeviceCovering(Vector2Int coord)
        {
            CircuitDevice direct = GetDevice(coord);
            if (direct != null) return direct;

            CircuitDevice owner;
            if (footprintOwner.TryGetValue(coord, out owner)) return owner;
            return null;
        }
    }
}
