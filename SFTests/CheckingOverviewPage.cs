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
        public const string QuestionsAreaItems = $"{QuestionsArea}/mdc-list-item";
        public static string BookIcon = $"{QuestionsArea}/mat-expansion-panel/mat-expansion-panel-header//*[contains(@class,'mat-expansion-indicator')]";
        public static string ArchiveBookButton = $"{QuestionsArea}/mdc-list-item[1]//button[contains(@class,'archive-btn')]";
        public static string ChapterIcon = $"{QuestionsArea}/mat-expansion-panel/div//mat-expansion-panel[1]//*[contains(@class,'mat-expansion-indicator')]";
        public static string ArchiveChapterButton = $"{QuestionsArea}/mdc-list-item[2]//button[contains(@class,'archive-btn')]";
        private static string QuestionSelector(int q) => $"{QuestionsArea}//mat-list-item[{q}]";
        public static string QuestionText(int q) => $"{QuestionSelector(q)}/span/div/span[1]";
        public static string EditQuestionButton(int q) => $"{QuestionSelector(q)}//button[contains(@class,'edit-btn')]";
        public static string ArchiveQuestionButton(int q) => $"{QuestionSelector(q)}//button[contains(@class,'archive-btn')]";
        public static string ConfirmArchiveButton = "//button/span[contains(text(),'Archive')]";
        public static string CancelButton = "//button/span[contains(text(),'Cancel')]";

        // Project Stats area:
        public static string QuestionCount = "//mat-card[1]/span[1]/div[1]";
        public static string AnswerCount = "//mat-card[2]/span[1]/div[1]";
        public static string CommentCount = "//mat-card[3]/span[1]/div[1]";
        public static string LikeCount = "//mat-card[4]/span[1]/div[1]";

        // Archived Questions area
        private const string ArchivedArea = "//mdc-list[@id='text-with-archived-questions']";
        public const string ArchivedAreaItems = $"{ArchivedArea}/mdc-list-item";
        public static string ArchivedAreaIcon(int row) => $"{ArchivedArea}//mdc-list-item[{row}]/div/mat-icon";
        private static string ArchivedQuestionSelector(int q) => $"{ArchivedArea}//mdc-list-item[{q+2}]";
        public static string ArchivedQuestionText(int q) => $"{ArchivedQuestionSelector(q)}/div/span[2]/span";
        public static string RepublishButton(int row) => $"{ArchivedArea}/mdc-list-item[{row}]//button";
        public static string ConfirmRepublishButton = "//span[contains(text(),'Republish')]";
    }

}
