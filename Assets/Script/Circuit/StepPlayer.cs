using System;
using System.Collections.Generic;
using UnityEngine;

namespace CircuitGame
{
    /// <summary>
    /// 主角的"一格一格"移动。
    ///
    /// 和原来的连续速度移动不同：
    /// - 一次按键 = 走一格，走到格子中心停住，绝不会停在两格之间；
    /// - 移动是平滑插值的，但逻辑位置永远是整数格子；
    /// - 接电线阶段（Phase = BuildPhase）完全屏蔽操作。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody2D))]
    public class StepPlayer : MonoBehaviour
    {
        [Header("引用")]
        public GridLevel level;

        [Header("移动手感")]
        [Tooltip("走一格需要的时间（秒）。越大越慢。")]
        public float moveDuration = 0.14f;

        [Tooltip("两次按键之间忽略输入的时间，防止一次按键走两格。")]
        public float inputLockDuration = 0.03f;

        [Tooltip("勾上 = 每次进关都按 sprite 高度强制缩放（会覆盖你手动改的 Scale）。\n不勾 = 完全手动，代码一次都不碰 Scale（推荐）。\n想要一个合适的起始值，右键组件点「① 按格子高度校准一次缩放」。")]
        public bool autoFitScaleToCell = false;

        [Tooltip("只在「校准一次缩放」时用到：主角应该占几格高。1 = 正好一格。")]
        public float playerCellHeight = 1f;

        [Header("对齐")]
        [Tooltip("把主角 sprite 的视觉中心对准格子中心。\n关掉的话就是 transform 位置直接落在格子中心。")]
        public bool centerColliderInCell = true;

        [Header("障碍（碰撞体）")]
        [Tooltip("哪些 Layer 的碰撞体算障碍。\n你在关卡里给背景加的墙 / 桌子 / 石头，只要在这几个 Layer 上，主角就走不进它盖住的格子。\n默认 Everything，一般不用改。")]
        public LayerMask obstacleLayers = ~0;

        [Tooltip("判定框相对格子收缩多少。\n1 = 整格；0.9 = 缩到 90%，贴着墙边一点点不算挡（推荐）。\n如果墙和格子对不齐、老是误判，把它调小一点。")]
        [Range(0.3f, 1f)]
        public float obstacleShrink = 0.9f;

        [Header("调试")]
        [Tooltip("勾上后，每次把主角摆到格子上都会在 Console 打一行（带帧号）。\n排查「开局抽搐 / 瞬移」时打开，看完记得关掉。")]
        public bool logReposition = false;

        [Header("状态")]
        public int lives = 3;

        /// <summary>当前能不能接受操作。</summary>
        public bool AcceptInput { get; set; }

        public Vector2Int CurrentCell { get; private set; }
        public bool IsMoving { get; private set; }
        public int FacingX { get; private set; }
        public int FacingY { get; private set; }

        /// <summary>主角碰撞体在世界里的实际尺寸（用来和单格尺寸对照）。</summary>
        public Vector2 WorldFootprint
        {
            get
            {
                if (colliders == null) return Vector2.zero;

                Vector2 size = Vector2.zero;
                for (int i = 0; i < colliders.Length; i++)
                {
                    Collider2D c = colliders[i];
                    if (c == null || !c.enabled) continue;
                    size.x = Mathf.Max(size.x, c.bounds.size.x);
                    size.y = Mathf.Max(size.y, c.bounds.size.y);
                }
                return size;
            }
        }

        /// <summary>踩到带电格子时触发（由 GameSession 扣血）。</summary>
        public event Action<Vector2Int> SteppedOnPoweredCell;

        /// <summary>每次成功走完一格时触发（参数是这一步跨过的格子）。</summary>
        public event Action<Vector2Int> StepCompleted;

        private Rigidbody2D body;
        private Animator animator;
        private Collider2D[] colliders;
        private SpriteRenderer spriteRenderer;

        private Vector2 stepStart;
        private Vector2 stepEnd;
        private float stepTimer;
        private Vector2Int pendingCell;
        private float sideInputCooldown;
        private float spawnFlickerTimer;
        private bool spawnFlickerActive;

        /// <summary>标准出生点（重置时回到这里）。</summary>
        public Vector2Int SpawnCell { get; set; }

        /// <summary>出生格是否已经解析过（Awake 里会先解析一次）。</summary>
        private bool spawnResolved;

        /// <summary>上次请求的出生格。换了一个才重新解析。</summary>
        private Vector2Int requestedSpawn;

