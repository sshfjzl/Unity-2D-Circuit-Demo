using UnityEngine;
using UnityEngine.UI;

namespace CircuitGame
{
    /// <summary>
    /// 开始页（主菜单）。
    ///
    /// 界面**完全在 Scene 里**：按钮的位置、大小、贴图、文字、颜色都由你自己摆。
    /// 这个脚本只做两件事：
    ///   1. 找到那几个按钮（引用拖了就用你拖的，没拖就按名字自动找）；
    ///   2. 给它们挂上点击事件。
    ///
    /// 它**不会**改任何 RectTransform、Text、Image 的颜色 —— 你摆成什么样，运行起来就是什么样。
    ///
    /// 界面要自己在 Scene 里摆（从别的场景复制一份 Canvas 最省事）；
    /// 找不到按钮时只会在 Console 打一条警告，脚本不会帮你建任何东西。
    /// </summary>
    [DisallowMultipleComponent]
    public class MainMenuScreen : MonoBehaviour
    {
        private const string UiHostName = "UI";
        private const string StartButtonName = "StartButton";
        private const string ContinueButtonName = "ContinueButton";
        private const string QuitButtonName = "QuitButton";
        private const string ClearDataButtonName = "ClearDataButton";

        [Header("按钮引用（在 Scene 里把按钮拖进来；留空会自动按名字找）")]
        public Button startButton;
        [Tooltip("回到上次退出的那一关、那个状态。没存档时等同于「开始游戏」。")]
        public Button continueButton;
        public Button quitButton;
        [Tooltip("清除数据：点了会清空所有通关进度 + 「继续游戏」的关卡快照。\n" +
                 "按钮的位置 / 大小 / 贴图都由你在 Scene 里摆，脚本只绑点击事件。")]
        public Button clearDataButton;

        [Header("流程")]
        [Tooltip("点开始游戏后进入的场景名。")]
        public string levelSelectScene = LevelFlow.LevelSelectScene;

        [Header("调试")]
        [Tooltip("勾上后，每次点开始游戏都会清空通关进度（只用来测试）。")]
        public bool resetProgressOnStart = false;

        private void Start()
        {
            if (!Application.isPlaying) return;
            BindUi();
        }

        /// <summary>只找引用、只绑事件。位置和大小一个都不碰。</summary>
        private void BindUi()
        {
            Transform host = UiRefs.FindHost(transform, UiHostName);
            if (host == null)
            {
                Debug.LogWarning("[主菜单] 找不到 UI 节点（应该在 " + name + "/UI 下面）。\n" +
                                 "界面要自己在 Scene 里摆：从别的场景复制一份 Canvas，或者新建 Canvas 再摆按钮。");
                return;
            }

            if (startButton == null) startButton = UiRefs.FindButton(host, StartButtonName);
            if (continueButton == null) continueButton = UiRefs.FindButton(host, ContinueButtonName);
            if (quitButton == null) quitButton = UiRefs.FindButton(host, QuitButtonName);
            if (clearDataButton == null) clearDataButton = UiRefs.FindButton(host, ClearDataButtonName);

            Bind(startButton, "开始游戏", OnStartClicked);
            Bind(continueButton, "继续游戏", OnContinueClicked);
            Bind(quitButton, "退出游戏", OnQuitClicked);
            Bind(clearDataButton, "清除数据", OnClearDataClicked, true);
        }

        /// <summary>
        /// 在 Inspector 里右键组件 → 「自动查找并填好引用」。
        /// 只是把 Scene 里那几个按钮填进上面的格子，方便你之后换绑。
        /// </summary>
        [ContextMenu("自动查找并填好引用")]
        private void AutoFillRefs()
        {
            if (Application.isPlaying) return;

            Transform host = UiRefs.FindHost(transform, UiHostName);
            if (host == null)
            {
                Debug.LogWarning("[主菜单] 没找到 UI 节点（应该在 " + name + "/UI 下面）。\n" +
                                 "界面要自己在 Scene 里摆：从别的场景复制一份 Canvas，或者新建 Canvas 再摆按钮。");
                return;
            }

            startButton = UiRefs.FindButton(host, StartButtonName);
            continueButton = UiRefs.FindButton(host, ContinueButtonName);
            quitButton = UiRefs.FindButton(host, QuitButtonName);
            clearDataButton = UiRefs.FindButton(host, ClearDataButtonName);

            Debug.Log("[主菜单] 引用已填好：" +
                      (startButton != null ? "开始 ✓ " : "开始 ✗ ") +
                      (continueButton != null ? "继续 ✓ " : "继续 ✗ ") +
                      (quitButton != null ? "退出 ✓ " : "退出 ✗ ") +
                      (clearDataButton != null ? "清除数据 ✓" : "清除数据 ✗"));

#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(this);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
#endif
        }

        /// <summary>
        /// 挂点击事件。optional = true 时，场景里没有这个按钮就不报警告
        /// （「清除数据」是可选的，你不想留就把它删掉）。
        /// </summary>
        private static void Bind(Button button, string label, UnityEngine.Events.UnityAction action,
                                 bool optional = false)
        {
            if (button == null)
            {
                if (optional) return;

                Debug.LogWarning("[主菜单] 场景里找不到「" + label + "」按钮（应该叫 " +
                                 "StartButton / ContinueButton / QuitButton / ClearDataButton）。");
                return;
            }

            button.onClick.RemoveListener(action);
            button.onClick.AddListener(action);
        }

        private void OnStartClicked()
        {
            if (resetProgressOnStart)
            {
                GameProgress.ResetAll();
                Debug.Log("[主菜单] 已按设置清空通关进度。");
            }

            LevelFlow.Load(levelSelectScene);
        }

        /// <summary>
        /// 继续游戏：回到上次退出时正在玩的那一关、那个状态。
        /// 没有存档（或那一关已经不在 Build Settings 里）就等同于「开始游戏」→ 关卡选择页。
        /// </summary>
        private void OnContinueClicked()
        {
            LevelFlow.ContinueGame(levelSelectScene);
        }

        private void OnQuitClicked()
        {
            LevelFlow.Quit();
        }

        /// <summary>
        /// 清除数据：把「通关进度」和「继续游戏的关卡快照」全部删掉，回到全新存档的状态。
        ///
        /// 只删本游戏自己的键（见 <see cref="GameProgress.ResetAll"/>），
        /// 不会去碰 PlayerPrefs 里别的东西。
        ///
        /// 界面上一个像素都不动 —— 「继续游戏」的按钮文字、颜色都是你自己设的，
        /// 想让它跟着变就自己写逻辑，这个脚本不碰。
        /// </summary>
        private void OnClearDataClicked()
        {
            GameProgress.ResetAll();

            Debug.Log("[主菜单] 已清除所有游戏数据：通关进度 + 关卡快照。" +
                      "现在只剩第一关可玩，「继续游戏」也不再指向任何关卡。");
        }
    }
}
