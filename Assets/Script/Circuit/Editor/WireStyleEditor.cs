#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace CircuitGame
{
    /// <summary>
    /// WireStyle 的自定义 Inspector。
    /// 按形状分行摆放"未通电 / 已通电"两个贴图框，一眼能看出还缺哪几个。
    /// </summary>
    [CustomEditor(typeof(WireStyle))]
    public class WireStyleEditor : Editor
    {
        private static readonly WireShape[] MainShapes =
        {
            WireShape.Horizontal, WireShape.Vertical,
            WireShape.CornerUR, WireShape.CornerDR,
            WireShape.CornerDL, WireShape.CornerUL
        };

        private static readonly string[] MainLabels =
        {
            "横向（左+右）", "纵向（上+下）",
            "拐角（上+右）", "拐角（下+右）",
            "拐角（下+左）", "拐角（上+左）"
        };

        private static readonly WireShape[] OptionalShapes =
        {
            WireShape.EndUp, WireShape.EndRight, WireShape.EndDown, WireShape.EndLeft,
            WireShape.TeeUp, WireShape.TeeRight, WireShape.TeeDown, WireShape.TeeLeft
        };

        private static readonly string[] OptionalLabels =
        {
            "接线头 上", "接线头 右", "接线头 下", "接线头 左",
            "T 型 上", "T 型 右", "T 型 下", "T 型 左"
        };

        private bool showOptional;

        public override void OnInspectorGUI()
        {
            WireStyle style = (WireStyle)target;
            style.EnsureArrays();

            EditorGUILayout.HelpBox(
                "不配贴图也能用：留空就会用代码生成的线条，颜色由下面的" +
                "「未通电颜色 / 已通电颜色」决定。\n\n" +
                "想用自己的美术图再往下配；最少只需 6 个核心形状，" +
                "接线头和 T 型留空会自动退回直条。",
                MessageType.Info);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("颜色（不用贴图时，全靠这两个颜色）", EditorStyles.boldLabel);
            style.offColor = EditorGUILayout.ColorField(
                new GUIContent("未通电颜色", "电还没爬到的格子"), style.offColor);
            style.onColor = EditorGUILayout.ColorField(
                new GUIContent("已通电颜色", "电已经爬到的格子（踩上去会掉命）"), style.onColor);

            EditorGUILayout.HelpBox(
                "占位线条本身是纯白的，所以这里调什么颜色，画面上就是什么颜色。",
                MessageType.None);

            style.tintSprites = EditorGUILayout.Toggle(
                new GUIContent("给贴图染色",
                    "只影响你自己配的贴图：勾上会套用上面的颜色，取消则保留原图颜色。"),
                style.tintSprites);

            EditorGUILayout.Space();
            DrawShapeTable(style, "核心形状（建议全部配置）", MainShapes, MainLabels);

            EditorGUILayout.Space();
            showOptional = EditorGUILayout.Foldout(showOptional,
                "接线头 / T 型（可选，留空自动退回直条）", true);
            if (showOptional)
                DrawShapeTable(style, null, OptionalShapes, OptionalLabels);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("排序 / 遮挡层（完全由你设置）", EditorStyles.boldLabel);

            style.sortingLayerName = EditorGUILayout.TextField(
                new GUIContent("Sorting Layer", "电线用哪一层。留空 = 用 Unity 默认层。"),
                style.sortingLayerName);

            style.sortingOrder = EditorGUILayout.IntField(
                new GUIContent("Order in Layer",
                    "电线格子的排序值。装置、主角、背景的排序脚本一律不碰，都由你自己在 SpriteRenderer 上设。"),
                style.sortingOrder);

            EditorGUILayout.Space();
            int missing = CountMissing(style);
            if (missing > 0)
            {
                EditorGUILayout.HelpBox(
                    "还有 " + missing + " 个格子缺贴图，现在会用代码生成的占位线条显示。",
                    MessageType.None);
                if (GUILayout.Button("清空所有贴图（全部回到占位线条）"))
                {
                    Undo.RecordObject(style, "清空电线贴图");
                    for (int i = 0; i < 14; i++)
                    {
                        style.offSprites[i] = null;
                        style.onSprites[i] = null;
                    }
                    EditorUtility.SetDirty(style);
                }
            }
            else
            {
                EditorGUILayout.HelpBox("贴图都配齐了。", MessageType.Info);
            }

            if (GUI.changed)
                EditorUtility.SetDirty(style);
        }

        private static void DrawShapeTable(
            WireStyle style, string title, WireShape[] shapes, string[] labels)
        {
            if (!string.IsNullOrEmpty(title))
                EditorGUILayout.LabelField(title, EditorStyles.boldLabel);

            // 表头：说明左右两列分别是哪一套贴图
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label("形状", EditorStyles.miniBoldLabel, GUILayout.Width(104f));
            GUILayout.Label("未通电", EditorStyles.miniBoldLabel, GUILayout.Width(72f));
            GUILayout.Label("已通电", EditorStyles.miniBoldLabel, GUILayout.Width(72f));
            GUILayout.Space(28f);
            EditorGUILayout.EndHorizontal();

            for (int i = 0; i < shapes.Length; i++)
            {
                int index = (int)shapes[i];
                EditorGUILayout.BeginHorizontal();

                GUILayout.Label(labels[i], GUILayout.Width(104f));

                style.offSprites[index] = (Sprite)EditorGUILayout.ObjectField(
                    style.offSprites[index], typeof(Sprite), false, GUILayout.Width(72f));
                style.onSprites[index] = (Sprite)EditorGUILayout.ObjectField(
                    style.onSprites[index], typeof(Sprite), false, GUILayout.Width(72f));

                bool missing = style.offSprites[index] == null || style.onSprites[index] == null;
                GUILayout.Label(missing ? "缺" : "OK",
                    EditorStyles.miniLabel, GUILayout.Width(28f));

                EditorGUILayout.EndHorizontal();
            }

            EditorGUILayout.LabelField("", "左边 = 未通电，右边 = 已通电", EditorStyles.miniLabel);
        }

        private static int CountMissing(WireStyle style)
        {
            int missing = 0;
            for (int i = 0; i < MainShapes.Length; i++)
            {
                int index = (int)MainShapes[i];
                if (style.offSprites[index] == null || style.onSprites[index] == null) missing++;
            }
            return missing;
        }
    }
}
#endif
