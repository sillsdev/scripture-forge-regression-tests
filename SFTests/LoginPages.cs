namespace SFTests
{
    // This class holds the xpaths for the various pages involved in 
    // logging into Scripture Forge.
    static class LoginPages
    {
        public const string LoginButton = "xpath=//a[text()='Log In']";
        static public string WithParatextButton = "xpath=//div[text()='Log in with paratext']";
        static public string ParatextEmailInput = "id=email";
        static public string ParatextSubmitButton = "xpath=//form[@id='login-form']//button[@type='submit']";
    }
}
