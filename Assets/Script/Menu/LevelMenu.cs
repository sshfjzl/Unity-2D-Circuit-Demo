using UnityEngine;
using UnityEngine.UI;

namespace CircuitGame
{
    /// <summary>
    /// 关卡内的悬浮菜单 + 通关 / 失败结算面板。
    ///
    /// 界面在 Scene 里手摆，脚本只按名字找节点、绑事件，**不改任何位置和大小**。
    ///
    /// 认得的节点名字（层级随便你怎么放，名字对上就行）：
    ///   MenuButton                          左下角那个「菜单」按钮
    ///   MenuPanel                           菜单面板（平时关着）
    ///   MenuPanel/Options/Option_Resume     继续游戏 → 关掉菜单接着玩，不重开
    ///   MenuPanel/Options/Option_ExitLevel  退出关卡 → 回关卡选择页
    ///   MenuPanel/Options/Option_Quit       退出游戏
    ///   ResultPanel                         结算面板（平时关着）
    ///   ResultPanel/Title / Subtitle        结算标题和副标题（文字由脚本填）
    ///   ResultPanel/Options/Option_Next     下一关（没有下一关时自动隐藏）
    ///   ResultPanel/Options/Option_Restart  重玩本关
    ///   ResultPanel/Options/Option_Back     返回关卡选择
    ///
    /// 少了哪个就少绑哪个，不会报错崩掉。
    /// 菜单展开时会把主角输入和拖线关掉，关掉菜单再恢复。
    /// </summary>
    [DisallowMultipleComponent]
    public class LevelMenu : MonoBehaviour
    {
        private const string UiHostName = "MenuUI";

        [Header("节点引用（留空会自动按名字找）")]
        public Button menuButton;
        public GameObject menuPanel;
        public GameObject resultPanel;
        public Transform menuOptions;
        public Transform resultOptions;
        public Text resultTitle;
        public Text resultSubtitle;

        [Header("行为")]
        [Tooltip("按这个键也能开关菜单。")]
        public KeyCode toggleKey = KeyCode.Escape;

        [Header("流程")]
        public string levelSelectScene = LevelFlow.LevelSelectScene;

        [Header("文案（结算面板上由脚本填的两行）")]
        public string winTitle = "关卡完成！";
        public string loseTitle = "关卡失败";
        [Tooltip("结算面板上那行小字，{0} = 剩余生命，{1} = 最大生命。")]
        public string livesFormat = "剩余生命：{0} / {1}";

        private Button nextButton;
        private string nextSceneName;

        private GameSession session;
        private StepPlayer player;
        private WireInteraction wiring;
        private bool wiringWasEnabled;

        private bool menuOpen;
        private bool resultOpen;

        /// <summary>菜单或结算面板是否开着（开着的时候主控不处理键盘）。</summary>
        public bool IsOpen
        {
            get { return menuOpen || resultOpen; }
        }

        // ------------------------------------------------------------------
        // 生命周期
        // ------------------------------------------------------------------

        private void Awake()
        {
            session = GetComponent<GameSession>();
            if (session == null) session = UnityEngine.Object.FindFirstObjectByType<GameSession>();

            player = UnityEngine.Object.FindFirstObjectByType<StepPlayer>();
            wiring = UnityEngine.Object.FindFirstObjectByType<WireInteraction>();
        }

        private void Start()
        {
            if (!Application.isPlaying) return;
            BindUi();
        }

        private void Update()
        {
            if (!Application.isPlaying) return;
            if (toggleKey == KeyCode.None) return;
            if (!Input.GetKeyDown(toggleKey)) return;

            // 结算面板开着的时候，Esc 不做任何事（用面板上的按钮）
            if (resultOpen) return;

            ToggleMenu();
        }

        // ------------------------------------------------------------------
        // 只找引用、只绑事件
        // ------------------------------------------------------------------

        private void BindUi()
        {
            Transform host = UiRefs.FindHost(transform, UiHostName);
            if (host == null)
            {
                Debug.LogWarning("[关卡菜单] 找不到 MenuUI 节点（应该在 " + name + "/MenuUI 下面）。\n" +
                                 "界面要自己在 Scene 里摆：从别的场景复制一份 Canvas，或者新建 Canvas 再摆按钮。");
                return;
            }

            ResolveRefs(host);

            BindOption(menuButton, ToggleMenu);

            BindOption(FindIn(menuOptions, "Option_Resume"), ContinueLevel);
            BindOption(FindIn(menuOptions, "Option_ExitLevel"), ExitToLevelSelect);
            BindOption(FindIn(menuOptions, "Option_Quit"), QuitGame);

            nextButton = FindIn(resultOptions, "Option_Next");
            BindOption(nextButton, OnNextLevelClicked);

            BindOption(FindIn(resultOptions, "Option_Restart"), RestartLevel);
            BindOption(FindIn(resultOptions, "Option_Back"), ExitToLevelSelect);

            if (nextButton != null) nextButton.gameObject.SetActive(false);

            // 面板平时必须是关着的，不然会挡住整个关卡
            if (menuPanel != null) menuPanel.SetActive(false);
            if (resultPanel != null) resultPanel.SetActive(false);

            VerifyBindings();
        }

