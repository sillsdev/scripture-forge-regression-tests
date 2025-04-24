namespace SFTests
{
    // This class holds the xpaths for the various pages involved in 
    // logging into Scripture Forge.
    static class LoginPages
    {
        public const string LoginButton = "//a[text()='Log In']";
        static public string WithParatextButton = "//div[contains(text(), 'in with Paratext')]";
        static public string SignUpWithGoogleButton = "//div[text()='Sign up with Google']";
        static public string ParatextEmailInput = "id=email";
        static public string ParatextSubmitButton = "//form[@id='login-form']//button[@type='submit']";
        static public string GoogleUserButton(string user) => $"//div[text()='{user}']";
        static public string LogoutConfirmButton = "//*[contains(text(),'Yes, log out')]";
    }
}
