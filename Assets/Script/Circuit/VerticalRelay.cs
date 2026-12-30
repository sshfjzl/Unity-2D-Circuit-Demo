namespace CircuitGame
{
    /// <summary>
    /// 纵向继电器。逻辑和 HorizontalRelay 完全相同，只是默认轴向为纵向。
    /// 单独给一个组件，是为了在「Add Component」菜单里一眼能找到。
    ///
    /// 默认轴通过 <see cref="DefaultAxis"/> 提供，运行时和编辑器都生效
    /// （不再依赖只在编辑器调用的 OnValidate，打包后行为一致）。
    /// </summary>
    public class VerticalRelay : HorizontalRelay
    {
        protected override RelayAxis DefaultAxis { get { return RelayAxis.Vertical; } }
    }
}
