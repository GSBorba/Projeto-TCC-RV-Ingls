using System;
using System.Collections.Generic;
using Oculus.Voice;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Lets one character answer the player out loud, with the answer shown in a speech bubble beside
/// its head and what the player said in another one on the other side.
///
/// The character only listens while the player is standing inside its talk zone: a small circle
/// in front of it, drawn on the floor so it is obvious where a conversation can happen. When the
/// player speaks inside that zone, the transcribed sentence is matched against this character's
/// <see cref="questions"/> and the matching answer is shown for <see cref="answerSeconds"/>;
/// anything else gets <see cref="fallbackAnswer"/>.
///
/// Wit.ai is used for speech-to-text only — its NLU returns empty intents (see wit-ai/wit#2851) —
/// so matching is done on the words of the transcription, like every other voice feature here.
/// Unlike the one-phrase commands, this one only acts on the *final* transcription: a partial one
/// is by definition an unfinished sentence, and answering "I did not understand" to the first half
/// of a question the player is still asking would be wrong.
/// </summary>
public class CharacterVoiceResponder : MonoBehaviour
{
    private const string LogPrefix = "[CharacterVoiceResponder]";

    /// <summary>
    /// Every responder that is currently enabled, used to make sure a single spoken sentence is
    /// answered by one character only — the nearest one — if two talk zones ever overlap.
    /// </summary>
    private static readonly List<CharacterVoiceResponder> ActiveResponders = new List<CharacterVoiceResponder>();

    /// <summary>One question this character recognizes, and what it answers.</summary>
    [Serializable]
    public class SpokenQuestion
    {
        [Tooltip("What this entry is, for the Inspector and the logs. Not matched against speech.")]
        public string label;

        [Tooltip("The sentence must contain a word from every group here. Inside a group, write alternatives separated by '|' — useful for the homophones speech-to-text returns, e.g. \"night|knight\".")]
        public string[] wordGroups;

        [TextArea(1, 3)]
        [Tooltip("What the character replies. Shown over its head.")]
        public string answer;

        [Tooltip("Optional. The character's recorded voice for this answer, played while the text is up.")]
        public AudioClip clip;
    }

    [Header("Character")]
    [SerializeField]
    [Tooltip("Name used in the logs and written on the character's speech bubble. Left empty, the GameObject's name is used.")]
    private string characterName;

    [SerializeField]
    [Tooltip("Transform at the character's feet, facing the way the character looks. It carries the talk zone and the speech bubble. Left empty, the first child is used, then this GameObject.")]
    private Transform characterRoot;

    [Header("Dialogue")]
    [SerializeField]
    [Tooltip("Questions this character recognizes. The first match wins.")]
    private List<SpokenQuestion> questions = new List<SpokenQuestion>();

    [SerializeField]
    [TextArea(1, 3)]
    [Tooltip("Answer when the player says something that matches no question.")]
    private string fallbackAnswer = "I'm sorry, I didn't understand what you said.";

    [SerializeField]
    [Tooltip("Optional. Voice line played with the fallback answer.")]
    private AudioClip fallbackClip;

    [SerializeField]
    [Tooltip("Seconds the answer stays over the character's head. A longer recording keeps it up until it finishes.")]
    private float answerSeconds = 10f;

    [SerializeField]
    [Tooltip("Minimum seconds between two answers, so one long sentence cannot be answered twice.")]
    private float cooldown = 1f;

    [Header("Talk zone")]
    [SerializeField]
    [Tooltip("Radius in meters of the circle the player has to stand in to be heard.")]
    private float zoneRadius = 1.1f;

    [SerializeField]
    [Tooltip("How far in front of the character the circle sits, in meters. This is what makes the character only answer when you face it. Negative values move the circle behind it.")]
    private float zoneForwardOffset = 0.8f;

    [SerializeField]
    [Tooltip("Height in meters of the talk zone above the character's floor. The player's head has to be between that floor and this height, so someone on the floor below or above, right under or over the circle, is not heard.")]
    private float zoneHeight = 2.5f;

