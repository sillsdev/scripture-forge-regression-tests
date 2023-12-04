namespace SFTests
{
    // This class holds the xpaths for the Checking Overview page.
    static class CheckingOverviewPage
    {
        public static string UrlSuffix = "/checking";
        public static string ImportButton = "//button[@id='import-btn']";
        public static string ImportSpreadsheetButton = "//span[contains(text(),'Import from spreadsheet')]";
        public static string ImportTransButton = "//span[contains(text(),'Import from Transcelerator')]";
        public static string AddQuestionButton = "//button[@id='add-question-button']";
        
        // Manage Questions area
        private const string QuestionsArea = "//*[@id='text-with-questions-list']";

        public static string BookQuestionsArea = $"{QuestionsArea}/mat-expansion-panel/mat-expansion-panel-header";
        public static string BookIcon = $"{BookQuestionsArea}//*[contains(@class,'mat-expansion-indicator')]";
        public static string BookQuestionsCount = $"{BookQuestionsArea}//span[@class='questions-count']";
        public static string BookAnswersCount = $"{BookQuestionsCount}/following-sibling::span[1]";
        public static string ArchiveBookButton = $"{BookQuestionsArea}//button[contains(@class,'archive-btn')]";

        public static string ChapterQuestionsArea = $"{QuestionsArea}/mat-expansion-panel/div[1]//mat-expansion-panel[1]";
        public static string ChapterIcon = $"{ChapterQuestionsArea}//*[contains(@class,'mat-expansion-indicator')]";
        public static string ChapterQuestionsCount = $"{ChapterQuestionsArea}//span[@class='questions-count']";
        public static string ChapterAnswersCount = $"{ChapterQuestionsCount}/following-sibling::span[1]";

        public static string QuestionsAreaQuestions = $"{QuestionsArea}//mat-list-item";
        private static string QuestionSelector(int q) => $"{QuestionsArea}//mat-list-item[{q}]";
        public static string QuestionText(int q) => $"{QuestionSelector(q)}/span/div/span[1]";
        public static string EditQuestionButton(int q) => $"{QuestionSelector(q)}//button[contains(@class,'edit-btn')]";
        public static string QuestionAnswersCount(int q) => $"{QuestionSelector(q)}/span/div/span[2]";
        public static string ArchiveQuestionButton(int q) => $"{QuestionSelector(q)}//button[contains(@class,'archive-btn')]";

        public static string ConfirmArchiveButton = "//button/span[contains(text(),'Archive')]";
        public static string CancelButton = "//button/span[contains(text(),'Cancel')]";

        // Project Stats area:
        public static string QuestionCount = "//mat-card[1]/span[1]/div[1]";
        public static string AnswerCount = "//mat-card[2]/span[1]/div[1]";
        public static string CommentCount = "//mat-card[3]/span[1]/div[1]";
        public static string LikeCount = "//mat-card[4]/span[1]/div[1]";

        // Archived Questions area
        private const string ArchivedArea = "//*[@id='text-with-archived-questions']";
        public static string ArchivedAreaQuestions = $"{ArchivedArea}//mat-list-item";
        public const string ArchivedBookArea = $"{ArchivedArea}/mat-expansion-panel/mat-expansion-panel-header";
        public static string ArchivedBookIcon = $"{ArchivedBookArea}//*[contains(@class,'mat-expansion-indicator')]";
        private static string ArchivedChapterArea(int c) => $"{ArchivedArea}/mat-expansion-panel/div//mat-expansion-panel[{c}]";
        public static string ArchivedChapterIcon(int c) => $"{ArchivedChapterArea(c)}//*[contains(@class,'mat-expansion-indicator')]";
        private static string ArchivedQuestionSelector(int c, int q) => $"{ArchivedChapterArea(c)}//mat-list-item[{q}]";
        public static string ArchivedQuestionText(int c, int q) => $"{ArchivedQuestionSelector(c, q)}//*[@class='ng-star-inserted']";
        public static string RepublishButton(int row) => $"{ArchivedArea}/mdc-list-item[{row}]//button";
        public static string ConfirmRepublishButton = "//span[contains(text(),'Republish')]";
    }

}