        private void Awake()
        {
            if (level == null) level = UnityEngine.Object.FindFirstObjectByType<GridLevel>();
            body = GetComponent<Rigidbody2D>();
            animator = GetComponent<Animator>();
            colliders = GetComponentsInChildren<Collider2D>();
            spriteRenderer = GetComponentInChildren<SpriteRenderer>();

            if (body != null)
            {
                body.gravityScale = 0f;
                body.linearVelocity = Vector2.zero;

                // ------------------------------------------------------------------
                // 主角是靠「一格一格改位置」移动的，不能让物理引擎再插一脚。
                //
                // 原来刚体是 Dynamic（会被重力 / 碰撞求解器推动）。只要碰撞体和墙
                // 有一点重叠，求解器就会把主角顶出去，下一帧代码又把它拉回格子中心 ——
                // 画面上就是「先瞬移到旁边一格，再瞬移回来」。
                //
                // FreezeAll 把位置锁死：物理只负责「有没有重叠」（OverlapBox 查询照常），
                // 不再负责「往哪挪」。刚体仍然是 Dynamic，所以 Trigger 之类的行为不变。
                // ------------------------------------------------------------------
                body.constraints = RigidbodyConstraints2D.FreezeAll;
            }

            FacingX = 0;
            FacingY = -1;

            // ------------------------------------------------------------------
            // 开局第一帧就要「站对地方 + 播对动画」，否则会看到角色抽搐一下。
            //
            // 抽搐的两个来源：
            //   1) 在没人 SetFloat 之前，Animator 用的是控制器里的默认参数 (0,0)。
            //      (0,0) 正好落在 Idle 混合树的正中间 —— 四个方向混在一起，
            //      最后画出来的那一张往往就是「朝右」，看着像在播 right 动画。
            //   2) GameSession 要等一帧才调 Setup，那一帧里角色还停在你在 Scene 里
            //      随手摆的位置上，然后「啪」地跳到出生格。
            //
            // GridLevel 的执行顺序是 -200，它的 Awake 一定比这里早，网格已经建好了，
            // 所以这里可以直接把自己摆到出生格上。之后 Setup 会再摆一次，
            // 摆的是同一个格子，画面上看不出任何变化。
            // ------------------------------------------------------------------
            ApplyFacingToAnimator();

            if (level != null && level.IsBuilt)
            {
                SpawnCell = level.SpawnCell;
                requestedSpawn = SpawnCell;

                // 出生格要避开你加的墙，先把碰撞体位置同步给物理世界再查
                Physics2D.SyncTransforms();

                ResolveSpawnCell();
                spawnResolved = true;
                RepositionToCell(SpawnCell, true);
            }
        }

        /// <summary>初始化：算好缩放，并设定出生点。</summary>
        public void Setup(Vector2Int spawnCell)
        {
            if (level == null) level = UnityEngine.Object.FindFirstObjectByType<GridLevel>();
            if (level == null || !level.IsBuilt)
            {
                Debug.LogError("[StepPlayer] GridLevel 还没准备好。", this);
                return;
            }

            if (autoFitScaleToCell) ApplyScaleForCell();

            // 出生格只解析一次。
            // Awake 里已经解析过就直接沿用 —— 两次解析的时机不一样
            // （Awake 时装置还没登记，Setup 时已经登记了），结果可能不同，
            // 角色就会从一格跳到另一格，看起来正是那种「抽搐」。
            if (!spawnResolved || spawnCell != requestedSpawn)
            {
                SpawnCell = spawnCell;
                requestedSpawn = spawnCell;
                ResolveSpawnCell();
                spawnResolved = true;
            }

            RepositionToCell(SpawnCell, true);
        }

        /// <summary>
        /// 让主角正好占 <see cref="playerCellHeight"/> 格高。
        ///
        /// **绝对缩放**：只按「sprite 实际有多高」算，不再乘场景里原本的 localScale。
        /// 以前那个写法换一张分辨率不同的贴图就会把主角缩成看不见的小点
        /// （新图 429px 高、旧图 41px 高，差 10 倍，缩放也跟着差 10 倍）。
        /// </summary>
        private void ApplyScaleForCell()
        {
            float cellUnit;
            if (!TryGetCellUnit(out cellUnit)) return;

            float spriteH = GetSpriteHeight();

            // 量不出 sprite 高度就干脆别动缩放，总比缩成 0 强
            if (spriteH <= 0.0001f) return;

            float fit = cellUnit * Mathf.Clamp(playerCellHeight, 0.1f, 5f) / spriteH;
            transform.localScale = new Vector3(fit, fit, 1f);
        }

