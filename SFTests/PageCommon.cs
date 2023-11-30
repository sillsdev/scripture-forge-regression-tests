namespace SFTests
{
    // This class holds the xpaths for the items that are common to many pages
    static class PageCommon
    {

        // The buttons on the top bar:
        static public string Logo = "id=nav-logo";
        static public string Title = "//mdc-top-app-bar-title";
        static public string LanguageMenu = "//mdc-icon[@title='Language']";
        static public string HelpMenu = "//button[@title='Help']";
        static public string UserMenu = "id=avatarId";
        // When one of the above menus is opened there is a transparent backdrop that
        // covers everything else so we can't click on anything else, including the
        // button that opened the menu.  If we click on the backdrop, the menu closes.
        static public string MenuBackdrop = "//div[contains(@class, 'cdk-overlay-backdrop')]";

        // The Help menu items:
        static public string VersionText = "//div[@id='version-number']";
        
        // The User menu items:
        static public string LoggedInAs = "//div[@id='user-menu-name']";
        static public string ProjectHomeButton = "//button[@id='project-home-link'";
        static public string LogoutButton = "//button[@id='log-out-link']";

        // The items along the left edge
        static public string ProjectName = "//*[@id='menu-drawer']//*[contains(@class,'mat-mdc-select-value-text')]/span";
        static public string ProjectDropdown = "//mat-select[@id='mat-select-0']";
        // On the project dropdown:
        static public string ProjectSelect(string projectName) => $"//div[@role='listbox']/mat-option/span[contains(text(), '{projectName}')]";
        static public string ConnectToProject = "//mat-option[@id='mat-option-0']";
        // If that doesn't work, try:
        // static public string ConnectToProject = "//div[@role='listbox']/mat-option/span[contains(text(), 'Connect project')]";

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
        static public string Synchronize = $"{AdminScope}/div[1]/a";
        static public string Users = $"{AdminScope}/div[2]/a";
        static public string Settings = $"{AdminScope}/div[3]/a";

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
