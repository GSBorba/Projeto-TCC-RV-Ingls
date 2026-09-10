using System.Collections.Generic;
using Oculus.Voice;
using UnityEngine;

/// <summary>
/// Shared plumbing for a spoken command: finds the voice service, listens to transcriptions,
/// tokenizes them, and calls <see cref="Execute"/> once per utterance when <see cref="Matches"/>
/// recognizes the phrase.
///
/// Wit.ai's NLU returns empty intents (see wit-ai/wit#2851), so every command in this project
/// parses the transcribed text instead. Commands also act on *partial* transcriptions, which
/// Wit.ai streams while the user is still speaking — that is worth roughly a second of latency
/// against waiting for the final result, and the per-utterance latch is what stops the later
/// partials and the final transcription from running the same command several times.
/// </summary>
public abstract class VoiceCommandBehaviour : MonoBehaviour
{
    [Header("Voice")]
    [SerializeField]
    [Tooltip("Voice experience whose transcriptions are parsed. Left empty, one is found on this GameObject, then anywhere in the scene.")]
    private AppVoiceExperience appVoiceExperience;

    [SerializeField]
    [Tooltip("Act as soon as the phrase appears in a partial transcription instead of waiting for the final one. Much more responsive, very slightly more prone to false positives.")]
    private bool triggerOnPartialTranscription = true;

    [SerializeField]
    [Tooltip("Minimum seconds between two activations, so one long sentence cannot fire the command repeatedly.")]
    private float cooldown = 0.4f;

    private readonly List<string> words = new List<string>();
    private float lastTriggerTime = float.NegativeInfinity;
    private bool triggeredThisUtterance;

    /// <summary>Human-readable command name, used in caption and log messages.</summary>
    protected abstract string CommandName { get; }

    /// <summary>
    /// Decides whether a transcription contains this command.
    /// </summary>
    /// <param name="spokenWords">
    /// The transcription split into lowercase, letters-only words. Valid only for the duration of
    /// the call — the list is reused between transcriptions, so do not hold onto it.
    /// </param>
    /// <returns><see langword="true"/> to run the command.</returns>
    protected abstract bool Matches(List<string> spokenWords);

    /// <summary>Runs the command. Called at most once per utterance.</summary>
    protected abstract void Execute();

    /// <summary>
    /// Creates an instance of <typeparamref name="T"/> if the scene has none.
    ///
    /// Subclasses call this from their own <c>[RuntimeInitializeOnLoadMethod]</c>, because
    /// forgetting to add the component is indistinguishable, from inside the headset, from the
    /// command being broken — which has already cost a full build-and-test cycle. Adding the
    /// component to the scene's "VoiceCommands" GameObject is still the right thing to do; when it
    /// is there, this finds it and does nothing.
    /// </summary>
    /// <typeparam name="T">The command component to ensure exists.</typeparam>
    protected static void EnsureInScene<T>() where T : VoiceCommandBehaviour
    {
        if (FindAnyObjectByType<T>(FindObjectsInactive.Include) != null)
        {
            return;
        }

        new GameObject($"{typeof(T).Name} (auto)").AddComponent<T>();
    }

    protected virtual void Awake()
    {
        if (appVoiceExperience == null)
        {
            // The scene keeps everything voice-related on one "VoiceCommands" GameObject, so the
            // local lookup succeeds for properly wired components; the scene-wide search is what
            // lets an auto-bootstrapped instance on its own GameObject still find the service.
            appVoiceExperience = GetComponent<AppVoiceExperience>();
        }

        if (appVoiceExperience == null)
        {
            appVoiceExperience = FindAnyObjectByType<AppVoiceExperience>(FindObjectsInactive.Exclude);
        }

        if (appVoiceExperience == null)
        {
            Debug.LogError($"[{CommandName}] No AppVoiceExperience anywhere in the scene; this command will not work.");
        }
    }

    protected virtual void OnEnable()
    {
        if (appVoiceExperience == null)
        {
            return;
        }

        appVoiceExperience.VoiceEvents.OnPartialTranscription.AddListener(HandlePartialTranscription);
        appVoiceExperience.VoiceEvents.OnFullTranscription.AddListener(HandleFullTranscription);
        appVoiceExperience.VoiceEvents.OnStartListening.AddListener(BeginUtterance);

        // Announced on the caption so the absence of this line is itself the diagnosis.
        VoiceCaptionHud.Report($"{CommandName} command ready.");
    }

    protected virtual void OnDisable()
    {
        if (appVoiceExperience == null)
        {
            return;
        }

        appVoiceExperience.VoiceEvents.OnPartialTranscription.RemoveListener(HandlePartialTranscription);
        appVoiceExperience.VoiceEvents.OnFullTranscription.RemoveListener(HandleFullTranscription);
        appVoiceExperience.VoiceEvents.OnStartListening.RemoveListener(BeginUtterance);
    }

    /// <summary>
    /// Clears the once-per-utterance latch. The microphone restarting is what separates one spoken
    /// command from the next, since partials of a single utterance arrive as a growing string.
    /// </summary>
    private void BeginUtterance()
    {
        triggeredThisUtterance = false;
    }

    private void HandlePartialTranscription(string transcription)
    {
        if (triggerOnPartialTranscription)
        {
            TryTrigger(transcription, "partial");
        }
    }

    private void HandleFullTranscription(string transcription)
    {
        TryTrigger(transcription, "full");

        // The final transcription ends the utterance whether or not it matched, so the next one
        // starts unlatched even if OnStartListening is missed.
        triggeredThisUtterance = false;
    }

    private void TryTrigger(string transcription, string source)
    {
        if (triggeredThisUtterance || string.IsNullOrWhiteSpace(transcription))
        {
            return;
        }

        Tokenize(transcription, words);

        if (!Matches(words))
        {
            return;
        }

        if (Time.time - lastTriggerTime < cooldown)
        {
            Debug.Log($"[{CommandName}] Matched but still on cooldown.");
            return;
        }

        triggeredThisUtterance = true;
        lastTriggerTime = Time.time;

        Debug.Log($"[{CommandName}] Matched in {source} transcription \"{transcription}\".");
        Execute();
    }

    /// <summary>
    /// Splits a sentence into lowercase, letters-only words, so punctuation and casing coming from
    /// the transcription never break the word comparisons.
    /// </summary>
    /// <param name="sentence">The sentence to split.</param>
    /// <param name="destination">List to fill. Cleared first.</param>
    protected static void Tokenize(string sentence, List<string> destination)
    {
        SpokenText.Tokenize(sentence, destination);
    }

    /// <summary>
    /// Tests for a two-word phrase that speech-to-text may also return as a single joined word,
    /// tolerating a trailing plural on the last part.
    /// </summary>
    /// <param name="spokenWords">Tokenized transcription.</param>
    /// <param name="first">First word of the phrase.</param>
    /// <param name="second">Second word of the phrase.</param>
    /// <returns><see langword="true"/> if the phrase is present.</returns>
    protected static bool ContainsPhrase(List<string> spokenWords, string first, string second)
    {
        string joined = first + second;

        for (int i = 0; i < spokenWords.Count; i++)
        {
            string word = spokenWords[i];

            if (word == joined || word == joined + "s")
            {
                return true;
            }

            if (word != first || i + 1 >= spokenWords.Count)
            {
                continue;
            }

            string next = spokenWords[i + 1];

            if (next == second || next == second + "s")
            {
                return true;
            }
        }

        return false;
    }
}
