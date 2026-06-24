namespace SFTests
{
    // This class holds the xpaths for the Add Question Dialog.
    static class AddQuestionDialog
    {
        // If we try to click on the input, it is intercepted, so click on the mat-form-field.
        // But we can't set text on the mat-form-field, so we need the input also.
        public static string StartReferenceInput = "//input[@formcontrolname='scriptureStart']";
        public static string StartReferenceControl = "//mat-form-field[@id='scripture-start']";
        public static string StartReferenceDropdown = "//mat-form-field[@id='scripture-start']//button";
        public static string EndReferenceInput = "//input[@formcontrolname='scriptureEnd']";
        public static string EndReferenceControl = "//mat-form-field[@id='scripture-end']";
        public static string EndReferenceDropdown = "//mat-form-field[@id='scripture-end']//button";

        public static string ChooseBookTitle = "//h1//span[contains(text(),'Choose book')]";
        public static string BookButton(string book) => $"//button//span[contains(text(),'{book}')]";

        public static string ChooseChapterTitle = "//h1//span[contains(text(),'Choose chapter')]";
        public static string ChapterButton(int chapter) => $"//button//span[text()='{chapter}']";

        public static string ChooseVerseTitle = "//h1//span[contains(text(),'Choose verse')]";
        public static string VerseButton(int verse) => $"//button//span[text()='{verse}']";

        public static string ChooseEndVerseTitle = "//span[contains(text(),'Choose end verse')]";

        public static string QuestionText = "//textarea";
        public static string SaveButton = "id=question-save-btn";
        public static string CancelButton = "id=question-cancel-btn";
        public static string StartReferenceError = "//*[@id='question-scripture-start-helper-text']";
        public static string QuestionTextError = "//*[contains(text(),'Provide text or audio before saving')]";

        // This is the verse in 
        public static string Verse(int chapter, int verse) => $"//*[@data-segment='verse_{chapter}_{verse}']";

        public static void AddQuestion(User user, string startRef, string desiredQuestionText)
        {
            user.WaitsForVisible(QuestionText);
            user.SetsTextOfTo(StartReferenceInput, startRef);
            user.ClicksOn(QuestionText);
            user.SetsTextOfTo(QuestionText, desiredQuestionText);
            user.ClicksOn(SaveButton);
            user.WaitsFor(() => user.AsksIsVisible(AddQuestionDialog.QuestionText) == false);
        }
    }
}
