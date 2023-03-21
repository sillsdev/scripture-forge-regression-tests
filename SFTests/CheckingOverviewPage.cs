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
        private const string QuestionsArea = "//mdc-list[@id='text-with-questions-list']";

        public static string BookIcon = $"xpath={QuestionsArea}//mdc-list-item[1]/div/mat-icon";
        public static string ChapterIcon = $"xpath={QuestionsArea}//mdc-list-item[2]/div/mat-icon";
        public static string QuestionText(int q) => $"xpath={QuestionsArea}//mdc-list-item[{q+2}]/div/span[2]/span";
        public static string EditQuestionButton(int q) => $"xpath={QuestionsArea}//mdc-list-item[{q+2}]//button[contains(@class,'edit-btn')]";
    }
}