    [SerializeField]
    [Tooltip("Draws the talk zone on the floor. Debug aid — turn it off once the zones are placed.")]
    private bool showZone = true;

    [SerializeField]
    [Tooltip("Color of the drawn talk zone.")]
    private Color zoneColor = new Color(0.25f, 0.85f, 1f, 0.28f);

    [Header("Speech bubbles")]
    [SerializeField]
    [Tooltip("Meters above the character's feet of the bottom edge of the two speech bubbles, which sit on either side of the head and grow upward. Roughly chin height.")]
    private float bubbleHeight = 1.6f;

    [SerializeField]
    [Tooltip("Color of this character's speech bubble. Left fully transparent, each character in the scene is given a different one automatically.")]
    private Color bubbleColor = new Color(0f, 0f, 0f, 0f);

    [Header("Voice playback")]
    [SerializeField]
    [Tooltip("Audio source the answers are played through. Left empty, one is built at the character's mouth height.")]
    private AudioSource voiceSource;

    [SerializeField]
    [Tooltip("Meters above the character's feet the voice comes from, when the audio source is built automatically.")]
    private float voiceHeight = 1.6f;

    [SerializeField]
    [Tooltip("Meters beyond which the voice can no longer be heard.")]
    private float voiceMaxDistance = 12f;

    [SerializeField]
    [Tooltip("Extra seconds after a line finishes during which the character ignores the microphone, so it cannot answer its own voice.")]
    private float selfEchoGuard = 0.75f;

    [Header("Voice service")]
    [SerializeField]
    [Tooltip("Voice experience whose transcriptions are parsed. Left empty, one is found anywhere in the scene.")]
    private AppVoiceExperience appVoiceExperience;

    private readonly List<string> words = new List<string>();
    private CharacterSpeechBubble bubble;
    private GameObject zoneVisual;
    private float lastAnswerTime = float.NegativeInfinity;
    private float ignoreTranscriptionsUntil;

    /// <summary>Center of the talk zone, on the floor in front of the character.</summary>
    private Vector3 ZoneCenter => characterRoot.position + characterRoot.forward * zoneForwardOffset;

    private string DisplayName => string.IsNullOrWhiteSpace(characterName) ? gameObject.name : characterName;

    /// <summary>
    /// Fills in the two questions the scene starts with when the component is added in the Editor,
    /// so only the answers have to be typed.
    /// </summary>
    private void Reset()
    {
        questions = BuildDefaultQuestions();
    }

    /// <summary>
    /// The question list this project starts from: what the player can ask every character.
    /// </summary>
    /// <returns>A fresh list, with the answers left empty.</returns>
    public static List<SpokenQuestion> BuildDefaultQuestions()
    {
        return new List<SpokenQuestion>
        {
            new SpokenQuestion
            {
                label = "What's your name?",

                // "what's" is transcribed as "what" + "s", and "name" alone is specific enough here
                // that no second group is needed to keep this from matching the other question.
                wordGroups = new[] { "name|names" },
                answer = string.Empty,
            },
            new SpokenQuestion
            {
                label = "Where were you last night?",

                // "night" is easily transcribed "knight" in this medieval-sounding scene, and
                // "where"/"wear" and "were"/"was" are the usual homophones for the rest.
                wordGroups = new[] { "where|wear|were|was", "night|knight|nights|evening|yesterday" },
                answer = string.Empty,
            },
        };
    }

    private void Awake()
    {
        if (characterRoot == null)
        {
            // The scene keeps each character as an empty "Character N" holder with the model as its
            // only child, and it is the model that stands on the floor facing the room — the holder
            // itself sits at an arbitrary offset, so the zone must not be built from it.
            characterRoot = transform.childCount > 0 ? transform.GetChild(0) : transform;
        }

        if (appVoiceExperience == null)
        {
            appVoiceExperience = FindAnyObjectByType<AppVoiceExperience>(FindObjectsInactive.Exclude);
        }

        if (appVoiceExperience == null)
        {
            Debug.LogError($"{LogPrefix} {DisplayName}: no AppVoiceExperience anywhere in the scene; this character will never answer.");
        }
    }