        /// <summary>
        /// 算出一格在世界里有多大（不依赖是否已经 Build 过，编辑器里也能算）。
        /// </summary>
        private bool TryGetCellUnit(out float cellUnit)
        {
            cellUnit = 0f;

            if (level == null) level = UnityEngine.Object.FindFirstObjectByType<GridLevel>();
            if (level == null) return false;

            int columns, rows;
            Vector2 cell;
            level.ComputeGrid(level.RoomBounds, out columns, out rows, out cell);

            cellUnit = Mathf.Min(cell.x, cell.y);
            return cellUnit > 0.0001f;
        }

        // ------------------------------------------------------------------
        // 右键菜单：手动调大小用
        // ------------------------------------------------------------------

        /// <summary>
        /// 算一次「正好 playerCellHeight 格高」的缩放，**写进 Transform 就结束**。
        /// 之后随便拖 Scale，运行时也不会再被改（除非勾上 Auto Fit Scale To Cell）。
        /// </summary>
        [ContextMenu("① 按格子高度校准一次缩放（之后完全手动）")]
        private void FitScaleOnce()
        {
            float cellUnit;
            if (!TryGetCellUnit(out cellUnit))
            {
                Debug.LogWarning("[StepPlayer] 算不出格子尺寸。先确认 GridLevel 的 roomSprite / manualSize 配好了。", this);
                return;
            }

            float spriteH = GetSpriteHeight();
            if (spriteH <= 0.0001f)
            {
                Debug.LogWarning("[StepPlayer] SpriteRenderer 上没有 sprite，量不出高度。", this);
                return;
            }

            float fit = cellUnit * Mathf.Clamp(playerCellHeight, 0.1f, 5f) / spriteH;
            transform.localScale = new Vector3(fit, fit, 1f);

            Debug.Log("[StepPlayer] 已校准成「" + playerCellHeight.ToString("0.##") + " 格高」，Scale = " +
                      fit.ToString("0.0000") + "。\n之后可以直接拖 Scale 微调，运行时代码不会再改它。", this);

#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(this);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
#endif
        }

        /// <summary>只是把「现在占几格」打印到 Console，方便对照。</summary>
        [ContextMenu("② 打印现在占几格")]
        private void LogCellHeight()
        {
            float cellUnit;
            if (!TryGetCellUnit(out cellUnit))
            {
                Debug.LogWarning("[StepPlayer] 算不出格子尺寸。", this);
                return;
            }

            float spriteH = GetSpriteHeight();
            float scaleY = Mathf.Abs(transform.localScale.y);
            float worldH = spriteH * scaleY;

            Debug.Log("[StepPlayer] sprite 高 " + spriteH.ToString("0.###") +
                      " × Scale " + scaleY.ToString("0.####") +
                      " = 世界高度 " + worldH.ToString("0.####") +
                      "；一格 " + cellUnit.ToString("0.####") +
                      " → 现在占 " + (worldH / cellUnit).ToString("0.00") + " 格。", this);
        }