        /// <summary>
        /// 绑完自检：结算面板上的按钮如果点不动，多半是「容器找错了」或「名字不对」。
        /// 这种情况在界面上看不出来（按钮长得一样），所以必须在 Console 里喊一声。
        /// </summary>
        private void VerifyBindings()
        {
            if (resultPanel == null) return;

            Button[] buttons = resultPanel.GetComponentsInChildren<Button>(true);
            if (buttons.Length == 0)
            {
                Debug.LogWarning("[关卡菜单] 结算面板「" + resultPanel.name + "」下面一个 Button 都没有。");
                return;
            }

            int unbound = 0;
            for (int i = 0; i < buttons.Length; i++)
            {
                if (buttons[i] != null && buttons[i].onClick.GetPersistentEventCount() == 0 &&
                    !HasRuntimeListener(buttons[i]))
                {
                    unbound++;
                    Debug.LogWarning("[关卡菜单] 结算面板上的按钮「" + buttons[i].name + "」没绑事件，点了不会有反应。\n" +
                                     "处理：确认它叫 Option_Restart / Option_Back / Option_Next，" +
                                     "并且在 ResultPanel/Options 下面。");
                }
            }

            if (unbound == 0)
                Debug.Log("[关卡菜单] 结算面板 " + buttons.Length + " 个按钮全部绑好了。");
        }

        /// <summary>Button.onClick 没法直接读运行时监听器数量，用一个标记兜底：绑过就记下来。</summary>
        private readonly System.Collections.Generic.HashSet<Button> boundButtons =
            new System.Collections.Generic.HashSet<Button>();

        private bool HasRuntimeListener(Button button)
        {
            return button != null && boundButtons.Contains(button);
        }

        private static GameObject FindGo(Transform root, string name)
        {
            Transform t = UiRefs.Find(root, name);
            return t != null ? t.gameObject : null;
        }

        /// <summary>把 Scene 里那几个节点找出来填进字段。</summary>
        private void ResolveRefs(Transform host)
        {
            if (menuButton == null) menuButton = UiRefs.FindButton(host, "MenuButton");
            if (menuPanel == null) menuPanel = FindGo(host, "MenuPanel");
            if (resultPanel == null) resultPanel = FindGo(host, "ResultPanel");
            if (menuOptions == null) menuOptions = UiRefs.Find(host, "MenuPanel/Options");
            if (resultOptions == null) resultOptions = UiRefs.Find(host, "ResultPanel/Options");
            if (resultTitle == null) resultTitle = UiRefs.FindText(host, "ResultPanel/Title");
            if (resultSubtitle == null) resultSubtitle = UiRefs.FindText(host, "ResultPanel/Subtitle");
        }

        /// <summary>在 Inspector 里右键组件 → 「自动查找并填好引用」。</summary>
        [ContextMenu("自动查找并填好引用")]
        private void AutoFillRefs()
        {
            if (Application.isPlaying) return;

            Transform host = UiRefs.FindHost(transform, UiHostName);
            if (host == null)
            {
                Debug.LogWarning("[关卡菜单] 没找到 MenuUI 节点（应该在 " + name + "/MenuUI 下面）。\n" +
                                 "界面要自己在 Scene 里摆：从别的场景复制一份 Canvas，或者新建 Canvas 再摆按钮。");
                return;
            }

            menuButton = UiRefs.FindButton(host, "MenuButton");
            menuPanel = FindGo(host, "MenuPanel");
            resultPanel = FindGo(host, "ResultPanel");
            menuOptions = UiRefs.Find(host, "MenuPanel/Options");
            resultOptions = UiRefs.Find(host, "ResultPanel/Options");
            resultTitle = UiRefs.FindText(host, "ResultPanel/Title");
            resultSubtitle = UiRefs.FindText(host, "ResultPanel/Subtitle");

            Debug.Log("[关卡菜单] 引用已填好：菜单按钮 " + Mark(menuButton != null) +
                      "，菜单面板 " + Mark(menuPanel != null) +
                      "，结算面板 " + Mark(resultPanel != null));

#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(this);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
#endif
        }

        private static string Mark(bool ok)
        {
            return ok ? "✓" : "✗";
        }

        private static Button FindIn(Transform root, string name)
        {
            if (root == null)
            {
                Debug.LogWarning("[关卡菜单] 没找到按钮的容器（" + name + " 应该在 MenuPanel/Options 或 ResultPanel/Options 里）。" +
                                 "在 Scene 里补一个同名节点就行。");
                return null;
            }

            Button button = UiRefs.FindButton(root, name);
            if (button != null) return button;

            Debug.LogWarning("[关卡菜单] 在「" + root.name + "」下面找不到按钮「" + name + "」。" +
                             "在 Scene 里补一个同名按钮就行。");
            return null;
        }

