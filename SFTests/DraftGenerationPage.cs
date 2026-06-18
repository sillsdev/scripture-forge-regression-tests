namespace SFTests
{
    internal class DraftGenerationPage
    {
        // Main page:
        public static string UrlSuffix = "draft-generation";
        public static string Title = "//app-draft-generation//h1";
        public static string GenerateDraftButton = "//span[@class='mdc-button__label'][contains(text(), 'Generate draft')]";
        public static string SignUpForDraftingButton = "//span[@class='mdc-button__label'][contains(text(), 'Sign up for drafting')]";
        //public static string ConfigureSourcesButton = "//span[contains(text(),'Configure sources')]";
        public static string ConfigureSourcesButton = "//button[@data-test-id='configure-button']";
        public static string DiagnosticInformationToggle = "//h3[contains(text(), 'Diagnostic Information')]";
        public static string ServalAdministrationToggle = "//*[contains(text(), 'Serval Administration')]";
        public static string PreTranslationDraftingEnabledCheckbox = "//input";
        public static string CancelButton = "//mat-card//button";
        public static string ServalConfiguration = "//textarea[@id='serval-config']";
        public static string SaveServalConfigButton = "//button[@id='save-serval-config']";

        // Step 1:
        public static string ReviewSetupTitle = "//div[contains(@class,'mat-horizontal-stepper-content-current')]//h1[contains(text(),'Review draft setup')]";
        public static string ReviewTrainingSourceProjectName(int which) => $"//div[@class='training-data']//div[@class='sources']/div[{which}]/span[@class='project-name']";
        public static string ReviewTrainingTargetProjectName = "//div[@class='training-data']//div[@class='targets']//span[@class='project-name']";
        public static string ReviewTranslationSourceProjectName = "//div[@class='translation-data']//span[@class='project-name']";
        public static string ReviewNextButton = "//div[@role='tabpanel'][1]//button//span[contains(text(),'Next')]";

        public static string RefProjectsDropdown = "//span[contains(text(),'Reference projects')]";
        public static string AddRefButton = "//span[contains(text(),'Add another reference')]";
        public static string AddRefInput = "//app-project-select[2]//input";
        public static string SelectProject(string name) => $"//mat-option/span[contains(text(),'{name}')]";
        public static string LanguageCodesAreCorrectCheckbox = "//label[contains(text(),'language codes are correct')]";
        public static string SaveAndSyncButton = "//span[contains(text(),'Save & sync')]";
        public static string CloseButton = "//span[contains(text(),'Close')]";
        public static string Notice = "//mat-card-title[contains(text(),'Saving draft sources')]";

        // Step 2:
        public static string SelectDraftTitle = "//div[contains(@class,'mat-horizontal-stepper-content-current')]//h1[contains(text(),'Select books to draft')]";
        public static string SelectDraftBackButton = "//div[@role='tabpanel'][2]//button//span[contains(text(),'Back')]";
        public static string SelectDraftNextButton = "//div[@role='tabpanel'][2]//button//span[contains(text(),'Next')]";
        public static string SelectDraftBookButton(string bookName) => $"//div[@role='tabpanel'][2]//span[text()=' {bookName} ']";

        public static string OldTestamentTranslateCheckBox = "//app-book-multi-select[contains(@data-test-id,'draft-stepper-translate-books')]//input[contains(@value,'OT')]";
        public static string NewTestamentTranslateCheckBox = "//app-book-multi-select[contains(@data-test-id,'draft-stepper-translate-books')]//input[contains(@value,'NT')]";
        // Step 3:
        public static string SelectTrainingTitle = "//div[contains(@class,'mat-horizontal-stepper-content-current')]//h1[contains(text(),'Select books to train on')]";
        public static string SelectTrainingNextButton = "//div[@role='tabpanel'][3]//button//span[contains(text(),'Next')]";
        public static string SelectTrainingBookButton(string bookName) => $"//div[@role='tabpanel'][3]//app-book-multi-select[1]//span[text()=' {bookName} ']";
        public static string OldTestamentTrainingCheckBox = "//app-book-multi-select[contains(@data-test-id,'draft-stepper-training-books')]//input[contains(@value,'OT')]";
        public static string NewTestamentTrainingCheckBox = "//app-book-multi-select[contains(@data-test-id,'draft-stepper-training-books')]//input[contains(@value,'NT')]";
        public static string ReferenceBookButtonByName(string bookName) => $"//app-book-multi-select[2]//span[text()=' {bookName} ']";
        public static string ReferenceError = "//div[contains(@class,'mat-horizontal-stepper-content-current')]//app-notice[@type='error']//span[@class='notice-content']";

        // Step 4:
        public static string SummaryTitle = "//div[contains(@class,'mat-horizontal-stepper-content-current')]//h1[contains(text(),'Summary')]";
        public static string SummaryTrainingBooks = "//tbody//tr[1]/td[1]/div";
        public static string SummaryDraftingBooks = "//mat-card[2]/div";
        public static string SummaryBackButton = "//div[@role='tabpanel'][4]//button//span[contains(text(),'Back')]";

        // The GenerateDraftButton from the first page also works on the fourth page.

        // Completed page:
        public static string ProgressDialog = "//mat-card-title";
        public static string DraftReady = "//app-draft-history-list//h2";
        public static string FormattingOptionsButton = "//button//span[contains(text(),'Formatting options')]";
        public static string SaveOptionsButton = "//button//span[contains(text(),'Save')]";
        public static string PreviewDraftForBook(string bookName) => $"//app-draft-preview-books//span[contains(text(),'{bookName}')]";
        public static string ErrorNotice = "//h2[contains(text(), 'error')]";
    }
}
