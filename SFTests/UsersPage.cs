namespace SFTests
{
    // This class holds the xpaths for the Users page.
    static class UsersPage
    {
        public static string UrlSuffix = "/users";

        public static string EmailInput = "//input[@id='mat-input-1']";
        public static string SendButton = "//*[@id='send-btn']";
        public static string ShareLinkButton = "//app-share-button";
        public static string RemoveUserButton(int row) => $"//tr[{row}]//button";
        public static string ConfirmRemoveUserButton = "//div[@id='cdk-overlay-0']//button[2]";
        
    }
}
