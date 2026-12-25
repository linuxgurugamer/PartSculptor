using System.Runtime.CompilerServices;
using UnityEngine;

namespace PartSculptor
{
    internal static class OpaqueTooltip
    {
        private static readonly ConditionalWeakTable<GUIStyle, GUIStyle> TextStyles =
            new ConditionalWeakTable<GUIStyle, GUIStyle>();
        private static readonly ConditionalWeakTable<GUIStyle, GUIStyle> BoxStyles =
            new ConditionalWeakTable<GUIStyle, GUIStyle>();
        private static readonly ConditionalWeakTable<GUIStyle, GUIStyle> HoverStyles =
            new ConditionalWeakTable<GUIStyle, GUIStyle>();

        internal static GUIStyle TextStyle(GUIStyle source)
        {
            return TextStyles.GetValue(source, CreateTextStyle);
        }

        private static GUIStyle CreateTextStyle(GUIStyle source)
        {
            var style = new GUIStyle(source);
            style.normal.background = null;
            style.normal.textColor = Color.white;
            return style;
        }

        internal static GUIStyle BoxStyle(GUIStyle source)
        {
            return BoxStyles.GetValue(source, CreateBoxStyle);
        }

        private static GUIStyle CreateBoxStyle(GUIStyle source)
        {
            var style = CreateTextStyle(source);
            style.wordWrap = true;
            style.alignment = TextAnchor.UpperLeft;
            return style;
        }

        private static GUIStyle CreateHoverStyle(GUIStyle source)
        {
            var style = CreateBoxStyle(source);
            style.richText = true;
            style.padding = new RectOffset(8, 8, 5, 5);
            return style;
        }

        internal static void Background(Rect bounds)
        {
            if (Event.current.type != EventType.Repaint) return;
            Color old = GUI.color;
            try
            {
                GUI.color = new Color(0.10f, 0.10f, 0.10f, 1f);
                GUI.DrawTexture(bounds, Texture2D.whiteTexture);
            }
            finally { GUI.color = old; }
        }

        internal static void Label(Rect bounds, GUIContent content, GUIStyle style)
        {
            Color old = GUI.color;
            Color oldContent = GUI.contentColor;
            bool enabled = GUI.enabled;
            try
            {
                GUI.enabled = true;
                GUI.color = Color.white;
                GUI.contentColor = Color.white;
                GUI.Label(bounds, content, style);
            }
            finally { GUI.enabled = enabled; GUI.color = old; GUI.contentColor = oldContent; }
        }

        internal static void Draw(Rect bounds, GUIContent content, GUIStyle style)
        {
            DrawPrepared(bounds, content, TextStyle(style));
        }

        internal static void DrawPrepared(Rect bounds, GUIContent content, GUIStyle style)
        {
            Background(bounds);
            Label(bounds, content, style);
        }

        internal static void Hover(string message, float hostWidth, float hostHeight)
        {
            if (Event.current.type != EventType.Repaint || string.IsNullOrEmpty(message)) return;
            var style = HoverStyles.GetValue(GUI.skin.label, CreateHoverStyle);
            var content = new GUIContent(message);
            float width = Mathf.Min(hostWidth, Mathf.Clamp(style.CalcSize(content).x, 120f, 340f));
            float height = Mathf.Min(hostHeight, Mathf.Max(24f, style.CalcHeight(content, width)));
            Vector2 mouse = Event.current.mousePosition;
            float x = Mathf.Clamp(mouse.x + 16f, 0f, Mathf.Max(0f, hostWidth - width));
            float y = mouse.y + 18f;
            if (y + height > hostHeight) y = mouse.y - height - 8f;
            y = Mathf.Clamp(y, 0f, Mathf.Max(0f, hostHeight - height));
            DrawPrepared(new Rect(x, y, width, height), content, style);
        }
    }
}
