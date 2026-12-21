using KSP_Log;

using ToolbarControl_NS;

using UnityEngine;

namespace PartSculptor
{
    internal static class Styles
    {
        internal static GUIStyle helpStyle;
        internal static GUIStyle WithoutHelpBackgroundBox;
        internal static GUIStyle internalOverwriteWordWrap;
        internal static GUIStyle internalOverwriteWordWrapError;
        internal static GUIStyle warningStyle;
        internal static GUIStyle internalOverwriteNoWrap;
        internal static GUIStyle errorStyle;
        internal static GUIStyle boldLabel;
        internal static GUIStyle centeredLabel, centeredWrapLabel;
        internal static GUIStyle buttonWrap;
        internal static GUIStyle labelWrap;
        internal static GUIStyle warningWrap;
        internal static GUIStyle headerNoWrap;
        internal static GUIStyle cellStyle;
        internal static GUIStyle textStyle;
        internal static GUIStyle labelWrapNoRich;
        internal static GUIStyle selectionStyle;
        internal static GUIStyle introText, introToggle, introToggleLabel;
        internal static GUIStyle hatchCheckboxStyle, hatchToggleStyle;
        internal static GUIStyle detailStyle, invalidNameStyle, invalidNameUpperLeftStyle, invalidNameTextStyle;
        internal static GUIStyle restartStyle;
        internal static GUIStyle moduleStatusStyle;
        internal static GUIStyle weldActionStyle;
        internal static GUIStyle insetStyle;
        internal static GUIStyle validTitleStyle;
        internal static GUIStyle weldStatusStyle;
        internal static GUIStyle tabStyle;
        internal static GUIStyle weldConfirmationStyle;
        internal static GUIStyle weldPlanReportPreviewStyle;
        internal static GUIStyle editorStyle, styleButtonSettingsStyle, partHeadingStyle, invalidNameBoldStyle, moduleStatusBoldStyle, bodyStyle, titleStyle, headingStyle;
        internal static GUIStyle foldStyle, foldStyleRed, foldStyleYellow;

        private static bool stylesInitialized = false;
        internal static void InitStyles(bool force)
        {
            if (Styles.stylesInitialized && !force)
            {
                return;
            }

            Styles.stylesInitialized = true;

            helpStyle = new GUIStyle(GUI.skin.label) { wordWrap = true, richText = true };

            WithoutHelpBackgroundBox = new GUIStyle(GUI.skin.box);
            WithoutHelpBackgroundBox.normal.background = null;
            WithoutHelpBackgroundBox.hover.background = null;
            WithoutHelpBackgroundBox.active.background = null;
            WithoutHelpBackgroundBox.focused.background = null;
            WithoutHelpBackgroundBox.onNormal.background = null;
            WithoutHelpBackgroundBox.onHover.background = null;
            WithoutHelpBackgroundBox.onActive.background = null;
            WithoutHelpBackgroundBox.onFocused.background = null;

            internalOverwriteWordWrap = new GUIStyle(GUI.skin.label) { wordWrap = true };
            internalOverwriteNoWrap = new GUIStyle(GUI.skin.label) { wordWrap = false };

            internalOverwriteWordWrapError = new GUIStyle(internalOverwriteWordWrap);
            {
                internalOverwriteWordWrapError.fontStyle = FontStyle.Bold;
                internalOverwriteWordWrapError.normal.textColor = Color.red;
            }

            warningStyle = new GUIStyle(GUI.skin.label)
            {
                fontStyle = FontStyle.Bold
            };
            Color amber = new Color32(255, 191, 0, 255);
            warningStyle.normal.textColor = amber;
            warningStyle.hover.textColor = amber;
            warningStyle.active.textColor = amber;
            warningStyle.focused.textColor = amber;

            errorStyle = new GUIStyle(GUI.skin.label)
            {
                fontStyle = FontStyle.Bold,
                wordWrap = true
            };
            errorStyle.normal.textColor = Color.red;

            boldLabel = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
            centeredLabel = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter };
            centeredWrapLabel = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, wordWrap = true };
            buttonWrap = new GUIStyle(GUI.skin.button) { wordWrap = true };
            labelWrap = new GUIStyle(GUI.skin.label) { wordWrap = true };
            warningWrap = new GUIStyle(labelWrapNoRich) { fontStyle = FontStyle.Bold };


