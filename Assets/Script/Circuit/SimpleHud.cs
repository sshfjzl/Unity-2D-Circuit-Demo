using System;
using UnityEngine;
using UnityEngine.UI;

namespace CircuitGame
{
    /// <summary>
    /// 关卡里的简易 HUD：左上状态文字 + 右下确认按钮 + 底部接线剩余格数。
    ///
    /// 和菜单一样，**界面在 Scene 里手摆**，脚本只按名字找节点、绑事件、填文字，
    /// 不改任何位置和大小。
    ///
    /// 认得的节点名字：
    ///   StatusPanel/StatusText   左上角状态文字
    ///   ActionButton             右下角「接电完成」之类的按钮
    ///   ActionButton/Label       按钮上的字
    ///   WireBudget               底部「可接长度还剩 N 格」
    ///
    /// 以后你有了正式 UI，把 SimpleHud 删掉，直接让按钮调
    /// GameSession.ConfirmBuild() / RestartLevel() 即可。
    /// </summary>
    [DisallowMultipleComponent]
    public class SimpleHud : MonoBehaviour
    {
        private const string UiHostName = "HudUI";

        [Header("节点引用（留空会自动按名字找）")]
        public Text statusText;
        public Button actionButton;
        public Text buttonText;
        public Text budgetText;

        [Header("文案")]
        public string buildTitle = "接电阶段";
        public string buildHint = "在电源上按住鼠标左键拖出电线，接到继电器 / 电力门后松开；\n接好后按 Enter 或点下面的按钮开始行动。";
        public string playHint = "方向键 / WASD 移动一格";

        private Canvas canvas;
        private Action currentAction;

        private void Awake()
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
                Debug.LogWarning("[HUD] 找不到 HudUI 节点（应该在 " + name + "/HudUI 下面）。\n" +
                                 "界面要自己在 Scene 里摆：从别的场景复制一份 Canvas，或者新建 Canvas 再摆按钮。");
                return;
            }

            if (canvas == null) canvas = host.GetComponentInChildren<Canvas>(true);

            if (statusText == null) statusText = UiRefs.FindText(host, "StatusText");
            if (actionButton == null) actionButton = UiRefs.FindButton(host, "ActionButton");
            if (buttonText == null && actionButton != null) buttonText = UiRefs.LabelOf(actionButton);
            if (budgetText == null) budgetText = UiRefs.FindText(host, "WireBudget");
            if (actionButton != null)
            {
                actionButton.onClick.RemoveListener(OnButtonClicked);
                actionButton.onClick.AddListener(OnButtonClicked);
            }

            // 剩余格数平时不显示，等 SetWireBudget 来填
            if (budgetText != null) budgetText.gameObject.SetActive(false);
        }

        /// <summary>在 Inspector 里右键组件 → 「自动查找并填好引用」。</summary>
        [ContextMenu("自动查找并填好引用")]
        private void AutoFillRefs()
        {
            if (Application.isPlaying) return;

            Transform host = UiRefs.FindHost(transform, UiHostName);
            if (host == null)
            {
                Debug.LogWarning("[HUD] 没找到 HudUI 节点（应该在 " + name + "/HudUI 下面）。\n" +
                                 "界面要自己在 Scene 里摆：从别的场景复制一份 Canvas，或者新建 Canvas 再摆按钮。");
                return;
            }

            statusText = UiRefs.FindText(host, "StatusText");
            actionButton = UiRefs.FindButton(host, "ActionButton");
            buttonText = actionButton != null ? UiRefs.LabelOf(actionButton) : null;
            budgetText = UiRefs.FindText(host, "WireBudget");

            Debug.Log("[HUD] 引用已填好：状态文字 " + Mark(statusText != null) +
                      "，按钮 " + Mark(actionButton != null) +
                      "，按钮文字 " + Mark(buttonText != null) +
                      "，剩余格数 " + Mark(budgetText != null));

#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(this);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
#endif
        }

        private static string Mark(bool ok)
        {
            return ok ? "✓" : "✗";
        }

        /// <summary>
        /// 显示"接线剩余格数"。remaining &lt; 0 表示隐藏。
        /// </summary>
        public void SetWireBudget(int remaining, int total)
        {
            if (budgetText == null) return;

            if (remaining < 0)
            {
                budgetText.gameObject.SetActive(false);
                return;
            }

            budgetText.gameObject.SetActive(true);
            budgetText.text = "可接长度还剩 " + remaining + " 格" +
                              (total > 0 ? "（本次上限 " + total + " 格）" : "");
        }

        private void OnButtonClicked()
        {
            Action action = currentAction;
            if (action != null) action();
        }

        // ------------------------------------------------------------------
        // 对外接口
        // ------------------------------------------------------------------

        public void ShowBuildPhase(string status, Action onConfirm, string buttonLabel)
        {
            SetStatus(status);
            ShowButton(buttonLabel, onConfirm);
        }

        public void ShowPlayPhase(string status, Action onRestartOrNull, string buttonLabelOrNull)
        {
            SetStatus(status);
            if (onRestartOrNull != null && !string.IsNullOrEmpty(buttonLabelOrNull))
                ShowButton(buttonLabelOrNull, onRestartOrNull);
            else
                HideButton();
        }

        public void SetStatus(string status)
        {
            if (statusText != null)
                statusText.text = status;
        }

        public void ShowButton(string label, Action action)
        {
            currentAction = action;
            if (buttonText != null) buttonText.text = label;
            if (actionButton != null) actionButton.gameObject.SetActive(true);
        }

        public void HideButton()
        {
            currentAction = null;
            if (actionButton != null) actionButton.gameObject.SetActive(false);
        }

        public void SetVisible(bool visible)
        {
            if (canvas == null) return;
            canvas.gameObject.SetActive(visible);
        }

        /// <summary>拼装建线阶段的提示文字。</summary>
        public string ComposeBuildStatus(int wireCount, string message)
        {
            string s = buildTitle + "\n" + buildHint + "\n已接电线：" + wireCount + " 条";
            if (!string.IsNullOrEmpty(message))
                s += "\n> " + message;
            return s;
        }

        public string ComposePlayStatus(int lives, int maxLives, string message, bool lethalHint)
        {
            string s = "生命：" + new string('*', Mathf.Max(0, lives)) +
                       new string('-', Mathf.Max(0, maxLives - lives)) +
                       "  (" + lives + "/" + maxLives + ")";
            s += "\n" + playHint;
            if (lethalHint)
                s += "\n踩到通电的格子会掉一条命！";
            if (!string.IsNullOrEmpty(message))
                s += "\n> " + message;
            return s;
        }
    }
}