        /// <summary>
        /// 把「哪些格子被碰撞体挡住」画成一张字符地图打到 Console。
        ///
        /// 往关卡里加墙 / 障碍物的时候用它验收：改完墙的位置点一下这个菜单，
        /// 立刻能看到挡了哪几格、有没有挡多、出生格和出口格还在不在。
        /// 编辑模式（没按 Play）也能用。
        /// </summary>
        [ContextMenu("③ 打印障碍分布（哪些格子走不了）")]
        private void LogObstacleMap()
        {
            if (level == null) level = UnityEngine.Object.FindFirstObjectByType<GridLevel>();
            if (level == null)
            {
                Debug.LogWarning("[StepPlayer] 场景里找不到 GridLevel。", this);
                return;
            }

            int columns, rows;
            Vector2 cell;
            level.ComputeGrid(level.RoomBounds, out columns, out rows, out cell);
            if (columns < 1 || rows < 1 || cell.x <= 0.0001f || cell.y <= 0.0001f)
            {
                Debug.LogWarning("[StepPlayer] 房间尺寸算不出来，先检查 GridLevel 的背景 / 手工范围。", this);
                return;
            }

            Bounds room = level.RoomBounds;
            Vector2 origin = new Vector2(room.min.x, room.min.y);
            Vector2 probe = cell * Mathf.Clamp(obstacleShrink, 0.3f, 1f);

            Physics2D.SyncTransforms();

            var sb = new System.Text.StringBuilder();
            sb.Append("[StepPlayer] 障碍分布（").Append(columns).Append(" 列 × ").Append(rows).Append(" 行，单格 ")
              .Append(cell.x.ToString("0.###")).Append(" × ").Append(cell.y.ToString("0.###")).Append("）\n");
            sb.Append("  # = 走不了（压着碰撞体）    D = 走不了（被关着的电力门挡住）\n");
            sb.Append("  . = 可以走    S = 出生格    E = 出口格    X = 出生/出口被挡住了\n");
            sb.Append("  （D 只有按 Play 之后才会出现，编辑模式查不到装置占格）\n");

            int blockedCount = 0;

            for (int y = rows - 1; y >= 0; y--)
            {
                sb.Append("  ").Append(y.ToString().PadLeft(2)).Append(" ");

                for (int x = 0; x < columns; x++)
                {
                    Vector2Int coord = new Vector2Int(x, y);
                    Vector2 center = origin + new Vector2((x + 0.5f) * cell.x, (y + 0.5f) * cell.y);

                    bool blocked = false;
                    Collider2D[] hits = Physics2D.OverlapBoxAll(center, probe, 0f, obstacleLayers);
                    for (int i = 0; i < hits.Length; i++)
                    {
                        Collider2D hit = hits[i];
                        if (hit == null) continue;
                        if (hit.isTrigger) continue;
                        if (hit.GetComponentInParent<StepPlayer>() != null) continue;
                        if (hit.GetComponentInParent<PowerDoor>() != null) continue;

                        blocked = true;
                        break;
                    }

                    bool doorBlocked = false;
                    if (!blocked && level.IsBuilt)
                    {
                        CircuitDevice covering = level.GetDeviceCovering(coord);
                        doorBlocked = covering != null && covering.BlocksMovementAt(coord);
                    }

                    if (blocked || doorBlocked) blockedCount++;

                    if (level.SpawnCell == coord) sb.Append(blocked || doorBlocked ? 'X' : 'S');
                    else if (level.ExitCell == coord) sb.Append(blocked || doorBlocked ? 'X' : 'E');
                    else if (blocked) sb.Append('#');
                    else if (doorBlocked) sb.Append('D');
                    else sb.Append('.');
                }

                sb.Append('\n');
            }

            sb.Append("     ");
            for (int x = 0; x < columns; x++) sb.Append((char)('0' + (x % 10)));
            sb.Append("   ← 列号\n");
            sb.Append("  被挡住 ").Append(blockedCount).Append(" / ").Append(columns * rows).Append(" 格。\n");
            sb.Append("  只想挡最外一圈却挡进来好几行 → 把墙的厚度调薄，");
            sb.Append("或者把 Obstacle Shrink 调小（0.8 之类）再点一次看效果。");

            Debug.Log(sb.ToString(), this);
        }

