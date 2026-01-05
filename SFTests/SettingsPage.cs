using System.Runtime.CompilerServices;

namespace SFTests
{
    // This class holds the xpaths for the Settings page.
    static class SettingsPage
    {
        public static string UrlSuffix = "/settings";
        public static string Title = "//h1";

        // The items under "Translate"
        public static string SourceTextInput = "//input[@type='text']";
        public static string SourceTextTickMark = "//app-write-status[@id='based-on-status']/mat-icon[text()='done']";
        public static string SourceTextSelector(int i) => $"//mat-optgroup[1]//mat-option[{i}]";

        public static string TranslateShareCheckbox = "//label[@for='checkbox-translate-share-input']";
        public static string TranslateSpecificRadioButton = "//label[@for='radio-translateShareLevel-specific-input']";

        public static string EnableBiblicalTermsCheckbox = "//label[@for='checkbox-biblical-terms-input']";
        public static string BiblicalTermsTickMark = "//app-write-status[@id='biblical-terms-status']/mat-icon[text()='done']";

        // The items under "Translation draft generation"
        public static string DifferentSourceDraftingCheckbox = "//input[@id='checkbox-alternate-source-enabled-input']";
        public static string DifferentSourceTrainingCheckbox = "//input[@id='checkbox-alternate-training-source-enabled-input']";
        public static string AdditionalSourceTrainingCheckbox = "//input[@id='checkbox-additional-training-source-enabled-input']";

        public static string AlternateDraftingSourceText = "//input[contains(@placeholder, 'Alternate drafting source text')]";
        public static string AlternateTrainingSourceText = "//input[contains(@placeholder, 'Alternate training source text')]";
        public static string AdditionalTrainingSourceText = "//input[contains(@placeholder, 'Additional training source text')]";

        public static string ServalConfiguration = "//textarea[@id='serval-config']";

        // This works for all the project selection dropdowns in the "Translation draft generation" area
        public static string SelectProject(string name)  => $"//mat-option/span[contains(text(),'{name}')]";
        
        public static string AlternateTrainingSourceEnabledTick = "//*[@id='alternate-training-source-enabled-status']/mat-icon";
        public static string AlternateTrainingSourceTick = "//*[@id='alternate-training-source-status']/mat-icon";
        public static string AdditionalTrainingSourceEnabledTick = "//*[@id='additional-training-source-enabled-status']/mat-icon";
        public static string AdditionalTrainingSourceTick = "//*[@id='additional-training-source-status']/mat-icon";

        // The items under "Community Checking"
        public static string CommunityCheckingCheckbox = "//input[@id='checkbox-community-checking-input']";
        public static string CommunityCheckingTickMark = "//app-write-status[@id='checking-status']/mat-icon[text()='done']";

        public static string CommunitySeeOthersCheckbox = "//input[@id='checkbox-see-others-responses-input']";
        public static string CommunityHideScriptureCheckbox = "//input[@id='checkbox-hide-community-checking-text-input']";
        public static string CommunityHideScriptureTickMark = "//app-write-status[@id='hide-community-checking-text-status']";

        // Options for setting "which answers will be exported..."
        public static string FlaggedForReviewRadioButton = "//input[@id='radio-checkingExport-exportable-input']";
        public static string AllAnswersRadioButton = "//input[@id='radio-checkingExport-exportable-input']";
        public static string NoAnswersRadioButton = "//input[@id='radio-checkingExport-exportable-input']";

        // The items under "Sharing Settings"
        //This input is disabled?:
        public static string AllowAdminsToInviteAnyGuestRole = "//input[@id='mat-mdc-checkbox-4-input']";
        public static string AllowTranslatorsToInviteAnyGuestRole = "//input[@id='checkbox-translators-share-input']";
        public static string AllowCheckersToInviteCheckers = "//input[@id='checkbox-community-checkers-share-input']";
        public static string AllowCommentersToInviteCommenters = "//input[@id='checkbox-commenters-share-input']";
        public static string AllowViewersToInviteViewers = "//input[@id='checkbox-viewers-share-input']";

        public static string AllowTranslatorsTickMark = "//input[@id='checkbox-translators-share-input']//ancestor::div[contains(@class,'tool-setting-field')]//mat-icon";
        public static string AllowCheckersTickMark = "//input[@id='checkbox-community-checkers-share-input']//ancestor::div[contains(@class,'tool-setting-field')]//mat-icon";
        public static string AllowCommentersTickMark = "//input[@id='checkbox-commenters-share-input']//ancestor::div[contains(@class,'tool-setting-field')]//mat-icon";
        public static string AllowViewersTickMark = "//input[@id='checkbox-viewers-share-input']//ancestor::div[contains(@class,'tool-setting-field')]//mat-icon";

        // Insights area:
        public static string InsightSectionTitle = "//mat-card-title[contains(text(),'Insights')]";
        public static string AutoCorrectionsCheckBox = "//input[@id='checkbox-lynx-auto-corrections-input']";
        public static string AssessmentsCheckBox = "//input[@id='checkbox-lynx-assessments-input']";


        // The delete button
        public static string DeleteProjectButton = "//button[@id='delete-btn']";
        public static string DeleteProjectButtonLabel = DeleteProjectButton + "//*[contains(@class,'mdc-button__label')]";

        // Delete confirmation dialog
        public static string DeleteProjectNameInput = "//mat-dialog-content//input";
        public static string DeleteCancelButton = "//button[@id='cancel-btn']";
        public static string ReallyDeleteButton = "//button[@id='project-delete-btn']";
        public static string DeletedNotification = "//*[contains(text(),'project has been deleted')]";
        public static string CloseNotificationButton = "//*[contains(text(), 'Close')]";
    }
}
