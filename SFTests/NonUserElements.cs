namespace SFTests
{
    // This class holds the xpaths for the items that different when a nonuser is logged in.
    static class NonUserElements
    {
        // The items along the left edge
        static public string CommunityCheckingScope = "//mat-nav-list[@id='tools-menu-list']";
        static public string CommunityCheckingOverview = $"xpath={CommunityCheckingScope}/div[1]/a[1]";
        static public string CommunityCheckingBook(string book) => $"xpath={CommunityCheckingScope}/div[1]//span[contains(text(),'{book}')]";
        static public string CommunityCheckingBook(int book) => $"xpath={CommunityCheckingScope}/div[1]//a[{book+1}]";

    }
}
