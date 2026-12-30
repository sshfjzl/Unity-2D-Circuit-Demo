using UnityEngine;

namespace CircuitGame
{
    /// <summary>
    /// 继电器。它是一根"只沿一个轴导通的导线"：
    ///
    /// - **横向继电器**：左右两头都是接口。
    ///   电线从左边接进来、就从右边送出去；从右边接进来、就从左边送出去。
    ///   但**完全不能从上/下接入或接出**。
    /// - **纵向继电器**：上下两头都是接口，左右不行。
    ///
    /// 换轴用右键菜单「旋转 90°」，贴图会自动跟着转。
    /// 因为没有"固定进/出侧"，所以不再需要 Flip 之类的东西 ——
    /// 哪边进都行，剩下的那个方向就是出。
    ///
    /// 想四向全通请用 <see cref="CrossRelay"/>。
    /// </summary>
    public class HorizontalRelay : CircuitDevice
    {
        [Header("继电器轴向")]
        [Tooltip("横向 = 左右两头都能接；纵向 = 上下两头都能接。")]
        public RelayAxis axis = RelayAxis.Horizontal;

        [Tooltip("贴图跟着轴向自动旋转 90°。你的美术图是横着画的时候就保持勾选。")]
        public bool rotateSpriteWithAxis = true;

        /// <summary>
        /// 轴向是否已经被明确配置过（玩家转过、或在 Inspector 里改过）。
        ///
        /// 用途：VerticalRelay 需要在"刚创建、还没被配置"时默认成纵向。
        /// 如果只靠 OnValidate 来做，打包之后 OnValidate 不执行，
        /// 运行时创建的 VerticalRelay 就会错误地保持横向。
        /// 所以这里用一个会被序列化的标记，编辑器和构建都走同一套判断。
        /// </summary>
        [HideInInspector] public bool axisConfigured;

        /// <summary>
        /// 最多只接出一条电线。
        /// 这样当两根线分别接在左右两侧时，不会出现"电又沿进来的那根线倒着爬回去"。
        ///
        /// 现在做成了可调字段：如果某一关想让继电器分叉成两路，
        /// 把这个值改成 2 就行（默认 1，行为和以前完全一致）。
        /// </summary>
        [Header("出线数量")]
        [Tooltip("最多能从这个继电器接出几条电线。1 = 只当成「穿过去」用；2 以上 = 允许分叉。")]
        public int maxOutgoingWires = 1;

        public override int MaxOutgoingWires { get { return Mathf.Max(0, maxOutgoingWires); } }

        [Header("接线长度")]
        [Tooltip("电线接到本继电器后，还能再往外多接几格。0 表示不额外增加。")]
        public int wireLengthGrant = 6;

        public override int WireLengthGrant { get { return Mathf.Max(0, wireLengthGrant); } }

        private float appliedSpriteZ;
        private bool spriteRotationApplied;

        public RelayAxis Axis { get { return axis; } }

        /// <summary>这个轴上的两个方向（横向是左右，纵向是上下）。</summary>
        public Direction[] PortSides
        {
            get
            {
                return axis == RelayAxis.Horizontal
                    ? new[] { Direction.Left, Direction.Right }
                    : new[] { Direction.Down, Direction.Up };
            }
        }

        /// <summary>横向 0°、纵向 90°。</summary>
        public float Degrees { get { return axis == RelayAxis.Horizontal ? 0f : 90f; } }

        protected override DeviceKind GetKind() { return DeviceKind.HorizontalRelay; }

        protected override void ApplyPortDefaults()
        {
            base.ApplyPortDefaults();

            // 关键：轴上的两个方向，**既能进也能出**。
            // 既不是"只能左进"，也不是"只能右进"。
            canAcceptInput = new bool[4];
            canOutput = new bool[4];

            Direction[] sides = PortSides;
            for (int i = 0; i < sides.Length; i++)
            {
                canAcceptInput[(int)sides[i]] = true;
                canOutput[(int)sides[i]] = true;
            }
        }

        protected override void Start()
        {
            base.Start();
            ApplySpriteRotation(true);
        }

        /// <summary>
        /// 子类可以在这里给出"没被配置过时的默认轴向"。
        /// 打包后 OnValidate 不执行，所以默认值必须在这里兜住。
        /// </summary>
        protected virtual RelayAxis DefaultAxis { get { return RelayAxis.Horizontal; } }

        protected override void Awake()
        {
            // 必须在 base.Awake() 之前定轴，否则 ApplyPortDefaults 会按错的轴算端口。
            //
            // 判断规则（兼顾老场景迁移）：
            // - 只有 axis 还停在字段默认值 Horizontal 时，才套用子类给的默认轴；
            // - 老场景里被手动转成纵向的 HorizontalRelay，axis 已经是 Vertical，
            //   不会被这里重置。
            if (!axisConfigured)
            {
                if (axis == RelayAxis.Horizontal) axis = DefaultAxis;
                axisConfigured = true;
            }

            base.Awake();
        }

        protected override void OnPowerChanged(bool value)
        {
            ApplyPortDefaults();
        }

#if UNITY_EDITOR
        protected override void OnValidate()
        {
            // 编辑器里改轴也算"已配置"
            if (axis != DefaultAxis) axisConfigured = true;

            base.OnValidate();
            ApplyPortDefaults();
        }
#endif

        private void ApplySpriteRotation(bool force)
        {
            if (!rotateSpriteWithAxis) return;
            if (spriteRenderer == null) return;

            float z = Degrees;
            if (!force && spriteRotationApplied && Mathf.Approximately(appliedSpriteZ, z))
                return;

            Transform t = spriteRenderer.transform;
            Vector3 euler = t.localEulerAngles;
            t.localEulerAngles = new Vector3(euler.x, euler.y, z);
            appliedSpriteZ = z;
            spriteRotationApplied = true;
        }

        /// <summary>旋转 90°：横向 ↔ 纵向。</summary>
        public void ToggleAxis()
        {
            axis = axis == RelayAxis.Horizontal ? RelayAxis.Vertical : RelayAxis.Horizontal;
            axisConfigured = true;   // 明确配置过，之后就不再套用默认轴
            ApplyPortDefaults();
            ApplySpriteRotation(true);
        }

        [ContextMenu("旋转 90°（横向 ↔ 纵向）")]
        private void ContextRotate()
        {
            ToggleAxis();
#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(this);
#endif
        }
    }
}
