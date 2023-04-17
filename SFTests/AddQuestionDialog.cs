namespace SFTests
{
    // This class holds the xpaths for the Add Question Dialog.
    static class AddQuestionDialog
    {
        public static string StartReferenceDropdown = "//input[@formcontrolname='scriptureStart']";
        public static string EndReferenceDropdown = "//input[@formcontrolname='scriptureEnd']";
        public static string BookButton(string book) => $"//button[contains(text(),{book})]";
        public static string ChapterButton(int chapter) => $"//button[contains(text(),{chapter})]";
        public static string QuestionText = "//textarea";
        public static string SaveButton = "id=question-save-btn";
        public static string CancelButton = "id=question-cancel-btn";
        public static string StartReferenceError = "//*[@id='question-scripture-start-helper-text']";
        public static string QuestionTextError = "//mat-error[contains(text(),'Required')]";
    }
}
