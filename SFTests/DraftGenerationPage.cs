namespace SFTests
{
    internal class DraftGenerationPage
    {
        // First page:
        public static string Header = "//h1";
        public static string GenerateDraftButton = "//span[@class='mdc-button__label'][contains(text(), 'Generate draft')]";
        public static string SignUpForDraftingButton = "//span[@class='mdc-button__label'][contains(text(), 'Sign up for drafting')]";
        public static string DiagnosticInformationToggle = "//h3[contains(text(), 'Diagnostic Information')]";
        public static string ServalAdministrationToggle = "//h3[contains(text(), 'Serval Administration')]";
        public static string PreTranslationDraftingEnabledCheckbox = "//input";
        public static string CancelButton = "//span[contains(text(), 'Cancel')]";

        // Second page:
        public static string OldTestamentTranslateCheckBox = "//app-book-multi-select[contains(@data-test-id,'draft-stepper-translate-books')]//input[contains(@value,'OT')]";
        public static string NewTestamentTranslateCheckBox = "//app-book-multi-select[contains(@data-test-id,'draft-stepper-translate-books')]//input[contains(@value,'NT')]";

        // Third page:
        public static string PageTitle = "//div[@role='tabpanel'][contains(@style,'visibility: inherit')]//h1";
        public static string OldTestamentTrainingCheckBox = "//app-book-multi-select[contains(@data-test-id,'draft-stepper-training-books')]//input[contains(@value,'OT')]";
        public static string NewTestamentTrainingCheckBox = "//app-book-multi-select[contains(@data-test-id,'draft-stepper-training-books')]//input[contains(@value,'NT')]";
        // The GenerateDraftButton from the first page also works on the third page.

        // Second and Third pages:
        public static string BookButton(string bookName) => $"//div[@role='tabpanel'][contains(@style,'visibility: inherit')]//span[text()=' {bookName} ']";
        public static string BackButton = "//button[contains(@class,'backout-button')]";
        public static string NextButton = "//button//span[contains(text(),'Next')]";

        // Completed page:
        public static string SpinningWheels = "//app-working-animated-indicator";
        public static string DraftReady = "//mat-card-title";
        public static string ShowFirstBook = "//mat-button-toggle[1]/button/span";
    }
}
