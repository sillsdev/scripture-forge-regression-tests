namespace SFTests
{
    // This class holds the xpaths for the Users page.
    static class UsersPage
    {
        public static string UrlSuffix = "/users";
        public static string Header = "//app-users//h1";

        public static string AllTab = "//div[@role='tab']//span[contains(text(),'All')]";
        public static string MembersTab = "//div[@role='tab']//span[contains(text(),'Paratext Members')]";
        public static string GuestsTab = "//div[@role='tab']//span[contains(text(),'Project Guests')]";
        public static string FilterInput = "//input[@formcontrolname='filter']";

        public static string GuestUserRows = "//table[@id='guest']//tr";
        public static string GuestUserName(int row) => $"//table[@id='guest']//tr[{row}]/td[2]";
        public static string OldUserName = "//tr[1]/td[2]/div[1]";
        public static string NewUserStatus = "//table[@id='guest']//tr[1]/td[2]/div[1]";
        public static string NewUserRole = "//table[@id='guest']//tr[1]/td[contains(@class,'mat-column-role')]/em";
        public static string GuestOptions(int row) => $"//table[@id='guest']//tr[{row}]/td[contains(@class,'mat-column-more')]/button";
        public static string NewUserCancelInvite = "//button/span[contains(text(),'Cancel invite')]";
        public static string RemoveOption = "//div[@class='mat-mdc-menu-content']/button[1]";
        public static string ConfirmRemoveUser = "//button//span[contains(text(), 'Remove User')]";

        public static string EmailInput = "//input[@type='email']";
        public static string RoleSelector = "//mat-form-field[@id='invitation-role']";
        public static string ChooseCommenter = "//div[contains(text(),'Commenter')]";
        public static string ChooseCommChecker = "//div[contains(text(),'Community Checker')]";
        public static string ChooseViewer = "//div[contains(text(),'Viewer')]";

        // Role selector options:
        public static string RoleOptionName(int row) => $"//mat-option[{row}]//div[contains(@class,'role-name')]";
        public static string RoleOptionDescription(int row) => $"//mat-option[{row}]//div[contains(@class,'role-description')]";


        public static string InviteLanguage = "//mat-form-field[@id='invitation-language']";
        public static string ChooseEnglish = "//mat-option/span[contains(text(),'English (US)')]";
        public static string SendButton = "//*[@id='send-btn']";
        public static string SendButtonLabel = SendButton + "//*[contains(@class,'mdc-button__label')]";

        public static string ShareLinkButton = "//app-share-button";
        public static string ShareLinkButtonLabel = ShareLinkButton + "//*[contains(@class,'mdc-button__label')]";
        public static string RemoveUserButton(int row) => $"//tr[{row}]//button";
        
    }
}
