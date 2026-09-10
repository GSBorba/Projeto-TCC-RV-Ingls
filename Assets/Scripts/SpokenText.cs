using System.Collections.Generic;

/// <summary>
/// Text helpers shared by everything in the project that parses what Wit.ai transcribed.
///
/// Wit.ai is used for speech-to-text only (its NLU returns empty intents, see wit-ai/wit#2851),
/// so every voice feature here compares words of the transcribed sentence. Doing that reliably
/// means always comparing the same normalized form: lowercase, letters only.
/// </summary>
public static class SpokenText
{
    /// <summary>
    /// Splits a sentence into lowercase, letters-only words, so punctuation and casing coming from
    /// the transcription never break the word comparisons. Note that "what's" becomes two words,
    /// "what" and "s".
    /// </summary>
    /// <param name="sentence">The sentence to split.</param>
    /// <param name="destination">List to fill. Cleared first.</param>
    public static void Tokenize(string sentence, List<string> destination)
    {
        destination.Clear();

        if (string.IsNullOrEmpty(sentence))
        {
            return;
        }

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
                destination.Add(sentence.Substring(start, i - start).ToLowerInvariant());
                start = -1;
            }
        }
    }

    /// <summary>
    /// Tests whether any word of a '|'-separated alternatives group was spoken, e.g. "night|knight"
    /// matches a sentence containing either spelling. Alternatives exist because speech-to-text
    /// picks a spelling from a language model and regularly returns a homophone of the word that
    /// was actually said.
    /// </summary>
    /// <param name="spokenWords">Tokenized transcription.</param>
    /// <param name="alternatives">Words separated by '|'. Compared lowercase.</param>
    /// <returns><see langword="true"/> if at least one alternative is present.</returns>
    public static bool ContainsAny(List<string> spokenWords, string alternatives)
    {
        if (spokenWords == null || string.IsNullOrEmpty(alternatives))
        {
            return false;
        }

        int start = 0;

        while (start <= alternatives.Length)
        {
            int separator = alternatives.IndexOf('|', start);
            int end = separator < 0 ? alternatives.Length : separator;
            string alternative = alternatives.Substring(start, end - start).Trim().ToLowerInvariant();

            if (alternative.Length > 0 && spokenWords.Contains(alternative))
            {
                return true;
            }

            if (separator < 0)
            {
                break;
            }

            start = separator + 1;
        }

        return false;
    }
}
