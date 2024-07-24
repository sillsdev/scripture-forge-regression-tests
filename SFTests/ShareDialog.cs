namespace SFTests
{
    internal class ShareDialog
    {
        public static string DialogTitle = "//h1[contains(@class, 'mat-mdc-dialog-title')]";
        public static string CopyLinkButton = "//button[@id='copy-btn']";
        public static string CloseButton = "//button[@mat-dialog-close]";

        public static string ChangeNumLinkUsersButton = "//a[contains(@title, 'how the link can be used')]";
        public static string OnlyRecipientChoice = "//span[contains(text(),'Only the recipient')]";
        public static string AnyoneChoice = "//span[contains(text(),'Anyone with the link')]";

        public static string ChangeLanguageButton = "//a[contains(@title, 'invitation language')]";
        public static string EnglishUSChoice = "//span[contains(text(),'English (US)')]";
    }
}
