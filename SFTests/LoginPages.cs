namespace SFTests
{
    // This class holds the xpaths for the various pages involved in 
    // logging into Scripture Forge.
    static class LoginPages
    {
        // On the home page:
        public const string LoginButton = "//a[text()='Log In']";

        // Items in the footer:
        public const string Copyright = "//li[@class='copyright']";
        public const string TermsButton = "//footer//a[text()='Terms']";
        public const string PrivacyButton = "//footer//a[text()='Privacy']";
        public const string HelpButton = "//footer//a[text()='Help']";
        public const string LearnMoreButton = "//footer//a[text()='Learn More']";
        public const string CommunitySupportButton = "//footer//a[text()='Community Support']";

        // On other pages:
        static public string WithParatextButton = "//div[contains(text(), 'in with Paratext')]";
        static public string SignUpWithGoogleButton = "//div[text()='Sign up with Google']";
        static public string ParatextEmailInput = "id=email";
        static public string ParatextSubmitButton = "//form[@id='login-form']//button[@type='submit']";
        static public string GoogleUserButton(string user) => $"//div[text()='{user}']";
        static public string LogoutConfirmButton = "//*[contains(text(),'Yes, log out')]";
    }
}
