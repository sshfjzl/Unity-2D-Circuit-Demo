using UnityEngine;
using UnityEngine.SceneManagement;

namespace CircuitGame
{
    /// <summary>
    /// 场景跳转的统一入口。所有页面切换都走这里，方便以后改场景名。
    ///
    /// 场景约定（可以在各页面的 Inspector 里改）：
    ///   MainMenu    开始页
    ///   LevelSelect 关卡选择页
    ///   其余        关卡场景（绑在每个关卡按钮的 LevelButton 上，不经过任何清单）
    /// </summary>
    public static class LevelFlow
    {
        public const string MainMenuScene = "MainMenu";
        public const string LevelSelectScene = "LevelSelect";

        /// <summary>
        /// 下一次加载关卡时，要不要用存档里的进度恢复（开始页「继续游戏」用）。
        /// 是个静态标记，跨场景加载一直保留到被关卡读到为止。
        /// </summary>
        public static bool RestoreRequested { get; set; }

        /// <summary>这个场景能不能加载（在不在 Build Settings 里）。</summary>
        public static bool CanLoad(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName)) return false;
            return Application.CanStreamedLevelBeLoaded(sceneName);
        }

        public static void LoadMainMenu()
        {
            Load(MainMenuScene);
        }

        /// <summary>进入某一关（正常开新局，不恢复进度）。</summary>
        public static void LoadLevel(string sceneName)
        {
            RestoreRequested = false;
            Load(sceneName);
        }

        /// <summary>
        /// 开始页的「继续游戏」：
        /// 有存档就回到那一关、那个状态；没有存档就当「开始游戏」处理，跳到关卡选择页。
        /// </summary>
        public static void ContinueGame(string fallbackScene)
        {
            LevelState state = LevelSnapshotStore.Load();

            if (state == null || string.IsNullOrEmpty(state.sceneName) || !CanLoad(state.sceneName))
            {
                RestoreRequested = false;
                Load(string.IsNullOrEmpty(fallbackScene) ? LevelSelectScene : fallbackScene);
                return;
            }

            RestoreRequested = true;
            Load(state.sceneName);
        }

        public static void Load(string sceneName)
        {
            if (!CanLoad(sceneName))
            {
                Debug.LogError(
                    "[关卡加载] 场景「" + sceneName + "」不在 Build Settings 里，无法加载。\n" +
                    "处理办法：File → Build Settings → 把 " + sceneName + ".unity 拖进 Scenes In Build 列表。");
                return;
            }

            SceneManager.LoadScene(sceneName);
        }

        /// <summary>退出游戏。编辑器里就是停止运行。</summary>
        public static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        /// <summary>当前关卡场景名。</summary>
        public static string CurrentSceneName
        {
            get { return SceneManager.GetActiveScene().name; }
        }
    }
}
