using System.Collections.Generic;
using UnityEngine;

namespace CircuitGame
{
    /// <summary>
    /// 电力门。**不能接电线**，它的开关完全由绑定的 <see cref="DoorRelay"/> 决定。
    ///
    /// 结构（横着或竖着连放 3 格）：
    /// - 两侧 2 格 = **常规碰撞**，永远挡人，跟通电状态无关；
    /// - 中间 1 格 = **特殊碰撞**，未通电时挡人，绑定的继电器一通电这一格就放开。
    ///
    /// **挡哪几格，完全由你自己摆的碰撞体决定**：一个碰撞体算一格（看它的中心落在哪一格）。
    /// 脚本只读取碰撞体在哪儿，用来知道该挡哪几格；
    /// **绝不改 enabled、不挪位置、不改大小、不新建、不删除。**
    ///
    /// 特殊碰撞 = 你摆的所有碰撞体沿门走向的**正中间那一格**，不需要任何额外配置。
    /// 只摆一个碰撞体时，它就是中间那格。
    /// </summary>
    public class PowerDoor : CircuitDevice
    {
        [Header("尺寸 / 朝向")]
        [Tooltip("门的朝向。横向 = 沿左右铺开，纵向 = 沿上下铺开。")]
        public RelayAxis doorAxis = RelayAxis.Horizontal;

        [Tooltip("门一共占几格。默认 3 格（2 格常规碰撞 + 1 格特殊碰撞）。")]
        [Range(1, 8)]
        public int doorLength = 3;

        [Tooltip("勾上后门朝反方向铺开（横向朝左、纵向朝下）。")]
        public bool flip = false;

        [Header("挡路")]
        [Tooltip("未通电时，特殊碰撞格（正中间那个碰撞体所在的格子）是否挡人。\n" +
                 "关掉 = 中间那格永远不挡；两侧常规碰撞照旧永远挡。")]
        public bool blockWhenUnpowered = true;

        [Header("贴图：关 / 开")]
        [Tooltip("没通电时用的贴图（门关）。")]
        public Sprite closedSprite;

        [Tooltip("通电后用的贴图（门开）。")]
        public Sprite openSprite;

        [Header("绑定的继电器")]
        [Tooltip("这扇门由哪个继电器控制。这个继电器通电，门就打开。")]
        public DoorRelay linkedRelay;

        [Header("穿门奖励")]
        [Tooltip("通电后穿过门这一步额外推进的通电格数（用户需求：+2）。")]
        public int passBonusSteps = 2;

        private readonly List<Vector2Int> occupied = new List<Vector2Int>();
        private readonly List<Collider2D> doorColliders = new List<Collider2D>();
        private readonly List<Vector2Int> doorColliderCells = new List<Vector2Int>();
        private bool collidersCached;

        // 从「碰撞体的实际排布」反推出来的门走向（带正负号）。
        // 你把门旋转 90° 之后不用改任何字段，脚本自己就跟着转。
        private Vector2Int alongAxis = new Vector2Int(1, 0);
        private bool alongAxisValid;

        protected override DeviceKind GetKind() { return DeviceKind.PowerDoor; }

        // ------------------------------------------------------------------
        // 通电：完全看绑定的继电器
        // ------------------------------------------------------------------

        /// <summary>
        /// 把继电器状态同步成门自己的真实通电状态。
        ///
        /// 以前这里直接重写 IsPowered 去读继电器，结果门内部的 powered 一直是 false，
        /// 任何按"装置是否带电"来判断的地方（Gizmo、体检、后续逻辑）都认为门没电。
        /// 现在改成**真的调用 SetPowered**，门就是一台"通电的电器"了。
        /// </summary>
        public void SyncPowerFromRelay()
        {
            bool want = linkedRelay != null && linkedRelay.IsPowered;
            if (IsPowered != want) SetPowered(want);
        }

        /// <summary>现在能不能通过。</summary>
        public bool IsOpenNow { get { return IsPowered; } }

        /// <summary>电力门完全不接电线（没有输入、也没有输出）。</summary>
        public override bool CanWire { get { return false; } }

