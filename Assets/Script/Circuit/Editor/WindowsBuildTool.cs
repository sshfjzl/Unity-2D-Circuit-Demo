#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace CircuitGame
{
    /// <summary>
    /// Windows EXE 出包。
    ///
    /// 选 **Mono 后端**：不需要装 Visual Studio C++ 工具链，打出来就能跑，
    /// 迭代也快。等要上架、要防逆向的时候再换 IL2CPP。
    /// </summary>
    public static class WindowsBuildTool
    {
        private const string OutputDir = "Builds/Windows64";
        private const string ExeName = "CircuitDemo.exe";

        [MenuItem("Tools/电路关卡/① 设置 Windows 出包参数")]
        public static void Configure()
        {
            PlayerSettings.companyName = "CircuitGame";
            PlayerSettings.productName = "CircuitDemo";

            // 窗口模式 + 可调整大小
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 720;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.runInBackground = false;

            // Mono 后端：不需要 C++ 工具链
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);

            // Mono 下不做代码裁剪，避免反射/泛型被裁掉
            PlayerSettings.SetManagedStrippingLevel(
                NamedBuildTarget.Standalone, ManagedStrippingLevel.Disabled);

            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;

            AssetDatabase.SaveAssets();

            Debug.Log("[出包] 参数已设置：\n" +
                      "  窗口 1280×720，可调整大小，窗口模式\n" +
                      "  脚本后端 Mono（不需要 VS C++ 工具链）\n" +
                      "  代码裁剪 关闭\n" +
                      "现在可以点「工具 → 电路关卡 → ② 打 Windows 包」");
        }

        [MenuItem("Tools/电路关卡/② 打 Windows 包")]
        public static void Build()
        {
            string[] scenes = EnabledScenes();

            if (scenes.Length == 0)
            {
                Debug.LogError("[出包] Build Settings 里没有启用的场景。" +
                               "请打开 File → Build Settings，把 SampleScene 加进去。");
                return;
            }

            Directory.CreateDirectory(OutputDir);
            string path = Path.Combine(OutputDir, ExeName);

            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = path,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;

            if (summary.result == BuildResult.Succeeded)
            {
                Debug.Log("[出包] 成功：" + Path.GetFullPath(path) +
                          "\n体积 " + (summary.totalSize / 1024f / 1024f).ToString("0.0") + " MB" +
                          "，耗时 " + summary.totalTime.TotalSeconds.ToString("0") + " 秒" +
                          "\n注意：exe 必须和同目录的 " +
                          Path.GetFileNameWithoutExtension(path) + "_Data 文件夹一起拷走，不能只拷 exe。");

                EditorUtility.RevealInFinder(Path.GetFullPath(path));
            }
            else
            {
                Debug.LogError("[出包] 失败：" + summary.result +
                               "，错误 " + summary.totalErrors + " 个。看 Console 上面的具体报错。");
            }
        }

        [MenuItem("Tools/电路关卡/③ 打开出包目录")]
        public static void OpenOutput()
        {
            if (!Directory.Exists(OutputDir))
            {
                Debug.LogWarning("[出包] 还没有打过包，目录不存在：" + Path.GetFullPath(OutputDir));
                return;
            }
            EditorUtility.RevealInFinder(Path.GetFullPath(OutputDir));
        }

        private static string[] EnabledScenes()
        {
            var list = new System.Collections.Generic.List<string>();
            EditorBuildSettingsScene[] all = EditorBuildSettings.scenes;

            for (int i = 0; i < all.Length; i++)
                if (all[i].enabled) list.Add(all[i].path);

            return list.ToArray();
        }
    }
}
#endif
