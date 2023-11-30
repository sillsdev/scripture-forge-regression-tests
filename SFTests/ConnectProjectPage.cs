namespace SFTests
{
    /// <summary>
    /// This class holds xpaths for items on the Connect Project page.
    /// </summary>
    public static class ConnectProjectPage
    {
        public const string UrlSuffix = "/connect-project";
        public static string ProjectDropdown = $"//*[@id='project-select']/div";
        public static string SelectProject(string project) => $"//*[contains(text(), '{project}')]";
        public static string ConnectProjectButton = $"id=connect-submit-button";
        //Dropdown: //input[@role='combobox']
        // enable translation suggestions: //input[@id='translation-suggestions-checkbox-input']
        // Enable community checking: //input[@id='checking-checkbox-input']


        // Translate overview page:
        //      Progress bar: //mat-progress-bar[contains class: mat-progress-bar--closed] when not showing progress
        //      Retrain button: //button[@id='retrain-button']
        //      Segment count: //span[@class='engine-card-segments-count']

        // Translate Book page:
        // verse content: //div[@id='target-text-area']//div[@class='ql-editor']//usx-segment[{verse}]

    }
}