    private void Start()
    {
        bubble = CharacterSpeechBubble.Create(characterRoot, bubbleHeight, DisplayName, ResolveBubbleColor());

        if (voiceSource == null)
        {
            voiceSource = BuildVoiceSource();
        }

        if (showZone)
        {
            BuildZoneVisual();
        }
    }

    private void OnEnable()
    {
        ActiveResponders.Add(this);

        if (appVoiceExperience == null)
        {
            return;
        }

        appVoiceExperience.VoiceEvents.OnPartialTranscription.AddListener(HandlePartialTranscription);
        appVoiceExperience.VoiceEvents.OnFullTranscription.AddListener(HandleFullTranscription);
    }

    private void OnDisable()
    {
        ActiveResponders.Remove(this);

        if (bubble != null)
        {
            bubble.SetPlayerPresent(false);
        }

        if (appVoiceExperience == null)
        {
            return;
        }

        appVoiceExperience.VoiceEvents.OnPartialTranscription.RemoveListener(HandlePartialTranscription);
        appVoiceExperience.VoiceEvents.OnFullTranscription.RemoveListener(HandleFullTranscription);
    }

    private void Update()
    {
        if (bubble == null)
        {
            return;
        }

        // The player's bubble belongs to whichever character would answer them right now, which is
        // the same test the answer itself goes through.
        bubble.SetPlayerPresent(TryGetPlayerDistance(out float distance) && IsNearestListener(distance));
    }

    /// <summary>
    /// Picks the accent color of this character's speech bubble: the one set in the Inspector, or
    /// else one from the shared palette that no other character in the scene gets.
    /// </summary>
    private Color ResolveBubbleColor()
    {
        if (bubbleColor.a > 0f)
        {
            return bubbleColor;
        }

        // Ranking by name rather than by creation order keeps each character on the same color from
        // one run to the next, and after the menu's "Restart".
        int rank = 0;

        foreach (CharacterVoiceResponder other in FindObjectsByType<CharacterVoiceResponder>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (other != this && string.CompareOrdinal(other.DisplayName, DisplayName) < 0)
            {
                rank++;
            }
        }

        return CharacterSpeechBubble.Palette[rank % CharacterSpeechBubble.Palette.Length];
    }

    private void HandlePartialTranscription(string transcription)
    {
        // Empty partials arrive routinely between utterances, and while this character is talking
        // the microphone is mostly hearing the character.
        if (bubble == null || string.IsNullOrWhiteSpace(transcription) || Time.time < ignoreTranscriptionsUntil)
        {
            return;
        }

        bubble.ShowPlayerPartial(transcription);
    }

    private void HandleFullTranscription(string transcription)
    {
        // Silent listening cycles end with an empty transcription; that is not the player saying
        // something the character failed to understand.
        if (string.IsNullOrWhiteSpace(transcription))
        {
            return;
        }

        if (Time.time < ignoreTranscriptionsUntil)
        {
            Debug.Log($"{LogPrefix} {DisplayName}: still speaking, ignoring \"{transcription}\".");
            return;
        }

        if (Time.time - lastAnswerTime < cooldown)
        {
            return;
        }

        if (!TryGetPlayerDistance(out float distance))
        {
            return;
        }

        if (!IsNearestListener(distance))
        {
            Debug.Log($"{LogPrefix} {DisplayName}: another character is closer to the player, staying quiet.");
            return;
        }

        SpokenText.Tokenize(transcription, words);

        SpokenQuestion match = FindQuestion(words);
        string answer = match != null ? match.answer : fallbackAnswer;

        if (string.IsNullOrWhiteSpace(answer))
        {
            Debug.LogWarning($"{LogPrefix} {DisplayName}: matched \"{match?.label}\" but no answer is set for it.");
            return;
        }

        lastAnswerTime = Time.time;

        AudioClip voiceLine = match != null ? match.clip : fallbackClip;

        // A recording that runs past the ten seconds the text is meant to stay up would otherwise
        // leave the character talking to an empty bubble.
        float bubbleSeconds = voiceLine != null ? Mathf.Max(answerSeconds, voiceLine.length) : answerSeconds;

        string matchedLabel = match != null ? match.label : "(no question matched)";
        Debug.Log($"{LogPrefix} {DisplayName} heard \"{transcription}\" -> {matchedLabel} -> \"{answer}\".");
        VoiceCaptionHud.Report($"{DisplayName}: {answer}");

        if (bubble != null)
        {
            // The question stays up beside its answer for just as long, so the two read as one
            // exchange.
            bubble.ShowPlayerFinal(transcription, bubbleSeconds);
            bubble.ShowReply(answer, bubbleSeconds);
        }

        PlayVoiceLine(voiceLine);
    }

