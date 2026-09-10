using System.Collections.Generic;
using Oculus.Voice;
using UnityEngine;

/// <summary>
/// Changes the color of the LeftCube/RightCube GameObjects in HandsDemoScene in response to
/// spoken commands such as "left green" or "make the right cube blue".
///
/// Wit.ai is used for speech-to-text only: its NLU currently returns an empty "intents" array
/// even for exactly trained utterances (open Wit.ai platform bug, see wit-ai/wit#2851), so
/// Conduit/[MatchIntent] dispatch never fires. Instead this component listens to
/// VoiceEvents.OnFullTranscription and parses the transcribed sentence itself, which is more
/// than enough for the tiny grammar here (2 sides x 3 colors).
/// </summary>
public class CubeVoiceColorController : MonoBehaviour
{
    private const string LogPrefix = "[CubeVoiceColorController]";

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    // Word -> value lookups used by the transcription parser. Extra synonyms can simply be
    // added here if the transcription turns out to use other words for the same thing.
    private static readonly Dictionary<string, CubeSide> SideWords = new Dictionary<string, CubeSide>
    {
        { "left", CubeSide.Left },
        { "right", CubeSide.Right },

        // Homophones Wit.ai returns instead of "right". Speech-to-text picks a spelling from a
        // language model, and with no sentence context to disambiguate them, a bare "right" is
        // regularly transcribed as one of these. This is the most likely reason the right-hand
        // cube commands fail while the left-hand ones work.
        { "write", CubeSide.Right },
        { "rite", CubeSide.Right },
        { "wright", CubeSide.Right },
    };

    private static readonly Dictionary<string, CubeColor> ColorWords = new Dictionary<string, CubeColor>
    {
        { "red", CubeColor.Red },
        { "green", CubeColor.Green },
        { "blue", CubeColor.Blue },

        // Same tolerance for the colors.
        { "read", CubeColor.Red },
        { "blew", CubeColor.Blue },
    };

    [SerializeField]
    [Tooltip("Renderer of the LeftCube GameObject in the scene.")]
    private Renderer leftCubeRenderer;

    [SerializeField]
    [Tooltip("Renderer of the RightCube GameObject in the scene.")]
    private Renderer rightCubeRenderer;

    [SerializeField]
    [Tooltip("Voice experience whose transcriptions are parsed. Left empty, the AppVoiceExperience on this same GameObject is used.")]
    private AppVoiceExperience appVoiceExperience;

    private MaterialPropertyBlock propertyBlock;

    private void Awake()
    {
        propertyBlock = new MaterialPropertyBlock();

        if (leftCubeRenderer == null)
        {
            Debug.LogError($"{LogPrefix} Left Cube Renderer is not assigned in the Inspector.");
        }

        if (rightCubeRenderer == null)
        {
            Debug.LogError($"{LogPrefix} Right Cube Renderer is not assigned in the Inspector.");
        }

        if (appVoiceExperience == null)
        {
            // The scene wires AppVoiceExperience, this component and ContinuousVoiceActivation
            // onto the same "VoiceCommands" GameObject, so no manual wiring is needed.
            appVoiceExperience = GetComponent<AppVoiceExperience>();
        }

        if (appVoiceExperience == null)
        {
            Debug.LogError($"{LogPrefix} No AppVoiceExperience assigned or found on this GameObject; voice commands will not work.");
        }
    }

    private void OnEnable()
    {
        if (appVoiceExperience == null)
        {
            return;
        }

        appVoiceExperience.VoiceEvents.OnFullTranscription.AddListener(HandleTranscription);

        VoiceCaptionHud.Report("Cube color commands ready.");
    }

    private void OnDisable()
    {
        if (appVoiceExperience == null)
        {
            return;
        }

        appVoiceExperience.VoiceEvents.OnFullTranscription.RemoveListener(HandleTranscription);
    }

    /// <summary>
    /// Parses a transcribed sentence and applies every side+color pair found in it.
    /// Words are matched whole (so "bright" never counts as "right") and the side stays
    /// "sticky" until another side word appears, which makes phrasings like "left green",
    /// "make the left cube green" and "turn left red and right blue" all work.
    /// </summary>
    /// <param name="transcription">The full transcription reported by Wit.ai.</param>
    public void HandleTranscription(string transcription)
    {
        if (string.IsNullOrWhiteSpace(transcription))
        {
            return;
        }

        CubeSide? pendingSide = null;
        bool appliedAny = false;
        bool sawOrphanColor = false;

        foreach (string word in Tokenize(transcription))
        {
            if (SideWords.TryGetValue(word, out CubeSide side))
            {
                pendingSide = side;
                continue;
            }

            if (ColorWords.TryGetValue(word, out CubeColor color))
            {
                if (pendingSide.HasValue)
                {
                    SetCubeColor(pendingSide.Value, color);
                    appliedAny = true;
                }
                else
                {
                    sawOrphanColor = true;
                }
            }
        }

        if (appliedAny)
        {
            return;
        }

        if (sawOrphanColor)
        {
            // Worth calling out separately: it means the microphone and the color half of the
            // grammar are fine, and only the side word went missing or came back misspelled.
            VoiceCaptionHud.Report("Heard a color but no side word (left/right).");
        }

        Debug.Log($"{LogPrefix} No cube command found in \"{transcription}\".");
    }

    /// <summary>
    /// Splits a sentence into lowercase, letters-only words so punctuation and casing coming
    /// from the transcription never break the word lookups.
    /// </summary>
    private static IEnumerable<string> Tokenize(string sentence)
    {
        int start = -1;

        for (int i = 0; i <= sentence.Length; i++)
        {
            bool isLetter = i < sentence.Length && char.IsLetter(sentence[i]);

            if (isLetter && start < 0)
            {
                start = i;
            }
            else if (!isLetter && start >= 0)
            {
                yield return sentence.Substring(start, i - start).ToLowerInvariant();
                start = -1;
            }
        }
    }

    /// <summary>
    /// Applies a color to one of the cubes.
    /// </summary>
    /// <param name="side">Which cube to affect (Left or Right).</param>
    /// <param name="color">Which color to apply (Red, Green or Blue).</param>
    public void SetCubeColor(CubeSide side, CubeColor color)
    {
        Renderer targetRenderer = side == CubeSide.Left ? leftCubeRenderer : rightCubeRenderer;

        if (targetRenderer == null)
        {
            VoiceCaptionHud.Report($"Understood '{side} {color}', but no renderer is assigned for the {side} cube.");
            return;
        }

        Color resolvedColor = ResolveColor(color);

        // Use a MaterialPropertyBlock instead of touching targetRenderer.material: both cubes
        // share the URP default "Lit" material asset, and mutating it (or instantiating via
        // .material) would recolor every other object in the project using that same material.
        targetRenderer.GetPropertyBlock(propertyBlock);
        propertyBlock.SetColor(BaseColorId, resolvedColor);
        targetRenderer.SetPropertyBlock(propertyBlock);

        VoiceCaptionHud.Report($"Set {side} cube to {color}.");
    }

    private static Color ResolveColor(CubeColor color)
    {
        switch (color)
        {
            case CubeColor.Red:
                return Color.red;
            case CubeColor.Green:
                return Color.green;
            case CubeColor.Blue:
                return Color.blue;
            default:
                return Color.white;
        }
    }
}
