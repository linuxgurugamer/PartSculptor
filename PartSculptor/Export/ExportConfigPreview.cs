using UnityEngine;

namespace PartSculptor
{
    internal enum PreviewAction
    {
        None, Reset, Save, Cancel
    }

    // The caller owns the text, scroll position, baseline and validation policy.
    internal static class ExportConfigPreview
    {
        internal const float ScreenMargin = 8f, Padding = 12f, TitleHeight = 28f, FooterHeight = 44f;
        internal static void Fit(ref Rect previewWindow)
        {
            previewWindow.width = Mathf.Min(760f, Mathf.Max(1f, Screen.width - 2f * ScreenMargin));
            previewWindow.height = Mathf.Min(600f, Mathf.Max(1f, Screen.height - 2f * ScreenMargin));
            previewWindow.x = Mathf.Clamp(previewWindow.x, ScreenMargin, Mathf.Max(ScreenMargin, Screen.width - ScreenMargin - previewWindow.width));
            previewWindow.y = Mathf.Clamp(previewWindow.y, ScreenMargin, Mathf.Max(ScreenMargin, Screen.height - ScreenMargin - previewWindow.height));
        }
        internal static PreviewAction Draw(Rect previewWindow, ref string previewText, string previewStatus, ref Vector2 previewScroll)
        {
            float width = Mathf.Max(1f, previewWindow.width - 2f * Padding);
            var wrap = Styles.labelWrap;
            var editor = Styles.editorStyle;
            string text = previewText ?? "";
            float statusHeight = Mathf.Min(96f, Mathf.Max(42f, wrap.CalcHeight(new GUIContent(previewStatus ?? ""), width)));
            GUI.Label(new Rect(Padding, TitleHeight, width, statusHeight), previewStatus ?? "", wrap);
            float top = TitleHeight + statusHeight + 4f;
            Rect scrollRect = new Rect(Padding, top, width, Mathf.Max(1f, previewWindow.height - top - FooterHeight));
            float textWidth = Mathf.Max(1f, scrollRect.width - 24f);
            float textHeight = Mathf.Max(scrollRect.height, editor.CalcHeight(new GUIContent(text + "\n"), textWidth) + 12f);
            previewScroll = GUI.BeginScrollView(scrollRect, previewScroll, new Rect(0f, 0f, textWidth, textHeight));
            previewText = GUI.TextArea(new Rect(0f, 0f, textWidth, textHeight), text, editor);
            GUI.EndScrollView();
            float y = previewWindow.height - FooterHeight + 5f;
            float h = FooterHeight - 12f;
            float w = Mathf.Max(1f, (width - 8f) / 3f);
            var action = PreviewAction.None;
            if (GUI.Button(new Rect(Padding, y, w, h), global::KSP.Localization.Localizer.Format("#PartSculptor_Reset_to_generated")))
            {
                action = PreviewAction.Reset;
            }

            if (GUI.Button(new Rect(Padding + w + 4f, y, w, h), global::KSP.Localization.Localizer.Format("#PartSculptor_Save")))
            {
                action = PreviewAction.Save;
            }

            if (GUI.Button(new Rect(Padding + 2f * (w + 4f), y, w, h), global::KSP.Localization.Localizer.Format("#PartSculptor_Cancel")) | WindowCloseButton.Draw(previewWindow))
            {
                action = PreviewAction.Cancel;
            }

            GUI.DragWindow(new Rect(0f, 0f, previewWindow.width, TitleHeight));
            return action;
        }
    }
}
