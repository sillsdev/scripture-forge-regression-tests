namespace SFTests
{
    /// <summary>
    /// This class holds strings and ILocator for items on the Checking Overview page.
    /// </summary>
    public static class CheckingBookPage
    {
        public static string AddQuestionButton = $"xpath=//div[@class='action-icons']/button[2]";
        public static string QuestionListItems = $"xpath=//app-checking-questions//mdc-list-item";
        public static string QuestionText(int item) => $"xpath=//app-checking-questions//mdc-list-item[{item}]/div/span";

    }
}
