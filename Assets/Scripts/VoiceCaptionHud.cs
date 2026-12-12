using UnityEngine;

/// <summary>
/// Where the voice features report what they did with a spoken sentence — or why they did nothing.
///
/// This used to be a head-locked caption at the bottom of the view that also showed the raw
/// transcription. That part moved to the speech bubbles beside each character's head (see
/// <see cref="CharacterSpeechBubble"/>), so nothing is drawn here anymore and the reports go to the
/// log only, where adb logcat picks them up.
///
/// It stays a component, rather than becoming a static class, because the scene still carries one.
/// </summary>
public class VoiceCaptionHud : MonoBehaviour
{
    private const string LogPrefix = "[VoiceCaptionHud]";

    /// <summary>
    /// Logs a line describing what a voice feature did.
    /// </summary>
    /// <param name="message">The message to log.</param>
    public static void Report(string message)
    {
        Debug.Log($"{LogPrefix} {message}");
    }
}