        /// <summary>
        /// 电力门专项体检。按「2 格常规碰撞 + 1 格特殊碰撞」的结构逐格核对：
        /// 每一格是常规还是特殊、现在挡不挡、有没有碰撞体压在上面。
        /// 按 Play 之后点最准（编辑模式装置还没登记格子）。
        /// </summary>
        [ContextMenu("④ 诊断电力门（为什么穿过去了）")]
        private void DiagnosePowerDoors()
        {
            if (level == null) level = UnityEngine.Object.FindFirstObjectByType<GridLevel>();
            if (level == null)
            {
                Debug.LogWarning("[StepPlayer] 场景里找不到 GridLevel。", this);
                return;
            }

            PowerDoor[] doors = UnityEngine.Object.FindObjectsByType<PowerDoor>(FindObjectsSortMode.None);
            if (doors == null || doors.Length == 0)
            {
                Debug.LogWarning("[StepPlayer] 场景里没有 PowerDoor。", this);
                return;
            }

            Physics2D.SyncTransforms();

            var sb = new System.Text.StringBuilder();
            sb.Append("[StepPlayer] 电力门体检（共 ").Append(doors.Length).Append(" 扇）\n");
            sb.Append("网格：").Append(level.Columns).Append(" 列 x ").Append(level.Rows).Append(" 行，单格 ")
              .Append(level.CellSize.x.ToString("0.####")).Append(" x ").Append(level.CellSize.y.ToString("0.####"))
              .Append("，左下角 ").Append(level.Origin.ToString("0.####")).Append('\n');
            sb.Append("主角当前格：")
              .Append(Application.isPlaying ? CurrentCell.ToString() : "（没按 Play，算不出来）")
              .Append('\n');

            for (int d = 0; d < doors.Length; d++)
            {
                PowerDoor door = doors[d];
                if (door == null) continue;

                sb.Append("\n== ").Append(door.name)
                  .Append("  世界坐标 ").Append(door.transform.position.ToString("0.####")).Append('\n');
                sb.Append("  锚点格 ").Append(door.Cell)
                  .Append("，字段方向 ").Append(door.doorAxis)
                  .Append("，实际走向 ").Append(door.AlongAxis)
                  .Append("，doorLength ").Append(door.doorLength)
                  .Append("，flip ").Append(door.flip).Append('\n');

                IReadOnlyList<Vector2Int> cells = door.OccupiedCells;
                sb.Append("  占的格子：");
                for (int i = 0; i < cells.Count; i++)
                {
                    sb.Append(cells[i]);
                    if (i != cells.Count - 1) sb.Append(" / ");
                }
                sb.Append('\n');

                sb.Append("  继电器通电 = ").Append(door.IsPowered)
                  .Append("（特殊碰撞格现在").Append(door.IsOpenNow ? "放开，能穿过" : "挡着").Append("）")
                  .Append("，blockWhenUnpowered = ").Append(door.blockWhenUnpowered).Append('\n');

                door.RefreshDoorColliders();
                Collider2D[] own = door.GetComponentsInChildren<Collider2D>(true);

                sb.Append("  你自己摆的碰撞体（共 ").Append(own.Length).Append(" 个，脚本只读）：\n");
                if (own.Length == 0)
                {
                    sb.Append("    （一个都没有 —— 这扇门现在谁都不挡）\n");
                }
                else
                {
                    for (int k = 0; k < own.Length; k++)
                    {
                        Collider2D c = own[k];
                        if (c == null) continue;
                        Vector2Int at = level.WorldToCell(c.bounds.center);
                        sb.Append("    - ").Append(c.name)
                          .Append("  enabled=").Append(c.enabled)
                          .Append("  中心 ").Append(((Vector2)c.bounds.center).ToString("0.####"))
                          .Append("  压在格 ").Append(at)
                          .Append(door.IsSpecialCell(at)
                              ? "  <- 特殊碰撞（未通电挡，通电放开）"
                              : "  <- 常规碰撞（永远挡）")
                          .Append('\n');
                    }
                }

                // 逐格核对
                for (int i = 0; i < cells.Count; i++)
                {
                    Vector2Int cell = cells[i];
                    bool has = door.HasColliderOnCell(cell);
                    bool isSpecial = door.IsSpecialCell(cell);
                    bool blocked = door.BlocksMovementAt(cell);

                    sb.Append("    ").Append(cell)
                      .Append("  碰撞体=").Append(has ? "有" : "无")
                      .Append(isSpecial ? "（特殊）" : "（常规）")
                      .Append("  -> 现在").Append(blocked ? "挡住" : "能走过去");

                    if (!has) sb.Append("   <-- 这格没摆碰撞体，所以不挡");
                    sb.Append('\n');
                }

                // 结论
                if (own.Length == 0)
                {
                    sb.Append("  !! 结论：门身上一个碰撞体都没有，所以它谁都不挡。\n");
                }
                else if (!door.blockWhenUnpowered)
                {
                    sb.Append("  !! 结论：blockWhenUnpowered 没勾，特殊碰撞格任何时候都不挡。\n");
                }
                else
                {
                    sb.Append("  OK 结论：现在").Append(door.IsOpenNow ? "通电，特殊碰撞格放开。" : "没电，特殊碰撞格挡着。")
                      .Append("（只挡有碰撞体的格子，旁边格子不受影响）\n");
                }
            }

            Debug.Log(sb.ToString(), this);
        }

        /// <summary>
        /// 确认出生格真的站得下。如果预先设的格子被墙/障碍占了，
        /// 就在网格里找一个离它最近、又确实能站的位置，
        /// 免得一开局主角卡在墙里不能动。
        /// </summary>
        private void ResolveSpawnCell()
        {
            if (level == null || !level.IsBuilt) return;

            if (CanStandAt(level, SpawnCell))
                return;

            var candidates = new List<GridCell>(level.AllCells);
            Vector2Int wanted = SpawnCell;
            Vector2 origin = level.CellCenter(wanted);
            candidates.Sort((a, b) =>
            {
                float da = (level.CellCenter(a.Coord) - origin).sqrMagnitude;
                float db = (level.CellCenter(b.Coord) - origin).sqrMagnitude;
                return da.CompareTo(db);
            });

            for (int i = 0; i < candidates.Count; i++)
            {
                GridCell c = candidates[i];
                if (!CanStandAt(level, c.Coord)) continue;

                Debug.LogWarning(
                    "[StepPlayer] 出生格 " + wanted + " 站不下（被墙或障碍挡住），" +
                    "已自动改用最近的空格 " + c.Coord + "。", this);
                SpawnCell = c.Coord;
                return;
            }

            Debug.LogError("[StepPlayer] 整张网格都找不到能站的地方，请检查房间设置。", this);
        }

