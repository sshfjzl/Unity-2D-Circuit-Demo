using UnityEngine;

namespace CircuitGame
{
    /// <summary>
    /// 专用继电器：电力门的开关控制器。
    ///
    /// - 四个方向都能接进、也都能接出（和十字继电器一样）；
    /// - 但**只能接出一条电线**（十字继电器不限）；
    /// - 它通电时，绑定的 <see cref="PowerDoor"/> 就打开。
    ///
    /// 用法：把电力门的 `Linked Relay` 指向它，或者右键电力门
    /// 「自动绑定最近的专用继电器」。
    /// </summary>
    public class DoorRelay : CircuitDevice
    {
        [Header("接线长度")]
        [Tooltip("电线接到本继电器后，还能再往外多接几格。")]
        public int wireLengthGrant = 6;

        protected override DeviceKind GetKind() { return DeviceKind.DoorRelay; }

        /// <summary>只能接出一条电线。</summary>
        public override int MaxOutgoingWires { get { return 1; } }

        public override int WireLengthGrant { get { return Mathf.Max(0, wireLengthGrant); } }

        protected override void ApplyPortDefaults()
        {
            base.ApplyPortDefaults();
            canAcceptInput = new[] { true, true, true, true };
            canOutput = new[] { true, true, true, true };
        }

        protected override void OnPowerChanged(bool value)
        {
            base.OnPowerChanged(value);
            RefreshDoor();
        }

        protected override void Start()
        {
            base.Start();
            RefreshDoor();
        }

        /// <summary>让所有绑定了本继电器的门立刻同步通电状态。</summary>
        public void RefreshDoor()
        {
            PowerDoor[] doors = Object.FindObjectsByType<PowerDoor>(FindObjectsSortMode.None);
            for (int i = 0; i < doors.Length; i++)
            {
                PowerDoor d = doors[i];
                if (d == null || d.linkedRelay != this) continue;

                d.SyncPowerFromRelay();
            }
        }
    }
}
