using UnityEngine;

namespace CircuitGame
{
    /// <summary>
    /// 十字继电器。四个方向都能接进、也都能接出。
    /// 只要有一路进线把它点亮，它就能同时向其它三个方向送电。
    /// </summary>
    public class CrossRelay : CircuitDevice
    {
        [Header("接线长度")]
        [Tooltip("电线接到本继电器后，还能再往外多接几格。0 表示不额外增加。")]
        public int wireLengthGrant = 6;

        [Header("出线数量")]
        [Tooltip("最多能接出几条电线。默认 99 = 不限；想限制分叉就改小。")]
        public int maxOutgoingWires = 99;

        public override int MaxOutgoingWires { get { return Mathf.Max(0, maxOutgoingWires); } }

        protected override DeviceKind GetKind() { return DeviceKind.CrossRelay; }

        public override int WireLengthGrant { get { return Mathf.Max(0, wireLengthGrant); } }

        protected override void ApplyPortDefaults()
        {
            base.ApplyPortDefaults();
            canAcceptInput = new[] { true, true, true, true };
            canOutput = new[] { true, true, true, true };
        }
    }
}
