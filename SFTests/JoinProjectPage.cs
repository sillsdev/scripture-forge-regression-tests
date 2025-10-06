namespace SFTests
{
    /// <summary>
    /// This class holds xpaths for items on the Join Project page.
    /// </summary>
    public static class JoinProjectPage
    {
        public const string UrlSuffix = "/en";
        public static string LoginButton = $"//*[text()='Log in']";
        // This input the only one on this page.
        // Its ID seems to change from time to time, so we can't depend on that.
        public static string NameInput = $"//input";
        public static string JoinButton = $"//button[@type='submit']";

    }
}
