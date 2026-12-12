using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The investigation board page of the <see cref="GameMenu"/>: the player picks a murderer, a weapon
/// and a motive, confirms the accusation, and gets a result screen.
///
/// A wrong accusation only tells the player which parts they got right, never the right answer for
/// the parts they missed, so "Continue" leads back into a case that is still worth investigating.
/// The board stays open for another accusation after that.
/// </summary>
public class InvestigationBoard
{
    private const string LogPrefix = "[InvestigationBoard]";

    private class Question
    {
        public string Title;
        public string Subject;
        public string[] Options;
        public int CorrectIndex;
        public int SelectedIndex = -1;
    }

    // The solution comes from HistoriaProjeto.txt: Thomas Reed poisoned the tonic with Black
    // Nightshade because Vane was about to report him to the Guild.
    private readonly Question[] questions =
    {
        new Question
        {
            Title = "WHO IS THE MURDERER?",
            Subject = "the murderer",
            Options = new[] { "Thomas Reed — the apprentice", "Charles Morgan — the investor", "Elizabeth Vane — the niece" },
            CorrectIndex = 0,
        },
        new Question
        {
            Title = "WHAT WAS THE WEAPON?",
            Subject = "the weapon",
            Options = new[] { "Black Nightshade Extract", "Wolfsbane Tincture", "The laboratory blade" },
            CorrectIndex = 0,
        },
        new Question
        {
            Title = "WHAT WAS THE MOTIVE?",
            Subject = "the motive",
            Options = new[] { "To silence him", "Money", "Inheritance" },
            CorrectIndex = 0,
        },
    };

    private readonly Action onRestart;
    private readonly Action onQuit;
    private readonly Action onContinue;
    private readonly Action onBack;
    private readonly ConfirmDialog confirmDialog;

    private RectTransform boardPage;
    private RectTransform resultPage;
    private Button accuseButton;
    private Text resultTitle;
    private Text resultBody;
    private Button continueButton;

    public InvestigationBoard(ConfirmDialog confirmDialog, Action onRestart, Action onQuit, Action onContinue, Action onBack)
    {
        this.confirmDialog = confirmDialog;
        this.onRestart = onRestart;
        this.onQuit = onQuit;
        this.onContinue = onContinue;
        this.onBack = onBack;
    }

    /// <summary>The page to show when the board is opened from the main menu.</summary>
    public GameObject BoardPage => boardPage.gameObject;

    /// <summary>
    /// Builds the board and result pages under <paramref name="pagesRoot"/>, both hidden.
    /// </summary>
    public void Build(Transform pagesRoot)
    {
        BuildBoardPage(pagesRoot);
        BuildResultPage(pagesRoot);

        boardPage.gameObject.SetActive(false);
        resultPage.gameObject.SetActive(false);
    }

    /// <summary>All pages this board owns, so the menu can hide them when switching pages.</summary>
    public IEnumerable<GameObject> Pages
    {
        get
        {
            yield return boardPage.gameObject;
            yield return resultPage.gameObject;
        }
    }

    /// <summary>
    /// Refreshes the board when it is shown. Selections are kept on purpose, so the player can come
    /// back and adjust a previous choice.
    /// </summary>
    public void OnShown()
    {
        RefreshAccuseButton();
    }

    private void BuildBoardPage(Transform pagesRoot)
    {
        boardPage = MenuUi.CreatePage("Investigation Board", pagesRoot, 30, 8f);

        MenuUi.CreateText(boardPage, "INVESTIGATION BOARD", 44, TextAnchor.MiddleCenter, MenuUi.AccentColor, 64f, FontStyle.Bold);

        foreach (Question question in questions)
        {
            MenuUi.CreateSeparator(boardPage);
            MenuUi.CreateText(boardPage, question.Title, 30, TextAnchor.MiddleLeft, MenuUi.MutedTextColor, 46f, FontStyle.Bold);

            GameObject groupObject = MenuUi.CreateRect(question.Title + " Group", boardPage).gameObject;
            MenuUi.SetHeight(groupObject, 0f).ignoreLayout = true;
            ToggleGroup group = groupObject.AddComponent<ToggleGroup>();
            group.allowSwitchOff = true;

            for (int i = 0; i < question.Options.Length; i++)
            {
                int optionIndex = i;
                Question owner = question;
                MenuUi.CreateRadioRow(boardPage, question.Options[i], group, 54f, isOn =>
                {
                    if (isOn)
                    {
                        owner.SelectedIndex = optionIndex;
                    }
                    else if (owner.SelectedIndex == optionIndex)
                    {
                        owner.SelectedIndex = -1;
                    }

                    RefreshAccuseButton();
                });
            }
        }

        MenuUi.CreateSeparator(boardPage);
        MenuUi.CreateSpacer(boardPage, 4f);

        RectTransform row = MenuUi.CreateButtonRow(boardPage, 78f);
        MenuUi.CreateButton(row, "BACK", 78f, () => onBack());
        accuseButton = MenuUi.CreateButton(row, "ACCUSE", 78f, ShowConfirmation, 38);
        accuseButton.GetComponentInChildren<Text>().fontStyle = FontStyle.Bold;
    }