    /// <summary>
    /// Plays one recorded answer, and stops the character from hearing itself say it.
    /// </summary>
    /// <param name="voiceLine">The recording, or <see langword="null"/> to show the text only.</param>
    private void PlayVoiceLine(AudioClip voiceLine)
    {
        if (voiceLine == null)
        {
            Debug.LogWarning($"{LogPrefix} {DisplayName}: no recording assigned for this answer, showing the text only.");
            return;
        }

        if (voiceSource == null)
        {
            return;
        }

        // Assigning the clip rather than PlayOneShot means a new answer cuts the previous line off,
        // the same way the new text replaces the old one in the bubble.
        voiceSource.Stop();
        voiceSource.clip = voiceLine;
        voiceSource.Play();

        // The headset speakers sit centimeters from its microphone, so a character's own voice comes
        // straight back as a transcription. Left alone, the character answers itself — and since its
        // own line is not one of the questions, the answer to it is always "I didn't understand".
        ignoreTranscriptionsUntil = Time.time + voiceLine.length + selfEchoGuard;
    }

    /// <summary>
    /// Builds the audio source the character speaks through, at roughly mouth height so the answer
    /// comes from the character rather than from its feet.
    /// </summary>
    private AudioSource BuildVoiceSource()
    {
        GameObject voiceObject = new GameObject("Voice (runtime)");
        voiceObject.transform.SetParent(characterRoot, false);
        voiceObject.transform.localPosition = Vector3.up * voiceHeight;

        AudioSource source = voiceObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = false;

        // Fully positional: hearing which of the three people in the room answered is most of what
        // makes them read as three people rather than one voice-over.
        source.spatialBlend = 1f;
        source.dopplerLevel = 0f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = 1f;
        source.maxDistance = voiceMaxDistance;

        return source;
    }

    private SpokenQuestion FindQuestion(List<string> spokenWords)
    {
        foreach (SpokenQuestion question in questions)
        {
            if (question?.wordGroups == null || question.wordGroups.Length == 0)
            {
                continue;
            }

            bool allGroupsPresent = true;

            foreach (string group in question.wordGroups)
            {
                if (SpokenText.ContainsAny(spokenWords, group))
                {
                    continue;
                }

                allGroupsPresent = false;
                break;
            }

            if (allGroupsPresent)
            {
                return question;
            }
        }

        return null;
    }

    /// <summary>
    /// Measures how far the player is from the middle of the talk zone.
    /// </summary>
    /// <param name="distance">Horizontal distance in meters. Only meaningful when this returns true.</param>
    /// <returns><see langword="true"/> when the player is standing inside the zone.</returns>
    private bool TryGetPlayerDistance(out float distance)
    {
        distance = float.PositiveInfinity;

        Transform head = CharacterSpeechBubble.ResolveHead();

        if (head == null)
        {
            return false;
        }

        Vector3 offset = head.position - ZoneCenter;

        // The zone is a cylinder standing on the character's floor. Without this height check it
        // would reach through floors: a player in the cellar right below a character was heard.
        if (offset.y < 0f || offset.y > zoneHeight)
        {
            return false;
        }

        // Distance itself is horizontal only: how tall the player is, or whether they crouch, has
        // nothing to do with whether the two are standing close enough to talk.
        offset.y = 0f;

        distance = offset.magnitude;

        return distance <= zoneRadius;
    }

