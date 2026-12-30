using UnityEngine;

namespace CircuitGame
{
    /// <summary>
    /// 网格可视化。用来解决"手动摆放装置时对不准格子"的问题。
    ///
    /// 编辑器里：选中挂了这个脚本的物体（或者开着 Gizmos）就能看到格子线，
    ///           黄色格 = 出生点，青色格 = 出口。
    /// 运行时：把 showInPlayMode 打开，可以在 Game 视图里看到通电情况，
    ///           调试接线逻辑非常方便（灰=电线没电，红=已通电，蓝=装置所在格）。
    /// </summary>
    [DisallowMultipleComponent]
    public class GridVisualizer : MonoBehaviour
    {
        [Header("引用")]
        public GridLevel level;

        [Header("编辑器 Gizmos")]
        public bool showCellGrid = true;
        public bool showCoordinates;
        public bool showSpawnAndExit = true;

        [Header("运行时显示")]
        public bool showInPlayMode;
        [Tooltip("在 Game 视图里把通电的格子画成红色。")]
        public bool showPowerOverlay = true;
        public Color cellColor = new Color(1f, 1f, 1f, 0.18f);
        public Color obstacleColor = new Color(1f, 0.3f, 0.2f, 0.35f);
        public Color wireColor = new Color(0.55f, 0.55f, 0.6f, 0.5f);
        public Color poweredColor = new Color(1f, 0.25f, 0.15f, 0.85f);
        public Color deviceColor = new Color(0.25f, 0.55f, 1f, 0.75f);
        public Color spawnColor = new Color(1f, 0.9f, 0.2f, 0.6f);
        public Color exitColor = new Color(0.2f, 1f, 1f, 0.6f);

        private PowerGrid powerGrid;

        private void Awake()
        {
            if (level == null) level = Object.FindFirstObjectByType<GridLevel>();
            powerGrid = Object.FindFirstObjectByType<PowerGrid>();
        }

        // ------------------------------------------------------------------
        // 编辑器 Gizmos
        // ------------------------------------------------------------------

#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            if (!showCellGrid) return;

            GridLevel lv = level;
            if (lv == null) lv = GetComponent<GridLevel>();
            if (lv == null) lv = Object.FindFirstObjectByType<GridLevel>();
            if (lv == null) return;

            if (!lv.IsBuilt)
            {
                // 编辑状态下如果还没构建过，用背景精灵估一个包围盒出来
                SpriteRenderer sr = lv.roomSprite != null ? lv.roomSprite : lv.GetComponent<SpriteRenderer>();
                if (sr != null && sr.sprite != null)
                {
                    Bounds b = sr.bounds;
                    Gizmos.color = new Color(0.3f, 0.8f, 1f, 0.6f);
                    Gizmos.DrawWireCube(b.center, b.size);
                }
                return;
            }

            Vector2 cs = lv.CellSize;
            Vector2 origin = lv.Origin;

            for (int y = 0; y < lv.Rows; y++)
            {
                for (int x = 0; x < lv.Columns; x++)
                {
                    var coord = new Vector2Int(x, y);
                    Vector3 center = lv.CellCenter3(coord);
                    var size = new Vector3(cs.x * 0.94f, cs.y * 0.94f, 0f);

                    if (!lv.IsWalkable(coord))
                        Gizmos.color = obstacleColor;
                    else
                        Gizmos.color = cellColor;

                    Gizmos.DrawWireCube(center, size);
                }
            }

            if (showSpawnAndExit)
            {
                Gizmos.color = spawnColor;
                Gizmos.DrawWireCube(lv.CellCenter3(lv.SpawnCell), new Vector3(cs.x, cs.y, 0f));
                Gizmos.DrawWireSphere(lv.CellCenter3(lv.SpawnCell), cs.x * 0.2f);

                Gizmos.color = exitColor;
                Gizmos.DrawWireCube(lv.CellCenter3(lv.ExitCell), new Vector3(cs.x, cs.y, 0f));
                Gizmos.DrawWireSphere(lv.CellCenter3(lv.ExitCell), cs.x * 0.2f);
            }
        }
#endif

        // ------------------------------------------------------------------
        // 运行时叠加显示
        // ------------------------------------------------------------------

        private void OnGUI()
        {
            if (!Application.isPlaying) return;
            if (!showInPlayMode || level == null || !level.IsBuilt) return;

            Camera cam = Camera.main;
            if (cam == null) return;

            DrawCells(cam);
            DrawLegend();
        }

        private void DrawCells(Camera cam)
        {
            Vector2 cs = level.CellSize;

            for (int y = 0; y < level.Rows; y++)
            {
                for (int x = 0; x < level.Columns; x++)
                {
                    var coord = new Vector2Int(x, y);
                    Color color;

                    CircuitDevice device = level.GetDevice(coord);
                    if (device != null)
                    {
                        color = device.IsPowered ? poweredColor : deviceColor;
                    }
                    else if (!level.IsWalkable(coord))
                    {
                        color = obstacleColor;
                    }
                    else if (showPowerOverlay && powerGrid != null && powerGrid.IsCellPowered(coord))
                    {
                        color = poweredColor;
                    }
                    else
                    {
                        color = wireColor;
                    }

                    Vector3 world = level.CellCenter3(coord);
                    Vector3 screen = cam.WorldToScreenPoint(world);
                    if (screen.z < 0f) continue;

                    float w = cs.x / (cam.orthographicSize * 2f) * Screen.height * 0.5f;
                    float h = cs.y / (cam.orthographicSize * 2f) * Screen.height * 0.5f;

                    Rect rect = new Rect(
                        screen.x - w, Screen.height - screen.y - h, w * 2f, h * 2f);

                    // 只描边，避免糊住美术资源
                    DrawRectOutline(rect, color, 1f);
                }
            }
        }

        private static Texture2D lineTex;

        private static Texture2D LineTex
        {
            get
            {
                if (lineTex == null)
                {
                    lineTex = new Texture2D(1, 1);
                    lineTex.SetPixel(0, 0, Color.white);
                    lineTex.Apply();
                    lineTex.hideFlags = HideFlags.HideAndDontSave;
                }
                return lineTex;
            }
        }

        private static void DrawRectOutline(Rect rect, Color color, float thickness)
        {
            Color old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(new Rect(rect.xMin, rect.yMin, rect.width, thickness), LineTex);
            GUI.DrawTexture(new Rect(rect.xMin, rect.yMax - thickness, rect.width, thickness), LineTex);
            GUI.DrawTexture(new Rect(rect.xMin, rect.yMin, thickness, rect.height), LineTex);
            GUI.DrawTexture(new Rect(rect.xMax - thickness, rect.yMin, thickness, rect.height), LineTex);
            GUI.color = old;
        }

        private void DrawLegend()
        {
            string text =
                "网格调试：格 " + level.Columns + " x " + level.Rows +
                "  单格 " + level.CellSize.x.ToString("0.000") +
                "\n出生点 " + level.SpawnCell + "   出口 " + level.ExitCell;

            GUI.color = Color.white;
            GUI.Label(new Rect(12f, Screen.height - 46f, 700f, 40f), text);
        }
    }
}
