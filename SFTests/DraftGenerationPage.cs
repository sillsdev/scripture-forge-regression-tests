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
        public static string CancelButton = "//mat-card//button";

        // Project's Serval Administration page (opened from the navigation menu):
        public static string ServalAdministrationNavItem = "//a[@id='serval-admin-nav-item']";
        public static string ServalAdministrationUrlSuffix = "serval-administration";
        public static string PreTranslationDraftingEnabledCheckbox = "//mat-checkbox[contains(., 'Pre-Translation Drafting Enabled')]//input";
        public static string ServalConfiguration = "//textarea[@id='serval-config']";
        public static string SaveServalConfigButton = "//button[@id='save-serval-config']";

        // Step 1:
        public static string ReviewSetupTitle = "//app-new-draft/div[contains(@class,'wrapper')]//app-confirm-sources//h1[contains(text(),'Review draft setup')]";
        public static string ReviewTrainingSourceProjectName(int which) => $"//div[@class='training-data']//div[@class='sources']/div[{which}]/span[@class='project-name']";
        public static string ReviewTrainingTargetProjectName = "//div[@class='training-data']//div[@class='targets']//span[@class='project-name']";
        public static string ReviewTranslationSourceProjectName = "//div[@class='translation-data']//span[@class='project-name']";
        public static string ReviewNextButton = "//app-new-draft/div[contains(@class,'wrapper')]//button[@data-testid='next-button']";

        public static string RefProjectsDropdown = "//span[contains(text(),'Reference projects')]";
        public static string AddRefButton = "//span[contains(text(),'Add another reference')]";
        public static string AddRefInput = "//app-project-select[2]//input";
        public static string SelectProject(string name) => $"//mat-option/span[contains(text(),'{name}')]";
        public static string LanguageCodesAreCorrectCheckbox = "//label[contains(text(),'language codes are correct')]";
        public static string SaveAndSyncButton = "//span[contains(text(),'Save & sync')]";
        public static string CloseButton = "//span[contains(text(),'Close')]";
        public static string Notice = "//mat-card-title[contains(text(),'Saving draft sources')]";

        // Step 2:
        public static string SelectDraftTitle = "//app-new-draft/div[contains(@class,'wrapper')]/h1[contains(text(),'Select books to draft')]";
        public static string SelectDraftBackButton = "//app-new-draft/div[contains(@class,'wrapper')]//div[contains(@class,'step-buttons')]/button[1]";
        public static string SelectDraftNextButton = "//app-new-draft/div[contains(@class,'wrapper')]//button[@data-testid='next-button']";
        public static string SelectDraftBookButton(string bookName) => $"//app-new-draft/div[contains(@class,'wrapper')]/app-book-multi-select[1]//span[text()=' {bookName} ']";

        public static string OldTestamentTranslateCheckBox = "//app-book-multi-select[contains(@data-test-id,'draft-stepper-translate-books')]//input[contains(@value,'OT')]";
        public static string NewTestamentTranslateCheckBox = "//app-book-multi-select[contains(@data-test-id,'draft-stepper-translate-books')]//input[contains(@value,'NT')]";
        // Step 3:
        public static string SelectTrainingTitle = "//app-new-draft/div[contains(@class,'wrapper')]/h1[contains(text(),'Select books to train on')]";
        public static string SelectTrainingNextButton = "//app-new-draft/div[contains(@class,'wrapper')]//button[@data-testid='next-button']";
        // The first book list is the user's project; each reference project follows with its own list.
        public static string SelectTrainingBookButton(string bookName) => $"//app-new-draft/div[contains(@class,'wrapper')]/app-book-multi-select[1]//span[text()=' {bookName} ']";
        public static string OldTestamentTrainingCheckBox = "//app-book-multi-select[contains(@data-test-id,'draft-stepper-training-books')]//input[contains(@value,'OT')]";
        public static string NewTestamentTrainingCheckBox = "//app-book-multi-select[contains(@data-test-id,'draft-stepper-training-books')]//input[contains(@value,'NT')]";
        public static string ReferenceBookButtonByName(string bookName) => $"//app-new-draft/div[contains(@class,'wrapper')]/app-book-multi-select[2]//span[text()=' {bookName} ']";
        public static string ReferenceBookButtonsByName(string bookName) => $"//app-new-draft/div[contains(@class,'wrapper')]/app-book-multi-select[position() > 1]//span[text()=' {bookName} ']";
        public static string ReferenceError = "//app-new-draft/div[contains(@class,'wrapper')]//p[contains(@class,'step-error')]";

        // Step 4:
        // The summary's title names the books being drafted, so look for its Generate Draft button instead.
        public static string SummaryGenerateDraftButton = "//app-new-draft/div[contains(@class,'wrapper')]//button[@data-testid='generate-draft-button']";
        public static string SummaryTitle = "//app-new-draft/div[contains(@class,'wrapper')]//button[@data-testid='generate-draft-button']";
        public static string SummaryTrainingBooks = "//app-new-draft/div[contains(@class,'wrapper')]//table[contains(@class,'summary-table')]/tbody/tr[1]/td[1]";
        public static string SummaryDraftingBooks = "//app-new-draft/div[contains(@class,'wrapper')]//ul[contains(@class,'draft-books-list')]";
        public static string SummaryBackButton = "//app-new-draft/div[contains(@class,'wrapper')]//div[contains(@class,'step-buttons')]/button[1]";

        // Completed page:
        public static string ProgressDialog = "//mat-card-title";
        public static string DraftReady = "//app-draft-history-list//h2";
        public static string FormattingOptionsButton = "//button//span[contains(text(),'Formatting options')]";
        public static string SaveOptionsButton = "//button//span[contains(text(),'Save')]";
        public static string PreviewDraftForBook(string bookName) => $"//app-draft-preview-books//span[contains(text(),'{bookName}')]";
        public static string ErrorNotice = "//h2[contains(text(), 'error')]";
    }
}
