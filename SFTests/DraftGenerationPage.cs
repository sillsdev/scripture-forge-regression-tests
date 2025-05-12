namespace SFTests
{
    internal class DraftGenerationPage
    {
        // First page:
        public static string Header = "//h1";
        public static string GenerateDraftButton = "//span[@class='mdc-button__label'][contains(text(), 'Generate draft')]";
        public static string SignUpForDraftingButton = "//span[@class='mdc-button__label'][contains(text(), 'Sign up for drafting')]";
        public static string ConfigureSourcesButton = "//span[contains(text(),'Configure sources')]";
        public static string DiagnosticInformationToggle = "//h3[contains(text(), 'Diagnostic Information')]";
        public static string ServalAdministrationToggle = "//*[contains(text(), 'Serval Administration')]";
        public static string PreTranslationDraftingEnabledCheckbox = "//input";
        public static string CancelButton = "//span[contains(text(), 'Cancel')]";

        // Second page:
        public static string RefProjectsDropdown = "//span[contains(text(),'Reference projects')]";
        public static string AddRefButton = "//span[contains(text(),'Add another reference')]";
        public static string AddRefInput = "//app-project-select[2]//input";
        public static string SelectProject(string name) => $"//mat-option/span[contains(text(),'{name}')]";
        public static string LanguageCodesAreCorrectCheckbox = "//label[contains(text(),'language codes are correct')]";
        public static string SaveAndSyncButton = "//span[contains(text(),'Save & sync')]";
        public static string CloseButton = "//span[contains(text(),'Close')]";
        public static string Notice = "//mat-card-title[contains(text(),'Saving draft sources')]";

        // Third page:
        public static string OldTestamentTranslateCheckBox = "//app-book-multi-select[contains(@data-test-id,'draft-stepper-translate-books')]//input[contains(@value,'OT')]";
        public static string NewTestamentTranslateCheckBox = "//app-book-multi-select[contains(@data-test-id,'draft-stepper-translate-books')]//input[contains(@value,'NT')]";
        public static string BookButton(string bookName) => $"//div[@role='tabpanel'][contains(@style,'visibility: inherit')]//span[text()=' {bookName} ']";

        // Fourth page:
        public static string PageTitle = "//div[@role='tabpanel'][contains(@style,'visibility: inherit')]//h1";
        public static string OldTestamentTrainingCheckBox = "//app-book-multi-select[contains(@data-test-id,'draft-stepper-training-books')]//input[contains(@value,'OT')]";
        public static string NewTestamentTrainingCheckBox = "//app-book-multi-select[contains(@data-test-id,'draft-stepper-training-books')]//input[contains(@value,'NT')]";
        // The GenerateDraftButton from the first page also works on the fourth page.

        // Second, Third, Fourth pages:
        public static string BackButton = "//div[contains(@style,'visibility: inherit')]//button//span[contains(text(),'Back')]";
        public static string NextButton = "//div[contains(@style,'visibility: inherit')]//button//span[contains(text(),'Next')]";

        // Completed page:
        public static string SpinningWheels = "//app-working-animated-indicator";
        public static string DraftReady = "//mat-card-title";
        public static string ShowFirstBook = "//mat-button-toggle[1]/button/span";
    }
}