    private void BuildResultPage(Transform pagesRoot)
    {
        resultPage = MenuUi.CreatePage("Accusation Result", pagesRoot, 40, 18f);

        MenuUi.CreateSpacer(resultPage, 20f);
        resultTitle = MenuUi.CreateText(resultPage, string.Empty, 50, TextAnchor.MiddleCenter, MenuUi.AccentColor, 80f, FontStyle.Bold);
        resultBody = MenuUi.CreateText(resultPage, string.Empty, 32, TextAnchor.UpperCenter, MenuUi.TextColor, 300f);
        MenuUi.CreateSpacer(resultPage, 20f);

        continueButton = MenuUi.CreateButton(resultPage, "CONTINUE INVESTIGATING", 80f, () => onContinue());
        MenuUi.CreateButton(resultPage, "RESTART", 80f, () => onRestart());
        MenuUi.CreateButton(resultPage, "QUIT GAME", 80f, () => onQuit());
    }

    private bool AllAnswered
    {
        get
        {
            foreach (Question question in questions)
            {
                if (question.SelectedIndex < 0)
                {
                    return false;
                }
            }

            return true;
        }
    }

    private void RefreshAccuseButton()
    {
        if (accuseButton != null)
        {
            accuseButton.interactable = AllAnswered;
        }
    }

    private void ShowConfirmation()
    {
        if (!AllAnswered)
        {
            return;
        }

        confirmDialog.Show("Are you sure?", "An accusation cannot be taken back.", Accuse);
    }

    private void Accuse()
    {
        List<Question> correct = new List<Question>();

        foreach (Question question in questions)
        {
            if (question.SelectedIndex == question.CorrectIndex)
            {
                correct.Add(question);
            }
        }

        bool solved = correct.Count == questions.Length;
        Debug.Log($"{LogPrefix} Accusation: {Describe()} -> {(solved ? "SOLVED" : $"{correct.Count}/{questions.Length} correct")}.");

        if (solved)
        {
            resultTitle.text = "CASE SOLVED!";
            resultTitle.color = MenuUi.SuccessColor;
            resultBody.text = "Congratulations, detective!\n\n"
                + "Thomas Reed poisoned Ezekiel Vane's tonic with Black Nightshade Extract "
                + "to silence him before he could report him to the Guild.";
        }
        else
        {
            resultTitle.text = "WRONG ACCUSATION";
            resultTitle.color = MenuUi.FailureColor;
            resultBody.text = "That is not what happened.\n\n" + DescribeCorrectParts(correct);
        }

        continueButton.gameObject.SetActive(!solved);
        boardPage.gameObject.SetActive(false);
        resultPage.gameObject.SetActive(true);
    }

    private static string DescribeCorrectParts(List<Question> correct)
    {
        if (correct.Count == 0)
        {
            return "You didn't get anything right.\nKeep investigating!";
        }

        string text = "But you got this right:\n";

        foreach (Question question in correct)
        {
            text += $"\n• {Capitalize(question.Subject)}: {question.Options[question.CorrectIndex]}";
        }

        return text;
    }

    private string Describe()
    {
        string[] parts = new string[questions.Length];

        for (int i = 0; i < questions.Length; i++)
        {
            parts[i] = questions[i].SelectedIndex >= 0 ? questions[i].Options[questions[i].SelectedIndex] : "-";
        }

        return string.Join(" / ", parts);
    }

    private static string Capitalize(string text)
    {
        return string.IsNullOrEmpty(text) ? text : char.ToUpperInvariant(text[0]) + text.Substring(1);
    }
}
