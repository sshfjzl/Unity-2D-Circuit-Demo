using UnityEngine;

namespace CircuitGame
{
    /// <summary>
    /// 电线每个格子用哪一种贴图。
    /// 值是按"这一格连了几个方向"区分的形状。
    /// </summary>
    public enum WireShape
    {
        /// <summary>横向直条（左右连）。</summary>
        Horizontal = 0,
        /// <summary>纵向直条（上下连）。</summary>
        Vertical = 1,
        /// <summary>右上直角。</summary>
        CornerUR = 2,
        /// <summary>右下直角。</summary>
        CornerDR = 3,
        /// <summary>左下直角。</summary>
        CornerDL = 4,
        /// <summary>左上直角。</summary>
        CornerUL = 5,
        /// <summary>只有一个方向连出来的"接线头"（贴图可选，留空自动用直条）。</summary>
        EndUp = 6,
        EndRight = 7,
        EndDown = 8,
        EndLeft = 9,
        /// <summary>三个方向都连（T 型，贴图可选，留空自动用直条）。</summary>
        TeeUp = 10,
        TeeRight = 11,
        TeeDown = 12,
        TeeLeft = 13
    }

    /// <summary>
    /// 电线外观配置。挂在 CircuitRoot 上即可（不挂也能跑，用代码生成的占位线条）。
    ///
    /// **上贴图的方法**：
    /// 1. 在 CircuitRoot 上 Add Component → Wire Style；
    /// 2. 把美术给的"没通电电线"贴图拖到 Off Sprites 对应的形状里；
    /// 3. 把"已通电电线"贴图拖到 On Sprites 对应的形状里。
    ///
    /// 最少只需要给 Horizontal / Vertical / 四个 Corner 共 6 个形状配图，
    /// 接线头和 T 型留空会自动退回用直条，不影响任何玩法。
    ///
    /// 每个格子都以格子中心为锚点、铺满一格，贴图建议做成正方形。
    /// </summary>
    [DisallowMultipleComponent]
    public class WireStyle : MonoBehaviour
    {
        [Header("颜色（不配贴图时就是靠这两个颜色区分通没通电）")]
        public Color offColor = new Color(0.32f, 0.35f, 0.42f, 1f);
        public Color onColor = new Color(1f, 0.78f, 0.25f, 1f);

        [Tooltip("用你自己的贴图时：勾上 = 也给贴图染色；取消 = 保留贴图原色。" +
                 "用代码生成的占位线条时，永远按上面两个颜色显示，不受这个开关影响。")]
        public bool tintSprites = true;

        [Header("没通电的电线贴图（14 个形状，最少配前 6 个）")]
        public Sprite[] offSprites = new Sprite[14];

        [Header("已通电的电线贴图（14 个形状，最少配前 6 个）")]
        public Sprite[] onSprites = new Sprite[14];

        [Header("排序 / 遮挡层（完全由你设置）")]
        [Tooltip("电线用的 Sorting Layer 名字。留空 = 不改，用 Unity 默认层。")]
        public string sortingLayerName = "";

        [Tooltip("电线用的 Order in Layer。\n" +
                 "电线是运行时按格子生成的，所以只能在这里给它一个排序值。\n" +
                 "脚本**不会**去改场景里任何 SpriteRenderer 的排序 —— 装置、主角、背景都由你自己设。")]
        public int sortingOrder = 1;

        private static WireStyle instance;

        private void Awake()
        {
            // 打包后 OnValidate 不会执行，所以数组必须在这里保证尺寸正确。
            EnsureArrays();
        }

        /// <summary>
        /// 把本配置里的排序值套到一条电线格子的 SpriteRenderer 上。
        /// 只写传进来的这个渲染器（它是运行时生成的），不碰场景里任何东西。
        /// </summary>
        public void ApplySorting(SpriteRenderer sr, int extraOrder)
        {
            if (sr == null) return;

            if (!string.IsNullOrEmpty(sortingLayerName))
                sr.sortingLayerName = sortingLayerName;

            sr.sortingOrder = sortingOrder + extraOrder;
        }

        /// <summary>场景里找一个 WireStyle，找不到就返回 null（调用方用默认值）。</summary>
        public static WireStyle Find()
        {
            if (instance != null) return instance;
            instance = Object.FindFirstObjectByType<WireStyle>();
            return instance;
        }

        private void OnEnable()
        {
            instance = this;
        }

        // 代码生成的占位贴图
        private Sprite[] generatedOff = new Sprite[14];
        private Sprite[] generatedOn = new Sprite[14];

        public Color ColorFor(bool powered)
        {
            return powered ? onColor : offColor;
        }

        /// <summary>
        /// 取某个形状的贴图。传 powered 决定用亮的那套还是暗的那套。
        /// 没配就退回到更简单的形状，最后实在没有就用代码生成的线条。
        /// </summary>
        public Sprite GetSprite(WireShape shape, bool powered)
        {
            Sprite[] custom = powered ? onSprites : offSprites;
            Sprite[] generated = powered ? generatedOn : generatedOff;

            Sprite s = Pick(custom, (int)shape);
            if (s != null) return s;

            // 没配这个形状，退回更简单的形状
            WireShape fallback = FallbackFor(shape);
            if (fallback != shape)
            {
                s = Pick(custom, (int)fallback);
                if (s != null) return s;
            }

            // 都没有 -> 用生成的占位线条
            if (generated[(int)shape] == null)
                generated[(int)shape] = WirePlaceholderFactory.CreateTile(shape, powered);

            return generated[(int)shape];
        }

        private static Sprite Pick(Sprite[] arr, int index)
        {
            if (arr == null || index < 0 || index >= arr.Length) return null;
            return arr[index];
        }

