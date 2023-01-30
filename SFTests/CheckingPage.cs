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


        // For the Import Questions dialog:
        public static string SelectAllCheckBox = "//input[@id='mat-checkbox-3-input']";
        public static string ImportQuestionsButton = "//button[@id='import-button']";
    }
}
