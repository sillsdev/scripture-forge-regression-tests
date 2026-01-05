namespace SFTests
{
    internal class ShareDialog
    {
        public static string DialogTitle = "//h1[contains(@class, 'mat-mdc-dialog-title')]";
        public static string CopyLinkButton = "//button[@id='copy-btn']";
        public static string CloseButton = "//button[@mat-dialog-close]";

        public static string ChangeRoleButton = "//div[contains(text(),'Anyone with the link can')]/a";
        public static string CommenterChoice = "//div[contains(text(),'Commenter')]";
        public static string CheckerChoice = "//div[contains(text(),'Checker')]";
        public static string ViewerChoice = "//div[contains(text(),'Viewer')]";

        public static string ChangeNumLinkUsersButton = "//div[contains(text(),'Link can be used by')]/a";
        public static string OnlyRecipientChoice = "//span[contains(text(),'recipient')]";
        public static string AnyoneChoice = "//span[contains(text(),'Anyone')]";

        public static string ChangeExpiriationButton = "//transloco[contains(text(),'Link expires in')]//following-sibling::a";
        public static string Expiration7daysChoice = "//span[contains(text(),'7 days')]";
        public static string Expiration14daysChoice = "//span[contains(text(),'14 days')]";
        public static string Expiration30daysChoice = "//span[contains(text(),'30 days')]";
        public static string Expiration90daysChoice = "//span[contains(text(),'90 days')]";
        public static string Expiration1YearChoice = "//span[contains(text(),'1 year')]";

        public static string ChangeLanguageButton = "//div[contains(text(),'Invitation will be shared in')]/a";
        public static string EnglishUSChoice = "//span[contains(text(),'English (US)')]";

        public static string AppNotice = "//div[contains(@class,'mdc-dialog__container')]//app-notice";
        public static string SnackBar = "//div[contains(@class, 'mdc-snackbar__label')]";
    }
}
