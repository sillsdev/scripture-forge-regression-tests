namespace SFTests
{
    // This class holds the xpaths for the various pages involved in 
    // logging into Scripture Forge.
    static class LoginPages
    {
        // On the home page:
        // There are two signup buttons.  This is at the top of the page:
        public const string SignUpButton = "//div[contains(@class,'login-buttons')]/a[@href='/login?sign-up=true'][1]";

        public const string LoginButton = "//a[@href='/login']";
        public const string SelectLanguage = "//select[@id='requestCulture_RequestCulture_UICulture_Name']";
        public const string SelectEnglish = "//option[@value='en']";
        public const string SelectFrench = "//option[@value='fr']";
        public const string BigText = "//h1";

        // Items in the footer:
        public const string Copyright = "//li[@class='copyright']";
        public const string TermsButton = "//footer//a[text()='Terms']";
        public const string PrivacyButton = "//footer//a[text()='Privacy']";
        public const string HelpButton = "//footer//a[text()='Help']";
        public const string LearnMoreButton = "//footer//a[text()='Learn More']";
        public const string CommunitySupportButton = "//footer//a[text()='Community Support']";

        // On other pages:
        static public string WithParatextButton = "//a[@data-provider='oauth2']";
        static public string SignUpWithGoogleButton = "//a[@data-provider='google-oauth2']";

        static public string ParatextLoginTitle = "//div[@class='consent-request']//p";
        static public string ParatextEmailInput = "//*[@id='email']";
        static public string ParatextPasswordInput = "//*[@id='password']";
        static public string ParatextSubmitButton = "//form[@id='login-form']//button[@type='submit']";
        static public string ParatextAcceptButton = "//form[@id='consent-form']//button[@type='submit']";
        static public string ParatextRememberMeCheckbox = "//*[@id='remember-me']";
        static public string GoogleUserButton(string user) => $"//div[text()='{user}']";
        static public string LogoutConfirmButton = "//*[contains(text(),'Yes, log out')]";
        static public string ErrorMessage = "//app-generic-dialog/h2";
        static public string TryAgainButton = "//button//span[contains(text(),'Try Again')]";
    }
}
