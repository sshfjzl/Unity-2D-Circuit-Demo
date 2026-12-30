#if UNITY_EDITOR
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace CircuitGame
{
    /// <summary>
    /// 编辑器里的逻辑自检。不进入 Play 模式，在内存里建一套临时网格和装置，
    /// 验证"接线规则 + 通电推进顺序"，最后把临时物体全部销毁（不会改动你的场景）。
    ///
    /// 用法：Project 窗口选中本文件 → 右键 → Run Self Test
    ///       或者菜单 Tools/电路关卡/运行逻辑自检
    /// </summary>
    public static class CircuitSelfTest
    {
        private static int checks;
        private static int failures;

        [MenuItem("Tools/电路关卡/运行逻辑自检")]
        public static void Run()
        {
            checks = 0;
            failures = 0;

            Debug.Log("===== 电路玩法逻辑自检开始 =====");

            TestPathBuilding();
            TestPortRules();
            TestPowerChain();

            if (failures == 0)
                Debug.Log("===== 逻辑自检全部通过（" + checks + " 项）=====");
            else
                Debug.LogError("===== 逻辑自检失败 " + failures + " / " + checks + " 项 =====");
        }

        // ------------------------------------------------------------------

        private static void Check(bool ok, string label)
        {
            checks++;
            if (ok) Debug.Log("  [通过] " + label);
            else
            {
                failures++;
                Debug.LogError("  [失败] " + label);
            }
        }

        private static void CheckEq(int actual, int expected, string label)
        {
            Check(actual == expected,
                label + "（期望 " + expected + "，实际 " + actual + "）");
        }

        private static GameObject NewGo(string name)
        {
            // HideAndDontSave：临时物体不写入场景、不会把场景标记成已修改
            GameObject go = new GameObject(name);
            go.hideFlags = HideFlags.HideAndDontSave;
            return go;
        }

        private static GridLevel MakeLevel()
        {
            GameObject go = NewGo("SelfTestLevel");
            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();

            Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            sr.sprite = Sprite.Create(tex, new Rect(0f, 0f, 410f, 494f), new Vector2(0.5f, 0.5f), 100f);
            sr.hideFlags = HideFlags.HideAndDontSave;

            GridLevel lv = go.AddComponent<GridLevel>();
            lv.roomSprite = sr;
            lv.sizingMode = GridLevel.SizingMode.TargetColumns;
            lv.targetColumns = 13;
            lv.Build();
            return lv;
        }

        private static T MakeDevice<T>(GridLevel lv, string name, Vector2Int cell) where T : CircuitDevice
        {
            GameObject go = NewGo(name);
            go.transform.position = lv.CellCenter3(cell);
            T device = go.AddComponent<T>();
            device.level = lv;
            device.SnapToGrid();

            // 编辑模式下不会自动跑 Awake/Start，这里手动初始化
            Invoke(device, "Awake");
            Invoke(device, "Start");

            lv.RegisterDevice(device);
            return device;
        }

        private static void Invoke(object target, string method)
        {
            if (target == null) return;
            MethodInfo mi = target.GetType().GetMethod(
                method, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (mi != null) mi.Invoke(target, null);
        }

        // ------------------------------------------------------------------

        private static void TestPathBuilding()
        {
            Debug.Log("[1] 拖动路径构建");
            GridLevel lv = MakeLevel();

            var path = new List<Vector2Int> { new Vector2Int(0, 0) };
            bool truncated;
            Check(WirePathBuilder.ExtendPath(lv, path, new Vector2Int(0, 1), out truncated), "可以向上延伸");
            Check(WirePathBuilder.ExtendPath(lv, path, new Vector2Int(1, 1), out truncated), "可以拐弯");
            Check(!WirePathBuilder.ExtendPath(lv, path, new Vector2Int(4, 4), out truncated), "拒绝斜角跳格");

            bool ok = WirePathBuilder.ExtendPath(lv, path, new Vector2Int(0, 1), out truncated);
            Check(ok && truncated && path.Count == 2, "鼠标回退时截断路径");

            Object.DestroyImmediate(lv.gameObject);
        }

        private static void TestPortRules()
        {
            Debug.Log("[2] 继电器的端口规则");
            GridLevel lv = MakeLevel();

            HorizontalRelay relay = MakeDevice<HorizontalRelay>(lv, "Relay", new Vector2Int(3, 3));

            // 横向继电器：左右**两头都能接进也都能接出**，上下完全不行
            Check(relay.CanAcceptFrom(Direction.Left) && relay.CanAcceptFrom(Direction.Right),
                "横向继电器：左右两头都能接进");
            Check(relay.CanOutputTo(Direction.Left) && relay.CanOutputTo(Direction.Right),
                "横向继电器：左右两头都能接出");
            Check(!relay.CanAcceptFrom(Direction.Up) && !relay.CanAcceptFrom(Direction.Down),
                "横向继电器：上下不能接进");
            Check(!relay.CanOutputTo(Direction.Up) && !relay.CanOutputTo(Direction.Down),
                "横向继电器：上下不能接出");

            // 旋转 90° -> 变成纵向
            relay.ToggleAxis();
            Check(relay.CanAcceptFrom(Direction.Up) && relay.CanAcceptFrom(Direction.Down),
                "旋转后（纵向）：上下两头都能接进");
            Check(!relay.CanAcceptFrom(Direction.Left) && !relay.CanAcceptFrom(Direction.Right),
                "旋转后（纵向）：左右不能接进");
            relay.ToggleAxis();

            CrossRelay cross = MakeDevice<CrossRelay>(lv, "Cross", new Vector2Int(5, 5));
            bool all = true;
            foreach (Direction d in DirectionUtil.All)
                if (!cross.CanAcceptFrom(d) || !cross.CanOutputTo(d)) all = false;
            Check(all, "十字继电器：四向都能进出");

            PowerDoor door = MakeDevice<PowerDoor>(lv, "Door", new Vector2Int(7, 7));
            bool canWire = door.CanWire;
            bool anyPort = false;
            foreach (Direction d in DirectionUtil.All)
                if (door.CanAcceptFrom(d) || door.CanOutputTo(d)) anyPort = true;
            Check(!canWire && !anyPort, "电力门：完全不接电线（无输入也无输出）");
            CheckEq(door.PowerStepWhenPassed, 3, "电力门：穿门那一步推进 3 格");
            Check(door.doorLength == 3, "电力门：默认占 3 格");

            Object.DestroyImmediate(lv.gameObject);
        }

        private static void TestPowerChain()
        {
            Debug.Log("[3] 通电推进顺序（电源 → 继电器 → 电力门）");
            GridLevel lv = MakeLevel();

            PowerSource source = MakeDevice<PowerSource>(lv, "Source", new Vector2Int(0, 0));
            CrossRelay relay = MakeDevice<CrossRelay>(lv, "Relay", new Vector2Int(0, 3));

            // 门不接电线，改由一个专用继电器控制
            DoorRelay doorRelay = MakeDevice<DoorRelay>(lv, "DoorRelay", new Vector2Int(0, 6));
            PowerDoor door = MakeDevice<PowerDoor>(lv, "Door", new Vector2Int(0, 7));
            door.linkedRelay = doorRelay;

            GameObject gridGo = NewGo("SelfTestPowerGrid");
            PowerGrid grid = gridGo.AddComponent<PowerGrid>();
            grid.Initialize(lv);

            string reason;
            CircuitWire wireA = grid.TryCreateWire(source, new List<Vector2Int>
            {
                new Vector2Int(0, 0), new Vector2Int(0, 1), new Vector2Int(0, 2), new Vector2Int(0, 3)
            }, out reason);
            Check(wireA != null, "电源接上继电器" + (wireA == null ? " -> " + reason : ""));

            CircuitWire wireB = grid.TryCreateWire(relay, new List<Vector2Int>
            {
                new Vector2Int(0, 3), new Vector2Int(0, 4), new Vector2Int(0, 5), new Vector2Int(0, 6)
            }, out reason);
            Check(wireB != null, "继电器接上专用继电器" + (wireB == null ? " -> " + reason : ""));

            // 门本身接不上电线
            CircuitWire wireDoor = grid.TryCreateWire(relay, new List<Vector2Int>
            {
                new Vector2Int(0, 3), new Vector2Int(0, 4), new Vector2Int(0, 5),
                new Vector2Int(0, 6), new Vector2Int(0, 7)
            }, out reason);
            Check(wireDoor == null, "电力门接不上电线（不能作为终点）");

            CircuitWire wireC = grid.TryCreateWire(source,
                new List<Vector2Int> { new Vector2Int(0, 0), new Vector2Int(1, 0) }, out reason);
            Check(wireC == null, "松手时没接上电器 → 不保留电线");

            grid.ResetPowerState(false);
            Check(source.IsPowered, "电源天生带电");
            Check(!relay.IsPowered && !door.IsPowered, "继电器 / 电力门初始不带电");

            grid.Advance(1);
            CheckEq(wireA.Progress, 1, "第 1 步：电线 A 推进 1 格");
            Check(!relay.IsPowered, "第 1 步：继电器还没电");

            grid.Advance(1);
            Check(grid.IsCellPowered(new Vector2Int(0, 1)), "第 2 步：格子 (0,1) 已通电");
            Check(grid.IsCellLethal(new Vector2Int(0, 1)), "第 2 步：踩到 (0,1) 会掉命");

            grid.Advance(1);
            grid.Advance(1);
            Check(relay.IsPowered, "第 4 步：继电器获得电源属性");

            grid.Advance(1);
            CheckEq(wireB.Progress, 1, "第 5 步：电线 B 开始通电（接力）");

            grid.Advance(1);
            grid.Advance(1);
            grid.Advance(1);
            Check(doorRelay.IsPowered, "第 8 步：专用继电器通电");
            Check(door.IsPowered, "第 8 步：电力门获得电源属性（门开了）");
            Check(!door.BlocksMovementAt(new Vector2Int(1, 7)), "门打开后中间格子可以通过");
            Check(!grid.IsCellLethal(new Vector2Int(0, 7)), "电力门通电后不致命（人是穿过去的）");

            Object.DestroyImmediate(gridGo);
            Object.DestroyImmediate(lv.gameObject);
        }
    }
}
#endif
