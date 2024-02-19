using System.Threading;
using System;

namespace SFTests
{
    // This class holds the xpaths for the items that are common to many pages
    static class PageCommon
    {
        // The buttons on the top bar:
        static public string SFLogo = "//span[@class='title']";
        static public string LanguageMenu = "//mdc-icon[@title='Language']";
        static public string HelpMenu = "//button[@title='Help']";
        static public string UserMenu = "id=avatarId";
        // When one of the above menus is opened there is a transparent backdrop that
        // covers everything else so we can't click on anything else, including the
        // button that opened the menu.  If we click on the backdrop, the menu closes.
        static public string MenuBackdrop = "//div[contains(@class, 'cdk-overlay-backdrop')]";

        // Occasional extra bar at the top:
        static public string UpdateMessage = "//span[@class='refresh-message']";
        static public string UpdateButton = UpdateMessage + "/following-sibling::button";

        // The Help menu items:
        static public string VersionText = "//div[@id='version-number']";
        
        // The User menu items:
        static public string LoggedInAs = "//div[@id='user-menu-name']";
        static public string ProjectHomeButton = "//button[@id='project-home-link']";
        static public string LogoutButton = "//button[@id='log-out-link']";

        // The items along the left edge
        static public string ProjectName = "//*[@id='menu-drawer']//*[contains(@class,'mat-mdc-select-value-text')]/span";
        static public string ProjectDropdown = "//mat-select[@panelclass='app-navigation-project-selector-panel']";

        // On the project dropdown:
        static public string ProjectSelect(string projectName) => $"//div[@role='listbox']/mat-option/span[contains(text(), '{projectName}')]";
        static public string ConnectToProject = "//div[@role='listbox']/mat-option//*[contains(text(), 'Connect project')]";

        // Primary navigation:
        private const string NavigationItems = "//mat-nav-list[@id='tools-menu-list']";
        static public string TranslateSection = NavigationItems + "//span[contains(text(), 'Translate')]";
        static public string TranslateOverview = NavigationItems + "//span[contains(text(), 'Overview')]";
        static public string TranslateEditAndReview = NavigationItems + "//span[contains(text(), 'Edit & review')]";
        static public string TranslateGenerateDraft = NavigationItems + "//span[contains(text(), 'Generate draft')]";
        static public string CommunityCheckingSection = NavigationItems + "//span[contains(text(), 'Community Checking')]";
        static public string CommunityCheckingManageQuestions = NavigationItems + "//span[contains(text(), 'Manage questions')]";
        static public string CommunityQandA = NavigationItems + "//span[contains(text(), 'Questions & answers')]";
        static public string CommunityMyProgress = NavigationItems + "//span[contains(text(), 'My progress')]";

        // Items at bottom of left side:
        private const string AdminScope = "//mat-nav-list[@id='admin-pages-menu-list']";
        static public string Synchronize = $"{AdminScope}/a[1]";
        static public string Users = $"{AdminScope}/a[2]";
        static public string Settings = $"{AdminScope}/a[3]";

        // These dialogs might show up:
        static public string ProjectDeletedDialogTitle = "//mat-dialog-title[contains(text(), 'project has been deleted')]";
        static public string ProjectErrorDialogTitle = "//mat-dialog-title[contains(text(), 'error has occurred')]";
        static public string ProgressBar = "//mat-progress-bar";
        static public string InactiveProgressBar = "//mat-progress-bar[contains(@class, 'closed')]";

        // These appear in various places:
        public static string OkButton = "id=ok-button";
        public static string CloseButton = "//button[text()='Close']";
        public static string ShowDetailsButton = "//a[text()='Show details']";

    }
}
