namespace SFTests
{
    /// <summary>
    /// This class holds xpaths for items on the Connect Project page.
    /// </summary>
    public static class ConnectProjectPage
    {
        public const string UrlSuffix = "/connect-project";
        public static string ProjectDropdown = $"//*[@id='project-select']/div";
        public static string SelectProject(string project) => $"//mat-option/span[contains(text(), '{project}')]";
        public static string ConnectProjectButton = $"id=connect-submit-button";

        public static string ProjectSettingsHeader = "//mat-card-title";
        public static string SourceTextInput = "//input[@type='text']";
        public static string SourceTextSelector(int i) => $"//mat-option[{i}]";
        public static string TranslationSuggestionsCheckState = "//mat-checkbox[@id='translation-suggestions-checkbox']";
        public static string TranslationSuggestionsClickTarget = "//mat-checkbox[@id='translation-suggestions-checkbox']/label";
        public static string CommunityCheckingCheckbox = "//mat-checkbox[@id='checking-checkbox']";

        // Translate overview page:
        //      Progress bar: //mat-progress-bar[contains class: mat-progress-bar--closed] when not showing progress
        //      Retrain button: //button[@id='retrain-button']
        //      Segment count: //span[@class='engine-card-segments-count']

        // Translate Book page:
        // verse content: //div[@id='target-text-area']//div[@class='ql-editor']//usx-segment[{verse}]

    }
}
