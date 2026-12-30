using System.Collections.Generic;
using UnityEngine;

namespace CircuitGame
{
    /// <summary>装置类型，方便外部按类型查找。</summary>
    public enum DeviceKind
    {
        PowerSource = 0,
        HorizontalRelay = 1,
        CrossRelay = 2,
        PowerDoor = 3,
        Exit = 4,
        DoorRelay = 5
    }

    /// <summary>
    /// 所有电力装置的基类。挂在场景里的一个 GameObject 上，
    /// 位置需要和某个格子中心对齐（把 GridVisualizer 打开就能看清）。
    ///
    /// 端口模型（关键）：
    ///   canAcceptInput[d] —— 允许电线从 d 方向接进来
    ///   canOutput[d]     —— 允许电线从 d 方向接出去
    /// 真正的电源四向都可以接出；横向继电器只有一个入一个出；
    /// 十字继电器四向都能进出；电力门只能接进不能接出。
    /// </summary>
    [DisallowMultipleComponent]
    [ExecuteAlways]
    public abstract class CircuitDevice : MonoBehaviour
    {
        [Header("网格")]
        [Tooltip("留空则自动找场景里的 GridLevel。")]
        public GridLevel level;

        [Tooltip("勾选后不使用自动吸附的格子，改用下面的手工坐标。")]
        public bool overrideCell;

        [Tooltip("运行时把装置强行吸附到格子中心。默认关 —— 你在场景里摆在哪就停在哪。")]
        public bool snapToCellCenter = false;

        [Tooltip("手工指定的格子坐标（overrideCell 勾选时生效）。")]
        public Vector2Int manualCell;

        [Header("显示")]
        [Tooltip("装置自己的 SpriteRenderer。贴图、颜色、排序全由你在它上面设置，脚本只读这个引用。")]
        public SpriteRenderer spriteRenderer;

        // 装置**不按通电状态改颜色** —— 通没通电看电线（WireStyle 的 Off/On Color）。
        // 排序（Sorting Layer / Order in Layer）也完全由你在 SpriteRenderer 上设置，
        // 脚本一个字都不写。以前这里有 deviceSortingOrder + 占位色块，全删了。

        [Header("端口（顺序固定：上、右、下、左）")]
        public bool[] canAcceptInput = { true, true, true, true };
        public bool[] canOutput = { true, true, true, true };

        private bool powered;
        private bool cellResolved;
        private Vector2Int cell;

        public DeviceKind Kind { get { return GetKind(); } }

        /// <summary>是否本身就是电源（不依赖电线就有电）。</summary>
        public virtual bool IsSource { get { return false; } }

        /// <summary>通电后每走一步推进几格电线（电力门穿门时临时提高）。</summary>
        public virtual int MovePowerStep { get { return 1; } }

        /// <summary>是否阻挡主角通行（关闭的电力门会挡）。</summary>
        public virtual bool BlocksMovement { get { return false; } }

        /// <summary>
        /// 这一格是否被本装置挡住。
        /// 单格装置默认只看锚点格；电力门会重写这个（挡哪几格由它自己的碰撞体决定）。
        /// </summary>
        public virtual bool BlocksMovementAt(Vector2Int at)
        {
            return BlocksMovement && at == Cell;
        }

        private Vector2Int[] occupiedCache;

        /// <summary>
        /// 本装置占用的所有格子（含锚点格）。
        /// 单格装置就是它自己那一格；电力门会重写成 4 格。
        /// </summary>
        public virtual IReadOnlyList<Vector2Int> OccupiedCells
        {
            get
            {
                if (occupiedCache == null) occupiedCache = new Vector2Int[1];
                occupiedCache[0] = Cell;
                return occupiedCache;
            }
        }

        /// <summary>主角踩到该格是否会掉血。</summary>
        public virtual bool IsLethalWhenPowered { get { return true; } }

