namespace SFTests
{
    // This class holds the xpaths for the Checking Overview page.
    static class CheckingOverviewPage
    {
        private const string QuestionsArea = "//mdc-list[@id='text-with-questions-list']";

        public static string BookIcon = $"xpath={QuestionsArea}//mdc-list-item[1]/div/mat-icon";
        public static string ChapterIcon = $"xpath={QuestionsArea}//mdc-list-item[2]/div/mat-icon";
        public static string QuestionText = $"xpath={QuestionsArea}/mdc-list-item[3]/div/span[2]/span";
    }
}
