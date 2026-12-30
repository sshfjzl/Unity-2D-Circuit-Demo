using UnityEngine;
using UnityEngine.UI;

namespace CircuitGame
{
    /// <summary>
    /// 关卡选择页。
    ///
    /// **没有任何清单资产。** 页面上有几个按钮，就有几关；
    /// 每个按钮上挂一个 <see cref="LevelButton"/>，自己说清楚「进哪个场景、两张贴图、什么时候解锁」。
    ///
    /// 这个脚本只做四件事，位置和大小一个都不碰：
    ///   · 没解锁的按钮 → 隐藏（或保留但点不动，看 Hide Locked Levels）；
    ///   · 已通关的 → 换成 `通关后贴图`；
    ///   · 点一下 → 进 `关卡场景`；
    ///   · 返回按钮 → 回开始页。
    /// </summary>
    [DisallowMultipleComponent]
    public class LevelSelectScreen : MonoBehaviour
    {
        private const string UiHostName = "UI";
        private const string BackButtonName = "BackButton";

        [Header("按钮引用")]
        [Tooltip("返回按钮。留空会自动按名字找 BackButton。")]
        public Button backButton;
        [Tooltip("关卡按钮的父物体。留空会自动找叫 LevelButtons 的节点。")]
        public Transform levelButtonRoot;

        [Header("未解锁的关卡")]
        [Tooltip("勾上：没解锁的关卡按钮直接隐藏（通关前一关才出现）。\n取消：按钮保留但点不动。")]
        public bool hideLockedLevels = true;

        [Header("流程")]
        public string mainMenuScene = LevelFlow.MainMenuScene;

        private void Start()
        {
            if (!Application.isPlaying) return;
            BindUi();
        }

        /// <summary>只找引用、只绑事件、只换贴图和显隐。位置和大小一个都不碰。</summary>
        private void BindUi()
        {
            Transform host = UiRefs.FindHost(transform, UiHostName);
            if (host == null)
            {
                Debug.LogWarning("[关卡选择] 找不到 UI 节点（应该在 " + name + "/UI 下面）。\n" +
                                 "界面要自己在 Scene 里摆：从别的场景复制一份 Canvas，或者新建 Canvas 再摆按钮。");
                return;
            }

            if (backButton == null) backButton = UiRefs.FindButton(host, BackButtonName);
            if (backButton != null)
            {
                backButton.onClick.RemoveAllListeners();
                backButton.onClick.AddListener(OnBackClicked);
            }

            if (levelButtonRoot == null) levelButtonRoot = UiRefs.Find(host, "LevelButtons");
            if (levelButtonRoot == null) levelButtonRoot = host;

            BindLevelButtons();
        }

        /// <summary>
        /// 把 `LevelButtons` 下面所有挂了 LevelButton 的按钮绑一遍。
        /// 有几个就绑几个 —— 没有清单，也不需要顺序。
        /// </summary>
        private void BindLevelButtons()
        {
            LevelButton[] buttons = levelButtonRoot.GetComponentsInChildren<LevelButton>(true);

            if (buttons.Length == 0)
            {
                Debug.LogWarning("[关卡选择] 「" + levelButtonRoot.name + "」下面一个关卡按钮都没有。\n" +
                                 "处理：复制一个按钮，给它挂上 LevelButton 组件，再把 .unity 拖进「关卡场景」。");
                return;
            }

            for (int i = 0; i < buttons.Length; i++)
            {
                if (buttons[i] == null) continue;
                ApplyLevelButton(buttons[i]);
            }
        }

