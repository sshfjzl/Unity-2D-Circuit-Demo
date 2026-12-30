using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CircuitGame
{
    /// <summary>
    /// 通关进度存档。
    ///
    /// 存哪儿：Unity 的 PlayerPrefs。
    /// - Windows 打包后写进注册表 `HKCU\Software\&lt;公司名&gt;\&lt;产品名&gt;`，
    ///   属于「本机 + 本用户」；
    /// - 所以你把 exe 发给别人，对方第一次玩是全新进度，**不会带上你的存档**；
    ///   反过来他通了关也影响不到你 —— 每台电脑各自独立。
    ///
    /// 键名用**场景名**而不是"第几关"，这样你以后在关卡清单里调整顺序，
    /// 已经通关的记录不会错位。
    /// </summary>
    public static class GameProgress
    {
        private const string ClearedPrefix = "CircuitGame.Cleared.";

        /// <summary>这一关通过没有。</summary>
        public static bool IsCleared(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName)) return false;
            return PlayerPrefs.GetInt(ClearedPrefix + sceneName, 0) == 1;
        }

        /// <summary>标记通关，并立刻落盘（防止中途崩溃丢进度）。</summary>
        public static void MarkCleared(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName)) return;
            PlayerPrefs.SetInt(ClearedPrefix + sceneName, 1);
            PlayerPrefs.Save();
        }

        /// <summary>
        /// 清空所有关卡进度，回到"只有第一关能玩"的状态。
        ///
        /// 没有清单可以遍历了，所以直接扫 **Build Settings 里的所有场景**，
        /// 把它们的通关标记一个个删掉 —— 这样连以前存的旧进度也能清干净。
        /// </summary>
        public static void ResetAll()
        {
            int count = SceneManager.sceneCountInBuildSettings;

            for (int i = 0; i < count; i++)
            {
                string path = SceneUtility.GetScenePathByBuildIndex(i);
                if (string.IsNullOrEmpty(path)) continue;

                string name = Path.GetFileNameWithoutExtension(path);
                if (!string.IsNullOrEmpty(name))
                    PlayerPrefs.DeleteKey(ClearedPrefix + name);
            }

            // 「继续游戏」的关卡快照也一起清掉，否则清完进度还能接着玩上一关
            LevelSnapshotStore.Clear();

            PlayerPrefs.Save();
        }
    }
}