        /// <summary>
        /// 该格能不能站人（**不会动主角的位置**）。
        ///
        /// 以前这里会「先把角色瞬移到目标格、查完物理重叠再瞬移回来」，
        /// 有两个毛病，现在都去掉了：
        ///   1) 那是真的在挪角色。找落脚点时连续试几个格子，一帧里把角色
        ///      来回丢好几次 —— 画面上的表现就是「抽搐 / 瞬移到旁边格子」。
        ///   2) 查的时候 transform 已经在目标格上了，位移差恒为 0，
        ///      IsBlockedPhysically 会直接返回「没挡住」，等于什么都没查。
        /// </summary>
        public bool CanStandAt(GridLevel lv, Vector2Int cell)
        {
            if (lv == null || !lv.IsWalkable(cell) || lv.IsObstacle(cell)) return false;

            // 多格装置（电力门）要用覆盖查询，不能只看锚点格
            CircuitDevice device = lv.GetDeviceCovering(cell);
            if (device != null && device.BlocksMovementAt(cell)) return false;

            // 这一格上压着墙 / 障碍物也不行（出生点、读档位置都要过这一关）
            return !IsBlockedAt(lv, cell);
        }

        /// <summary>
        /// 目标格上有没有静态障碍物（墙、箱子、石头……）。
        ///
        /// 判断方式和 GridLevel 算「电线阻挡」完全一样：
        /// 拿目标格的中心 + 单格大小做一个重叠框，看有没有静态碰撞体压在上面。
        ///
        /// 为什么不沿用以前的 BoxCast：
        /// 工程里 `Physics2D.queriesStartInColliders = true`，
        /// 而 BoxCast 的起点就在主角自己的碰撞体里面 —— 于是它第一个命中的
        /// 永远是主角自己。被「有刚体的不算墙」过滤掉之后，循环就结束了，
        /// 后面的墙再也不会被看到。结果就是**碰撞体形同虚设**，主角能直接穿进去。
        ///
        /// 改成重叠查询之后，你往关卡里加多少障碍物都没关系：加一个就挡一个。
        /// </summary>
        public bool IsBlockedPhysically(Vector2Int cell)
        {
            return IsBlockedAt(level, cell);
        }

        private bool IsBlockedAt(GridLevel lv, Vector2Int cell)
        {
            if (lv == null || !lv.IsBuilt) return false;

            Vector2 center = lv.CellCenter(cell);
            Vector2 size = lv.CellSize * Mathf.Clamp(obstacleShrink, 0.3f, 1f);

            Collider2D[] hits = Physics2D.OverlapBoxAll(center, size, 0f, obstacleLayers);
            for (int i = 0; i < hits.Length; i++)
            {
                Collider2D hit = hits[i];
                if (hit == null) continue;

                // 碰撞体就是碰撞体，一律算墙 —— 不管它挂在墙、继电器、电源、还是随便哪个物体上。
                //
                // 只有两种例外：
                //   1) 勾了 Is Trigger 的碰撞体不挡人（Unity 的标准语义）。
                //      不想让某个碰撞体挡人，就在它 Inspector 里勾上 Trigger —— 你自己决定，脚本不碰。
                //   2) 电力门：它身上挂的碰撞体是"标记挡哪几格"用的，
                //      挡不挡由继电器决定（BlocksMovementAt 按格子算）。
                //      不排除它的话，门通电也过不去 —— 除非脚本去关碰撞体，而那是你不允许的。
                if (hit.isTrigger) continue;

                if (hit.GetComponentInParent<StepPlayer>() != null) continue;

                if (hit.GetComponentInParent<PowerDoor>() != null) continue;

                return true;
            }

            return false;
        }

        /// <summary>当前 sprite 在世界里有多高。量不出来返回 0（调用方据此决定别动缩放）。</summary>
        private float GetSpriteHeight()
        {
            SpriteRenderer sr = GetSpriteRenderer();
            if (sr != null && sr.sprite != null)
                return sr.sprite.bounds.size.y;

            return 0f;
        }

        private SpriteRenderer GetSpriteRenderer()
        {
            // 缓存一份：LateUpdate 每帧都要用，别每帧去翻层级
            if (spriteRenderer == null) spriteRenderer = GetComponentInChildren<SpriteRenderer>();
            return spriteRenderer;
        }

