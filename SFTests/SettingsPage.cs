namespace SFTests
{
    // This class holds the xpaths for the Settings page.
    static class SettingsPage
    {
        public static string UrlSuffix = "/settings";

        // The items under "Translate"
        public static string SourceTextInput = "//input[@type='text']";
        public static string TranslationSuggestionsCheckbox = "//input[@id='checkbox-translation-suggestions-input']";
        public static string TranslateShareCheckbox = "//label[@for='checkbox-translate-share-input']";
        public static string TranslateSpecificRadioButton = "//label[@for='radio-translateShareLevel-specific-input']";
        public static string EnableBiblicalTermsCheckbox = "//label[@for='checkbox-biblical-terms-input']";

        // The items under "Community Checking"
        public static string CommunityCheckingCheckbox = "//input[@id='checkbox-community-checking-input']";
        public static string CommunitySeeOthersCheckbox = "//input[@id='checkbox-see-others-responses-input']";
        public static string CommunityShareCheckbox = "//label[@for='checkbox-checking-share-input']";
        public static string CommunitySpecificRadioButton = "//label[@for='radio-checkingShareLevel-specific-input']";

        // The delete button
        public static string DeleteProjectButton = "//button[@id='delete-btn']";

        // Delete confirmation dialog
        public static string DeleteProjectNameInput = "//mat-dialog-content//input";
        public static string DeleteCancelButton = "//button[@id='cancel-btn']";
        public static string ReallyDeleteButton = "//button[@id='project-delete-btn']";
        public static string DeletedNotification = "//*[contains(@id, 'mat-dialog-title')]";
        public static string CloseNotificationButton = "//*[contains(text(), 'Close')]";
    }
}
