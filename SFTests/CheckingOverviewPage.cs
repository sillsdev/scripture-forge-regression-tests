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
        private const string QuestionsArea = "//mdc-list[@id='text-with-questions-list']";
        public static string BookIcon = $"xpath={QuestionsArea}//mdc-list-item[1]/div/mat-icon";
        public static string ChapterIcon = $"xpath={QuestionsArea}//mdc-list-item[2]/div/mat-icon";
        private static string QuestionSelector(int q) => $"{QuestionsArea}//mdc-list-item[{q+2}]";
        public static string QuestionText(int q) => $"xpath={QuestionSelector(q)}/div/span[2]/span";
        public static string EditQuestionButton(int q) => $"xpath={QuestionSelector(q)}//button[contains(@class,'edit-btn')]";
        public static string ArchiveQuestionButton(int q) => $"xpath={QuestionSelector(q)}//button[contains(@class,'archive-btn')]";

        // Archived Questions area
        private const string ArchivedArea = "//mdc-list[@id='text-with-archived-questions']";
        public static string ArchivedBookIcon = $"xpath={ArchivedArea}//mdc-list-item[1]/div/mat-icon";
        public static string ArchivedChapterIcon = $"xpath={ArchivedArea}//mdc-list-item[2]/div/mat-icon";
        private static string ArchivedQuestionSelector(int q) => $"{ArchivedArea}//mdc-list-item[{q+2}]";
        public static string ArchivedQuestionText(int q) => $"xpath={ArchivedQuestionSelector(q)}/div/span[2]/span";

    }
}
