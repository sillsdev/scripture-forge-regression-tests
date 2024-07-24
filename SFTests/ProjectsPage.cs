namespace SFTests
{
    /// <summary>
    /// This class holds xpaths for items on the Projects page.
    /// </summary>
    public static class ProjectsPage
    {
        public const string UrlSuffix = "/projects";
        
        public static string ConnectProjectButton = "//span[contains(text(), 'Connect')]";
        public static string OpenProjectButton(int n) => $"//mat-card[{n}]//a";

        public static string ProjectName(string name) => $"//span[contains(text(), '{name}')]";

    }
}