            headerNoWrap = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, wordWrap = false };

            cellStyle = new GUIStyle(GUI.skin.label) { wordWrap = false, clipping = TextClipping.Clip };

            textStyle = new GUIStyle(GUI.skin.label)
            {
                wordWrap = true,
                clipping = TextClipping.Clip,
                alignment = TextAnchor.UpperLeft,
                padding = new RectOffset(4, 4, 3, 3)
            };

            labelWrapNoRich = new GUIStyle(GUI.skin.label) { wordWrap = true, richText = false };

            selectionStyle = new GUIStyle(GUI.skin.toggle) { wordWrap = true, fixedHeight = 0f };

            introText = new GUIStyle(GUI.skin.label)
            {
                wordWrap = true,
                richText = true,
                fontSize = 2 * Mathf.Max(16, GUI.skin.label.fontSize),
                fixedWidth = 0f,
                fixedHeight = 0f,
                alignment = TextAnchor.UpperLeft
            };
            // A skin may give its toggle a fixed width intended for just the check mark.
            // Draw the check mark and its clickable label separately across a full footer row.
            introToggle = new GUIStyle(GUI.skin.toggle)
            {
                wordWrap = false,
                fixedWidth = 0f,
                fixedHeight = 0f
            };
            introToggleLabel = new GUIStyle(GUI.skin.label)
            {
                wordWrap = true,
                fontSize = Mathf.Max(20, GUI.skin.label.fontSize),
                fixedWidth = 0f,
                fixedHeight = 0f,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(0, 0, 0, 0)
            };

            hatchCheckboxStyle = new GUIStyle(GUI.skin.toggle)
            {
                wordWrap = false,
                stretchWidth = false,
                stretchHeight = false,
                fixedWidth = 24f,
                fixedHeight = 24f
            };

            hatchToggleStyle = new GUIStyle(GUI.skin.label)
            {
                wordWrap = true,
                stretchWidth = true,
                stretchHeight = false,
                fixedWidth = 0f,
                fixedHeight = 0f,
                alignment = TextAnchor.MiddleLeft
            };
            foreach (var state in new[] { hatchToggleStyle.normal, hatchToggleStyle.hover, hatchToggleStyle.active, hatchToggleStyle.focused,
                hatchToggleStyle.onNormal, hatchToggleStyle.onHover, hatchToggleStyle.onActive, hatchToggleStyle.onFocused })
            {
                state.background = null;
            }

            restartStyle = new GUIStyle(internalOverwriteWordWrap)
            {
                fontSize = Mathf.Max(20, GUI.skin.label.fontSize + 8),
                fontStyle = FontStyle.Bold
            };
            restartStyle.normal.textColor = new Color(1f, 0.75f, 0.05f, 1f);

            detailStyle = new GUIStyle(internalOverwriteWordWrap)
            {
                alignment = TextAnchor.UpperLeft,
                richText = false
            };

            invalidNameStyle = new GUIStyle(internalOverwriteWordWrap)
            {
                fontStyle = FontStyle.Bold
            };
            invalidNameStyle.normal.textColor =
                invalidNameStyle.hover.textColor =
                invalidNameStyle.active.textColor =
                invalidNameStyle.focused.textColor = Color.red;
            invalidNameStyle.onNormal.textColor =
                invalidNameStyle.onHover.textColor =
                invalidNameStyle.onActive.textColor =
                invalidNameStyle.onFocused.textColor = Color.red;

            invalidNameUpperLeftStyle = new GUIStyle(internalOverwriteWordWrap)
            {
                fontStyle = FontStyle.Bold
            };
            invalidNameUpperLeftStyle.normal.textColor =
                invalidNameUpperLeftStyle.hover.textColor =
                invalidNameUpperLeftStyle.active.textColor =
                invalidNameUpperLeftStyle.focused.textColor = Color.red;
            invalidNameUpperLeftStyle.onNormal.textColor =
                invalidNameUpperLeftStyle.onHover.textColor =
                invalidNameUpperLeftStyle.onActive.textColor =
                invalidNameUpperLeftStyle.onFocused.textColor = Color.red;
            invalidNameUpperLeftStyle.alignment = TextAnchor.UpperLeft;
            invalidNameUpperLeftStyle.richText = false;


            invalidNameTextStyle = new GUIStyle(internalOverwriteWordWrap)
            {
                fontStyle = FontStyle.Bold
            };
            invalidNameTextStyle.normal.textColor =
                invalidNameTextStyle.hover.textColor =
                invalidNameTextStyle.active.textColor =
                invalidNameTextStyle.focused.textColor = Color.red;
            invalidNameTextStyle.onNormal.textColor =
                invalidNameTextStyle.onHover.textColor =
                invalidNameTextStyle.onActive.textColor =
                invalidNameTextStyle.onFocused.textColor = Color.red;

            moduleStatusStyle = new GUIStyle(internalOverwriteWordWrap);
            moduleStatusStyle.normal.textColor = Color.yellow;

            weldActionStyle = new GUIStyle(GUI.skin.button) { wordWrap = true, fixedHeight = 0f, fixedWidth = 0f };

            insetStyle = new GUIStyle(GUI.skin.box)
            {
                padding = new RectOffset(6, 6, 6, 6),
                margin = new RectOffset(4, 4, 4, 4),
                border = new RectOffset(2, 2, 2, 2),
                wordWrap = true,
                //stretchWidth = false, // keeps the 1px edges crisp when stretched
                alignment = TextAnchor.UpperLeft
            };
            var tex = MakeInsetTex();
            insetStyle.normal.background = tex;
            insetStyle.onNormal.background = tex;

            validTitleStyle = new GUIStyle(GUI.skin.textField) { richText = false };

            weldStatusStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                wordWrap = false,
                fixedWidth = 0f,
                fixedHeight = 0f,
                padding = new RectOffset(),
                fontSize = 13
            };

            tabStyle = new GUIStyle(GUI.skin.button) { wordWrap = true, fixedWidth = 0f, fixedHeight = 0f };

            weldConfirmationStyle = new GUIStyle(GUI.skin.label) { wordWrap = true, richText = false };

            weldPlanReportPreviewStyle = new GUIStyle(GUI.skin.label) { richText = false, wordWrap = false, alignment = TextAnchor.MiddleLeft };

            editorStyle = new GUIStyle(GUI.skin.textArea) { wordWrap = true, richText = false };

            styleButtonSettingsStyle = new GUIStyle(GUI.skin.button)
            {
                name = "ButtonSettings",
                padding = new RectOffset(1, 1, 1, 1)
            };
            styleButtonSettingsStyle.onNormal.background = styleButtonSettingsStyle.active.background;
            styleButtonSettingsStyle.alignment = TextAnchor.MiddleCenter;
            styleButtonSettingsStyle.normal.textColor = new Color32(177, 193, 205, 255);
            styleButtonSettingsStyle.fontStyle = FontStyle.Bold;

            partHeadingStyle = new GUIStyle(GUI.skin.box)
            {
                alignment = TextAnchor.MiddleLeft,
                wordWrap = true,
                stretchWidth = true
            };


            invalidNameBoldStyle = new GUIStyle(invalidNameStyle)
            {
                fontStyle = FontStyle.Bold
            };
            moduleStatusBoldStyle = new GUIStyle(moduleStatusStyle)
            {
                fontStyle = FontStyle.Bold
            };

            bodyStyle = new GUIStyle(labelWrap) { richText = true, alignment = TextAnchor.UpperLeft };
            titleStyle = new GUIStyle(bodyStyle) { fontStyle = FontStyle.Bold, fontSize = Mathf.Max(18, bodyStyle.fontSize + 4) };
            headingStyle = new GUIStyle(bodyStyle) { fontStyle = FontStyle.Bold, fontSize = Mathf.Max(15, bodyStyle.fontSize + 2) };

            foldStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleLeft,
                wordWrap = true,
                fixedHeight = 0f,
                fontStyle = FontStyle.Bold,
            };
            foldStyle.normal.textColor = Color.white;

            foldStyleRed = new GUIStyle(foldStyle);
            foldStyleRed.normal.textColor = Color.red;

            foldStyleYellow = new GUIStyle(foldStyle);
            ;
            foldStyleYellow.normal.textColor = Color.yellow;

        }


        private static Texture2D MakeInsetTex()
        {
            const int size = 8;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color fill = new Color(0.10f, 0.10f, 0.10f, 1f);
            Color shadow = new Color(0.02f, 0.02f, 0.02f, 1f); // top/left (inner shadow)
            Color light = new Color(0.35f, 0.35f, 0.35f, 1f); // bottom/right (highlight)

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var c = fill;
                    if (y == size - 1 || x == 0)
                    {
                        c = shadow;      // top and left (texture y is bottom-up)
                    }

                    if (y == 0 || x == size - 1)
                    {
                        c = light;       // bottom and right
                    }

                    tex.SetPixel(x, y, c);
                }
            }
            tex.Apply();
            tex.filterMode = FilterMode.Point;
            return tex;
        }
    }

    [KSPAddon(KSPAddon.Startup.MainMenu, true)]
    internal class RegisterToolbar : MonoBehaviour
    {
        public static Log Log = new Log("PartSculptor", Log.LEVEL.ERROR);


        private void Start()
        {
            ToolbarControl.RegisterMod(VesselInspectorHost.ModId, "PartSculptor");

            // Settings.Load may log warnings or errors, so provide a bootstrap logger.
            // Read Settings.cfg before choosing the final log level.
            Log = new Log("PartSculptor", Log.LEVEL.ERROR);
            Settings.Load();
            Log = Settings.DebugLogChanges ? new Log("PartSculptor", Log.LEVEL.DETAIL) : new Log("PartSculptor", Log.LEVEL.ERROR);
        }

        private void OnGUI()
        {
            GUI.skin = HighLogic.Skin;
            ;
            Styles.InitStyles(true);
        }
    }
}