        private void ApplyLevelButton(LevelButton level)
        {
            Button button = level.GetComponent<Button>();
            if (button == null)
            {
                Debug.LogWarning("[关卡选择] 「" + level.name + "」上有 LevelButton 但没有 Button 组件，" +
                                 "点不动。给它加一个 Button。");
                return;
            }

            if (string.IsNullOrEmpty(level.sceneName))
            {
                Debug.LogWarning("[关卡选择] 按钮「" + level.name + "」还没绑关卡场景，" +
                                 "点了不会有反应。把 .unity 拖到它 LevelButton 的「关卡场景」那一格。");
            }

            bool unlocked = level.IsAlwaysUnlocked || GameProgress.IsCleared(level.requiresClearedScene);
            bool cleared = GameProgress.IsCleared(level.sceneName);

            WarnIfZeroSize(button, level.name);

            button.gameObject.SetActive(unlocked || !hideLockedLevels);

            if (!unlocked)
            {
                button.interactable = false;
                return;
            }

            button.interactable = true;

            ApplySprite(button, level, cleared);

            string target = level.sceneName;
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(() =>
            {
                if (string.IsNullOrEmpty(target))
                {
                    Debug.LogWarning("[关卡选择] 按钮「" + level.name + "」没有配关卡场景，点了没反应。");
                    return;
                }

                LevelFlow.LoadLevel(target);
            });
        }

        /// <summary>
        /// 换按钮贴图：通关了用 `通关后贴图`，没通关用 `未通关贴图`。
        /// 两个都没配就不动，继续用你在 Scene 里给 Image 设的那张。
        ///
        /// **只换 sprite，别的一个字段都不碰** ——
        /// 以前这里还会写 `image.preserveAspect = true`，结果贴图按自己的长宽比缩在
        /// RectTransform 里，你在 Inspector 里设的 Width / Height 看着就不对。
        /// 现在要不要保持长宽比，由你自己在 Image 上勾。
        /// </summary>
        private static void ApplySprite(Button button, LevelButton level, bool cleared)
        {
            Sprite target = null;

            if (cleared)
                target = level.clearedSprite != null ? level.clearedSprite : level.normalSprite;
            else
                target = level.normalSprite;

            if (target == null) return;

            Image image = button.targetGraphic as Image;
            if (image == null) image = button.GetComponent<Image>();
            if (image == null) return;

            image.sprite = target;
        }

        /// <summary>
        /// 按钮宽度或高度是 0 的话，它是看不见也点不到的 —— 这种坑不会报错，
        /// 只会在屏幕上"凭空少一个按钮"，所以这里主动提醒一句。
        ///
        /// 只看固定锚点（anchorMin == anchorMax）的按钮：拉伸锚点的大小由父级决定，
        /// 它的 sizeDelta 是"相对父级的收缩量"，可能是负数，不能当尺寸看。
        /// </summary>
        private static void WarnIfZeroSize(Button button, string buttonName)
        {
            RectTransform rt = button.transform as RectTransform;
            if (rt == null) return;

            bool stretched = !Mathf.Approximately(rt.anchorMin.x, rt.anchorMax.x)
                          || !Mathf.Approximately(rt.anchorMin.y, rt.anchorMax.y);
            if (stretched) return;

            Vector2 size = rt.sizeDelta;
            if (size.x >= 1f && size.y >= 1f) return;

            Debug.LogWarning(
                "[关卡选择] 按钮「" + buttonName + "」的大小是 " +
                size.x.ToString("0") + "×" + size.y.ToString("0") +
                "，看不到也点不到。\n" +
                "处理：在 Scene 里选中它，把 Rect Transform 的 Width / Height 改成正常值（比如 300 / 170）。");
        }

        /// <summary>在 Inspector 里右键组件 → 「自动查找并填好引用」。</summary>
        [ContextMenu("自动查找并填好引用")]
        private void AutoFillRefs()
        {
            if (Application.isPlaying) return;

            Transform host = UiRefs.FindHost(transform, UiHostName);
            if (host == null)
            {
                Debug.LogWarning("[关卡选择] 没找到 UI 节点（应该在 " + name + "/UI 下面）。\n" +
                                 "界面要自己在 Scene 里摆：从别的场景复制一份 Canvas，或者新建 Canvas 再摆按钮。");
                return;
            }

            backButton = UiRefs.FindButton(host, BackButtonName);

            Transform root = UiRefs.Find(host, "LevelButtons");
            levelButtonRoot = root != null ? root : host;

            Debug.Log("[关卡选择] 引用已填好：返回按钮 " +
                      (backButton != null ? "✓" : "✗（没找到 BackButton）"));

#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(this);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
#endif
        }

        private void OnBackClicked()
        {
            LevelFlow.Load(mainMenuScene);
        }
    }
}