        /// <summary>门是让人穿过去的，通电也不会掉血。</summary>
        public override bool IsLethalWhenPowered { get { return false; } }

        /// <summary>主角穿过门时，这一步总共推进几格。</summary>
        public int PowerStepWhenPassed
        {
            get { return 1 + Mathf.Max(0, passBonusSteps); }
        }

        protected override void OnPowerChanged(bool value)
        {
            base.OnPowerChanged(value);
            SwapSprite(value);
        }

        private void Update()
        {
            // 每帧对一次账：继电器可能被别的逻辑改过，这里保证一定一致
            SyncPowerFromRelay();
        }

        private void SwapSprite(bool open)
        {
            if (spriteRenderer == null) return;

            Sprite wanted = open ? openSprite : closedSprite;
            if (wanted == null) return;   // 没配就保持原来的

            if (spriteRenderer.sprite != wanted)
                spriteRenderer.sprite = wanted;
        }

        // ------------------------------------------------------------------
        // 尺寸 / 占格
        // ------------------------------------------------------------------

        /// <summary>沿门朝向每前进一格的方向（Inspector 里的 doorAxis / flip 决定，兜底用）。</summary>
        public Vector2Int AxisStep
        {
            get
            {
                Vector2Int d = doorAxis == RelayAxis.Vertical
                    ? new Vector2Int(0, 1)
                    : new Vector2Int(1, 0);
                return flip ? new Vector2Int(-d.x, -d.y) : d;
            }
        }

        /// <summary>
        /// 门实际的走向（带正负号）。
        ///
        /// 优先用**你摆的碰撞体的排布**反推：横向排开就是 (1,0)/(-1,0)，纵向排开就是 (0,1)/(0,-1)。
        /// 所以你把门绕 Z 轴旋转 90° 之后，什么都不用改，走向会自己变成纵向。
        /// 没有碰撞体（或只有一个）时才退回 <see cref="AxisStep"/>。
        /// </summary>
        public Vector2Int AlongAxis
        {
            get { return alongAxisValid ? alongAxis : AxisStep; }
        }

        public override IReadOnlyList<Vector2Int> OccupiedCells
        {
            get
            {
                if (!collidersCached) RefreshDoorColliders();

                occupied.Clear();
                Vector2Int step = AlongAxis;
                Vector2Int start = Cell;
                int len = Mathf.Max(1, doorLength);
                for (int i = 0; i < len; i++)
                    occupied.Add(start + step * i);

                // 再把你摆的碰撞体所在的格子并进来。
                //
                // 为什么必须加：主角能不能进一格，是先问 GetDeviceCovering(格) 拿到装置、
                // 再调 BlocksMovementAt(格)。GetDeviceCovering 只认「锚点格 + 占格」。
                // 如果你的碰撞体摆在锚点格左边（比如门物体在中间、两侧各一个碰撞体），
                // 那几格就不在占格里 —— 装置查询直接返回 null，碰撞体再对也没人问它。
                for (int i = 0; i < doorColliderCells.Count; i++)
                {
                    Vector2Int c = doorColliderCells[i];
                    if (!occupied.Contains(c)) occupied.Add(c);
                }

                return occupied;
            }
        }

        public Vector2Int CellAt(int index)
        {
            return Cell + AxisStep * index;
        }

        public override bool BlocksMovement
        {
            get { return blockWhenUnpowered && !IsOpenNow; }
        }

        // ------------------------------------------------------------------
        // 碰撞体：**只读**。挡哪几格 = 你的碰撞体摆在哪几格
        // ------------------------------------------------------------------

