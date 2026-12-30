#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace CircuitGame.EditorTools
{
    /// <summary>
    /// 把 <see cref="LevelButton"/> 画成一个能拖 .unity 的面板：
    ///
    ///   关卡场景      [拖 .unity 进来]   ← 点这个按钮进哪个场景
    ///   未通关贴图    [Sprite]
    ///   通关后贴图    [Sprite]
    ///   必须先通关    [拖 .unity 进来]   ← 留空 = 一开始就解锁
    ///
    /// 底下存的仍然只是场景名字符串（打包后 `SceneManager.LoadScene` 要用名字）。
    /// </summary>
    [CustomEditor(typeof(LevelButton))]
    public class LevelButtonEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            SerializedProperty sceneName = serializedObject.FindProperty("sceneName");
            SerializedProperty normalSprite = serializedObject.FindProperty("normalSprite");
            SerializedProperty clearedSprite = serializedObject.FindProperty("clearedSprite");
            SerializedProperty requires = serializedObject.FindProperty("requiresClearedScene");

            // ---- 这一关 ----
            EditorGUILayout.LabelField("这一关", EditorStyles.boldLabel);

            DrawSceneField(sceneName, "关卡场景",
                "把 Project 窗口里的 .unity 拖到这一格。点这个按钮就进那个场景。");
            DrawSceneIssue(sceneName, false);

            EditorGUILayout.PropertyField(normalSprite,
                new GUIContent("未通关贴图", "还没通关时按钮长这样。留空 = 用 Scene 里 Image 设的那张。"));
            EditorGUILayout.PropertyField(clearedSprite,
                new GUIContent("通关后贴图", "通关后换成这张。留空 = 一直用上面那张。"));

            EditorGUILayout.Space(6);

            // ---- 解锁条件 ----
            EditorGUILayout.LabelField("解锁条件", EditorStyles.boldLabel);

            DrawSceneField(requires, "必须先通关",
                "要等这个场景通关后，本按钮才出现。\n留空 = 一开始就解锁（第一关留空就行）。");
            DrawSceneIssue(requires, true);

            serializedObject.ApplyModifiedProperties();
        }

        // ------------------------------------------------------------------

        private static void DrawSceneField(SerializedProperty sceneName, string label, string tooltip)
        {
            if (sceneName == null) return;

            SceneAsset current = LoadSceneAsset(sceneName.stringValue);

            EditorGUI.BeginChangeCheck();
            var picked = (SceneAsset)EditorGUI.ObjectField(
                EditorGUILayout.GetControlRect(true),
                new GUIContent(label, tooltip),
                current, typeof(SceneAsset), false);

            if (!EditorGUI.EndChangeCheck()) return;

            sceneName.stringValue = picked != null ? picked.name : string.Empty;
            scenePathCache.Clear();
        }

        private static SceneAsset LoadSceneAsset(string sceneName)
        {
            string path = ScenePathOf(sceneName);
            return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
        }

        /// <summary>没配好时的提示。optional = true 表示留空是合法的。</summary>
        private static void DrawSceneIssue(SerializedProperty sceneName, bool optional)
        {
            if (sceneName == null) return;

            string value = sceneName.stringValue;

            if (string.IsNullOrEmpty(value))
            {
                if (optional) return;

                EditorGUILayout.HelpBox(
                    "还没绑关卡场景，这个按钮点了不会有反应。\n" +
                    "把 Project 窗口里的 .unity 拖到上面那一格。",
                    MessageType.Warning);
                return;
            }

            if (ScenePathOf(value) == null)
            {
                EditorGUILayout.HelpBox(
                    "工程里找不到场景「" + value + "」（可能改名或删掉了），重新拖一次。",
                    MessageType.Warning);
                return;
            }

            if (!IsInBuildSettings(value))
            {
                EditorGUILayout.HelpBox(
                    "「" + value + "」不在 Build Settings 里，点了会加载失败。\n" +
                    "处理：File → Build Settings → 把 " + value + ".unity 拖进 Scenes In Build 列表\n" +
                    "（或者点列表下面的 Add Open Scenes，先打开那个场景再加）。",
                    MessageType.Error);
            }
        }

        // ------------------------------------------------------------------
        // 场景名 ↔ 资产路径
        // ------------------------------------------------------------------

        private static string ScenePathOf(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName)) return null;

            RefreshScenePathCache();

            string path;
            return scenePathCache.TryGetValue(sceneName, out path) ? path : null;
        }

        private static void RefreshScenePathCache()
        {
            double now = EditorApplication.timeSinceStartup;
            if (now - scenePathCacheAt < 1.0) return;

            scenePathCacheAt = now;
            scenePathCache.Clear();

            string[] guids = AssetDatabase.FindAssets("t:Scene");
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (string.IsNullOrEmpty(path)) continue;

                string n = Path.GetFileNameWithoutExtension(path);
                if (!string.IsNullOrEmpty(n) && !scenePathCache.ContainsKey(n))
                    scenePathCache[n] = path;
            }
        }

        private static readonly Dictionary<string, string> scenePathCache = new Dictionary<string, string>();
        private static double scenePathCacheAt = -1;

        internal static bool IsInBuildSettings(string sceneName)
        {
            EditorBuildSettingsScene[] scenes = EditorBuildSettings.scenes;
            for (int i = 0; i < scenes.Length; i++)
            {
                EditorBuildSettingsScene s = scenes[i];
                if (s == null || !s.enabled || string.IsNullOrEmpty(s.path)) continue;
                if (Path.GetFileNameWithoutExtension(s.path) == sceneName) return true;
            }

            return Application.CanStreamedLevelBeLoaded(sceneName);
        }
    }
}
#endif