        /// <summary>
        /// 把一个格子中心换算成主角 transform 应该放的位置。
        ///
        /// 这里**只看 sprite**，不看碰撞体 —— 以前用碰撞体的局部偏移来算，
        /// 那个偏移是「局部单位」，却被当成「世界单位」减到位置上，
        /// 结果换了大贴图之后主角被挪到房间外面去了（看不见）。
        /// </summary>
        public Vector3 PositionForCell(Vector2Int cell)
        {
            Vector2 center = level.CellCenter(cell);
            Vector3 pos = new Vector3(center.x, center.y, transform.position.z);

            if (!centerColliderInCell) return pos;

            SpriteRenderer sr = GetSpriteRenderer();
            if (sr == null || sr.sprite == null) return pos;

            // pivot 可能在脚底(0)、也可能在中心(0.5)。
            // 统一换算成「让 sprite 的视觉中心落在格子中心」，换图 / 改 pivot 都不会跑偏。
            float pivotRatio = sr.sprite.pivot.y / Mathf.Max(1f, sr.sprite.rect.height);
            float worldH = sr.sprite.bounds.size.y * Mathf.Abs(transform.lossyScale.y);

            pos.y += worldH * (0.5f - pivotRatio);
            return pos;
        }

        public void RepositionToCell(Vector2Int cell, bool instant)
        {
            CurrentCell = cell;
            IsMoving = false;
            pendingCell = cell;
            stepTimer = 0f;
            sideInputCooldown = 0f;

            Vector3 pos = PositionForCell(cell);
            transform.position = pos;
            if (body != null) body.position = new Vector2(pos.x, pos.y);
            // Rigidbody 只改 position 时，物理系统要等下一帧才同步；
            // 这里强制同步一下，避免"瞬间传送"后碰撞体还留在原地，
            // 导致 IsBlockedPhysically 的检测结果不对。
            Physics2D.SyncTransforms();

            ApplyFacingToAnimator();

            if (logReposition)
                Debug.Log("[StepPlayer] 第 " + Time.frameCount + " 帧 → 格子 " + cell +
                          "，世界坐标 " + pos.ToString("0.####") + "。", this);
        }

        /// <summary>把当前朝向写进 Animator，速度归零（站着不动）。</summary>
        private void ApplyFacingToAnimator()
        {
            if (animator == null) return;
            animator.SetFloat("Horizontal", FacingX);
            animator.SetFloat("Vertical", FacingY);
            animator.SetFloat("Speed", 0f);
        }

        public void SetFacing(int x, int y)
        {
            FacingX = x;
            FacingY = y;
            if (animator != null && !IsMoving)
            {
                animator.SetFloat("Horizontal", x);
                animator.SetFloat("Vertical", y);
            }
        }

        /// <summary>受伤后闪一下再回到出生点。</summary>
        public void RespawnWithFlicker(Vector2Int cell, float flickerSeconds)
        {
            RepositionToCell(cell, true);
            spawnFlickerActive = true;
            spawnFlickerTimer = Mathf.Max(0.05f, flickerSeconds);
        }

        // ------------------------------------------------------------------
        // 主循环
        // ------------------------------------------------------------------

        private void Update()
        {
            if (level == null || !level.IsBuilt) return;

            if (spawnFlickerActive)
            {
                spawnFlickerTimer -= Time.deltaTime;
                bool visible = Mathf.Repeat(spawnFlickerTimer, 0.14f) > 0.07f;
                SetRenderersEnabled(visible);
                if (spawnFlickerTimer <= 0f)
                {
                    spawnFlickerActive = false;
                    SetRenderersEnabled(true);
                }
            }

            if (IsMoving)
            {
                AdvanceStep();
                return;
            }

            if (sideInputCooldown > 0f) sideInputCooldown -= Time.deltaTime;
            if (!AcceptInput) return;
            if (sideInputCooldown > 0f) return;

            Vector2Int dir;
            if (TryReadDirection(out dir))
                TryStartStep(dir);
        }

        /// <summary>
        /// 兜底：渲染前把主角按回它「逻辑上应该在的格子中心」。
        ///
        /// 走格子的时候不插手（位置由 AdvanceStep 插值）。
        /// 站着不动的时候，万一有别的东西（物理求解器、别的脚本）把 transform 挪了，
        /// 这里在 LateUpdate（渲染之前）把它拉回去 —— 画面上永远不会看到偏移。
        /// </summary>
        private void LateUpdate()
        {
            if (IsMoving) return;
            if (level == null || !level.IsBuilt) return;

            Vector3 want = PositionForCell(CurrentCell);
            if ((transform.position - want).sqrMagnitude <= 0.000001f) return;

            transform.position = want;
            if (body != null) body.position = new Vector2(want.x, want.y);

            if (logReposition)
                Debug.Log("[StepPlayer] 第 " + Time.frameCount + " 帧 位置被外力挪走了，已拉回格子 " +
                          CurrentCell + "。", this);
        }

