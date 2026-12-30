using System.Text;
using UnityEngine;

namespace CircuitGame
{
    /// <summary>
    /// 关卡体检：把"网格设置和实际场景对不上"的常见问题一次性列出来。
    ///
    /// 主要盯这几件事：
    /// - 主角的碰撞体比一个格子还大 → 会卡在墙里走不动；
    /// - 出生格 / 出口格站不了人；
    /// - 背景里的墙体压到了出生格或出口格；
    /// - 横向格数、单格尺寸、网格实际铺开的范围。
    /// </summary>
    public static class LevelValidator
    {
        public static string Validate(GridLevel level, StepPlayer player)
        {
            if (level == null) return "找不到 GridLevel。";
            if (!level.IsBuilt) level.Build();
            if (!level.IsBuilt) return "网格还没建起来，请检查背景精灵 / 网格范围设置。";

            var sb = new StringBuilder();
            Bounds room = level.RoomBounds;
            Vector2 gridSize = level.GridWorldSize;

            sb.Append("[电路关卡] 网格：")
              .Append(level.Columns).Append(" 列 x ").Append(level.Rows).Append(" 行，")
              .Append("单格 ").Append(level.CellSize.x.ToString("0.0000"))
              .Append(" x ").Append(level.CellSize.y.ToString("0.0000"))
              .Append("（模式 ").Append(level.sizingMode).Append("）");

            // 网格实际铺开的范围，和房间比一比看有没有留空
            float gapX = room.size.x - gridSize.x;
            float gapY = room.size.y - gridSize.y;
            sb.Append("\n  房间 ").Append(room.size.x.ToString("0.000"))
              .Append(" x ").Append(room.size.y.ToString("0.000"))
              .Append("，网格实际铺开 ").Append(gridSize.x.ToString("0.000"))
              .Append(" x ").Append(gridSize.y.ToString("0.000"));

            if (gapY > level.CellSize.y * 0.5f)
            {
                sb.Append("\n  · 纵向还空着 ").Append(gapY.ToString("0.000"))
                  .Append(" 一格多的高度（在房间顶部）。")
                  .Append(level.sizingMode == GridLevel.SizingMode.TargetColumns
                      ? "把「行高拉伸铺满背景」勾上就能铺满；也可以把横向格数调大一点。"
                      : "想铺满可以改用 TargetColumns 模式并勾上拉伸。");
            }
            if (gapX > level.CellSize.x * 0.5f)
            {
                sb.Append("\n  · 横向还空着 ").Append(gapX.ToString("0.000"))
                  .Append("（在房间右侧）。");
            }

            // 主角碰撞体 vs 单格尺寸 —— 这是最容易踩的坑
            if (player != null)
            {
                Vector2 footprint = player.WorldFootprint;
                float cellUnit = Mathf.Min(level.CellSize.x, level.CellSize.y);

                sb.Append("\n  主角碰撞体 ").Append(footprint.x.ToString("0.0000"))
                  .Append(" x ").Append(footprint.y.ToString("0.0000"))
                  .Append("，单格 ").Append(cellUnit.ToString("0.0000"));

                if (cellUnit > 0.0001f && footprint.x > cellUnit * 0.95f)
                {
                    sb.Append("\n  · 【警告】主角碰撞体横向比一格还宽，会走不过一格宽的通道。")
                      .Append("把 GridLevel 的横向格数调小（格子变大），")
                      .Append("或把主角的碰撞体宽度收到单格的 90% 以内。");
                }
                else if (cellUnit > 0.0001f && footprint.x > cellUnit * 0.75f)
                {
                    sb.Append("\n  · 主角碰撞体占了单格 ")
                      .Append((footprint.x / cellUnit * 100f).ToString("0")).Append("%（偏满，能走但不宽裕）。");
                }
            }

            // 出生格 / 出口格
            sb.Append("\n  出生格 ").Append(level.SpawnCell)
              .Append(level.IsWalkable(level.SpawnCell) ? "（可走）" : "（不可走！）")
              .Append("，出口格 ").Append(level.ExitCell)
              .Append(level.IsWalkable(level.ExitCell) ? "（可走）" : "（不可走！）");

            if (!level.IsWalkable(level.SpawnCell))
                sb.Append("\n  · 【警告】出生格被障碍占了，运行时会自动挪到最近能站的格子。");

            if (level.SpawnCell == level.ExitCell)
                sb.Append("\n  · 【警告】出生格和出口格是同一格，开局就直接通关了。");

            // 墙体是否压住了关键格
            CircuitDevice exitDevice = level.GetDevice(level.ExitCell);
            if (exitDevice == null)
                sb.Append("\n  · 出口格上没有 LevelExit 装置（会以 Exit Cell 为准判定胜利）。");

            return sb.ToString();
        }

        /// <summary>在 Console 里打一份体检报告。</summary>
        public static void LogReport(GridLevel level, StepPlayer player, bool onlyOnProblem)
        {
            string report = Validate(level, player);
            bool problem = report.Contains("【警告】");

            if (onlyOnProblem && !problem)
            {
                Debug.Log(report);
                return;
            }

            if (problem) Debug.LogWarning(report);
            else Debug.Log(report);
        }
    }
}
