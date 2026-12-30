using UnityEngine;

namespace CircuitGame
{
    /// <summary>
    /// 一个会往上飘然后淡出的世界空间文字，用来做受伤反馈。
    /// 不依赖 UI Canvas，直接挂在被电到的格子上。
    /// </summary>
    public class FloatingText : MonoBehaviour
    {
        public float lifetime = 0.9f;
        public float riseSpeed = 0.9f;

        private TextMesh mesh;
        private Color startColor;
        private float age;

        public static FloatingText SpawnAt(Vector3 worldPosition, string text, Color color)
        {
            GameObject go = new GameObject("FloatingText");
            go.transform.position = worldPosition;

            FloatingText ft = go.AddComponent<FloatingText>();
            ft.Init(text, color);
            return ft;
        }

        public void Init(string text, Color color)
        {
            if (string.IsNullOrEmpty(text)) text = "!";

            mesh = gameObject.AddComponent<TextMesh>();
            mesh.text = text;
            mesh.fontSize = 64;
            mesh.characterSize = 0.02f;
            mesh.anchor = TextAnchor.MiddleCenter;
            mesh.alignment = TextAlignment.Center;
            mesh.color = color;

            MeshRenderer mr = GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.sortingOrder = 20;
                if (mesh.font != null)
                    mr.sharedMaterial = mesh.font.material;
            }

            startColor = color;
            age = 0f;
        }

        private void Update()
        {
            age += Time.deltaTime;
            transform.position += Vector3.up * (riseSpeed * Time.deltaTime);

            if (mesh != null)
            {
                float t = Mathf.Clamp01(age / Mathf.Max(0.01f, lifetime));
                Color c = startColor;
                c.a = 1f - t;
                mesh.color = c;
            }

            if (age >= lifetime)
                Destroy(gameObject);
        }
    }
}