        private bool TryReadDirection(out Vector2Int dir)
        {
            if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A))
            { dir = Vector2Int.left; return true; }
            if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D))
            { dir = Vector2Int.right; return true; }
            if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W))
            { dir = Vector2Int.up; return true; }
            if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S))
            { dir = Vector2Int.down; return true; }

            dir = Vector2Int.zero;
            return false;
        }

        private void TryStartStep(Vector2Int dir)
        {
            SetFacing(dir.x, dir.y);

            Vector2Int target = CurrentCell + dir;

            // 1) 网格层面：房间外 / 标记为障碍的格子不能走
            if (!level.IsWalkable(target) || level.IsObstacle(target))
                return;

            // 2) 装置层面：未通电的电力门挡路（门可能横跨好几格）
            CircuitDevice blocker = level.GetDeviceCovering(target);
            if (blocker != null && blocker.BlocksMovementAt(target))
                return;

            // 3) 物理层面：主角身体真的塞得进去吗
            if (IsBlockedPhysically(target))
                return;

            BeginStep(target);
        }

        private void BeginStep(Vector2Int target)
        {
            pendingCell = target;
            stepStart = transform.position;
            stepEnd = PositionForCell(target);
            stepTimer = 0f;
            IsMoving = true;

            // 这里**不能**先把 transform 瞬移到终点格。
            // 以前那样做会让主角在"按下的那一帧"已经被画到目的地，
            // 下一帧插值又把它拉回起点 —— 看起来就是目的地出现一个"影子"，
            // 等真正走过去才消失。
            // 位置统一交给 AdvanceStep 插值；物理判定本来就会临时试位，不受影响。

            if (animator != null)
                animator.SetFloat("Speed", 1f);
        }

        private void AdvanceStep()
        {
            float duration = Mathf.Max(0.01f, moveDuration);
            stepTimer += Time.deltaTime;
            float t = Mathf.Clamp01(stepTimer / duration);
            // 起停缓动，走格子看起来不会很生硬
            float eased = t * t * (3f - 2f * t);

            // 逻辑位置其实已经在终点格了（见 BeginStep），这里只做视觉插值
            Vector3 pos = Vector3.Lerp(stepStart, stepEnd, eased);
            transform.position = pos;
            if (body != null) body.position = new Vector2(pos.x, pos.y);

            if (t >= 1f)
            {
                transform.position = stepEnd;
                if (body != null) body.position = new Vector2(stepEnd.x, stepEnd.y);

                CurrentCell = pendingCell;
                IsMoving = false;
                sideInputCooldown = inputLockDuration;

                ApplyFacingToAnimator();

                if (StepCompleted != null) StepCompleted(CurrentCell);

                if (SteppedOnPoweredCell != null && IsCellLethal(CurrentCell))
                    SteppedOnPoweredCell(CurrentCell);
            }
        }

        /// <summary>该格是否带电致命（由 PowerGrid 注入判定）。</summary>
        public Func<Vector2Int, bool> LethalCheck;

        private bool IsCellLethal(Vector2Int cell)
        {
            return LethalCheck != null && LethalCheck(cell);
        }

        // ------------------------------------------------------------------
        // 物理检测
        // ------------------------------------------------------------------
        // IsBlockedPhysically / IsBlockedAt 已经挪到上面「出生格」那一段了，
        // 因为出生点解析和走路判定要共用同一套判断。
        // 这里原来那版是 BoxCast 实现，有个致命问题：
        //   Physics2D.queriesStartInColliders = true，而 BoxCast 的起点就在
        //   主角自己的碰撞体里面 → 第一个命中的永远是主角自己 → 被
        //   「有刚体的不算墙」过滤掉之后循环就结束了 → 墙永远检测不到。
        // 现在统一改成「按格子做 OverlapBox」，见 IsBlockedAt。

        private void SetRenderersEnabled(bool value)
        {
            SpriteRenderer[] renderers = GetComponentsInChildren<SpriteRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
                renderers[i].enabled = value;
        }

        /// <summary>加命 / 扣命。</summary>
        public void SetLives(int value)
        {
            lives = Mathf.Max(0, value);
        }
    }
}
