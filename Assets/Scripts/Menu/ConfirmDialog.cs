using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A YES / NO confirmation shown on top of whatever menu page is open, for actions that cannot be
/// undone: accusing, restarting and quitting.
///
/// It covers the whole menu with a raycast-blocking dim layer, so nothing behind the dialog can be
/// clicked while it is up.
/// </summary>
public class ConfirmDialog
{
    private RectTransform overlay;
    private Text titleText;
    private Text messageText;
    private Action pendingConfirm;

    public bool IsShown => overlay != null && overlay.gameObject.activeSelf;

    public void Build(Transform canvasRoot)
    {
        overlay = MenuUi.CreateRect("Confirm Overlay", canvasRoot);
        MenuUi.Stretch(overlay);
        overlay.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.75f);

        RectTransform dialog = MenuUi.CreateRect("Dialog", overlay);
        dialog.anchorMin = new Vector2(0.08f, 0.33f);
        dialog.anchorMax = new Vector2(0.92f, 0.67f);
        dialog.offsetMin = dialog.offsetMax = Vector2.zero;
        dialog.gameObject.AddComponent<Image>().color = MenuUi.SectionColor;
        MenuUi.AddVerticalLayout(dialog.gameObject, 30, 16f);

        titleText = MenuUi.CreateText(dialog, string.Empty, 40, TextAnchor.MiddleCenter, MenuUi.AccentColor, 56f, FontStyle.Bold);
        messageText = MenuUi.CreateText(dialog, string.Empty, 30, TextAnchor.MiddleCenter, MenuUi.TextColor, 90f);

        RectTransform row = MenuUi.CreateButtonRow(dialog, 78f);
        MenuUi.CreateButton(row, "YES", 78f, Confirm);
        MenuUi.CreateButton(row, "NO", 78f, Hide);

        Hide();
    }

    /// <summary>
    /// Asks the question; <paramref name="onConfirm"/> runs only if the player presses YES.
    /// </summary>
    public void Show(string title, string message, Action onConfirm)
    {
        titleText.text = title;
        messageText.text = message;
        pendingConfirm = onConfirm;

        // Last sibling so it draws over every page, whichever was created later.
        overlay.SetAsLastSibling();
        overlay.gameObject.SetActive(true);
    }

    public void Hide()
    {
        pendingConfirm = null;
        overlay.gameObject.SetActive(false);
    }

    private void Confirm()
    {
        Action action = pendingConfirm;
        Hide();
        action?.Invoke();
    }
}
