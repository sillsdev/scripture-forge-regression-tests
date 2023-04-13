namespace SFTests
{
    /// <summary>
    /// This class holds strings and ILocator for items on the Checking Overview page.
    /// </summary>
    public static class ConnectProjectPage
    {
        public const string UrlSuffix = "/connect-project";
        public static string ProjectDropdown = $"//mdc-select[@id='project-select']/div";
        public static string SelectProject(int project) => $"//mdc-select[@id='project-select']//mdc-list/mdc-list-item[{project}]";
        public static string SelectProject(string project) => $"//mdc-select[@id='project-select']//mdc-list/mdc-list-item[contains(text(), '{project}')]";
        public static string ConnectProjectButton = $"id=connect-submit-button";

    }
}
