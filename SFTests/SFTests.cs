using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

using Microsoft.Playwright;
using Newtonsoft.Json;
using NUnit.Framework;

namespace SFTests
{
    public class SFTests
    {
        public static string UrlBase;
        public static string ProjectName;
        public static Dictionary<string, string>? Settings;

        private IBrowserContext m_Context;

        // Our "user"
        private IPage m_Page;
        private User m_User;
        private Task m_Task;

        private bool m_TracingActive;

        public SFTests()
        {
            // Get the name of the setup file based on which server we are testing
            string server = Environment.GetEnvironmentVariable("server");
            if (string.IsNullOrEmpty(server))
            {
                server = "Local";
            }
            Log($"Using {server} server");

            // Get the location of the .DLL
            string td = TestContext.CurrentContext.TestDirectory;
            Console.Write("Test Context: " + td);

            // ... so we can get the location of the setup file
            string setupPath = td + $"/../../../../{server}TestSetup.json";
            Console.Write("Setup Path: " + setupPath);

            //Decode the test setup file
            try
            {
                string json = File.ReadAllText(setupPath);
                Settings = JsonConvert.DeserializeObject<Dictionary<string, string>>(json);
            }
            catch
            {
                throw;
            }
            // Quit if we cannot get our settings
            if (Settings == null)
            {
                throw new Exception($"Cannot decode {setupPath}");
            }

            UrlBase = Settings["UrlBase"];
            ProjectName = Settings["ProjectName"];

            // Get the browser
            IPlaywright playwright = Playwright.CreateAsync().Result;
            var options = new BrowserTypeLaunchPersistentContextOptions
                    { Headless = false, 
                    //SlowMo = 1000, 
                    Channel="chrome"};
            options.ViewportSize = new ViewportSize();
            options.ViewportSize.Width = 1600;
            options.ViewportSize.Height = 1000;

            // Get the context, which is needed for the "Tracing" capability

            // The ChromeConfig setting needs to point to the user data for the Admin user.
            // This allows you to re-use the user data so Chrome doesn't think this is an "untrusted app".
            // For linux, this was "/home/vagrant/.config/google-chrome"
            // For Windows, this was "C:\\Users\\Mike\\AppData\\Local\\Google\\Chrome\\User Data\\Profile 7"
            m_Context = playwright.Chromium.LaunchPersistentContextAsync(
                Settings["ChromeConfig"],
                options).Result;
            
            // Start the tracing capability
            m_Context.Tracing.StartAsync(new()
                {
                    Screenshots = true,
                    Snapshots = true,
                    Sources = true
                }).Wait();

            m_TracingActive = false;

            // Set up the Admin user
            m_Page = m_Context.NewPageAsync().Result;
            m_User = new User(m_Page);
            m_Task = new Task(m_User);

        }


        public static void Log(string line) => TestContext.Progress.WriteLine(line);


        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
            Log("In OneTimeSetUp()");
            
            // Start new trace for setup:
            m_Context.Tracing.StartChunkAsync().Wait();
            m_TracingActive = true;

            // Save the setup trace
            if (m_TracingActive)
            {
                m_Context.Tracing.StopChunkAsync(new()
                    {
                        Path = "Setup.zip"
                    }).Wait();
                m_TracingActive = false;
            }
        }

        [OneTimeTearDown]
        public void OneTimeTearDown()
        {
            Log("In OneTimeTearDown()");
            
            // If someone's trace didn't get saved, save it for them
            if (m_TracingActive)
            {
                m_Context.Tracing.StopChunkAsync(new()
                    {
                        Path = "Unknown.zip"
                    }).Wait();
                m_TracingActive = false;
            }

            // Start new trace for teardown:
            m_Context.Tracing.StartChunkAsync().Wait();
            m_TracingActive = true;

            // Save the teardown trace
            if (m_TracingActive)
            {
                m_Context.Tracing.StopChunkAsync(new()
                    {
                        Path = "Teardown.zip"
                    }).Wait();
                m_TracingActive = false;
            }

            // Close the browser pages we've been using
            m_Page.CloseAsync().Wait();
            //m_Context.CloseAsync().Wait();
        }

