using UnityEngine;
using UnityEngine.UI;

namespace CircuitGame
{
    public static class RuntimeUiFontFix
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Apply()
        {
            Font font = Resources.Load<Font>("RuntimeUIFont");
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) return;
            foreach (Text text in Object.FindObjectsByType<Text>(FindObjectsInactive.Include))
        {
            if (text == null) continue;
            text.enabled = true;
            text.font = font;
            Color color = text.color;
            color.a = Mathf.Max(color.a, 1f);
            text.color = color;
            if (text.transform.parent != null && text.transform.parent.GetComponent<Button>() != null)
                text.color = new Color(0.06f, 0.07f, 0.1f, 1f);
        }
        foreach (Canvas canvas in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include))
        {
            if (canvas == null) continue;
            canvas.enabled = true;
            Transform t = canvas.transform;
            while (t != null && t.parent != null)
            {
                RectTransform rt = t as RectTransform;
                if (rt != null && rt.localScale == Vector3.zero) rt.localScale = Vector3.one;
                t = t.parent;
            }
        }
        }
    }
}
