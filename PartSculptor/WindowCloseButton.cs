using UnityEngine;

namespace PartSculptor
{
    // One shared title-bar button, using the active window's skin.
    internal static class WindowCloseButton
    {
        static GUIStyle styleButtonSettings;
        static GUIStyle styleButtonSource;

        internal static bool Draw(Rect modWindowRect)
        {
            return DrawButton(new Rect(modWindowRect.width - 32, 2, 30, 20), "X");
        }

        internal static bool DrawHelp()
        {
            return DrawButton(new Rect(2, 2, 30, 20), "?");
        }

        static bool DrawButton(Rect rect, string label)
        {
            GUIStyle styleButton = GUI.skin.button;
            if (styleButtonSettings == null || !ReferenceEquals(styleButtonSource, styleButton))
            {
                styleButtonSource = styleButton;
                styleButtonSettings = new GUIStyle(styleButton);
                styleButtonSettings.name = "ButtonSettings";
                styleButtonSettings.padding = new RectOffset(1, 1, 1, 1);
                styleButtonSettings.onNormal.background = styleButtonSettings.active.background;
                styleButtonSettings.alignment = TextAnchor.MiddleCenter;
                styleButtonSettings.normal.textColor = new Color32(177, 193, 205, 255);
                styleButtonSettings.fontStyle = FontStyle.Bold;
            }
            return GUI.Button(rect, label, styleButtonSettings);
        }
    }
}
