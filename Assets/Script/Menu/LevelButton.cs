using UnityEngine;

namespace CircuitGame
{
    /// <summary>
    /// 挂在「关卡选择页」的**每一个关卡按钮**上。
    ///
    /// 这个按钮进哪个场景、两张贴图、什么时候解锁，全部在这个组件里配，
    /// **不经过任何清单资产** —— 加一关就是复制一个按钮，改一改字段。
    ///
    /// 用法：
    ///   1. 在 LevelSelect 场景里选中一个关卡按钮；
    ///   2. `关卡场景` 把 Project 窗口里的 .unity 拖进来；
    ///   3. 想换图就填 `未通关贴图` / `通关后贴图`（留空就用 Scene 里 Image 设的那张）；
    ///   4. 想让它「通关前一关才出现」，就把前一关的 .unity 拖到 `必须先通关`。
    /// </summary>
    [DisallowMultipleComponent]
    public class LevelButton : MonoBehaviour
    {
        [Tooltip("点这个按钮进哪个场景。\n把 Project 窗口里的 .unity 直接拖到这一格。")]
        public string sceneName = "";

        [Tooltip("还没通关时按钮用这张图。\n留空 = 用 Scene 里 Image 组件已经设好的那张。")]
        public Sprite normalSprite;

        [Tooltip("通关后换成这张图。\n留空 = 一直用上面那张。")]
        public Sprite clearedSprite;

        [Tooltip("必须先通关哪个场景，这个按钮才会出现。\n留空 = 一开始就解锁（第一关就该留空）。\n把那一关的 .unity 拖到这一格。")]
        public string requiresClearedScene = "";

        /// <summary>一开始就解锁（不需要先通关别的关）。</summary>
        public bool IsAlwaysUnlocked
        {
            get { return string.IsNullOrEmpty(requiresClearedScene); }
        }
    }
}
