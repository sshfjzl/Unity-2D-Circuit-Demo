using UnityEngine;
using UnityEngine.UI;

namespace CircuitGame
{
    /// <summary>
    /// 只在场景里「找」已经存在的 UI，**从不创建、从不改位置、从不改大小**。
    ///
    /// 所有界面脚本都靠它拿引用，所以你在 Scene 视图里摆好的东西，
    /// 运行的时候一个像素都不会被代码动。
    /// </summary>
    public static class UiRefs
    {
        public const string DefaultHostName = "UI";

        /// <summary>找 UI 宿主（一般是挂在界面脚本下面的 "UI" / "MenuUI" / "HudUI"）。</summary>
        public static Transform FindHost(Transform owner, string hostName)
        {
            if (owner == null) return null;

            string name = string.IsNullOrEmpty(hostName) ? DefaultHostName : hostName;

            Transform direct = owner.Find(name);
            if (direct != null) return direct;

            return FindDeep(owner, name);
        }

        /// <summary>
        /// 按路径找（"LevelSelectCanvas/BackButton"）。
        ///
        /// 三级兜底，一级比一级宽松：
        ///   1. 直接相对路径；
        ///   2. **后缀路径匹配**（"ResultPanel/Options" 能找到
        ///      "LevelMenuCanvas/ResultPanel/Options"）—— 这一级很关键：
        ///      界面里常有同名的 "Options" / "Title" 容器，
        ///      只按叶子名找会串台（MenuPanel/Options 和 ResultPanel/Options）；
        ///   3. 实在不行才退回「递归按叶子名找」。
        /// </summary>
        public static Transform Find(Transform root, string path)
        {
            if (root == null || string.IsNullOrEmpty(path)) return null;

            Transform direct = root.Find(path);
            if (direct != null) return direct;

            Transform suffix = FindBySuffixPath(root, path);
            if (suffix != null) return suffix;

            int slash = path.LastIndexOf('/');
            string leaf = slash >= 0 ? path.Substring(slash + 1) : path;
            return FindDeep(root, leaf);
        }

        /// <summary>
        /// 在 root 的整棵子树里找「相对路径正好等于 path」的节点，
        /// 允许从任意层级开始（也就是按后缀匹配）。
        /// path 只有一段时直接返回 null，交给 FindDeep。
        /// </summary>
        private static Transform FindBySuffixPath(Transform root, string path)
        {
            string[] parts = path.Split(SplitChars, System.StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) return null;

            return MatchPath(root, parts, 0);
        }

        private static readonly char[] SplitChars = { '/' };

        /// <summary>
        /// 在 parent 的子节点里继续匹配 parts[index]。
        /// 匹配上了就往下走；没匹配上就从那一层的子树里重新从 parts[0] 开始找。
        /// </summary>
        private static Transform MatchPath(Transform parent, string[] parts, int index)
        {
            if (parent == null) return null;

            for (int i = 0; i < parent.childCount; i++)
            {
                Transform child = parent.GetChild(i);
                if (child == null) continue;

                if (child.name == parts[index])
                {
                    if (index == parts.Length - 1) return child;

                    Transform deeper = MatchPath(child, parts, index + 1);
                    if (deeper != null) return deeper;
                }

                // 这一支不匹配：从它的子树里重新按完整路径的开头找
                Transform restart = MatchPath(child, parts, 0);
                if (restart != null) return restart;
            }

            return null;
        }

        public static Transform FindDeep(Transform root, string name)
        {
            if (root == null || string.IsNullOrEmpty(name)) return null;

            for (int i = 0; i < root.childCount; i++)
            {
                Transform child = root.GetChild(i);
                if (child == null) continue;

                if (child.name == name) return child;

                Transform found = FindDeep(child, name);
                if (found != null) return found;
            }

            return null;
        }

        public static T FindComp<T>(Transform root, string path) where T : Component
        {
            Transform t = Find(root, path);
            return t != null ? t.GetComponent<T>() : null;
        }

        public static Button FindButton(Transform root, string path)
        {
            return FindComp<Button>(root, path);
        }

        public static Text FindText(Transform root, string path)
        {
            return FindComp<Text>(root, path);
        }

        /// <summary>按钮里显示文字的那个 Text（子物体里第一个，含未激活）。</summary>
        public static Text LabelOf(Button button)
        {
            if (button == null) return null;
            return button.GetComponentInChildren<Text>(true);
        }
    }
}
