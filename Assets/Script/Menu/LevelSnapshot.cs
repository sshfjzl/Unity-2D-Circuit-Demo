using System;
using System.Collections.Generic;
using UnityEngine;

namespace CircuitGame
{
    /// <summary>一根电线的存档：两端装置 + 路径 + 已经通电到第几格。</summary>
    [Serializable]
    public class WireState
    {
        /// <summary>起点装置的标识（类型名@格子）。</summary>
        public string sourceKey;

        /// <summary>终点装置的标识。</summary>
        public string targetKey;

        /// <summary>路径格子，按 x,y,x,y… 展平。</summary>
        public int[] cells;

        /// <summary>已经通电到第几格（0 = 还没通电）。</summary>
        public int progress;

        /// <summary>这根线最多能占几格。0 表示不限。</summary>
        public int maxCells;
    }

    /// <summary>
    /// 「正在玩的那一关」的完整快照。
    /// 用来实现开始页的「继续游戏」：回到退出时那一关、那个状态。
    /// </summary>
    [Serializable]
    public class LevelState
    {
        public string sceneName;

        /// <summary>显示名，只用来在按钮上写「继续游戏（第 2 关）」。</summary>
        public string displayName;

        /// <summary>0 = 接电阶段，1 = 行动阶段。</summary>
        public int phase;

        public int lives;
        public int maxLives;

        public int playerX;
        public int playerY;

        public int returnX;
        public int returnY;

        public WireState[] wires;

        /// <summary>存档时间，只用来给玩家看。</summary>
        public string savedAt;
    }

    /// <summary>
    /// 关卡快照的读写。存在 PlayerPrefs 里（和通关进度同一套机制，
    /// 所以也是按电脑独立、不会跟着 exe 走）。
    /// </summary>
    public static class LevelSnapshotStore
    {
        private const string Key = "CircuitGame.Snapshot";

        /// <summary>有没有可以继续的关卡。</summary>
        public static bool Has
        {
            get
            {
                if (!PlayerPrefs.HasKey(Key)) return false;

                LevelState state = Load();
                return state != null && !string.IsNullOrEmpty(state.sceneName);
            }
        }

        public static LevelState Load()
        {
            if (!PlayerPrefs.HasKey(Key)) return null;

            string json = PlayerPrefs.GetString(Key, "");
            if (string.IsNullOrEmpty(json)) return null;

            try
            {
                return JsonUtility.FromJson<LevelState>(json);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[关卡进度] 解析失败，已忽略：" + e.Message);
                return null;
            }
        }

        public static void Save(LevelState state)
        {
            if (state == null || string.IsNullOrEmpty(state.sceneName)) return;

            state.savedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");

            try
            {
                PlayerPrefs.SetString(Key, JsonUtility.ToJson(state));
                PlayerPrefs.Save();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[关卡进度] 保存失败：" + e.Message);
            }
        }

        public static void Clear()
        {
            if (!PlayerPrefs.HasKey(Key)) return;

            PlayerPrefs.DeleteKey(Key);
            PlayerPrefs.Save();
        }

        // ------------------------------------------------------------------
        // 装置标识
        // ------------------------------------------------------------------

        /// <summary>
        /// 装置在场景里的稳定标识：类型名 + 所在格子。
        /// 场景固定时这两样都不会变，所以存下来能可靠找回同一个装置。
        /// </summary>
        public static string DeviceKey(CircuitDevice device)
        {
            if (device == null) return "";
            return device.GetType().Name + "@" + device.Cell.x + "," + device.Cell.y;
        }

        /// <summary>按标识找回场景里的装置。找不到返回 null。</summary>
        public static CircuitDevice FindDevice(GridLevel level, string key)
        {
            if (level == null || string.IsNullOrEmpty(key)) return null;

            int at = key.LastIndexOf('@');
            if (at <= 0 || at >= key.Length - 1) return null;

            string typeName = key.Substring(0, at);
            string coord = key.Substring(at + 1);

            int comma = coord.IndexOf(',');
            if (comma <= 0) return null;

            int x, y;
            if (!int.TryParse(coord.Substring(0, comma), out x)) return null;
            if (!int.TryParse(coord.Substring(comma + 1), out y)) return null;

            Vector2Int cell = new Vector2Int(x, y);

            CircuitDevice device = level.GetDevice(cell);
            if (device == null) device = level.GetDeviceCovering(cell);
            if (device == null) return null;

            return device.GetType().Name == typeName ? device : null;
        }

        // ------------------------------------------------------------------
        // 路径编解码
        // ------------------------------------------------------------------

        public static int[] EncodeCells(IReadOnlyList<Vector2Int> cells)
        {
            if (cells == null || cells.Count == 0) return new int[0];

            int[] flat = new int[cells.Count * 2];
            for (int i = 0; i < cells.Count; i++)
            {
                flat[i * 2] = cells[i].x;
                flat[i * 2 + 1] = cells[i].y;
            }
            return flat;
        }

        public static List<Vector2Int> DecodeCells(int[] flat)
        {
            var list = new List<Vector2Int>();
            if (flat == null) return list;

            for (int i = 0; i + 1 < flat.Length; i += 2)
                list.Add(new Vector2Int(flat[i], flat[i + 1]));

            return list;
        }
    }
}
