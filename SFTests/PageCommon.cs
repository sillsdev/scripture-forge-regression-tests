using System.Threading;
using System;
using System.Diagnostics;

namespace SFTests
{
    // This class holds the xpaths for the items that are common to many pages
    static class PageCommon
    {
        // The buttons on the top bar:
        static public string SFLogo = "//*[@id='sf-logo-button']";
        static public string LanguageMenu = "//header/mat-toolbar[1]/mat-toolbar-row[1]/button[1]";
        static public string HelpMenu = "//header/mat-toolbar[1]/mat-toolbar-row[1]/button[2]";
        static public string UserMenu = "//button[contains(@class,'user-menu-btn')]";
        static public string OfflineIcon = UserMenu + "//mat-icon";

        // When one of the above menus is opened there is a transparent backdrop that
        // covers everything else so we can't click on anything else, including the
        // button that opened the menu.  If we click on the backdrop, the menu closes.
        static public string MenuBackdrop = "//div[contains(@class, 'cdk-overlay-backdrop')]";

        // Occasional extra bar at the top:
        static public string UpdateMessage = "//span[@class='refresh-message']";
        static public string UpdateButton = UpdateMessage + "/following-sibling::button";

        // The Language menu items:
        static public string EnglishUS = "//span[text()='English (US)']/ancestor::button";
        static public string Spanish = "//span[text()='Español']/ancestor::button";
        static public string Portuguese = "//span[text()='Português']/ancestor::button";

        // The Help menu items:
        static public string VersionText = "//div[@id='version-number']";
        
        // The User menu items:
        static public string LoggedInAs = "//div[@id='user-menu-name']";
        static public string ProjectHomeButton = "//button[@id='project-home-link']";
        static public string LogoutButton = "//button[@id='log-out-link']";

        // The items along the left edge
        static public string ProjectName = "//span[contains(@class,'project-name-wrapper')]//span[1]";
        static public string ProjectShortName = "//span[contains(@class,'project-short-name')]";

        // On the project dropdown:
        static public string ProjectSelect(string projectName) => $"//div[@role='listbox']/mat-option/span[contains(text(), '{projectName}')]";
        static public string ConnectToProject = "//div[@role='listbox']/mat-option//*[contains(text(), 'Connect project')]";

        // Primary navigation:
        private const string NavigationItems = "//mat-nav-list[@id='tools-menu-list']";
        static public string TranslateSection = NavigationItems + "/mat-list-item[1]/span";
        static public string TranslateOverview = NavigationItems + "//span[contains(text(), 'Overview')]";
        static public string TranslateOverviewSpanish = NavigationItems + "//span[contains(text(), 'Panorama general')]";
        static public string TranslateEditAndReview = NavigationItems + "//span[contains(text(), 'Edit & review')]";
        static public string TranslateEditAndReviewSpanish = NavigationItems + "//span[contains(text(), 'Editar y revisar')]";
        static public string TranslateGenerateDraft = NavigationItems + "//span[contains(text(), 'Generate draft')]";
        static public string TranslateGenerateDraftSpanish = NavigationItems + "//span[contains(text(), 'Generar borrador')]";
        static public string CommunityCheckingSection = NavigationItems + "//span[contains(text(),'Community Checking')]";
        static public string CommunityCheckingMyProgress = NavigationItems + "//span[contains(text(), 'My progress')]";
        static public string CommunityCheckingManageQuestions = NavigationItems + "//span[contains(text(), 'Manage questions')]";
        static public string CommunityCheckingManageQuestionsSpanish = NavigationItems + "//span[contains(text(), ' Administrar preguntas ')]";
        static public string CommunityQandA = NavigationItems + "//span[contains(text(), 'Questions & answers')]";
        static public string CommunityQandASpanish = NavigationItems + "//span[contains(text(), 'Preguntas y respuestas')]";

        // Items at bottom of left side:
        private const string AdminScope = "//mat-nav-list[@id='admin-pages-menu-list']";
        static public string Synchronize = AdminScope + "//*[@id='sync-icon']";
        static public string SyncIcon = AdminScope + "//*[@id='sync-icon']";
        static public string Users = AdminScope + "//*[contains(text(),'Users')]";
        static public string UsersSpanish = AdminScope + "//*[contains(text(),'Usuarios')]";
        static public string Settings = AdminScope + "//*[contains(text(),'Settings')]";
        static public string SettingsSpanish = AdminScope + "//*[contains(text(),'Configuración')]";

        // These dialogs might show up:
        static public string ProjectDeletedDialogTitle = "//mat-dialog-title[contains(text(), 'project has been deleted')]";
        static public string ProjectErrorDialogTitle = "//*[contains(text(), 'error has occurred')]";
        static public string ProgressBar = "//mat-progress-bar";
        static public string InactiveProgressBar = "//mat-progress-bar[contains(@class, 'closed')]";
        static public string ErrorMessage = "//app-generic-dialog//h2";

        // These appear in various places:
        public static string OkButton = "id=ok-button";
        public static string CloseButton = "//*[contains(text(),'Close')]";
        public static string TryAgainButton = "//*[contains(text(),'Try Again')]";
        public static string ShowDetailsButton = "//a[text()='Show details']";
        public static string CloseErrorButton = "//ng-component//*[contains(text(), 'Close')]";
        public static string SnackBar = "//div[contains(@class, 'mdc-snackbar__label')]";
        static public string CloseErrorDialogButton = "//app-generic-dialog//*[contains(text(),'Close')]";
        static public string StayOnPageButton = "//app-generic-dialog//*[contains(text(),'Stay')]";
        static public string LeavePageButton = "//app-generic-dialog//*[contains(text(),'Leave')]";

        // "Page not found" items:
        static public string PageNotFound = "//h1[contains(text(),'Page not found')]";
        static public string RedirectingMessage = "//p[contains(text(), 'Redirecting')]";
        static public string RedirectBar = "//div[@id='redirect-progress-bar']";
    }
}
