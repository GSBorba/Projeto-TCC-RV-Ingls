using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Finds a font for the runtime-built UI in this project.
///
/// TextMeshPro is not set up here (no TMP Settings and no essential resources imported), so all
/// in-world text uses legacy <see cref="Text"/> with a built-in font, which is therefore always in
/// the build.
/// </summary>
public static class BuiltinFont
{
    private static Font cached;

    /// <summary>
    /// Returns a usable built-in font, or <see langword="null"/> if the project somehow has none.
    /// </summary>
    public static Font Resolve()
    {
        if (cached != null)
        {
            return cached;
        }

        // Unity 2022 renamed the built-in Arial to LegacyRuntime.ttf; the old name is tried second
        // so this keeps working if the project is ever opened on an older editor.
        cached = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        if (cached == null)
        {
            cached = Resources.GetBuiltinResource<Font>("Arial.ttf");
        }

        if (cached == null)
        {
            // Last resort: borrow the font off any label already in the scene.
            Text existing = Object.FindAnyObjectByType<Text>(FindObjectsInactive.Include);
            cached = existing != null ? existing.font : null;
        }

        if (cached == null)
        {
            Debug.LogError("[BuiltinFont] No built-in font available; runtime text will be invisible.");
        }

        return cached;
    }
}
