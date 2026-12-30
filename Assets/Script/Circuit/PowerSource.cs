using UnityEngine;

namespace CircuitGame
{
    /// <summary>
    /// 电源。它是网络里唯一"天生就有电"的装置，
    /// 四个方向都可以接出电线（也可以接进，方便你串并联）。
    /// </summary>
    public class PowerSource : CircuitDevice
    {
        [Header("电线长度上限")]
        [Tooltip("从电源接出的电线最多占几格（含电源自己那一格）。" +
                 "接上继电器后可以继续接，长度会叠加继电器给的长度。")]
        public int wireLengthLimit = 5;

        protected override DeviceKind GetKind() { return DeviceKind.PowerSource; }

        public override bool IsSource { get { return true; } }

        /// <summary>电源只能接出一条电线，想接更多就先经过继电器。</summary>
        public override int MaxOutgoingWires { get { return 1; } }

        public override int WireLengthLimit
        {
            get { return wireLengthLimit > 0 ? wireLengthLimit : 99; }
        }

        protected override void ApplyPortDefaults()
        {
            base.ApplyPortDefaults();
            canAcceptInput = new[] { true, true, true, true };
            canOutput = new[] { true, true, true, true };
        }

        public override void ResetDevice()
        {
            base.ResetDevice();
            // 电源永远有电
            SetPowered(true);
        }
    }
}