        /// <summary>
        /// 把门身上（含子物体）的碰撞体读一份引用出来，并按门的走向从前往后排序。
        ///
        /// **只读**：不改 enabled、不挪位置、不改大小、不新建、不删除。
        ///
        /// 排序只影响诊断打印的顺序；真正判断"哪一格是特殊碰撞"看的是
        /// <see cref="IsSpecialCell"/>：所有碰撞体格沿门走向的**正中间那一格**。
        /// </summary>
        public void RefreshDoorColliders()
        {
            doorColliders.Clear();
            doorColliderCells.Clear();
            collidersCached = false;
            alongAxisValid = false;

            Collider2D[] found = GetComponentsInChildren<Collider2D>(true);
            if (found == null || found.Length == 0)
            {
                collidersCached = true;   // 确实一个都没有，不用再找
                return;
            }

            Physics2D.SyncTransforms();

            var list = new List<Collider2D>(found.Length);
            for (int i = 0; i < found.Length; i++)
            {
                if (found[i] != null) list.Add(found[i]);
            }

            Vector2 axis = AxisStep;
            list.Sort((a, b) =>
            {
                float ta = Vector2.Dot(a.bounds.center, axis);
                float tb = Vector2.Dot(b.bounds.center, axis);
                return ta.CompareTo(tb);
            });

            GridLevel lv = ResolveLevel();
            if (lv == null || !lv.IsBuilt) return;   // 网格还没建好，这次不缓存，下次查询再试

            for (int i = 0; i < list.Count; i++)
            {
                doorColliders.Add(list[i]);
                doorColliderCells.Add(lv.WorldToCell(list[i].bounds.center));
            }

            ComputeAlongAxis();
            collidersCached = true;
        }

        /// <summary>
        /// 从碰撞体的实际排布反推门的走向（带正负号）。
        ///
        /// 你绕 Z 轴把门旋转 90° 之后，碰撞体在格子里就从"横向排开"变成"纵向排开"，
        /// 这里跟着变 —— 所以旋转之后**不需要改 doorAxis / flip**。
        ///
        /// 正负号按"碰撞体整体在锚点格的哪一侧"来定：
        /// 门物体摆在最上面那格时，走向就是 (0,-1)，占格会往下铺。
        /// </summary>
        private void ComputeAlongAxis()
        {
            alongAxisValid = false;

            if (doorColliderCells.Count == 0) return;

            int minX = int.MaxValue, maxX = int.MinValue;
            int minY = int.MaxValue, maxY = int.MinValue;

            for (int i = 0; i < doorColliderCells.Count; i++)
            {
                Vector2Int c = doorColliderCells[i];
                if (c.x < minX) minX = c.x;
                if (c.x > maxX) maxX = c.x;
                if (c.y < minY) minY = c.y;
                if (c.y > maxY) maxY = c.y;
            }

            int spanX = maxX - minX;
            int spanY = maxY - minY;

            // 只有一个碰撞体（或全压在同一格）：没有排布信息，用 doorAxis 兜底
            if (spanX == 0 && spanY == 0) return;

            bool horizontal;
            if (spanX == spanY) horizontal = doorAxis == RelayAxis.Horizontal;   // 斜着排的，按字段来
            else horizontal = spanX > spanY;

            Vector2Int anchor = Cell;
            int sum = 0;
            for (int i = 0; i < doorColliderCells.Count; i++)
            {
                Vector2Int c = doorColliderCells[i];
                sum += horizontal ? c.x - anchor.x : c.y - anchor.y;
            }

            int sign = sum < 0 ? -1 : 1;
            alongAxis = horizontal ? new Vector2Int(sign, 0) : new Vector2Int(0, sign);
            alongAxisValid = true;
        }

        /// <summary>
        /// 这一格上有没有你自己摆的门的碰撞体。
        /// 一个碰撞体算一格（只看它的中心落在哪一格），所以一个碰撞体只会挡住它自己那一格。
        /// </summary>
        public bool HasColliderOnCell(Vector2Int at)
        {
            if (!collidersCached) RefreshDoorColliders();

            for (int i = 0; i < doorColliderCells.Count; i++)
            {
                if (doorColliderCells[i] == at) return true;
            }
            return false;
        }

