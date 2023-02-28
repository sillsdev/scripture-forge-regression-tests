namespace SFTests
{
    // This class holds the xpaths for the Checking page.
    static class CheckingPage
    {
        public static string UrlSuffix = "/checking";
        public static string ImportButton = "//button[@id='import-btn']";
        public static string AddQuestionButton = "//button[@id='add-question-button']";
        public static string ImportSpreadsheetButton = "//span[contains(text(),'Import from spreadsheet')]";
        public static string ImportTransButton = "//span[contains(text(),'Import from Transcelerator')]";
        public static string SelectQuestion(int q) => $"//app-checking-questions/mdc-list/mdc-list-item[{q}]";
        public static string AddAnswerButton = "//button[@id='add-answer']";
        public static string AnswerText = "//mdc-textarea[@formcontrolname='answerText']/textarea";
        public static string NumAnswersText = "//h3[@id='totalAnswersMessage']";
        public static string CancelAnswerButton = "//button[@id='cancel-answer']";
        public static string SaveAnswerButton = "//button[@id='save-answer']";
        public static string DeleteAnswerButton = "//button[contains(text(),'Delete')]";
        public static string DeleteConfirmButton = "//span[contains(text(), 'Delete')]";
        


        // For the Import Questions dialog:
        public static string SelectAllCheckBox = "//input[@id='mat-checkbox-3-input']";
        public static string ImportQuestionsButton = "//button[@id='import-button']";
    }
}