    /// <summary>
    /// Decides whether this character is the one that should answer, so overlapping talk zones
    /// cannot make two characters reply to the same sentence at once.
    /// </summary>
    /// <param name="ownDistance">This character's distance to the player.</param>
    /// <returns><see langword="true"/> if no other listening character is closer.</returns>
    private bool IsNearestListener(float ownDistance)
    {
        foreach (CharacterVoiceResponder other in ActiveResponders)
        {
            if (other == this || !other.TryGetPlayerDistance(out float otherDistance))
            {
                continue;
            }

            if (otherDistance < ownDistance)
            {
                return false;
            }
        }

        return true;
    }

    private void BuildZoneVisual()
    {
        // A flat cylinder reads as a circle painted on the floor from every angle, which a quad
        // does not.
        zoneVisual = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        zoneVisual.name = "Talk Zone (runtime)";

        Collider collider = zoneVisual.GetComponent<Collider>();

        if (collider != null)
        {
            // The zone is a marker, not an obstacle: left in place, its collider would block the
            // player's movement and swallow the interactors' rays.
            Destroy(collider);
        }

        zoneVisual.transform.SetParent(characterRoot, true);

        // A cylinder primitive is 1 unit across and 2 units tall, hence the diameter on X and Z and
        // the very small Y that leaves it a couple of centimeters thick.
        zoneVisual.transform.localScale = new Vector3(zoneRadius * 2f, 0.01f, zoneRadius * 2f);
        zoneVisual.transform.position = ZoneCenter + Vector3.up * 0.02f;
        zoneVisual.transform.rotation = Quaternion.identity;

        Renderer renderer = zoneVisual.GetComponent<Renderer>();
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.sharedMaterial = BuildZoneMaterial();
    }

    /// <summary>
    /// Builds the translucent material for the floor circle. A material of its own per character is
    /// deliberate: writing a color onto a shared URP material would tint every other object using
    /// that same material.
    /// </summary>
    private Material BuildZoneMaterial()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");

        if (shader == null)
        {
            shader = Shader.Find("Sprites/Default");
        }

        Material material = new Material(shader);
        material.SetColor("_BaseColor", zoneColor);
        material.color = zoneColor;

        // URP's Unlit shader draws opaque until every one of these is set: the surface mode drives
        // the Inspector, the blend factors and ZWrite drive the actual draw, and the keyword drives
        // which shader variant is used.
        material.SetFloat("_Surface", 1f);
        material.SetFloat("_Blend", 0f);
        material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_ZWrite", 0f);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.DisableKeyword("_ALPHATEST_ON");
        material.renderQueue = (int)RenderQueue.Transparent;

        return material;
    }

    /// <summary>Draws the talk zone in the Scene view, so it can be placed without entering play mode.</summary>
    private void OnDrawGizmosSelected()
    {
        Transform root = characterRoot != null
            ? characterRoot
            : (transform.childCount > 0 ? transform.GetChild(0) : transform);

        Vector3 center = root.position + root.forward * zoneForwardOffset;
        Vector3 top = center + Vector3.up * zoneHeight;

        // The real shape of the zone: a cylinder from the floor up to zoneHeight.
        Gizmos.color = new Color(zoneColor.r, zoneColor.g, zoneColor.b, 1f);
        const int Segments = 32;
        for (int i = 0; i < Segments; i++)
        {
            float a0 = i * Mathf.PI * 2f / Segments;
            float a1 = (i + 1) * Mathf.PI * 2f / Segments;
            Vector3 p0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * zoneRadius;
            Vector3 p1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * zoneRadius;
            Gizmos.DrawLine(center + p0, center + p1);
            Gizmos.DrawLine(top + p0, top + p1);

            if (i % (Segments / 4) == 0)
            {
                Gizmos.DrawLine(center + p0, top + p0);
            }
        }

        Gizmos.DrawLine(root.position, center);
    }
}
