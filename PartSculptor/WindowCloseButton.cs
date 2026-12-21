using UnityEngine;

namespace PartSculptor
{
    // One shared title-bar button, using the active window's skin.
    internal static class WindowCloseButton
    {
        //static GUIStyle styleButtonSettings;
        //static GUIStyle styleButtonSource;

        internal static bool Draw(Rect modWindowRect)
        {
            return DrawButton(new Rect(modWindowRect.width - 32, 2, 30, 20), "X");
        }

        internal static bool DrawHelp()
        {
            return DrawButton(new Rect(2, 2, 30, 20), "?");
        }

        private static bool DrawButton(Rect rect, string label)
        {
            return GUI.Button(rect, label, Styles.styleButtonSettingsStyle);
        }
    }
}
