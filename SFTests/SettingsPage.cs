namespace SFTests
{
    // This class holds the xpaths for the Settings page.
    static class SettingsPage
    {
        public static string UrlSuffix = "/settings";

        // The items under "Translate"
        public static string TranslationSuggestionsCheckbox = "//input[@id='checkbox-translation-suggestions-input']";
        public static string TranslateShareCheckbox = "//input[@id='checkbox-translate-share-input']";
        public static string TranslateAnyoneRadioButton = "//input[@id='radio-translateShareLevel-anyone-input']";
        public static string TranslateSpecificRadioButton = "//input[@id='radio-translateShareLevel-anyone-input']";

        // The items under "Community Checking"
        public static string CommunityCheckingCheckbox = "//input[@id='checkbox-community-checking-input']";
        public static string CommunitySeeOthersCheckbox = "//input[@id='checkbox-see-others-responses-input']";
        public static string CommunityShareCheckbox = "//input[@id='checkbox-checking-share-input']";
        public static string CommunityAnyoneRadioButton = "//input[@id='radio-checkingShareLevel-anyone-input']";
        public static string CommunitySpecificRadioButton = "//input[@id='radio-checkingShareLevel-specific-input']";

        // The delete button
        public static string DeleteProjectButton = "//button[@id='delete-btn']";

        // Delete confirmation dialog
        public static string DeleteProjectNameInput = "//input[@id='project-entry']";
        public static string DeleteCancelButton = "//button[@id='cancel-btn']";
        public static string ReallyDeleteButton = "//button[@id='project-delete-btn']";
        public static string DeletedNotification = "xpath=//mdc-dialog-title";
        public static string NotificationDispatchButton = "id=ok-button";

        
    }
}