        /// <summary>
        /// 这一格是不是「特殊碰撞格」—— 你摆的所有碰撞体沿门走向的**正中间那一格**。
        ///
        /// 例：碰撞体在 (2,6) 和 (4,6) → 中间是 (3,6)，那两个都是常规碰撞（永远挡）；
        /// 碰撞体在 (2,6)/(3,6)/(4,6) → 中间是 (3,6)，那一格跟继电器走；
        /// 只摆 1 个 → 它自己就是中间那格。
        ///
        /// 为什么不用「排序后第 Count/2 个」：你只摆 2 个时，中间那格往往还是空的，
        /// 按个数取会随便挑一个当特殊，于是另一个看着就"不挡"了。
        /// </summary>
        public bool IsSpecialCell(Vector2Int at)
        {
            if (!collidersCached) RefreshDoorColliders();
            if (doorColliderCells.Count == 0) return false;

            // 用碰撞体反推出来的实际走向，不用 doorAxis ——
            // 你把门旋转 90° 之后 doorAxis 还是旧值，照它算会挑错格（以前就是挑到最下面那格）。
            Vector2Int axis = AlongAxis;
            Vector2Int perp = new Vector2Int(axis.y, axis.x);

            int perp0 = doorColliderCells[0].x * perp.x + doorColliderCells[0].y * perp.y;
            int min = int.MaxValue;
            int max = int.MinValue;

            for (int i = 0; i < doorColliderCells.Count; i++)
            {
                Vector2Int c = doorColliderCells[i];
                int t = c.x * axis.x + c.y * axis.y;
                if (t < min) min = t;
                if (t > max) max = t;
            }

            int mid = (min + max) / 2;

            Vector2Int special = new Vector2Int(
                axis.x * mid + perp.x * perp0,
                axis.y * mid + perp.y * perp0);

            return at == special;
        }

        /// <summary>
        /// 这一格挡不挡人。
        ///
        /// - 没摆碰撞体的格子 → **不挡**（挡哪几格完全由你摆的碰撞体决定，不会牵连旁边的格子）；
        /// - 常规碰撞（两侧）→ 永远挡；
        /// - 特殊碰撞（正中间）→ 未通电挡，继电器通电后放开。
        /// </summary>
        public override bool BlocksMovementAt(Vector2Int at)
        {
            if (!HasColliderOnCell(at)) return false;
            if (!IsSpecialCell(at)) return true;
            if (!blockWhenUnpowered) return false;
            return !IsOpenNow;
        }

        // ------------------------------------------------------------------
        // 外观：只换贴图。绝不新建物体、绝不挪位置、绝不改缩放
        // ------------------------------------------------------------------

        protected override void Start()
        {
            // 先读一遍你的碰撞体，这样下面注册占格时能把碰撞体所在的格子一起登记上
            RefreshDoorColliders();

            base.Start();
            SyncPowerFromRelay();
            SwapSprite(IsPowered);
        }

        // ------------------------------------------------------------------
        // 编辑器
        // ------------------------------------------------------------------

#if UNITY_EDITOR
        protected override void OnValidate()
        {
            base.OnValidate();

            doorLength = Mathf.Max(1, doorLength);

            if (!Application.isPlaying)
            {

                // 你可能刚在场景里挪了门 —— 让格子坐标重算（不移动物体）
                InvalidateCell();
            }
        }
#endif

        [ContextMenu("旋转 90°（横向 / 纵向）")]
        public void ToggleAxis()
        {
            doorAxis = doorAxis == RelayAxis.Horizontal ? RelayAxis.Vertical : RelayAxis.Horizontal;
            RefreshDoorColliders();
            SwapSprite(IsPowered);
        }

        [ContextMenu("刷新贴图 / 重新读一遍碰撞体")]
        public void RebuildDoor()
        {
            RefreshDoorColliders();
            SwapSprite(IsPowered);
        }

        [ContextMenu("自动绑定最近的专用继电器")]
        public void AutoBindRelay()
        {
            DoorRelay[] relays = Object.FindObjectsByType<DoorRelay>(FindObjectsSortMode.None);

            DoorRelay best = null;
            float bestDist = float.MaxValue;

            for (int i = 0; i < relays.Length; i++)
            {
                DoorRelay r = relays[i];
                if (r == null) continue;

                float d = (r.transform.position - transform.position).sqrMagnitude;
                if (d < bestDist)
                {
                    bestDist = d;
                    best = r;
                }
            }

            linkedRelay = best;
            Debug.Log(best != null
                ? "[" + name + "] 已绑定继电器：" + best.name
                : "[" + name + "] 场景里没有专用继电器（DoorRelay）。");
        }
    }
}
