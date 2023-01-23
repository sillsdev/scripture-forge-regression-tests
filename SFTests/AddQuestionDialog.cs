namespace SFTests
{
    // This class holds the xpaths for the Add Question Dialog.
    static class AddQuestionDialog
    {
        public static string StartReferenceDropdown = "xpath=//input[@ng-reflect-name='scriptureStart']";
        public static string EndReferenceDropdown = "xpath=//input[@ng-reflect-name='scriptureEnd']";
        public static string BookButton(string book) => $"//button[contains(text(),{book})]";
        public static string ChapterButton(int chapter) => $"//button[contains(text(),{chapter})]";
        public static string QuestionText = "xpath=//textarea";
        public static string SaveButton = "id=question-save-btn";
    }
}
