namespace SFTests
{
    // This class holds the xpaths for the Checking page.
    static class CheckingPage
    {
        public static string UrlSuffix = "/checking";
        public static string ImportButton = "//button[@id='import-btn']";
        public static string AddQuestionButton = "//button[@id='add-question-button']";
        public static string ImportCsvButton = "//span[contains(text(),'Import from CSV file')]";
        public static string ImportTransButton = "//span[contains(text(),'Import from Transcelerator')]";
    }
}
