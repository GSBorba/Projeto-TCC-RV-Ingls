using System.Collections;
using Meta.WitAi;
using Meta.WitAi.Json;
using Oculus.Voice;
using Oculus.VoiceSDK.Utilities;
using UnityEngine;

/// <summary>
/// Keeps an AppVoiceExperience continuously listening: activates it once on enable, then
/// re-activates it every time a voice request cycle finishes (success, failure, timeout or
/// abort), so the user never has to press a button to speak a command. Also logs the key
/// lifecycle events (mic start/stop, transcription, Wit.ai response/intent, errors) so the
/// pipeline can be diagnosed from adb logcat alone.
/// </summary>
public class ContinuousVoiceActivation : MonoBehaviour
{
    private const string LogPrefix = "[ContinuousVoiceActivation]";

    [SerializeField]
    [Tooltip("The AppVoiceExperience component to keep continuously activated.")]
    private AppVoiceExperience appVoiceExperience;

    private const float IdleSecondsBeforeRetry = 1f;

    private float idleSeconds;

    private void OnEnable()
    {
        if (appVoiceExperience == null)
        {
            Debug.LogError($"{LogPrefix} App Voice Experience is not assigned in the Inspector.");
            return;
        }

        appVoiceExperience.VoiceEvents.OnRequestCompleted.AddListener(ReActivate);
        appVoiceExperience.VoiceEvents.OnStartListening.AddListener(LogStartListening);
        appVoiceExperience.VoiceEvents.OnStoppedListening.AddListener(LogStoppedListening);
        appVoiceExperience.VoiceEvents.OnFullTranscription.AddListener(LogTranscription);
        appVoiceExperience.VoiceEvents.OnResponse.AddListener(LogResponse);
        appVoiceExperience.VoiceEvents.OnError.AddListener(LogError);
        appVoiceExperience.VoiceEvents.OnAborted.AddListener(LogAborted);

        Debug.Log($"{LogPrefix} OnEnable. Mic permission granted: {MicPermissionsManager.HasMicPermission()}");
        ActivateIfIdle();
    }

    private void OnDisable()
    {
        if (appVoiceExperience == null)
        {
            return;
        }

        appVoiceExperience.VoiceEvents.OnRequestCompleted.RemoveListener(ReActivate);
        appVoiceExperience.VoiceEvents.OnStartListening.RemoveListener(LogStartListening);
        appVoiceExperience.VoiceEvents.OnStoppedListening.RemoveListener(LogStoppedListening);
        appVoiceExperience.VoiceEvents.OnFullTranscription.RemoveListener(LogTranscription);
        appVoiceExperience.VoiceEvents.OnResponse.RemoveListener(LogResponse);
        appVoiceExperience.VoiceEvents.OnError.RemoveListener(LogError);
        appVoiceExperience.VoiceEvents.OnAborted.RemoveListener(LogAborted);

        // The Voice SDK does not end the running request when its service is disabled or destroyed:
        // the request lives on the SDK's DontDestroyOnLoad web socket client, so after a scene reload
        // (the menu's "Restart") it was left open with no audio feeding it while the new scene's
        // service tried to start its own. Ending it here hands the next scene a clean connection.
        appVoiceExperience.DeactivateAndAbortRequest();
    }

    private void Update()
    {
        if (appVoiceExperience == null)
        {
            return;
        }

        // The loop is otherwise driven only by OnRequestCompleted, so a single Activate() that the
        // SDK refuses (it just returns null, with no event) would stop the listening for good.
        if (appVoiceExperience.Active)
        {
            idleSeconds = 0f;
            return;
        }

        idleSeconds += Time.unscaledDeltaTime;

        if (idleSeconds >= IdleSecondsBeforeRetry)
        {
            idleSeconds = 0f;
            Debug.LogWarning($"{LogPrefix} Not listening for {IdleSecondsBeforeRetry}s. Re-activating.");
            ActivateIfIdle();
        }
    }

    private void ReActivate()
    {
        Debug.Log($"{LogPrefix} Request completed. Re-activating.");
        // AppVoiceExperience.IsRequestActive can still read true for a frame right after
        // OnRequestCompleted fires (its internal request reference hasn't been cleared yet),
        // which made ActivateIfIdle() bail out here and permanently stop the listening loop.
        // Waiting a frame lets that internal state settle before we check it.
        StartCoroutine(ReActivateNextFrame());
    }

    private IEnumerator ReActivateNextFrame()
    {
        yield return null;
        ActivateIfIdle();
    }

    private void ActivateIfIdle()
    {
        if (appVoiceExperience.IsRequestActive)
        {
            Debug.Log($"{LogPrefix} ActivateIfIdle: a request is already active, skipping.");
            return;
        }

        Debug.Log($"{LogPrefix} Calling Activate().");
        appVoiceExperience.Activate();
    }

    private static void LogStartListening()
    {
        Debug.Log($"{LogPrefix} Mic started listening.");
    }

    private static void LogStoppedListening()
    {
        Debug.Log($"{LogPrefix} Mic stopped listening.");
    }

    private static void LogTranscription(string transcription)
    {
        Debug.Log($"{LogPrefix} Full transcription: \"{transcription}\"");
    }

    private static void LogResponse(WitResponseNode response)
    {
        // Kept for diagnostics only: Wit.ai's NLU currently returns an empty "intents" array
        // even for exactly trained utterances (open platform bug wit-ai/wit#2851), so this
        // normally logs an empty name. Command handling is done by CubeVoiceColorController,
        // which parses the transcribed text instead of relying on intents.
        string intentName = response.GetIntentName();
        Debug.Log($"{LogPrefix} Wit.ai response received. Intent: \"{intentName}\"");
    }

    private static void LogError(string error, string message)
    {
        Debug.LogError($"{LogPrefix} Wit.ai error [{error}]: {message}");
    }

    private static void LogAborted()
    {
        Debug.LogWarning($"{LogPrefix} Request aborted.");
    }
}
