using UnityEngine;

namespace CircuitGame
{
    /// <summary>
    /// 关卡出口。主角走到这一格就通关。它不参与接电。
    /// </summary>
    public class LevelExit : CircuitDevice
    {
        protected override DeviceKind GetKind() { return DeviceKind.Exit; }

        public override bool IsLethalWhenPowered { get { return false; } }

        /// <summary>出口不参与接线，四个方向的端口就都不用配了。</summary>
        public override bool CanWire { get { return false; } }
    }
}
