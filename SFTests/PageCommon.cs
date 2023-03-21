namespace SFTests
{
    // This class holds the xpaths for the items that are common to many pages
    static class PageCommon
    {

        // The buttons on the top bar:
        static public string Logo = "id=nav-logo";
        static public string Title = "xpath=//mdc-top-app-bar-title";
        static public string LanguageMenu = "xpath=//mdc-icon[@title='Language']";
        static public string HelpMenu = "id=helpMenuIcon";
        static public string UserMenu = "id=avatarId";

        // The Help menu items:
        static public string VersionText = "//div[contains(@class,'version')]";
        
        // The User menu items:
        private const string UserMenuScope = "//mdc-menu[@id='user-menu']/mdc-list-group";
        static public string LoggedInAs = $"xpath={UserMenuScope}//strong";
        static public string ProjectHomeButton = $"xpath={UserMenuScope}//mdc-list-item[text()='Project home']";
        static public string LogoutButton = $"xpath=//*[@name='logout']";

        // The items along the left edge
        static public string ProjectName = "//*[@id='menu-drawer']//div[@role='button']";
        
        static public string TranslateItem = "//a[contains(@class,'translate-nav-item')]";
        static public string TranslateTwisty = TranslateItem + "//mat-icon";
        static public string TranslateScope = TranslateItem + "/following-sibling::div";

        static public string CommunityCheckingItem = "//a[contains(@class,'community-checking-nav-item')]";
        static public string CommunityCheckingTwisty = CommunityCheckingItem + "//mat-icon[2]";
        static public string CommunityCheckingScope = CommunityCheckingItem + "/following-sibling::div";
        static public string CommunityCheckingOverview = CommunityCheckingScope + "/a[1]";
        static public string CommunityCheckingBook(string book) => CommunityCheckingScope + $"//span[contains(text(),'{book}')]";
        static public string CommunityCheckingBook(int book) => CommunityCheckingScope + $"//a[{book+1}]";

        // Items at bottom of left side:
        private const string AdminScope = "//mat-nav-list[@id='admin-pages-menu-list']";
        static public string Synchronize = $"xpath={AdminScope}/div[1]/a";
        static public string Users = $"xpath={AdminScope}/div[2]/a";
        static public string Settings = $"xpath={AdminScope}/div[3]/a";

        // These dialogs might show up:
        static public string ProjectDeletedDialogTitle = "//mdc-dialog-title[contains(text(), 'project has been deleted')]";
        static public string ProjectErrorDialogTitle = "//mdc-dialog-title[contains(text(), 'error has occurred')]";
        static public string ProgressBar = "//mat-progress-bar";
        static public string InactiveProgressBar = "//mat-progress-bar[contains(@class, 'closed')]";

        // These appear in various places:
        public static string OkButton = "id=ok-button";
        public static string CloseButton = "//button[text()='Close']";
        public static string ShowDetailsButton = "//a[text()='Show details']";

    }
}
