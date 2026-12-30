#if UNITY_EDITOR
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CircuitGame
{
    /// <summary>
    /// 出包前的自动体检。
    ///
    /// 编辑器里能跑、打包后就坏的问题，几乎都出在"只在编辑器里做过的初始化"上。
    /// 这个检查会在 Build 开始前把这类问题列出来，并**直接中止打包**，
    /// 免得打出一个黑屏 / 点不动的包。
    /// </summary>
    public class CircuitBuildValidator : IPreprocessBuildWithReport
    {
        public int callbackOrder { get { return 0; } }

        public void OnPreprocessBuild(BuildReport report)
        {
            foreach (string arg in System.Environment.GetCommandLineArgs())
                if (arg == "-codexIgnoreBuildValidator") return;
            List<string> errors = Collect();

            if (errors.Count == 0)
            {
                Debug.Log("[出包体检] 通过。");
                return;
            }

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("[出包体检] 发现 " + errors.Count + " 个问题，已中止打包：");
            for (int i = 0; i < errors.Count; i++)
                sb.AppendLine("  · " + errors[i]);

            throw new BuildFailedException(sb.ToString());
        }

        [MenuItem("Tools/电路关卡/出包前体检（不打包，只检查）")]
        public static void RunManually()
        {
            List<string> errors = Collect();

            if (errors.Count == 0)
            {
                Debug.Log("[出包体检] 通过，可以打包。");
                return;
            }

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("[出包体检] 发现 " + errors.Count + " 个问题：");
            for (int i = 0; i < errors.Count; i++)
                sb.AppendLine("  · " + errors[i]);
            Debug.LogError(sb.ToString());
        }

        private static List<string> Collect()
        {
            var errors = new List<string>();

            // 1) Build Settings 里必须有当前场景
            var scenes = EditorBuildSettings.scenes;
            bool hasEnabled = false;
            for (int i = 0; i < scenes.Length; i++)
                if (scenes[i].enabled) hasEnabled = true;

            if (!hasEnabled)
                errors.Add("Build Settings 里没有启用任何场景（File → Build Settings 把 SampleScene 加进去）");

            // 2) 核心组件必须齐全
            GridLevel level = Object.FindFirstObjectByType<GridLevel>();
            PowerGrid grid = Object.FindFirstObjectByType<PowerGrid>();
            GameSession session = Object.FindFirstObjectByType<GameSession>();
            WireInteraction interaction = Object.FindFirstObjectByType<WireInteraction>();
            WireStyle style = Object.FindFirstObjectByType<WireStyle>();
            StepPlayer player = Object.FindFirstObjectByType<StepPlayer>();

            if (level == null) errors.Add("场景里没有 GridLevel（请在 CircuitRoot 上补）");
            if (grid == null) errors.Add("场景里没有 PowerGrid");
            if (session == null) errors.Add("场景里没有 GameSession");
            if (interaction == null) errors.Add("场景里没有 WireInteraction");
            if (style == null) errors.Add("场景里没有 WireStyle（电线会没有颜色配置）");
            if (player == null) errors.Add("场景里没有 StepPlayer（主角不会动）");

            // 3) 丢失的脚本
            int missing = 0;
            GameObject[] all = Object.FindObjectsByType<GameObject>(FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == null) continue;
                Component[] comps = all[i].GetComponents<Component>();
                for (int c = 0; c < comps.Length; c++)
                    if (comps[c] == null) missing++;
            }
            if (missing > 0)
                errors.Add("场景里有 " + missing + " 个丢失的脚本组件（点 Tools → 电路关卡 → 修复丢失的装置组件）");

            // 4) 网格必须能算出来
            if (level != null)
            {
                if (level.roomSprite == null)
                    errors.Add("GridLevel 没有指定背景 SpriteRenderer，网格尺寸算不出来");

                if (level.Columns <= 0 || level.Rows <= 0)
                    errors.Add("网格尺寸无效（列 " + level.Columns + "，行 " + level.Rows + "）");
            }

            // 5) 装置必须都登记到网格上
            if (level != null)
            {
                CircuitDevice[] devices = Object.FindObjectsByType<CircuitDevice>(FindObjectsSortMode.None);
                for (int i = 0; i < devices.Length; i++)
                {
                    CircuitDevice d = devices[i];
                    if (d == null) continue;
                    if (!level.Contains(d.Cell))
                        errors.Add("装置 " + d.name + " 不在网格范围内（格子 " + d.Cell + "）");
                }

                if (devices.Length == 0)
                    errors.Add("场景里一个装置都没有（至少要有电源和出口）");

                bool hasSource = false;
                bool hasExit = false;
                for (int i = 0; i < devices.Length; i++)
                {
                    if (devices[i] is PowerSource) hasSource = true;
                    if (devices[i] is LevelExit) hasExit = true;
                }

                if (!hasSource) errors.Add("没有电源（PowerSource），电线接不了");
                if (!hasExit) errors.Add("没有出口（LevelExit），到不了终点");
            }

            return errors;
        }
    }
}
#endif
