using System;
using System.Threading;

namespace SFTests
{
    // This class holds the xpaths for the Checking Overview page.
    static class ManageQuestionsPage
    {
        public static string UrlSuffix = "/checking";
        public static string ImportButton = "//button[@id='import-btn']";
        public static string ImportSpreadsheetButton = "//span[contains(text(),'Import from spreadsheet')]";
        public static string ImportTransButton = "//span[contains(text(),'Import from Transcelerator')]";
        
        // The following is not a standard XPath, but is something Playwright allows.
        // It is asking for a button with the class of add-question-button that is visible.
        // I needed to do this since there are two buttons with that class, one for browsers and one
        // for mobile, but only one is visible at a time.
        public static string AddQuestionButton = "button.add-question-button:visible";

        // Manage Questions area
        private static string QuestionsArea = "//*[@id='text-with-questions-list']";
        public static string ManageQuestionsAreaHeader = "//div[contains(@class,'header')][1]/h1";

        public static string BookQuestionsArea(string book) => QuestionsArea + $"//span[text()='{book}']//ancestor::mat-expansion-panel-header";
        public static string BookIcon(string book) => BookQuestionsArea(book) + "";
        public static string BookQuestionsCount(string book) => BookQuestionsArea(book) + "//span[contains(@class,'questions-count')]";
        public static string BookAnswersCount(string book) => BookQuestionsCount(book) + "/following-sibling::span[1]";
        public static string ArchiveBookButton(string book) => BookQuestionsArea(book) + "//button[contains(@class,'archive-btn')]";

        public static string ChapterQuestionsArea(string book, int chapter) => QuestionsArea + $"//span[text()='{book} {chapter} ']//ancestor::mat-expansion-panel-header";
        public static string ChapterIcon(string book, int chapter) => ChapterQuestionsArea(book, chapter) + "";
        public static string ChapterQuestionsCount(string book, int chapter) => ChapterQuestionsArea(book, chapter) + "//span[contains(@class,'questions-count')]";
        public static string ChapterAnswersCount(string book, int chapter) => ChapterQuestionsCount(book, chapter) + "/following-sibling::span[1]";

        public static string QuestionsAreaQuestions(string book, int chapter) => ChapterQuestionsArea(book, chapter) + "/following-sibling::div//mat-list-item";
        private static string QuestionSelector(string book, int chapter, int question) => ChapterQuestionsArea(book, chapter) + $"/following-sibling::div//mat-list-item[{question}]";
        public static string QuestionVerse(string book, int chapter, int question) => $"{QuestionSelector(book, chapter, question)}//div[@class='flex']";
        public static string QuestionText(string book, int chapter, int question) => $"{QuestionSelector(book, chapter, question)}//div/span[1]";
        public static string EditQuestionButton(string book, int chapter, int question) => $"{QuestionSelector(book, chapter, question)}//button[contains(@class,'edit-btn')]";
        public static string QuestionAnswersCount(string book, int chapter, int question) => $"{QuestionSelector(book, chapter, question)}//div/span[2]";
        public static string ArchiveQuestionButton(string book, int chapter, int question) => $"{QuestionSelector(book, chapter, question)}//button[contains(@class,'archive-btn')]";

        public static string ConfirmArchiveButton = "//button/span[contains(text(),'Archive')]";
        public static string CancelButton = "//button/span[contains(text(),'Cancel')]";

        // Project Stats area:
        public static string ProjectStatsAreaHeader = "//div[contains(@class,'header')]/parent::app-checking-overview/h2[1]";
        public static string QuestionCount = "//mat-card[1]//div[1]";
        public static string AnswerCount = "//mat-card[2]//div[1]";
        public static string CommentCount = "//mat-card[3]//div[1]";
        public static string LikeCount = "//mat-card[4]//div[1]";

        // Archived Questions area
        public static string ArchiveQuestionsAreaHeader = "//div[contains(@class,'header')]/parent::app-checking-overview/h2[2]";
        private const string ArchivedArea = "//*[@id='text-with-archived-questions']";
        public static string ArchivedAreaQuestions = $"{ArchivedArea}//mat-list-item";
        public const string ArchivedBookArea = $"{ArchivedArea}/mat-expansion-panel/mat-expansion-panel-header";
        public static string ArchivedBookIcon = ArchivedBookArea;
        public static string ArchivedBookQuestionCount = ArchivedBookArea + "//mat-panel-title/div[1]/span[2]";
        private static string ArchivedChapterArea(int c) => $"{ArchivedArea}/mat-expansion-panel/div//mat-expansion-panel[{c}]";
        public static string ArchivedChapterIcon(int c) => ArchivedChapterArea(c);
        public static string RepublishChapterButton(int c) => $"{ArchivedChapterArea(c)}/mat-expansion-panel-header//button";
        private static string ArchivedQuestionSelector(int c, int q) => $"{ArchivedChapterArea(c)}//mat-list-item[{q}]";
        public static string ArchivedQuestionText(int c, int q) => $"{ArchivedQuestionSelector(c, q)}//*[@class='overflow-ellipsis']";
        public static string RepublishQuestionButton(int row) => $"{ArchivedArea}//mat-list-item[{row}]//button";
        public static string ConfirmRepublishButton = "//span[contains(text(),'Republish')]";
        public static string NoArchivedQuestionsNotice = "//*[@id='no-archived-questions-label']";

        public static void AddQuestion(User user, string book, int chapter, int verse, string question)
        {
            SFTests.Log("    Click on the Add Question Button");
            // We need to wait some time or else the dialog doesn't know what books are in the project.
            Thread.Sleep(System.TimeSpan.FromMilliseconds(3000));
            user.ClicksOn(ManageQuestionsPage.AddQuestionButton);

            SFTests.Log("    Verify the New Question dialog box appeared");
            user.WaitsForVisible(AddQuestionDialog.StartReferenceInput);

            SFTests.Log("    Select the Scripture Reference and Choose the Book");
            user.ClicksOn(AddQuestionDialog.StartReferenceControl);

            SFTests.Log("    Choose the Chapter and Verse");
            user.SetsTextOfTo(AddQuestionDialog.StartReferenceInput, $"{book} {chapter}:{verse}");

            SFTests.Log("    Choose “End Verse”");
            user.ClicksOn(AddQuestionDialog.EndReferenceControl);
            user.SetsTextOfTo(AddQuestionDialog.EndReferenceInput, $"{book} {chapter}:{verse}");

            SFTests.Log("    Enter the Question Text in Question field");
            user.ClicksOn(AddQuestionDialog.QuestionText);
            user.SetsTextOfTo(AddQuestionDialog.QuestionText, question);

            SFTests.Log("    Click on the Save button");
            user.ClicksOn(AddQuestionDialog.SaveButton);
        }


        public static void ExpandSelectionTwisty(User user, string iconSelectorString)
        {
            string twistState = user.GetsAttributeOf(iconSelectorString, "class");
            if (false == twistState.Contains("mat-expanded"))
            {
                user.ClicksOn(iconSelectorString);
                user.WaitsFor(() => user.GetsAttributeOf(iconSelectorString, "class").Contains("mat-expanded"));
                Thread.Sleep(TimeSpan.FromMilliseconds(500));
            }
        }


    }

}