        /// <summary>
        /// 这个装置最多能接出几条电线。
        /// 电源是 1（只能拉一根线出去），其它装置默认不限制。
        /// </summary>
        public virtual int MaxOutgoingWires { get { return 99; } }

        /// <summary>该装置所在的格子。</summary>
        public Vector2Int Cell
        {
            get
            {
                ResolveCell();
                return cell;
            }
        }

        public virtual bool IsPowered { get { return powered; } }

        /// <summary>
        /// 从本装置接出的电线，最多能占几格（**含装置自己那一格**）。
        /// 0 表示不限。电源会重写这个。
        /// </summary>
        public virtual int WireLengthLimit { get { return 0; } }

        /// <summary>
        /// 电线接到本装置后，还能再往外多接几格。
        /// 继电器会重写这个。
        /// </summary>
        public virtual int WireLengthGrant { get { return 0; } }

        protected abstract DeviceKind GetKind();

        // ------------------------------------------------------------------
        // 生命周期
        // ------------------------------------------------------------------

        protected virtual void Awake()
        {
            if (level == null)
                level = Object.FindFirstObjectByType<GridLevel>();
            if (spriteRenderer == null)
                spriteRenderer = GetComponent<SpriteRenderer>();
            if (spriteRenderer == null)
                spriteRenderer = GetComponentInChildren<SpriteRenderer>();

            ApplyPortDefaults();
            ResolveCell();
        }

        protected virtual void Start()
        {
            RegisterWithLevel();
        }

#if UNITY_EDITOR
        protected virtual void OnValidate()
        {
            EnsurePortArraySizes();

            // 挂了贴图却忘了指到 spriteRenderer 上的话，帮忙自动找一下
            if (spriteRenderer == null)
                spriteRenderer = GetComponent<SpriteRenderer>();
        }
#endif

        private void EnsurePortArraySizes()
        {
            if (canAcceptInput == null || canAcceptInput.Length != 4)
            {
                bool[] old = canAcceptInput;
                canAcceptInput = new bool[4];
                for (int i = 0; i < 4; i++)
                    canAcceptInput[i] = old != null && i < old.Length ? old[i] : false;
            }
            if (canOutput == null || canOutput.Length != 4)
            {
                bool[] old = canOutput;
                canOutput = new bool[4];
                for (int i = 0; i < 4; i++)
                    canOutput[i] = old != null && i < old.Length ? old[i] : false;
            }
        }

        /// <summary>子类在这里写入自己的默认端口配置。</summary>
        protected virtual void ApplyPortDefaults()
        {
            EnsurePortArraySizes();
        }

        // ------------------------------------------------------------------
        // 格子
        // ------------------------------------------------------------------

        public void ResolveCell()
        {
            if (cellResolved) return;
            GridLevel lv = ResolveLevel();
            if (lv == null || !lv.IsBuilt) return;

            cell = overrideCell ? manualCell : lv.WorldToCell(transform.position);
            cellResolved = true;

            // 只在明确要求时才吸附到格子中心。
            // 默认不吸附 —— 你在场景里摆在哪，运行时就在哪。
            if (snapToCellCenter)
                transform.position = lv.CellCenter3(cell);
        }

        /// <summary>让格子坐标下次访问时重新从当前位置算一遍（不移动物体）。</summary>
        public void InvalidateCell()
        {
            cellResolved = false;
        }

        /// <summary>格子坐标变化后调用。</summary>
        public void RefreshCell()
        {
            GridLevel lv = ResolveLevel();
            if (lv == null) return;
            UnregisterFromLevel();
            if (lv.IsBuilt)
                cell = overrideCell ? manualCell : lv.WorldToCell(transform.position);
            cellResolved = true;
            transform.position = lv.CellCenter3(cell);
            RegisterWithLevel();
        }

        public GridLevel ResolveLevel()
        {
            if (level == null)
                level = Object.FindFirstObjectByType<GridLevel>();
            return level;
        }

