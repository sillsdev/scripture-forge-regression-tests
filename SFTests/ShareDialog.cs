namespace SFTests
{
    internal class ShareDialog
    {
        public static string DialogTitle = "//h1[contains(@class, 'mat-mdc-dialog-title')]";
        public static string CopyLinkButton = "//button[@id='copy-btn']";
        public static string CloseButton = "//button[@mat-dialog-close]";

        public static string ChangeRoleButton = "//a[contains(@title, 'invitation role')]";
        public static string CommenterChoice = "//div[contains(text(),'Commenter')]";
        public static string CheckerChoice = "//div[contains(text(),'Checker')]";
        public static string ViewerChoice = "//div[contains(text(),'Viewer')]";

        public static string ChangeNumLinkUsersButton = "//a[contains(@title, 'how the link can be used')]";
        public static string OnlyRecipientChoice = "//span[contains(text(),'recipient')]";
        public static string AnyoneChoice = "//span[contains(text(),'Anyone')]";

        public static string ChangeLanguageButton = "//a[contains(@title, 'invitation language')]";
        public static string EnglishUSChoice = "//span[contains(text(),'English (US)')]";

        public static string AppNotice = "//div[contains(@class,'mdc-dialog__container')]//app-notice";
        public static string SnackBar = "//div[contains(@class, 'mdc-snackbar__label')]";
    }
}