        private void BindOption(Button button, UnityEngine.Events.UnityAction action)
        {
            if (button == null) return;

            button.onClick.RemoveListener(action);
            button.onClick.AddListener(action);
            boundButtons.Add(button);
        }

        // ------------------------------------------------------------------
        // 菜单开关
        // ------------------------------------------------------------------

        public void ToggleMenu()
        {
            if (menuOpen) CloseMenu();
            else OpenMenu();
        }

        public void OpenMenu()
        {
            if (menuOpen || resultOpen) return;
            if (menuPanel == null) return;

            menuOpen = true;
            menuPanel.SetActive(true);
            PauseGameplay(true);
        }

        public void CloseMenu()
        {
            if (!menuOpen) return;

            menuOpen = false;
            if (menuPanel != null) menuPanel.SetActive(false);
            PauseGameplay(false);
        }

        /// <summary>
        /// 菜单展开时冻结玩法：主角不能走，拖线也停掉。
        /// 关掉菜单后按当前阶段决定要不要恢复主角操作。
        /// </summary>
        private void PauseGameplay(bool pause)
        {
            if (!Application.isPlaying) return;

            if (player == null) player = UnityEngine.Object.FindFirstObjectByType<StepPlayer>();
            if (wiring == null) wiring = UnityEngine.Object.FindFirstObjectByType<WireInteraction>();
            if (session == null) session = UnityEngine.Object.FindFirstObjectByType<GameSession>();

            if (pause)
            {
                if (wiring != null)
                {
                    wiring.CancelDrag();
                    wiringWasEnabled = wiring.enabled;
                    wiring.enabled = false;
                }

                if (player != null) player.AcceptInput = false;
                return;
            }

            if (wiring != null) wiring.enabled = wiringWasEnabled;

            if (player != null)
            {
                bool playPhase = session != null && session.Phase == GameSession.SessionPhase.PlayPhase;
                player.AcceptInput = playPhase;
            }
        }

        // ------------------------------------------------------------------
        // 结算
        // ------------------------------------------------------------------

        /// <summary>
        /// 显示通关 / 失败面板。nextScene 不为空时「下一关」按钮才会出现。
        /// 只改文字和按钮的显隐，不动任何位置大小。
        ///
        /// nextScene 从哪来：关卡场景里 `GameSession.nextLevelScene`（把 .unity 拖进去）。
        /// </summary>
        public void ShowResult(bool win, int lives, int maxLives, string nextScene, string nextLabel)
        {
            CloseMenu();

            if (resultPanel == null)
            {
                Debug.LogWarning("[关卡菜单] 没有结算面板（ResultPanel），没法显示通关/失败界面。");
                return;
            }

            resultOpen = true;
            PauseGameplay(true);

            if (resultTitle != null)
                resultTitle.text = win ? winTitle : loseTitle;

            bool hasNext = win && !string.IsNullOrEmpty(nextScene);
            nextSceneName = hasNext ? nextScene : null;

            if (resultSubtitle != null)
            {
                string text = string.Format(livesFormat, Mathf.Max(0, lives), Mathf.Max(1, maxLives));
                if (hasNext)
                    text += "\n下一关：" + (string.IsNullOrEmpty(nextLabel) ? nextScene : nextLabel);

                resultSubtitle.text = text;
            }

            if (nextButton != null)
                nextButton.gameObject.SetActive(hasNext);

            resultPanel.SetActive(true);
        }

        private void OnNextLevelClicked()
        {
            if (string.IsNullOrEmpty(nextSceneName)) return;

            CloseResult();
            LevelFlow.LoadLevel(nextSceneName);
        }

        private void CloseResult()
        {
            if (!resultOpen) return;

            resultOpen = false;
            if (resultPanel != null) resultPanel.SetActive(false);
            PauseGameplay(false);
        }

        // ------------------------------------------------------------------
        // 三个菜单动作
        // ------------------------------------------------------------------

        /// <summary>
        /// 菜单里的「继续游戏」：只是把菜单关掉，接着玩。
        /// 不重载场景、不动电线和主角位置 —— 就是「退出时什么样，回来还什么样」。
        /// </summary>
        public void ContinueLevel()
        {
            CloseMenu();
        }

        public void RestartLevel()
        {
            CloseMenu();
            CloseResult();

            if (session != null)
            {
                session.RestartLevel();
                return;
            }

            LevelFlow.Load(LevelFlow.CurrentSceneName);
        }

        public void ExitToLevelSelect()
        {
            CloseMenu();
            CloseResult();

            // 主动退出关卡 = 这一关不再"正在进行"。
            // 清掉快照，下次在开始页点「继续游戏」就会直接去关卡选择页。
            LevelSnapshotStore.Clear();

            LevelFlow.LoadLevel(levelSelectScene);
        }

        public void QuitGame()
        {
            LevelFlow.Quit();
        }
    }
}