        /// <summary>让格子中心对齐到该装置所在格。</summary>
        public void SnapToGrid()
        {
            GridLevel lv = ResolveLevel();
            if (lv == null) return;
            cell = overrideCell ? manualCell : lv.WorldToCell(transform.position);
            cellResolved = true;
            transform.position = lv.CellCenter3(cell);
        }

        /// <summary>把装置朝某个方向推一格（编辑器里微调位置很方便）。</summary>
        public void NudgeCell(int dx, int dy)
        {
            GridLevel lv = ResolveLevel();
            if (lv == null) return;

            ResolveCell();
            Vector2Int next = cell + new Vector2Int(dx, dy);
            next = new Vector2Int(
                Mathf.Clamp(next.x, 0, Mathf.Max(0, lv.Columns - 1)),
                Mathf.Clamp(next.y, 0, Mathf.Max(0, lv.Rows - 1)));

            manualCell = next;
            overrideCell = true;
            RefreshCell();
        }

        [ContextMenu("对齐到最近的格子中心")]
        private void ContextSnapToGrid()
        {
            overrideCell = false;
            cellResolved = false;
            SnapToGrid();
            Debug.Log("[" + name + "] 已对齐到格子 " + Cell, this);
        }

        [ContextMenu("上移一格")]
        private void ContextNudgeUp() { NudgeCell(0, 1); }
        [ContextMenu("下移一格")]
        private void ContextNudgeDown() { NudgeCell(0, -1); }
        [ContextMenu("左移一格")]
        private void ContextNudgeLeft() { NudgeCell(-1, 0); }
        [ContextMenu("右移一格")]
        private void ContextNudgeRight() { NudgeCell(1, 0); }

        // ------------------------------------------------------------------
        // 端口查询
        // ------------------------------------------------------------------

        /// <summary>
        /// 这个装置能不能接电线。
        /// 电力门完全不参与接线，直接重写成 false ——
        /// 这样它连"四个方向的端口数组"都不用去配置。
        /// </summary>
        public virtual bool CanWire { get { return true; } }

        /// <summary>电线能不能从这个装置的 dir 方向接出去。</summary>
        public bool CanOutputTo(Direction dir)
        {
            if (!CanWire) return false;
            EnsurePortArraySizes();
            return canOutput[(int)dir];
        }

        /// <summary>电线能不能从这个装置的 dir 方向接进来。</summary>
        public bool CanAcceptFrom(Direction dir)
        {
            if (!CanWire) return false;
            EnsurePortArraySizes();
            return canAcceptInput[(int)dir];
        }

        /// <summary>是否有任意方向可以接出（用于判断能不能起手拖线）。</summary>
        public bool HasAnyOutput()
        {
            if (!CanWire) return false;
            EnsurePortArraySizes();
            for (int i = 0; i < 4; i++)
                if (canOutput[i]) return true;
            return false;
        }

        // ------------------------------------------------------------------
        // 通电
        // ------------------------------------------------------------------

        public void SetPowered(bool value)
        {
            if (powered == value) return;
            powered = value;
            OnPowerChanged(value);
        }

        protected virtual void OnPowerChanged(bool value) { }

        // ------------------------------------------------------------------
        // 登记 / 表现
        // ------------------------------------------------------------------

        private void RegisterWithLevel()
        {
            GridLevel lv = ResolveLevel();
            if (lv == null || !lv.IsBuilt) return;

            lv.RegisterDevice(this);
            lv.RegisterFootprint(this, OccupiedCells);
        }

        private void UnregisterFromLevel()
        {
            GridLevel lv = ResolveLevel();
            if (lv != null && lv.IsBuilt)
                lv.UnregisterDevice(this);
        }

        // ------------------------------------------------------------------
        // 编辑器辅助
        // ------------------------------------------------------------------

        /// <summary>重新开始一局时调用。</summary>
        public virtual void ResetDevice()
        {
            SetPowered(false);
        }
    }
}