        [SetUp]
        public void SetupForEachTest()
        {
            Log("In SetupForEachTest()");
            
            // Start new trace for this test case:
            m_Context.Tracing.StartChunkAsync().Wait();
            m_TracingActive = true;
        }

        [TearDown]
        public void TeardownAfterEachTest()
        {
            Log("In TeardownAfterEachTest()");
            
            // If we aren't already logged out...
            if (m_User.CurrentUrl != UrlBase)
            {
                string username = m_User.GetsTextOf(PageCommon.LoggedInAs);
                if (username != Settings["AdminName"])
                {
                    m_Task.LogsOut();
                    m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);
                }

                // Delete the current project
                m_Task.DeleteCurrentProject();

                // Log out current user so the next test can log in the user it wants to use
                m_Task.LogsOut();
            }

            // Save the trace for this test case
            if (m_TracingActive)
            {
                string testName = TestContext.CurrentContext.Test.Name + "_trace.zip";
                m_Context.Tracing.StopChunkAsync(new()
                    {
                        Path = testName
                    }).Wait();
                m_TracingActive = false;
            }
        }

        [Test]
        public void TC001_AddProjectToCheckerUser()
        {
            Log("In TC001_AddProjectToCheckerUser...");
            Log("#Setup");
            Log("1.  Launch the chrome browser.");
            Log("2.  Navigate to the https://qa.scriptureforge.org/ ");
            Log("3.  Click the Login button on the “landing” page.");
            Log("4.  Click the “Log In With Paratext” button.");
            Log("5.  Enter the project admin credentials. ");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.  Select the project which already has a community checker task and transcelelator import dialog.");
            m_Task.SetUpTestCase(true);

            Log("7.  Go to the Overview page.");
            m_User.ClicksOn(PageCommon.CommunityCheckingOverview);

            Log("8.  Add two questions by clicking on the “Import” button.");
            string questionOneText = "The first question?";
            string questionTwoText = "The second question?";
            m_Task.AddQuestion("MAT 2:10", "MAT 2:10", questionOneText);
            m_Task.AddQuestion("MAT 2:12", "MAT 2:13", questionTwoText);

            Log("9.  Go to the “Settings” page.");
            m_User.ClicksOn(PageCommon.Settings);

            Log("10.  Check the \"Allow users to invite others to the project\" option and check the \"Anyone with a link\".");
            // There are two sets of these checkboxes, so make sure all four are checked:
            
            // The two under "Translation Settings":
            m_User.SetCheckedState(SettingsPage.TranslateShareCheckbox, true);
            m_User.SetCheckedState(SettingsPage.TranslateAnyoneRadioButton, true);

            // The two under "Community Checking Settings":
            m_User.SetCheckedState(SettingsPage.CommunityShareCheckbox, true);
            m_User.SetCheckedState(SettingsPage.CommunityAnyoneRadioButton, true);

            Log("11.  Go to the user’s page.");
            m_User.ClicksOn(PageCommon.Users);

            Log("12.  Copy the share URL by clicking the “Copy Link” button.");
            // Do the click so we know the link is actually there.
            m_User.ClicksOn(UsersPage.CopyLinkButton);
            // .Net Does not have an OS-independent way to paste from clipboard, so we get the link ourselves:
            string link = m_User.GetsInputValueOf(UsersPage.ShareLinkInput);
            SFTests.Log("Link: " + link);

            Log("13.  Logout from Project administrator");
            m_Task.LogsOut();

            Log("Action steps");
            Log("1.  Paste project URL in the address bar and press enter key.");
            Log("2.  Verify the navigation takes you to the sign or login page.");
            Log("3.  Login as a checker user.");
            m_Task.LogsInWithLink(Settings["NonuserName"], link);

            Log("4.  Verify the project added to the checker user.");
            m_User.WaitsForVisible(PageCommon.ProjectName);
            // It wasn't always filled in immediately, so give it a chance to show up.
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            string projectName = m_User.GetsTextOf(PageCommon.ProjectName);
            string expected = Settings["ProjectShortName"] + " - " + Settings["ProjectName"];
            Assert.That(projectName, Is.EqualTo(expected), "Project name should match");

            Log("5.  Verify the community checking task appears.");
            Assert.That(m_User.AsksIsVisible(NonUserElements.CommunityCheckingOverview),
                "The community checking task appears");

            Log("6.  Verify the book appears in the navigation drawer. ");
            Assert.That(m_User.AsksIsVisible(NonUserElements.CommunityCheckingBook("Matthew")),
                "The book appears in the navigation drawer");

            Log("7.  Select a book in the navigation drawer under community checking.");
            m_User.ClicksOn(NonUserElements.CommunityCheckingBook("Matthew"));

            Log("8.  Verify some questions appear in the questions pane.");
            string questionFromSf = m_User.GetsTextOf(CheckingBookPage.QuestionText(1));
            Assert.That(questionFromSf, Is.EqualTo(questionOneText), "Question matches what was set.");
            questionFromSf = m_User.GetsTextOf(CheckingBookPage.QuestionText(2));
            Assert.That(questionFromSf, Is.EqualTo(questionTwoText), "Question matches what was set.");

            m_Task.LogsOut();

            Log("Cleanup steps:");
            Log("1.  Launch the chrome browser.");
            Log("2.  Navigate to the https://qa.scriptureforge.org/ ");
            Log("3.  Login as a project admin user. ");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("4.  Go to the user page.");
            m_User.ClicksOn(PageCommon.Users);

            Log("5.  Remove the checker user by clicking the “X” button.");
            m_User.ClicksOn(UsersPage.RemoveUserButton(2));
            m_User.ClicksOn(UsersPage.ConfirmRemoveUserButton);
        }

        [Test]
        public void TC006_DeleteTextAnswer()
        {
            Log("In TC006_DeleteTextAnswer...");
            Log("#Setup");
            Log("1.  Launch the chrome browser.");
            Log("2.  Navigate to the https://qa.scriptureforge.org/ ");
            Log("3.  Click the Login button on the “landing” page.");
            Log("4.  Click the “Log In With Paratext” button.");
            Log("5.  Enter the project admin credentials. ");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.  Select the project which already has a community checker task and transcelelator import dialog.");
            m_Task.SetUpTestCase(true);

            Log("7.  Go to the Overview page.");
            m_User.ClicksOn(PageCommon.CommunityCheckingOverview);

            Log("8.  Add two questions by clicking on the “Import” button.");
            string questionOneText = "The first question?";
            string questionTwoText = "The second question?";
            m_Task.AddQuestion("MAT 2:10", "MAT 2:10", questionOneText);
            m_Task.AddQuestion("MAT 2:12", "MAT 2:13", questionTwoText);

            Log("9.  Go to the “Settings” page.");
            m_User.ClicksOn(PageCommon.Settings);

            Log("10.  Check the \"Allow users to invite others to the project\" option and check the \"Anyone with a link\".");
            // There are two sets of these checkboxes, so make sure all four are checked:
            
            // The two under "Translation Settings":
            m_User.SetCheckedState(SettingsPage.TranslateShareCheckbox, true);
            m_User.SetCheckedState(SettingsPage.TranslateAnyoneRadioButton, true);

            // The two under "Community Checking Settings":
            m_User.SetCheckedState(SettingsPage.CommunityShareCheckbox, true);
            m_User.SetCheckedState(SettingsPage.CommunityAnyoneRadioButton, true);

            Log("11.  Go to the user’s page.");
            m_User.ClicksOn(PageCommon.Users);

            Log("12.  Copy the share URL by clicking the “Copy Link” button.");
            string link = m_User.GetsInputValueOf(UsersPage.ShareLinkInput);
            SFTests.Log("Link: " + link);

            Log("13.  Logout from Project administrator");
            m_Task.LogsOut();

            Log("Action steps");
            Log("1.  Paste project URL in the address bar and press enter key.");
            Log("2.  Verify the navigation takes you to the sign or login page.");
            Log("3.  Login as a checker user.");
            m_Task.LogsInWithLink(Settings["NonuserName"], link);

            Log("4.  Verify the project added to the checker user.");
            m_User.WaitsForVisible(PageCommon.ProjectName);
            // It wasn't always filled in immediately, so give it a chance to show up.
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            string projectName = m_User.GetsTextOf(PageCommon.ProjectName);
            string expected = Settings["ProjectShortName"] + " - " + Settings["ProjectName"];
            Assert.That(projectName, Is.EqualTo(expected), "Project name should match");

            Log("5.  Verify the community checking task appears.");
            Assert.That(m_User.AsksIsVisible(NonUserElements.CommunityCheckingOverview),
                "The community checking task appears");

            Log("6.  Select a book in the navigation drawer under community checking.");
            m_User.ClicksOn(NonUserElements.CommunityCheckingBook("Matthew"));

            Log("7.  Verify the book appears in the navigation drawer. ");
            Assert.That(m_User.AsksIsVisible(NonUserElements.CommunityCheckingBook("Matthew")),
                "The book appears in the navigation drawer");

            Log("8.  Click on the Question");
            m_User.ClicksOn(CheckingPage.SelectQuestion(1));

            // Verify that no answers show up:
            Assert.That(m_User.AsksIsVisible(CheckingPage.NumAnswersText), Is.False, 
                "There should be no answers before we add one.");
            
            Log("9.  Click on the Add Answer button");
            m_User.ClicksOn(CheckingPage.AddAnswerButton);

            Log("10.  Enter the Answer in “Your Answer” field ");
            m_User.FillsInputWith(CheckingPage.AnswerText, "This is my final answer");

            Log("11.  Click on the Save Button");
            m_User.ClicksOn(CheckingPage.SaveAnswerButton);

            // Verify that the answer shows up:
            // Assert.That(m_User.AsksIsVisible(CheckingPage.NumAnswersText), Is.True, 
            //     "There should be an answer after we add one.");
            m_User.WaitsForVisible(CheckingPage.NumAnswersText);

            Log("12.  Click on the Delete button ");
            m_User.ClicksOn(CheckingPage.DeleteAnswerButton);

            // We also need to confirm that we want to delete the answer
            m_User.ClicksOn(CheckingPage.DeleteConfirmButton);
            
            Log("13.  Verify the Answer is deleted successfully");
            // Thread.Sleep(TimeSpan.FromMilliseconds(100));
            // Assert.That(m_User.AsksIsVisible(CheckingPage.NumAnswersText), Is.False, 
            //     "There should be no answers after deleting it.");
            var hiddenOption = new LocatorWaitForOptions{State = WaitForSelectorState.Hidden};
            m_User.WaitsForVisible(CheckingPage.NumAnswersText, null, hiddenOption);

            Log("Cleanup steps:");
            Log("1.  Launch the chrome browser.");
            Log("2.  Navigate to the https://qa.scriptureforge.org/ ");
            Log("3.  Login as a project admin user. ");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("4.  Go to the user page.");
            m_User.ClicksOn(PageCommon.Users);

            Log("5.  Remove the checker user by clicking the “X” button.");
            m_User.ClicksOn(UsersPage.RemoveUserButton(2));
            m_User.ClicksOn(UsersPage.ConfirmRemoveUserButton);
        }

        [Test]
        public void TC031_AddTextQuestionOnBookPage()
        {
            Log("In TC031_AddTextQuestionOnBookPage...");
            Log("#Setup");
            Log("1. Launch the chrome browser.");
            Log("2. Navigate to the https://qa.scriptureforge.org/ ");
            Log("3. Click the Login button on the “landing” page.");
            Log("4. Click the “Log In With Paratext” button.");
            Log("5. Enter the project admin credentials.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);
            
            Log("6. Select the project which already has a community checker task and transcelelator import dialog.");
            m_Task.SetUpTestCase(true);

            Log("Action Steps:");
            Log("1. Navigate to the Overview page.");
            m_User.ClicksOn(PageCommon.CommunityCheckingOverview);

            Log("2. Click on the Add Question Button");
            m_User.ClicksOn(CheckingPage.AddQuestionButton);

            Log("3. Select the Scripture reference dropdown listbox");
            m_User.ClicksOn(AddQuestionDialog.StartReferenceDropdown);

            Log("4. Choose Book, Chapter and Verse");
            m_User.SetsTextOfTo(AddQuestionDialog.StartReferenceDropdown, "MAT 1:1");
            
            Log("5. Choose “End Verse”");
            m_User.ClicksOn(AddQuestionDialog.EndReferenceDropdown);
            m_User.SetsTextOfTo(AddQuestionDialog.EndReferenceDropdown, "MAT 1:2");
            
            Log("6. Enter the Question Text in Question field");
            string desiredQuestionText = "This is my question.";
            m_User.SetsTextOfTo(AddQuestionDialog.QuestionText, desiredQuestionText);
            
            Log("7. Click on the Save button");
            m_User.ClicksOn(AddQuestionDialog.SaveButton);

            Log("8. Verify the Question is added with text in the overview page without any issues");
            string twistState = m_User.GetsTextOf(CheckingOverviewPage.BookIcon);
            if (twistState.Contains("right"))
            {
                m_User.ClicksOn(CheckingOverviewPage.BookIcon);
            }

            twistState = m_User.GetsTextOf(CheckingOverviewPage.ChapterIcon);
            if (twistState.Contains("right"))
            {
                m_User.ClicksOn(CheckingOverviewPage.ChapterIcon);
            }

            string questionFromSf = m_User.GetsTextOf(CheckingOverviewPage.QuestionText);
            Assert.That(questionFromSf, Is.EqualTo(desiredQuestionText), "Question matches what was set.");

            Log("9. Navigate to the Book page.");
            m_User.ClicksOn(PageCommon.CommunityCheckingBook("Matthew"));

            Log("10. Click on the Add Question Button");
            m_User.ClicksOn(CheckingBookPage.AddQuestionButton);

            Log("11. Select the Scripture reference dropdown listbox");
            Log("12. Choose Book, Chapter and Verse");
            m_User.SetsTextOfTo(AddQuestionDialog.StartReferenceDropdown, "MAT 1:3");

            Log("13. Choose “End Verse”");
            m_User.SetsTextOfTo(AddQuestionDialog.EndReferenceDropdown, "MAT 1:3");

            Log("14. Enter the Question Text in Question field");
            desiredQuestionText = "This is my other question.";
            m_User.SetsTextOfTo(AddQuestionDialog.QuestionText, desiredQuestionText);
            
            Log("15. Click on the Save button");
            m_User.ClicksOn(AddQuestionDialog.SaveButton);

            Log("16. Verify the Question is added with text in the Book page without any issues");
            questionFromSf = m_User.GetsTextOf(CheckingBookPage.QuestionText(2));
            Assert.That(questionFromSf, Is.EqualTo(desiredQuestionText), "Question matches what was set.");

            Log("Cleanup steps");
            // Log("1. Launch the chrome browser.");
            // Log("2. Navigate to the https://qa.scriptureforge.org/ ");
            // Log("3. Login as a project admin user. ");
            // Log("4.  Go to the user page.");
            // Log("5.  Remove the checker user by clicking the “X” button.");
            Log("There is no \"checker user\" for this test case, so no cleanup is needed");
        }

    }
}