        /// <summary>
        /// 这个形状现在用的是不是"代码生成的占位线条"（而不是你配的贴图）。
        /// 用占位线条时，渲染器会强制套用 未通电/已通电 颜色。
        /// </summary>
        public bool IsGeneratedSprite(WireShape shape, bool powered)
        {
            Sprite[] custom = powered ? onSprites : offSprites;

            if (Pick(custom, (int)shape) != null) return false;

            WireShape fallback = FallbackFor(shape);
            if (fallback != shape && Pick(custom, (int)fallback) != null) return false;

            return true;
        }

        /// <summary>形状退级：T 型 -> 直条；接线头 -> 直条；直角保持。</summary>
        private static WireShape FallbackFor(WireShape shape)
        {
            switch (shape)
            {
                case WireShape.TeeUp:
                case WireShape.TeeDown:
                    return WireShape.Vertical;

                case WireShape.TeeRight:
                case WireShape.TeeLeft:
                    return WireShape.Horizontal;

                case WireShape.EndUp:
                case WireShape.EndDown:
                    return WireShape.Vertical;

                case WireShape.EndLeft:
                case WireShape.EndRight:
                    return WireShape.Horizontal;

                default:
                    return shape;
            }
        }

        /// <summary>编辑器里点这个可以补齐数组长度。</summary>
        public void EnsureArrays()
        {
            if (offSprites == null || offSprites.Length != 14) Resize(ref offSprites);
            if (onSprites == null || onSprites.Length != 14) Resize(ref onSprites);
        }

        private static void Resize(ref Sprite[] arr)
        {
            Sprite[] old = arr;
            arr = new Sprite[14];
            if (old == null) return;
            for (int i = 0; i < arr.Length && i < old.Length; i++)
                arr[i] = old[i];
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            EnsureArrays();
        }
#endif
    }

    /// <summary>
    /// 没配贴图时，用代码画一根细线当占位电线。
    /// 已经彻底不再用 LineRenderer，每条电线都是按格子贴图。
    /// </summary>
    public static class WirePlaceholderFactory
    {
        private const int Size = 32;
        private const int HalfWidth = 3;

        private static Sprite[] cache = new Sprite[28]; // 14 形状 x 2 状态

        public static Sprite CreateTile(WireShape shape, bool powered)
        {
            int key = (int)shape * 2 + (powered ? 1 : 0);
            if (cache[key] != null) return cache[key];

            Texture2D tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;

            Color32 clear = new Color32(0, 0, 0, 0);

            // 纯白：SpriteRenderer.color 乘上去之后，显示的就是 WireStyle 里调的
            // 未通电 / 已通电 颜色本身，不会被占位色二次压暗。
            Color32 ink = new Color32(255, 255, 255, 255);

            Color32[] px = new Color32[Size * Size];
            for (int i = 0; i < px.Length; i++) px[i] = clear;

            int mid = Size / 2;

            // 中心一小块，保证拐角处连得上
            FillRect(px, mid - HalfWidth, mid - HalfWidth, HalfWidth * 2 + 1, HalfWidth * 2 + 1, ink);

            bool up, right, down, left;
            SocketDirections(shape, out up, out right, out down, out left);

            if (up) FillRect(px, mid - HalfWidth, mid, HalfWidth * 2 + 1, mid + 1, ink);
            if (down) FillRect(px, mid - HalfWidth, 0, HalfWidth * 2 + 1, mid + 1, ink);
            if (right) FillRect(px, mid, mid - HalfWidth, mid + 1, HalfWidth * 2 + 1, ink);
            if (left) FillRect(px, 0, mid - HalfWidth, mid + 1, HalfWidth * 2 + 1, ink);

            tex.SetPixels32(px);
            tex.Apply();
            tex.hideFlags = HideFlags.HideAndDontSave;

            Sprite sprite = Sprite.Create(
                tex, new Rect(0f, 0f, Size, Size), new Vector2(0.5f, 0.5f), Size);
            sprite.name = "WirePlaceholder_" + shape + (powered ? "_On" : "_Off");
            sprite.hideFlags = HideFlags.HideAndDontSave;

            cache[key] = sprite;
            return sprite;
        }

        private static void FillRect(Color32[] px, int x0, int y0, int w, int h, Color32 c)
        {
            for (int y = y0; y < y0 + h; y++)
            {
                if (y < 0 || y >= Size) continue;
                for (int x = x0; x < x0 + w; x++)
                {
                    if (x < 0 || x >= Size) continue;
                    px[y * Size + x] = c;
                }
            }
        }

        /// <summary>这个形状往哪几个方向伸出去。</summary>
        public static void SocketDirections(
            WireShape shape, out bool up, out bool right, out bool down, out bool left)
        {
            up = right = down = left = false;

            switch (shape)
            {
                case WireShape.Horizontal:
                    left = right = true;
                    break;

                case WireShape.Vertical:
                    up = down = true;
                    break;

                case WireShape.CornerUR:
                    up = right = true;
                    break;

                case WireShape.CornerDR:
                    down = right = true;
                    break;

                case WireShape.CornerDL:
                    down = left = true;
                    break;

                case WireShape.CornerUL:
                    up = left = true;
                    break;

                case WireShape.EndUp:
                    up = true;
                    break;

                case WireShape.EndRight:
                    right = true;
                    break;

                case WireShape.EndDown:
                    down = true;
                    break;

                case WireShape.EndLeft:
                    left = true;
                    break;

                case WireShape.TeeUp:
                    up = left = right = true;
                    break;

                case WireShape.TeeRight:
                    right = up = down = true;
                    break;

                case WireShape.TeeDown:
                    down = left = right = true;
                    break;

                case WireShape.TeeLeft:
                    left = up = down = true;
                    break;
            }
        }
    }
}
