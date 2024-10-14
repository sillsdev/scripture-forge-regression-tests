using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;

using Microsoft.Playwright;
using Newtonsoft.Json;
using NUnit.Framework;
using NUnit.Framework.Internal;

namespace SFTests
{
    public class SFTests
    {
        public static string UrlBase = "";
        public static string ProjectName = "";
        public static Dictionary<string, string> Settings = new();

        private IBrowserContext m_Context;

        // Our "user"
        private IPage m_Page;
        private User m_User;
        private Task m_Task;

        private bool m_TracingActive;
        private bool m_SavedVersion;
        private string m_RootFolder;

        public SFTests()
        {
            // Get the name of the setup file based on which server we are testing
            string? server = Environment.GetEnvironmentVariable("server");
            if (string.IsNullOrEmpty(server))
            {
                server = "Local";
            }
            Log($"Using {server} server");

            // Get the location of the .DLL
            string td = TestContext.CurrentContext.TestDirectory;
            Log("Test Context: " + td);

            // ... so we can get the location of the setup file
            m_RootFolder = td + "/../../../../";
            string setupPath = m_RootFolder + $"{server}TestSetup.json";
            Log("Setup Path: " + setupPath);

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
                throw new Exception($"Cannot decode {setupPath} as JSON.");
            }

            UrlBase = Settings["UrlBase"];
            if (UrlBase == null)
            {
                throw new Exception($"Must specify a UrlBase in the settings file.");
            }

            ProjectName = Settings["ProjectName"];
            if (ProjectName == null)
            {
                throw new Exception($"Must specify a ProjectName in the settings file.");
            }

            // Get the browser
            IPlaywright playwright = Playwright.CreateAsync().Result;

            var options = new BrowserTypeLaunchPersistentContextOptions
            {
                Headless = false,
                //SlowMo = 1000, 
                Channel = "chrome",
                Permissions = new[] {"clipboard-write", "clipboard-read"}

            };
            options.ViewportSize = new ViewportSize();
            options.ViewportSize.Width = 1500;
            options.ViewportSize.Height = 700;

            // Get the context, which is needed for the "Tracing" capability

            // The ChromeConfig setting needs to point to the user data for the Admin user.
            // This allows you to re-use the user data so Chrome doesn't think this is an "untrusted app".
            // For linux, this was "/home/vagrant/.config/google-chrome"
            // For Windows, this was "C:\\Users\\Mike\\AppData\\Local\\Google\\Chrome\\User Data"
            m_Context = playwright.Chromium.LaunchPersistentContextAsync(
                Settings["ChromeConfig"],
                options).Result;


//            // Nathaniel suggested this as a way to convince Chrome that it isn't being run in an automated way:
//            m_Context.AddInitScriptAsync(@"
// Object.defineProperty(window, 'navigator', {
//   value: new Proxy(navigator, {
//     has: (target, key) => (key === 'webdriver' ? false : key in target),
//     get: (target, key) =>
//       key === 'webdriver'
//         ? undefined
//         : typeof target[key] === 'function'
//         ? target[key].bind(target)
//         : target[key]
//   })
// })
//");

            // Start the tracing capability
            m_Context.Tracing.StartAsync(new()
                {
                    Screenshots = true,
                    Snapshots = true,
                    Sources = true
                }).Wait();

            m_TracingActive = false;

            // Set up our user
            m_Page = m_Context.NewPageAsync().Result;
            m_User = new User(m_Page);
            m_Task = new Task(m_User);

            m_SavedVersion = false;

        }


        public static void Log(string line)
        {
            string timestamp = DateTime.Now.ToUniversalTime().ToString("u");
            TestContext.Out.WriteLine($"{timestamp} {line}");
            TestContext.Progress.WriteLine($"{timestamp} {line}");
        }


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

            // log in so we can do some initial cleanup
            try
            {
                m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);
            }
            catch
            {
                Assert.Fail("Unable to log into Scripture Forge");
            }

            // Set UI language to English, if it isn't already
            SetUiLanguageToEnglish();

            // If we have a project already open (due to failing to delete it last run), delete it
            TryToDeleteCurrentProject();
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
            // Put a blank line between tests:
            Log("");
            Log($"In SetupForEachTest() for {TestContext.CurrentContext.Test.Name}");

            // If there is an error dialog showing, close it
            CloseErrorDialog();

            // Check if Scripture Forge wants us to update ourselves:
            if (m_User.AsksIsVisible(PageCommon.UpdateMessage))
            {
                Log("There is an update message; we will try to do the update.");
                m_User.ClicksOn(PageCommon.UpdateButton);
                m_User.WaitsFor(() => false == (m_User.AsksIsVisible(PageCommon.UpdateMessage)));
                Thread.Sleep(TimeSpan.FromSeconds(5));
            }

            // Set UI language to English, if it isn't already
            SetUiLanguageToEnglish();

            // Start new trace for this test case:
            m_Context.Tracing.StartChunkAsync().Wait();
            m_TracingActive = true;

            // Save the version, once
            if (!m_SavedVersion && m_User.AsksIsVisible(PageCommon.HelpMenu))
            {
                m_User.ClicksOn(PageCommon.HelpMenu);
                string version = m_User.GetsTextOf(PageCommon.VersionText);
                Log(version);
                File.WriteAllText(m_RootFolder + "Version.txt", version);
                m_User.ClicksOn(PageCommon.MenuBackdrop);   // Close the menu by clicking outside it
                m_SavedVersion = true;
            }

            // Delete the current project if it isn't already deleted
            TryToDeleteCurrentProject();
        }

        private void CloseErrorDialog()
        {
            // If a previous test caused an error dialog to appear, try to close it.
            Log("Looking for error dialog");
            if (m_User.AsksIsVisible(PageCommon.ProjectErrorDialogTitle))
            {
                Log("There is some error dialog showing; we will try to close it...");
                m_User.ClicksOn(PageCommon.CloseErrorButton);
                // Give dialog time to close before doing the next check
                Thread.Sleep(TimeSpan.FromSeconds(5));
            }

            Log("Looking for a dialog with a close button");
            // If there is some dialog up with a close button on it, close it.
            if (m_User.AsksIsVisible(PageCommon.CloseButton))
            {
                // See if it goes away on its own, which it often does.
                Thread.Sleep(TimeSpan.FromSeconds(2));
                if (m_User.AsksIsVisible(PageCommon.CloseButton))
                {
                    Log("There is something with a close button showing; we will try to close it...");
                    m_User.ClicksOn(PageCommon.CloseButton);
                    // Give dialog time to close before we continue
                    Thread.Sleep(TimeSpan.FromSeconds(2));
                }
            }
        }

        private void SetUiLanguageToEnglish()
        {
            // Check if language is English
            Thread.Sleep(TimeSpan.FromSeconds(2));
            if (m_User.AsksIsVisible(PageCommon.TranslateSection))
            {
                string currentLanguage = m_User.GetsTextOf(PageCommon.TranslateSection);
                if (false == currentLanguage.Contains("Translate"))
                {
                    // if not, set it to English
                    Log($"Changing UI language from {currentLanguage} to US English");
                    m_User.ClicksOn(PageCommon.LanguageMenu);
                    m_User.WaitsForVisible(PageCommon.EnglishUS);
                    Thread.Sleep(TimeSpan.FromSeconds(1));
                    m_User.ClicksOn(PageCommon.EnglishUS);
                    m_User.WaitsFor(() => false == m_User.AsksIsVisible(PageCommon.EnglishUS));
                }
            }
        }

        [TearDown]
        public void TeardownAfterEachTest()
        {
            Log("In TeardownAfterEachTest()");

            // A failure might be caused by an unexpected error showing up
            if (m_User.AsksIsVisible(PageCommon.ProjectErrorDialogTitle))
            {
                Log("We see unexpected error notification");
                if (m_User.AsksIsVisible(PageCommon.ShowDetailsButton))
                {
                    Log("Asking to see error details");
                    m_User.ClicksOn(PageCommon.ShowDetailsButton);

                    // Give time for details to show up before taking the screenshot:
                    Thread.Sleep(TimeSpan.FromMilliseconds(1000));
                }
            }

            if (TestContext.CurrentContext.Result.Outcome.Status == NUnit.Framework.Interfaces.TestStatus.Failed)
            {
                Log($"{TestContext.CurrentContext.Test.Name} failed so we will save a screenshot.");
                string path = Path.GetRandomFileName();
                path = Path.GetFileNameWithoutExtension(path) + "_" + TestContext.CurrentContext.Test.Name + ".png";
                path = Path.Combine(@"..\..\..\Screenshots", path);
                Log("Saving screenshot at " + path);
                var _ = m_Page.ScreenshotAsync(new()
                {
                    Path = path,
                    FullPage = true
                }).Result;
            }

            // If there is an error dialog showing, close it
            CloseErrorDialog();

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

            // Delete the current project if it isn't already deleted
            TryToDeleteCurrentProject();
        }

        private void TryToDeleteCurrentProject()
        {
            // If we are logged in...
            if ((m_User.CurrentUrl.Contains(ProjectsPage.UrlSuffix)) ||
                (m_User.CurrentUrl.Contains(ConnectProjectPage.UrlSuffix)))
            {
                if (false == m_User.AsksIsVisible(PageCommon.LoggedInAs))
                {
                    m_User.ClicksOn(PageCommon.UserMenu);
                    Thread.Sleep(TimeSpan.FromMilliseconds(500));
                }
                string username = m_User.GetsTextOf(PageCommon.LoggedInAs);
                m_User.ClicksOn(PageCommon.MenuBackdrop);   // Close the menu by clicking outside it
                string adminName = Settings["AdminName"];
                if (username != adminName)
                {
                    Log($"{username} is not the admin ({adminName}) so we are logging them out.");
                    m_Task.LogsOut();
                    m_Task.LogsIn(Settings["AdminEmail"], adminName);
                }

                // Delete the current project
                m_Task.DeleteCurrentProject();

            }
            else
            {
                Log("Nobody is logged in, so log in Admin to delete current project.");
                m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);
                // Delete the current project
                m_Task.DeleteCurrentProject();
            }
        }


        /// <testlodgedate>12/18/2023</testlodgedate>
        [Test]
        [Category("Daily")]
        // TestLodge needs to be updated around Action Step 6.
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

            Log("7.  Go to the Overview page under Community Checking.");
            m_User.ClicksOn(PageCommon.TranslateOverview);

            Log("8.  Click on the “Bulk Import” button.");
            Log("9.  Add two questions either via the “Import from Transcelerator” or “Import from spreadsheet” option");
            string questionOneText = "The first question?";
            string questionTwoText = "The second question?";
            m_Task.AddQuestion("MAT 2:10", "MAT 2:10", questionOneText);
            m_Task.AddQuestion("MAT 2:12", "MAT 2:13", questionTwoText);

            Log("10.  Go to the “Settings” page.");
            m_User.ClicksOn(PageCommon.Settings);

            Log("11. Verify that the \"User Invites\" section appears");
            Log("12. Check the \"Allow users to invite others to the project\" check box.");
            Log("13. Verify that the green tick appears");
            m_User.SetCheckedState(SettingsPage.TranslateShareCheckbox, true);
            m_User.SetCheckedState(SettingsPage.CommunityShareCheckbox, true);

            Log("14.  Navigate to the user’s page.");
            m_User.ClicksOn(PageCommon.Users);

            Log("15. Open the Share dialog by clicking the \"Share\" button.");
            Log("16. Click the \"Change\" button and then select \"Community checker or Reviewer\" in the Public.");
            Log("17. Click the \"Change\" button and then select \"Anyone with the link\" in the Group.");
            Log("18. Copy the share URL by clicking the “Copy Link” button.");
            Log("19. Close the share dialog by clicking the \"X\" button.");
            Log("20. Share the \"Copy Link\" URL to the checker or Reviewer user via slack / skype / mail.");
            string link = m_Task.GetLink();

            Log("21.  Logout from Project administrator");
            m_Task.LogsOut();

            Log("Action steps");
            Log("1.  Paste project URL in the address bar and press enter key.");
            Log("2.  Verify the navigation takes you to the “Join a project” page.");
            Log("3.  Click on the “Log in” button on the “Join a project” page.");
            Log("4.  Verify the navigation takes you to the login page.");
            Log("5.  Click on the “Alternatively, log in with a different method” button");
            Log("6.  Log in as a checker user.");
            m_Task.LogsInWithLink(Settings["CheckerName"], link);

            Log("7.  Verify the project added to the checker user.");
            m_User.WaitsForVisible(PageCommon.ProjectName);
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectName) == Settings["ProjectName"]);

            Log("8.  Verify the community checking task appears.");
            m_User.WaitsForVisible(PageCommon.CommunityQandA);

            Log("9.  Verify the book appears in the navigation drawer. ");

            Log("10.  Click the “Questions & Answers” in the navigation drawer.");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("11.  Select a book by clicking the book list box that has a question.");
            // We need to show more than chapter 1 (the default?) since our questions are on chapter 2:
            m_User.ClicksOn(CheckingBookPage.QuestionFilterDropdown);
            m_User.ClicksOn(CheckingBookPage.SelectAllBooks);


            Log("12.  Verify that the admin-added questions appear in the questions pane.");
            string questionFromSf = m_User.GetsTextOf(CheckingBookPage.QuestionText(1));
            Assert.That(questionFromSf, Is.EqualTo(questionOneText), "Question matches what was set.");
            questionFromSf = m_User.GetsTextOf(CheckingBookPage.QuestionText(2));
            Assert.That(questionFromSf, Is.EqualTo(questionTwoText), "Question matches what was set.");

            Log("13.  Click on the Question");
            m_User.ClicksOn(CheckingBookPage.SelectQuestion(1));

            // Verify that no answers show up:
            Assert.That(m_User.AsksIsVisible(CheckingBookPage.NumAnswersText), Is.False, 
                "There should be no answers before we add one.");
            
            Log("14.  Click on the Add Answer button");
            m_User.ClicksOn(CheckingBookPage.AddAnswerButton);

            Log("15.  Enter the Answer in “Your Answer” field ");
            m_User.FillsInputWith(CheckingBookPage.AnswerTextArea, "This is my final answer");

            Log("16.  Click on the Save Button");
            m_User.ClicksOn(CheckingBookPage.SaveAnswerButton);

            Log("17.  Verify that the answer is added successfully");
            m_User.WaitsForVisible(CheckingBookPage.NumAnswersText);

            Log("18.  Click on the Delete button ");
            m_User.ClicksOn(CheckingBookPage.DeleteAnswerButton);

            Log("19.  Verify a confirmation message with Cancel and Delete buttons");
            m_User.WaitsForVisible(CheckingBookPage.DeleteConfirmTitle);

            Log("20.  Click on the Delete button");
            // We also need to confirm that we want to delete the answer
            m_User.ClicksOn(CheckingBookPage.DeleteConfirmButton);
            
            Log("21.  Verify the Answer is deleted successfully");
            var hiddenOption = new LocatorWaitForOptions{State = WaitForSelectorState.Hidden};
            m_User.WaitsForVisible(CheckingBookPage.NumAnswersText, null, hiddenOption);

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("TC006_DeleteTextAnswer has completed!");
        }

        /// <testlodgedate>12/18/2023</testlodgedate>
        [Test]
        [Category("Daily")]
        // TestLodge needs to be updated around Action Step 6.
        public void TC017_EditCommentUnderAnswer()
        {
            Log("In TC017_EditCommentUnderAnswer...");

            Log("#Setup");
            Log("1.  Launch the chrome browser.");
            Log("2.  Navigate to the https://qa.scriptureforge.org/ ");
            Log("3.  Click the Login button on the “landing” page.");
            Log("4.  Click the “Log In With Paratext” button.");
            Log("5.  Enter the project admin credentials. ");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.  Select the project which already has a community checker task and transcelelator import dialog.");
            m_Task.SetUpTestCase(true);

            Log("7.  Navigate to the “Manage Questions” page under Community Checking");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);

            Log("8.  Add two questions by clicking on the “Bulk Import” button.");
            string questionOneText = "The first question?";
            string questionTwoText = "The second question?";
            m_Task.AddQuestion("MAT 2:10", "MAT 2:10", questionOneText);
            m_Task.AddQuestion("MAT 2:12", "MAT 2:13", questionTwoText);

            Log("9.  Navigate to the “Settings” page.");
            m_User.ClicksOn(PageCommon.Settings);

            Log("10. Enable the “ Allow users of Community Checking to invite others help” check box.");
            m_User.SetCheckedState(SettingsPage.TranslateShareCheckbox, true);
            m_User.SetCheckedState(SettingsPage.CommunityShareCheckbox, true);

            Log("11.  Navigate to the user’s page.");
            m_User.ClicksOn(PageCommon.Users);

            Log("12. Open the Share dialog by clicking the \"Share\" button.");
            Log("13. Click the \"Change\" button and then select \"Community checker or Reviewer\" in the Public.");
            Log("14. Click the \"Change\" button and then select \"Anyone with the link\" in the Group.");
            Log("15. Copy the share URL by clicking the “Copy Link” button.");
            Log("16. Close the share dialog by clicking the \"X\" button.");
            Log("17. Share the \"Copy Link\" URL to the checker or Reviewer user via slack / skype / mail.");
            string link = m_Task.GetLink();

            Log("18.  Logout from Project administrator");
            m_Task.LogsOut();

            Log("Action steps");
            Log("1.  Paste the project URL from slack/skype/mail in the address bar and press enter key.");
            Log("2.  Verify the navigation takes you to the “Join a project” page.");
            Log("3.  Click on the “Log in” button on the “Join a project” page.");
            Log("4.  Verify the navigation takes you to the “Login or sign” page.");
            Log("5.  Enter the Checker use credential.");
            m_Task.LogsInWithLink(Settings["CheckerEmail"], link);

            Log("6.  Verify the project added to the checker user.");
            m_User.WaitsForVisible(PageCommon.ProjectName);
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectName) == Settings["ProjectName"]);

            Log("7.  Verify the community checking task appears.");
            Log("8.  Verify the “Manage questions” and “Questions & Answers” appeared in the navigation drawer.");
            m_User.WaitsForVisible(PageCommon.CommunityQandA);

            Log("10.  Click the “Questions & Answers” in the navigation drawer.");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("10.  Verify some questions appear in the questions pane.");
            string questionFromSf = m_User.GetsTextOf(CheckingBookPage.QuestionText(1));
            Assert.That(questionFromSf, Is.EqualTo(questionOneText), "Question matches what was set.");
            questionFromSf = m_User.GetsTextOf(CheckingBookPage.QuestionText(2));
            Assert.That(questionFromSf, Is.EqualTo(questionTwoText), "Question matches what was set.");

            Log("11.  Select a Question");
            m_User.ClicksOn(CheckingBookPage.SelectQuestion(1));

            // Verify that no answers show up:
            Assert.That(m_User.AsksIsVisible(CheckingBookPage.NumAnswersText), Is.False, 
                "There should be no answers before we add one.");

            Log("12.  Click on the Add Answer button");
            m_User.ClicksOn(CheckingBookPage.AddAnswerButton);

            Log("13.  Enter the Answer in “Your Answer” field ");
            m_User.FillsInputWith(CheckingBookPage.AnswerTextArea, "I dunno!");

            Log("14.  Click on the Save Answer Button");
            m_User.ClicksOn(CheckingBookPage.SaveAnswerButton);

            if (m_User.AsksIsVisible(CheckingBookPage.ConfirmNameTitle))
            {
                m_User.ClicksOn(CheckingBookPage.ConfirmNameButton);
            }

            // Verify that the answer shows up:
            m_User.WaitsForVisible(CheckingBookPage.NumAnswersText);

            Log("15.  Click on the Add a comment button");
            m_User.ClicksOn(CheckingBookPage.AddCommentButton(1));

            Log("16.  Enter the “comments” in your comment field");
            string myText = "My wonderful comment.";
            m_User.FillsInputWith(CheckingBookPage.CommentInput, myText);

            Log("17.  Click on the Save Comment button");
            m_User.ClicksOn(CheckingBookPage.SaveCommentButton);

            Log("18.  Verified the comment is saved successfully and it displayed correctly");
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.CommentText(1)) == myText);
 
            Log("19.  Click on the Edit button under comment section ");
            m_User.WaitsForVisible(CheckingBookPage.EditCommentButton);
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            m_User.ClicksOn(CheckingBookPage.EditCommentButton);

            Log("20.  Update the “comments” in your comment field");
            string newCommentText = "My improved comment.";
            m_User.WaitsForVisible(CheckingBookPage.EditCommentInput);
            m_User.FillsInputWith(CheckingBookPage.EditCommentInput, newCommentText);

            Log("21.  Click on the Save Comment button");
            m_User.ClicksOn(CheckingBookPage.SaveCommentButton);

            Log("22.  Verified the comment is saved successfully and it displayed correctly");
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.CommentText(1)) == newCommentText);

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("TC017_EditCommentUnderAnswer has completed!");
        }

        /// <testlodgedate>12/18/2023</testlodgedate>
        [Test]
        [Category("Daily")]
        public void TC018_DeleteCommentUnderAnswer()
        {
            Log("In TC018_DeleteCommentUnderAnswer...");

            Log("#Setup");
            Log("1.  Launch the chrome browser.");
            Log("2.  Navigate to the https://qa.scriptureforge.org/ ");
            Log("3.  Click the Login button on the “landing” page.");
            Log("4.  Click the “Log In With Paratext” button.");
            Log("5.  Enter the project admin credentials. ");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.  Select the project which already has a community checker task and transcelelator import dialog.");
            m_Task.SetUpTestCase(true);

            Log("7. Navigate to the “Manage Questions” page under Community Checking.");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);

            Log("8.  Add two questions by clicking on the “Bulk Import” button.");
            string questionOneText = "The first question?";
            string questionTwoText = "The second question?";
            m_Task.AddQuestion("MAT 2:10", "MAT 2:10", questionOneText);
            m_Task.AddQuestion("MAT 2:12", "MAT 2:13", questionTwoText);

            Log("9.  Navigate to the “Settings” page.");
            m_User.ClicksOn(PageCommon.Settings);

            Log("10. Enable the “ Allow users of Community Checking to invite others help” check box.");
            m_User.SetCheckedState(SettingsPage.TranslateShareCheckbox, true);
            m_User.SetCheckedState(SettingsPage.CommunityShareCheckbox, true);

            Log("11.  Navigate to the user’s page.");
            m_User.ClicksOn(PageCommon.Users);

            Log("12. Open the Share dialog by clicking the \"Share\" button.");
            Log("13. Click the \"Change\" button and then select \"Community checker or Reviewer\" in the Public.");
            Log("14. Click the \"Change\" button and then select \"Anyone with the link\" in the Group.");
            Log("15. Copy the share URL by clicking the “Copy Link” button.");
            Log("16. Close the share dialog by clicking the \"X\" button.");
            Log("17. Share the \"Copy Link\" URL to the checker or Reviewer user via slack / skype / mail.");
            string link = m_Task.GetLink();

            Log("18.  Logout from Project administrator");
            m_Task.LogsOut();

            Log("Action steps");
            Log("1.  Paste project URL in the address bar and press enter key.");
            Log("2.  Verify the navigation takes you to the “Join a project” page.");
            Log("3.  Click on the “Log in” button on the “Join a project” page.");
            Log("4.  Verify the navigation takes you to the “Login or sign” page.");
            Log("5.  Enter the Checker use credential.");
            m_Task.LogsInWithLink(Settings["CheckerEmail"], link);

            Log("6.  Verify the project added to the checker user.");
            m_User.WaitsForVisible(PageCommon.ProjectName);
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectName) == Settings["ProjectName"]);

            Log("7.  Verify the community checking task appears.");
            Log("8.  Verify the “Manage questions” and “Questions & Answers” appeared in the navigation drawer.");
            m_User.WaitsForVisible(PageCommon.CommunityQandA);

            Log("9.  Click the “Questions & Answers” in the navigation drawer.");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("10.  Verify some questions appear in the questions pane.");
            string questionFromSf = m_User.GetsTextOf(CheckingBookPage.QuestionText(1));
            Assert.That(questionFromSf, Is.EqualTo(questionOneText), "Question matches what was set.");
            questionFromSf = m_User.GetsTextOf(CheckingBookPage.QuestionText(2));
            Assert.That(questionFromSf, Is.EqualTo(questionTwoText), "Question matches what was set.");

            Log("11.  Select a Question");
            m_User.ClicksOn(CheckingBookPage.SelectQuestion(1));

            // Verify that no answers show up:
            Assert.That(m_User.AsksIsVisible(CheckingBookPage.NumAnswersText), Is.False, 
                "There should be no answers before we add one.");
            
            Log("12.  Click on the Add Answer button");
            m_User.ClicksOn(CheckingBookPage.AddAnswerButton);

            Log("13.  Enter the Answer in “Your Answer” field ");
            m_User.FillsInputWith(CheckingBookPage.AnswerTextArea, "I won't say!");

            Log("14.  Click on the \"Save Answer\" Button");
            m_User.ClicksOn(CheckingBookPage.SaveAnswerButton);

            if (m_User.AsksIsVisible(CheckingBookPage.ConfirmNameTitle))
            {
                m_User.ClicksOn(CheckingBookPage.ConfirmNameButton);
            }

            // Verify that the answer shows up:
            m_User.WaitsForVisible(CheckingBookPage.NumAnswersText);

            Log("15.  Click on the “Add a comment” button");
            m_User.ClicksOn(CheckingBookPage.AddCommentButton(1));

            Log("16.  Enter the “comments” in your comment field");
            string myText = "I'm not surprised.";
            m_User.FillsInputWith(CheckingBookPage.CommentInput, myText);

            Log("17.  Click on the “Save Comment” button");
            m_User.ClicksOn(CheckingBookPage.SaveCommentButton);

            Log("18.  Verified the comment is saved successfully and it displayed correctly");
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.CommentText(1)) == myText);

            Log("19.  Click on the Delete button under comment section ");
            m_User.ClicksOn(CheckingBookPage.DeleteCommentButton);

            Log("20.  Verify a confirmation message with Cancel and Delete buttons");
            m_User.WaitsForVisible(CheckingBookPage.DeleteCommentConfirmTitle);

            Log("21.  Click on the Delete button ");
            m_User.ClicksOn(CheckingBookPage.DeleteConfirmButton);

            Log("22.  Verified the comment is deleted successfully and it does not displayed in the comment section");
            m_User.WaitsFor(() => m_User.AsksIsVisible(CheckingBookPage.CommentText(1)) == false);

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("TC018_DeleteCommentUnderAnswer has completed!");
        }

        /// <testlodgedate>12/18/2023</testlodgedate>
        [Test]
        [Category("Daily")]
        public void TC020_LikeUnlikeOtherUserAnswer()
        {
            Log("In TC020_LikeUnlikeOtherUserAnswer...");

            Log("#Setup");
            Log("1.  Launch the chrome browser.");
            Log("2.  Navigate to the https://qa.scriptureforge.org/ ");
            Log("3.  Click the Login button on the “landing” page.");
            Log("4.  Click the “Log In With Paratext” button.");
            Log("5.  Enter the project admin credentials. ");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.  Select the project which already has a community checker task and transcelelator import dialog.");
            m_Task.SetUpTestCase(true);

            Log("7.  Navigate to the “Manage Questions” page under Community Checking.");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);

            Log("8.  Add two questions by clicking on the “Bulk Import” button.");
            string questionOneText = "Why is the sky blue?";
            string questionTwoText = "Why is grass green?";
            m_Task.AddQuestion("MAT 2:10", "MAT 2:10", questionOneText);
            m_Task.AddQuestion("MAT 2:12", "MAT 2:13", questionTwoText);

            Log("9.  Navigate to the “Settings” page.");
            m_User.ClicksOn(PageCommon.Settings);

            Log("10. Enable the “ Allow users of Community Checking to invite others help” check box.");
            m_User.SetCheckedState(SettingsPage.TranslateShareCheckbox, true);
            m_User.SetCheckedState(SettingsPage.CommunityShareCheckbox, true);

            Log("11. Navigate to the user’s page.");
            m_User.ClicksOn(PageCommon.Users);

            Log("12. Open the Share dialog by clicking the \"Share\" button.");
            Log("13. Click the \"Change\" button and then select \"Community checker or Reviewer\" in the Public.");
            Log("14. Click the \"Change\" button and then select \"Anyone with the link\" in the Group.");
            Log("15. Copy the share URL by clicking the “Copy Link” button.");
            Log("16. Close the share dialog by clicking the \"X\" button.");
            Log("17. Share the \"Copy Link\" URL to the checker or Reviewer user via slack / skype / mail.");
            string link = m_Task.GetLink();

            Log("18.  Logout from Project administrator");
            m_Task.LogsOut();
            Thread.Sleep(TimeSpan.FromSeconds(10));

            Log("Action steps");
            Log("As a first checker user.");
            Log("1.  Paste project URL in the address bar and press enter key.");
            Log("2.  Verify the navigation takes you to the “Join a project” page.");
            Log("3.  Click on the “Log in” link.");
            Log("4.  Verify the navigation takes you to the “Login or sign” page.");
            Log("5.  Enter the Checker user credential.");
            m_Task.LogsInWithLink(Settings["CheckerName"], link);

            Log("6.  Verify the project added to the checker user.");
            m_User.WaitsForVisible(PageCommon.ProjectName);
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectName) == Settings["ProjectName"]);

            Log("7.  Verify the community checking task appears.");
            Log("8.  Verify the “Manage questions” and “Questions & Answers” appeared in the navigation drawer.");
            m_User.WaitsForVisible(PageCommon.CommunityQandA);

            Log("9.  Click the “Questions & Answers” in the navigation drawer. ");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("10.  Verify some questions appear in the questions pane.");
            string questionFromSf = m_User.GetsTextOf(CheckingBookPage.QuestionText(1));
            Assert.That(questionFromSf, Is.EqualTo(questionOneText), "Question matches what was set.");
            questionFromSf = m_User.GetsTextOf(CheckingBookPage.QuestionText(2));
            Assert.That(questionFromSf, Is.EqualTo(questionTwoText), "Question matches what was set.");

            // We will work with question 2 since question 1 is automatically selected and may switch to "read" by itself.
            m_User.WaitsForVisible(CheckingBookPage.SelectQuestion(2));

            // The question should not be "read":
            string cssClass = m_User.GetsAttributeOf(CheckingBookPage.SelectQuestion(2), "class");
            Assert.That(cssClass.Contains("question-read"), Is.False, "Question should not be \"read\" before it is selected.");

            Log("11.  Select a Question.");
            m_User.ClicksOn(CheckingBookPage.SelectQuestion(2));

            // Verify that no answers show up:
            Assert.That(m_User.AsksIsVisible(CheckingBookPage.NumAnswersText), Is.False, 
                "There should be no answers before we add one.");

            Log("12.  Click on the Add Answer button");
            m_User.ClicksOn(CheckingBookPage.AddAnswerButton);

            Log("13.  Enter the answers in \"Your Answer\" Field");
            m_User.FillsInputWith(CheckingBookPage.AnswerTextArea, "That is a good question.");

            Log("14.  Click on the \"Save Answer\" button");
            m_User.ClicksOn(CheckingBookPage.SaveAnswerButton);

            if (m_User.AsksIsVisible(CheckingBookPage.ConfirmNameTitle))
            {
                m_User.ClicksOn(CheckingBookPage.ConfirmNameButton);
            }

            Log("     Verified the first user’s Answers are displayed ");
            m_User.WaitsForVisible(CheckingBookPage.NumAnswersText);

            Log("     Log out the previous user");
            m_Task.LogsOut();

            Log("As a second checker or Reviewer user.");
            Log("1.  Open the Firefox browser");
            // I will continue to use the chrome instance
            Log("2.  Paste project URL in the address bar and press enter key.");
            Log("3.  Verify the navigation takes you to the “Join a project” page.");
            Log("4.  Click on the “Log in” link.");
            Log("5.  Verify the navigation takes you to the “Login or sign” page.");
            Log("6.  Enter the Checker user credential.");
            m_Task.LogsInWithLink(Settings["NonuserName"], link);

            Log("7.  Verify the project added to the checker user.");
            m_User.WaitsForVisible(PageCommon.ProjectName);
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectName) == Settings["ProjectName"]);

            Log("8.  Verify the community checking task appears.");
            Log("9.  Verify the “Manage questions” and “Questions & Answers” appeared in the navigation drawer.");
            m_User.WaitsForVisible(PageCommon.CommunityQandA);

            Log("10.  Click the “Questions & Answers” in the navigation drawer.");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("11.  Verify some questions appear in the questions pane.");
            // The question should not be "read":
            cssClass = m_User.GetsAttributeOf(CheckingBookPage.SelectQuestion(2), "class");
            Assert.That(cssClass.Contains("question-read"), Is.False, "Question should not be \"read\" before it is selected.");

            Log("12.  Select a question.");
            m_User.ClicksOn(CheckingBookPage.SelectQuestion(2));

            Log("13.  Verify the question turns grey color into white color.");
            m_User.WaitsFor(() => m_User.GetsAttributeOf(CheckingBookPage.SelectQuestion(2), "class").Contains("question-read"));

            // Verify that no answers show up:
            Assert.That(m_User.AsksIsVisible(CheckingBookPage.NumAnswersText), Is.False, 
                "There should be no answers before we add one.");
            
            Log("14.  Click on the Add Answer button");
            m_User.ClicksOn(CheckingBookPage.AddAnswerButton);

            Log("15.  Enter the answers in Answer Field");
            m_User.FillsInputWith(CheckingBookPage.AnswerTextArea, "Ask Joe.");

            Log("16.  Click on the Save Answer button");
            m_User.ClicksOn(CheckingBookPage.SaveAnswerButton);

            if (m_User.AsksIsVisible(CheckingBookPage.ConfirmNameTitle))
            {
                m_User.ClicksOn(CheckingBookPage.ConfirmNameButton);
            }

            // Verify that the answer shows up:
            m_User.WaitsForVisible(CheckingBookPage.NumAnswersText);

            Log("17.  Verified the first user’s Answers is displayed ");
            m_User.WaitsForVisible(CheckingBookPage.AnswerLikeButton(2));

            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.AnswerLikeCounts(2)) == "0");

            Log("18.  Click on the Like (thumbs up) icon");
            m_User.ClicksOn(CheckingBookPage.AnswerLikeButton(2));

            Log("19.  Verify the like count is increased from 0 to 1");
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.AnswerLikeCounts(2)) == "1");

            Log("20.  Verify the like color is turned from black to blue");
            m_User.WaitsFor(() => m_User.GetsAttributeOf(CheckingBookPage.AnswerLikeButton(2), "class").Contains("liked"));

            Log("21.  Again Click on the Like (thumbs up) icon to unlike the Answer");
            m_User.ClicksOn(CheckingBookPage.AnswerLikeButton(2));

            Log("22.  Verify the like count is decreased from 1 to 0");
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.AnswerLikeCounts(2)) == "0");

            Log("23.  Verify the like color is turned from blue to black");
            m_User.WaitsFor(() => false == m_User.GetsAttributeOf(CheckingBookPage.AnswerLikeButton(2), "class").Contains("liked"));

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("TC020_LikeUnlikeOtherUserAnswer has completed!");
        }


        /// <testlodgedate>12/18/2023</testlodgedate>
        [Test]
        [Category("Daily")]
        public void TC028_AddAndEditQuestionOnOverviewPage()
        {
            Log("In TC028_AddAndEditQuestionOnOverviewPage...");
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
            Log("1. Navigate to the “Manage Questions” page under Community Checking.");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);

            Log("2. Click on the Add Question Button");
            Thread.Sleep(TimeSpan.FromMilliseconds(3000));
            m_User.ClicksOn(ManageQuestionsPage.AddQuestionButton);

            Log("3. Verify the New Question dialog box appeared");
            Log("4. Select the Scripture reference dropdown listbox and choose the book");
            m_User.ClicksOn(AddQuestionDialog.StartReferenceControl);

            Log("5. Choose any Chapter and Choose any verse");
            m_User.SetsTextOfTo(AddQuestionDialog.StartReferenceInput, "MAT 1:1");
            
            Log("6. Choose “End Verse”");
            m_User.ClicksOn(AddQuestionDialog.EndReferenceControl);
            m_User.SetsTextOfTo(AddQuestionDialog.EndReferenceInput, "MAT 1:2");
            
            Log("7. Enter the Question Text or click the record button to record audio in the Question field");
            string desiredQuestionText = "This is my question.";
            m_User.ClicksOn(AddQuestionDialog.QuestionText);
            m_User.SetsTextOfTo(AddQuestionDialog.QuestionText, desiredQuestionText);
            
            Log("8. Click on the Save button");
            m_User.ClicksOn(AddQuestionDialog.SaveButton);

            Log("9. Verify the Question is added with text in the  “Manage Questions” page without any issues");
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.BookIcon("Matthew"));
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.ChapterIcon("Matthew", 1));

            string questionFromSf = m_User.GetsTextOf(ManageQuestionsPage.QuestionText("Matthew", 1, 1));
            Assert.That(questionFromSf, Is.EqualTo(desiredQuestionText), "Question matches what was set.");

            Log("10. Navigate to the “Manage Questions” page and select the question which was added recently");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);

            Log("11. Click on the pencil symbol Edit icon");
            m_User.ClicksOn(ManageQuestionsPage.EditQuestionButton("Matthew", 1, 1));

            Log("12. Edit the Question text by adding some more text in the question field");
            string addedText = " More questioning.";
            m_User.AddsTextTo(AddQuestionDialog.QuestionText, addedText);

            Log("13. Click on the Save button");
            m_User.ClicksOn(AddQuestionDialog.SaveButton);

            Log("14. Verify the Question is added with the updated text in the overview page without any issues");
            // We need to wait a bit for the edited text to show up:
            Thread.Sleep(TimeSpan.FromMilliseconds(1000));

            questionFromSf = m_User.GetsTextOf(ManageQuestionsPage.QuestionText("Matthew", 1, 1));
            Assert.That(questionFromSf, Is.EqualTo(desiredQuestionText + addedText), "Question matches what was set.");

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("TC028_AddAndEditQuestionOnOverviewPage has completed!");
        }

        /// <testlodgedate>12/19/2023</testlodgedate>
        [Test]
        [Category("Daily")]
        public void TC030_ArchivedQuestionsOnOverviewPage()
        {
            Log("In TC030_ArchivedQuestionsOnOverviewPage...");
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
            Log("1. Navigate to the “Manage Questions” page under Community Checking.");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);

            Log("2. Click on the Add Question Button");
            Thread.Sleep(TimeSpan.FromMilliseconds(3000));
            m_User.ClicksOn(ManageQuestionsPage.AddQuestionButton);

            Log("3. Verify the New Question dialog box appeared");
            Log("4. Select the Scripture reference dropdown listbox and choose a book");
            m_User.ClicksOn(AddQuestionDialog.StartReferenceControl);

            Log("5. Choose any Chapter and Choose any verse");
            m_User.SetsTextOfTo(AddQuestionDialog.StartReferenceInput, "MAT 1:1");
            
            Log("6. Choose “End Verse”");
            m_User.ClicksOn(AddQuestionDialog.EndReferenceControl);
            m_User.SetsTextOfTo(AddQuestionDialog.EndReferenceInput, "MAT 1:2");
            
            Log("7. Enter the Question Text in Question field");
            string desiredQuestionText = "This is my question.";
            m_User.ClicksOn(AddQuestionDialog.QuestionText);
            m_User.SetsTextOfTo(AddQuestionDialog.QuestionText, desiredQuestionText);
            
            Log("8. Click on the Save button");
            m_User.ClicksOn(AddQuestionDialog.SaveButton);

            Log("9. Verify the Question is added with text in the overview page without any issues");
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.BookIcon("Matthew"));
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.ChapterIcon("Matthew", 1));

            string questionFromSf = m_User.GetsTextOf(ManageQuestionsPage.QuestionText("Matthew", 1, 1));
            Assert.That(questionFromSf, Is.EqualTo(desiredQuestionText), "Question matches what was set.");

            Log("We need to add another question for the rest of the test");
            string secondQuestion = "Another question";
            m_Task.AddQuestion("MAT 2:12", "MAT 2:13", secondQuestion);

            Log("10.  Navigate to the “Manage Questions” page under Community Checking and navigate to the Question added recently");
            // We are already there

            Log("11. Navigate to the particular question row under the book->chapter");
            Log("12. Click on the Archive button present on the question");
            m_User.ClicksOn(ManageQuestionsPage.ArchiveQuestionButton("Matthew", 1, 1));

            Log("13. Verify that the particular question under the book/chapter is archived and moved to the Archived list under Archived Questions.");
            // We need to expand the twisties to see the question:
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.ArchivedBookIcon);
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.ArchivedChapterIcon(1));
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.ArchivedQuestionText(1,1)) == desiredQuestionText);

            Log("14. Navigate to the Book or Chapter in Manage Questions");
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.BookIcon("Matthew"));
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.ChapterIcon("Matthew", 2));

            Log("15. Click on the Archive icon present in the Book or chapter row.");
            m_User.ClicksOn(ManageQuestionsPage.ArchiveBookButton("Matthew"));

            Log("16. Verify the pop - up confirmation message appears with Cancel and Archive buttons.");
            m_User.WaitsForVisible(ManageQuestionsPage.ConfirmArchiveButton);
            m_User.WaitsForVisible(ManageQuestionsPage.CancelButton);

            Log("17. Click on the Archive button and verify that all questions under the book or chapter are archived and moved to the Archived list under Archived Questions.");
            m_User.ClicksOn(ManageQuestionsPage.ConfirmArchiveButton);

            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.ArchivedBookIcon);
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.ArchivedChapterIcon(1));
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.ArchivedChapterIcon(2));

            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.ArchivedQuestionText(2, 1)) == secondQuestion);

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("TC030_ArchivedQuestionsOnOverviewPage has completed!");
        }


        /// <testlodgedate>12/18/2023</testlodgedate>
        [Test]
        [Category("Daily")]
        public void TC034_AddAndEditQuestionOnBookPage()
        {
            Log("In TC034_AddAndEditQuestionOnBookPage...");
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
            Log("1. Navigate to the “Manage Questions” page under Community Checking.");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);

            Log("2. Click on the Add Question Button");
            // We need to wait some time or else the dialog doesn't know what books are in the project.
            Thread.Sleep(TimeSpan.FromMilliseconds(3000));
            m_User.ClicksOn(ManageQuestionsPage.AddQuestionButton);

            Log("3. Verify the New Question dialog box appeared");
            m_User.WaitsForVisible(AddQuestionDialog.StartReferenceInput);

            Log("4. Select the Scripture Reference and Choose the Book");
            m_User.ClicksOn(AddQuestionDialog.StartReferenceControl);

            Log("5. Choose any Chapter and Verse");
            m_User.SetsTextOfTo(AddQuestionDialog.StartReferenceInput, "MAT 1:1");
            
            Log("6. Choose “End Verse”");
            m_User.ClicksOn(AddQuestionDialog.EndReferenceControl);
            m_User.SetsTextOfTo(AddQuestionDialog.EndReferenceInput, "MAT 1:2");
            
            Log("7. Enter the Question Text or click the record button to record audio in the Question field");
            string desiredQuestionText = "This is my question.";
            m_User.ClicksOn(AddQuestionDialog.QuestionText);
            m_User.SetsTextOfTo(AddQuestionDialog.QuestionText, desiredQuestionText);
            
            Log("8. Click on the Save button");
            m_User.ClicksOn(AddQuestionDialog.SaveButton);

            Log("9. Verify the Question is added with text in the overview page without any issues");
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.BookIcon("Matthew"));
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.ChapterIcon("Matthew", 1));

            string questionFromSf = m_User.GetsTextOf(ManageQuestionsPage.QuestionText("Matthew", 1, 1));
            Assert.That(questionFromSf, Is.EqualTo(desiredQuestionText), "Question matches what was set.");

            Log("10. Navigate to the “Questions & Answers” page.");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("11. Click on the Add Question Button");
            m_User.ClicksOn(CheckingBookPage.AddQuestionButton);

            Log("12. Select the Scripture reference dropdown listbox");
            m_User.ClicksOn(AddQuestionDialog.StartReferenceControl);

            Log("13. Choose Book, Chapter and Verse");
            m_User.SetsTextOfTo(AddQuestionDialog.StartReferenceInput, "MAT 1:3");

            Log("14. Choose “End Verse”");
            m_User.ClicksOn(AddQuestionDialog.EndReferenceControl);
            m_User.SetsTextOfTo(AddQuestionDialog.EndReferenceInput, "MAT 1:3");

            Log("15. Enter the Question Text in Question field");
            desiredQuestionText = "This is my other question.";
            m_User.ClicksOn(AddQuestionDialog.QuestionText);
            m_User.SetsTextOfTo(AddQuestionDialog.QuestionText, desiredQuestionText);
            
            Log("16. Click on the Save button");
            m_User.ClicksOn(AddQuestionDialog.SaveButton);

            Log("17. Verify the Question is added with text in the Book page without any issues");
            questionFromSf = m_User.GetsTextOf(CheckingBookPage.QuestionText(2));
            Assert.That(questionFromSf, Is.EqualTo(desiredQuestionText), "Question matches what was set.");

            Log("18. Navigate to the Question that is added recently on the book page");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            m_User.ClicksOn(CheckingBookPage.QuestionText(2));

            Log("19. Click on the Edit button under question(that is added recently on the book page)");
            m_User.ClicksOn(CheckingBookPage.EditQuestionButton);

            Log("20. Edit the Question text by adding some more text in the question field");
            string addedText = " More questioning.";
            m_User.AddsTextTo(AddQuestionDialog.QuestionText, addedText);
            desiredQuestionText += addedText;

            Log("21. Click on the Save button");
            m_User.ClicksOn(AddQuestionDialog.SaveButton);

            Log("22. Verify the Question is added with the updated text in the Book or Overview page without any issues");
            // We need to wait a bit for the edited text to show up:
            Thread.Sleep(TimeSpan.FromMilliseconds(1000));

            questionFromSf = m_User.GetsTextOf(CheckingBookPage.QuestionText(2));
            Assert.That(questionFromSf, Is.EqualTo(desiredQuestionText), "Question matches what was set.");
            // Go to the Overview page:
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.BookIcon("Matthew"));
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.ChapterIcon("Matthew", 1));

            questionFromSf = m_User.GetsTextOf(ManageQuestionsPage.QuestionText("Matthew", 1, 2));
            Assert.That(questionFromSf, Is.EqualTo(desiredQuestionText), "Question matches what was set.");

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("TC034_AddAndEditQuestionOnBookPage has completed!");
        }


        /// <testlodgedate>12/18/2023</testlodgedate>
        [Test]
        [Category("Daily")]
        public void TC035_ArchivedQuestionsOnBookPage()
        {
            Log("In TC035_ArchivedQuestionsOnBookPage...");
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
            Log("1. Navigate to the “Manage Questions” page under Community Checking.");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);

            Log("2. Click on the Add Question Button");
            // We need to wait some time or else the dialog doesn't know what books are in the project.
            Thread.Sleep(TimeSpan.FromMilliseconds(3000));
            m_User.ClicksOn(ManageQuestionsPage.AddQuestionButton);

            Log("3. Verify the New Question dialog box appeared");
            m_User.WaitsForVisible(AddQuestionDialog.StartReferenceInput);

            Log("4. Select the Scripture Reference and Choose the Book");
            m_User.ClicksOn(AddQuestionDialog.StartReferenceControl);

            Log("5. Choose any Chapter and Verse");
            m_User.SetsTextOfTo(AddQuestionDialog.StartReferenceInput, "MAT 1:1");

            Log("6. Choose “End Verse”");
            m_User.ClicksOn(AddQuestionDialog.EndReferenceControl);
            m_User.SetsTextOfTo(AddQuestionDialog.EndReferenceInput, "MAT 1:2");

            Log("7. Enter the Question Text in Question field");
            string desiredQuestionText = "This is my question.";
            m_User.ClicksOn(AddQuestionDialog.QuestionText);
            m_User.SetsTextOfTo(AddQuestionDialog.QuestionText, desiredQuestionText);

            Log("8. Click on the Save button");
            m_User.ClicksOn(AddQuestionDialog.SaveButton);

            Log("9. Verify the Question is added with text in the overview page without any issues");
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.BookIcon("Matthew"));
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.ChapterIcon("Matthew", 1));

            string questionFromSf = m_User.GetsTextOf(ManageQuestionsPage.QuestionText("Matthew", 1, 1));
            Assert.That(questionFromSf, Is.EqualTo(desiredQuestionText), "Question matches what was set.");

            Log("10. Click the “Questions & Answers” in the navigation drawer.");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("11.Verify some questions appear in the questions pane.");
            questionFromSf = m_User.GetsTextOf(CheckingBookPage.QuestionText(1));
            Assert.That(questionFromSf, Is.EqualTo(desiredQuestionText), "Question matches what was set.");

            Log("12. Click on the Add Question Button");
            // Sometimes the Add Question dialog didn't know we had a book.
            Thread.Sleep(TimeSpan.FromMilliseconds(3000));
            m_User.ClicksOn(CheckingBookPage.AddQuestionButton);

            Log("13. Select the Scripture reference dropdown listbox");
            m_User.ClicksOn(AddQuestionDialog.StartReferenceControl);

            Log("14. Choose Book, Chapter and Verse");
            m_User.SetsTextOfTo(AddQuestionDialog.StartReferenceInput, "MAT 1:1");

            Log("15. Choose “End Verse”");
            m_User.ClicksOn(AddQuestionDialog.EndReferenceControl);
            m_User.SetsTextOfTo(AddQuestionDialog.EndReferenceInput, "MAT 1:2");

            Log("16. Enter the Question Text in Question field");
            desiredQuestionText = "This is my second question.";
            m_User.ClicksOn(AddQuestionDialog.QuestionText);
            m_User.SetsTextOfTo(AddQuestionDialog.QuestionText, desiredQuestionText);

            Log("17. Click on the Save button");
            m_User.ClicksOn(AddQuestionDialog.SaveButton);

            Log("18. Verify the Question is added with text in the book page without any issues");
            questionFromSf = m_User.GetsTextOf(CheckingBookPage.QuestionText(2));
            Assert.That(questionFromSf, Is.EqualTo(desiredQuestionText), "Question matches what was set.");

            Log("19. Click on the Archive button under the question. (that is created recently on the book page)");
            m_User.ClicksOn(CheckingBookPage.ArchiveQuestionButton);

            Log("20. Verify that the question is archived and moved to the \"Archived Questions\" on the Overview page.");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);
            // We need to expand the twisties to see the question:
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.ArchivedBookIcon);
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.ArchivedChapterIcon(1));

            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.ArchivedQuestionText(1, 1)) == desiredQuestionText);

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("TC035_ArchivedQuestionsOnBookPage has completed!");
        }

        // Can't Do: I can't log in two different people with the same chrome browser.
        /// <testlodgedate>3/31/2023</testlodgedate>
        [Test]
        [Category("Can't Do")]
        public void TC036_DeleteCheckerAnswer()
        {
            Log("In TC036_DeleteCheckerAnswer...");
            Log("#Pre-Setup");

            // We need to create a project with a question already in it.
            Log("  Logs in as Admin.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);
            Log("  Sets up the test case.");
            m_Task.SetUpTestCase(true);
            Log("  Clicks on Community checking overview.");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);
            Thread.Sleep(TimeSpan.FromMilliseconds(3000));
            Log("  Clicks on Add Question.");
            m_User.ClicksOn(ManageQuestionsPage.AddQuestionButton);
            Log("  Clicks on Start Reference.");
            m_User.ClicksOn(AddQuestionDialog.StartReferenceControl);
            Log("  Enters a reference.");
            m_User.SetsTextOfTo(AddQuestionDialog.StartReferenceInput, "MAT 1:1");
            Log("  Clicks on End Reference.");
            m_User.ClicksOn(AddQuestionDialog.EndReferenceControl);
            Log("  Enters a reference.");
            m_User.SetsTextOfTo(AddQuestionDialog.EndReferenceInput, "MAT 1:2");
            Log("  Enters the question.");
            string desiredQuestionText = "This is my question.";
            m_User.ClicksOn(AddQuestionDialog.QuestionText);
            m_User.SetsTextOfTo(AddQuestionDialog.QuestionText, desiredQuestionText);
            Log("  Clicks Save.");
            m_User.ClicksOn(AddQuestionDialog.SaveButton);
            Log("  Admin logs out.");
            m_Task.LogsOut();

            Log("#Setup");
            Log("1. Launch the chrome browser.");
            Log("2. Navigate to the https://qa.scriptureforge.org/ ");
            Log("3. Click the Login button on the “landing” page.");
            Log("4. Enter the Checker/Reviewer credentials.");
            m_Task.LogsIn(Settings["CheckerEmail"], Settings["CheckerName"]);

            Log("5. Select the project which already has a question in the community checker task.");
            m_Task.ConnectToProject(ProjectName);

            Log("6. Navigate to the book page under the Community Checking");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("7. Select the question from the question pane.");
            m_User.ClicksOn(CheckingBookPage.SelectQuestion(1));
            // Verify that no answers show up:
            Assert.That(m_User.AsksIsVisible(CheckingBookPage.NumAnswersText), Is.False,
                "There should be no answers before we add one.");

            Log("8. Click on the Add answer button and Enter the Answer for the question");
            m_User.ClicksOn(CheckingBookPage.AddAnswerButton);
            m_User.FillsInputWith(CheckingBookPage.AnswerTextArea, "This is my final answer");

            Log("9. Click on the \"Save Answer\" button");
            m_User.ClicksOn(CheckingBookPage.SaveAnswerButton);

            // Verify that the answer shows up:
            m_User.WaitsForVisible(CheckingBookPage.NumAnswersText);

            m_Task.LogsOut();

            Log("#Action Steps");
            Log("1. Launch the Firefox browser.");
            // We will use Chrome
            Log("2. Navigate to the https://qa.scriptureforge.org/ ");
            Log("3. Click the Login button on the “landing” page.");
            Log("4. Click the “Log In With Paratext” button.");
            Log("5. Enter the project admin credentials.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6. Select the project which already has a question and Answered by checker user in the community checker task");
            // Project automatically opens

            Log("7. Click on the Delete button under the Answer section");
            m_User.ClicksOn(PageCommon.CommunityQandA);
            m_User.ClicksOn(CheckingBookPage.DeleteAnswerButton);

            Log("8. Verify a confirmation message with Cancel and Delete buttons");
            m_User.WaitsForVisible(CheckingBookPage.DeleteConfirmButton);

            Log("9. Click on the Delete button");
            m_User.ClicksOn(CheckingBookPage.DeleteConfirmButton);

            Log("10. Verify the Answer is removed successfully");
            m_User.WaitsFor(() => false == m_User.AsksIsVisible(CheckingBookPage.NumAnswersText));

            Log("11. Verify the Answer is removed on the Checker user’s page");
            m_Task.LogsOut();
            Log("  Enter the Checker/Reviewer credentials.");
            m_Task.LogsIn(Settings["CheckerEmail"], Settings["CheckerName"]);
            // SF seems to remember which project we were using.
            Log("  Go to book checking page");
            m_User.ClicksOn(PageCommon.CommunityQandA);
            Log("  Click on the Question");
            m_User.ClicksOn(CheckingBookPage.SelectQuestion(1));
            Log("  Verify there is no answer");
            Assert.That(m_User.AsksIsVisible(CheckingBookPage.NumAnswersText), Is.False,
                "There should be no answers since it was deleted.");

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("TC036_DeleteCheckerAnswer has completed!");
        }

        // Can't Do: I can't log in two different Paratext users with the same chrome browser.
        /// <testlodgedate>11/3/2023</testlodgedate>
        [Test]
        [Category("Can't Do")]
        public void TC037_AddCommentUnderOtherUserAnswer()
        {
            Log("In TC037_AddCommentUnderOtherUserAnswer...");

            Log("#Setup");
            Log("1.  Launch the chrome browser.");
            Log("2.  Navigate to the https://qa.scriptureforge.org/ ");
            Log("3.  Click the Login button on the “landing” page.");
            Log("4.  Click the “Log In With Paratext” button.");
            Log("5.  Enter the project admin credentials. ");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.  Select the project which already has a community checker task and transcelelator import dialog.");
            m_Task.SetUpTestCase(true);

            Log("7.  Go to the Overview page under Community Checking.");
            m_User.ClicksOn(PageCommon.TranslateOverview);

            Log("8. Click on the Add Question Button");
            // We need to wait some time or else the dialog doesn't know what books are in the project.
            Thread.Sleep(TimeSpan.FromMilliseconds(3000));
            m_User.ClicksOn(ManageQuestionsPage.AddQuestionButton);

            Log("9. Select the Scripture reference dropdown list box");
            m_User.ClicksOn(AddQuestionDialog.StartReferenceControl);

            Log("10. Choose the Book, Chapter, and Verse");
            m_User.SetsTextOfTo(AddQuestionDialog.StartReferenceInput, "MAT 1:1");

            Log("    Choose “End Verse”");
            m_User.ClicksOn(AddQuestionDialog.EndReferenceControl);
            m_User.SetsTextOfTo(AddQuestionDialog.EndReferenceInput, "MAT 1:2");

            Log("11. Enter the Question Text in Question field");
            string desiredQuestionText = "This is my question for TC037.";
            m_User.ClicksOn(AddQuestionDialog.QuestionText);
            m_User.SetsTextOfTo(AddQuestionDialog.QuestionText, desiredQuestionText);

            Log("12. Click on the Save button");
            m_User.ClicksOn(AddQuestionDialog.SaveButton);

            Log("13.  Go to the “Settings” page.");
            m_User.ClicksOn(PageCommon.Settings);

            Log("14. Verify that the \"User Invites\" section appears");
            Log("15. Check the \"Allow users to invite others to the project\" check box.");
            Log("16. Verify that the green tick appears");
            m_User.SetCheckedState(SettingsPage.TranslateShareCheckbox, true);
            m_User.SetCheckedState(SettingsPage.CommunityShareCheckbox, true);

            Log("17.  Navigate to the user’s page.");
            m_User.ClicksOn(PageCommon.Users);

            Log("18. Open the Share dialog by clicking the \"Share\" button.");
            Log("19. Click the \"Change\" button and then select \"Community checker or Reviewer\" in the Public.");
            Log("20. Click the \"Change\" button and then select \"Anyone with the link\" in the Group.");
            Log("21. Copy the share URL by clicking the “Copy Link” button.");
            Log("22. Close the share dialog by clicking the \"X\" button.");
            Log("23. Share the \"Copy Link\" URL to the checker or Reviewer user via slack / skype / mail.");
            string link = m_Task.GetLink();

            Log("     Logout from Project administrator");
            m_Task.LogsOut();

            Log("Action steps");
            Log("As checker or Reviewer user.");
            Log("1. Launch the Chrome browser in incognito mode.");
            Log("2. Paste the project URL from Slack/ skype / mail in the address bar and press enter key.");
            Log("3. Verify the navigation takes you to the “Join a project” page.");
            Log("4. Click on the “Log in” button on the “Join a project” page.");
            Log("5. Verify the navigation takes you to the login page.");
            Log("6. Click on the “Alternatively, log in with a different method” button");
            Log("7. Log in as a checker user using username and password");
            m_Task.LogsInWithLink(Settings["CheckerEmail"], link);

            Log("    Verify the project added to the checker or Reviewer user.");
            m_User.WaitsForVisible(PageCommon.ProjectName);
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectName) == Settings["ProjectName"]);

            Log("8. Select the project which already has a question");
            Log("   Verify the book appears in the navigation drawer. ");

            Log("9. Select a book in the navigation drawer under community checking.");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("   Click on the Question");
            m_User.ClicksOn(CheckingBookPage.SelectQuestion(1));

            // Verify that no answers show up:
            Assert.That(m_User.AsksIsVisible(CheckingBookPage.NumAnswersText), Is.False,
                "There should be no answers before we add one.");

            Log("10.  Click on the Add Answer button");
            m_User.ClicksOn(CheckingBookPage.AddAnswerButton);

            Log("11.  Enter the Answer in “Your Answer” field and click on the Save button");
            string checkerAnswer = "This is the checker's answer";
            m_User.FillsInputWith(CheckingBookPage.AnswerTextArea, checkerAnswer);
            m_User.ClicksOn(CheckingBookPage.SaveAnswerButton);

            Log("      Logout the checker user");
            m_Task.LogsOut();

            Log("As Translator user.");
            Log("1.  Launch the Firefox browser.");
            Log("2.  Paste the project URL from Slack/ skype / mail in the address bar and press enter key.");
            Log("3.  Verify the navigation takes you to the “Join a project” page.");
            Log("4.  Click on the “Log in” button on the “Join a project” page.");
            Log("5.  Verify the navigation takes you to the login page.");
            Log("6.  Click on the “Alternatively, log in with a different method” button");
            Log("7.  log in as a Translator user by clicking the \"Log in with paratext\" button");
            
            // TODO: I need to log in as a different Paratext user
            
            m_Task.LogsInWithLink(Settings["NonuserEmail"], link);

            Log("      Verify the project added to the checker user.");
            m_User.WaitsForVisible(PageCommon.ProjectName);
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectName) == Settings["ProjectName"]);

            Log("8. Select the project which already has a question");
            Log("     Verify the book appears in the navigation drawer. ");
            Log("     Select a book in the navigation drawer under community checking.");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("     Click on the Question");
            m_User.ClicksOn(CheckingBookPage.SelectQuestion(1));

            // Verify that no answers show up:
            Assert.That(m_User.AsksIsVisible(CheckingBookPage.NumAnswersText), Is.False,
                "There should be no answers before we add one.");

            Log("9.  Click on the Add Answer button");
            m_User.ClicksOn(CheckingBookPage.AddAnswerButton);

            Log("10.  Enter the Answer in “Your Answer” field and click on the Save button");
            m_User.FillsInputWith(CheckingBookPage.AnswerTextArea, "This is the Translator's answer");
            m_User.ClicksOn(CheckingBookPage.SaveAnswerButton);

            Log("11.  Verify the checker user answer is displayed");
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.AnswerText(2)) == checkerAnswer);

            Log("12.  Click on the Add a comment button under the checked user answer");
            m_User.ClicksOn(CheckingBookPage.AddCommentButton(2));

            Log("      Enter the “comments” in your comment field");
            string myText = "My wonderful comment.";
            m_User.FillsInputWith(CheckingBookPage.CommentInput, myText);

            Log("      Click on the Save Comment button");
            m_User.ClicksOn(CheckingBookPage.SaveCommentButton);

            Log("13.  Verify the added Comment is displayed successfully");
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.CommentText(1)) == myText);

            Log("      As an Admin user.");
            m_Task.LogsInWithLink(Settings["AdminEmail"], link);

            Log("1. Navigate to the book page under the community checking task");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("2. Select the question that has both checker and translator user answers");
            m_User.ClicksOn(CheckingBookPage.SelectQuestion(1));

            Log("3. Verify the translator user comment is displayed under the Checker user’s answer");
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.CommentText(1)) == myText);

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("TC037_AddCommentUnderOtherUserAnswer has completed!");
        }

        // Can't Do: The 12/18/23 updates have the checker logging in with a Paratext account.
        // Chrome won't let us log in a different Paratext user.
        /// <testlodgedate>3/31/2023</testlodgedate>
        [Test]
        [Category("Can't Do")]
        public void TC038_DeleteTheCheckersComment()
        {
            Log("In TC038_DeleteTheCheckersComment...");
            Log("#Setup");
            Log("As an admin user:");
            Log("1.  Launch the chrome browser.");
            Log("2.  Navigate to the https://qa.scriptureforge.org/ ");
            Log("3.  Click the Login button on the “landing” page.");
            Log("4.  Click the “Log In With Paratext” button.");
            Log("5.  Enter the project admin credentials. ");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.  Select the project which already has a community checker task and transcelelator import dialog.");
            m_Task.SetUpTestCase(true);

            Log("7. Navigate to the “Manage Questions” page under Community Checking.");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);

            Log("8.  Add two questions by clicking on the “Bulk Import” button.");
            string questionOneText = "The first question?";
            string questionTwoText = "The second question?";
            m_Task.AddQuestion("MAT 2:10", "MAT 2:10", questionOneText);
            m_Task.AddQuestion("MAT 2:12", "MAT 2:13", questionTwoText);

            Log("9.  Go to the “Settings” page.");
            m_User.ClicksOn(PageCommon.Settings);

            Log("10.  Enable the “Allow users of Community Checking to invite others help” check box.");
            m_User.SetCheckedState(SettingsPage.TranslateShareCheckbox, true);
            m_User.SetCheckedState(SettingsPage.CommunityShareCheckbox, true);

            Log("11.  Navigate to the user’s page.");
            m_User.ClicksOn(PageCommon.Users);

            Log("12. Open the Share dialog by clicking the \"Share\" button.");
            Log("13. Click the \"Change\" button and then select \"Community checker or Reviewer\" in the Public.");
            Log("14. Click the \"Change\" button and then select \"Anyone with the link\" in the Group.");
            Log("15. Copy the share URL by clicking the “Copy Link” button.");
            Log("16. Close the share dialog by clicking the \"X\" button.");
            Log("17. Share the \"Copy Link\" URL to the checker or Reviewer user via slack / skype / mail.");
            string link = m_Task.GetLink();

            Log("18. Logout from the Project Administrator.");
            m_Task.LogsOut();

            Log("As a checker or Reviewer user:");
            Log("1.  Paste project URL in the address bar and press enter key.");
            Log("2.  Verify the navigation takes you to the sign or login page.");
            Log("3.  Login as a checker or Reviewer user.");
            m_Task.LogsInWithLink(Settings["CheckerEmail"], link);

            Log("      Verify the project added to the checker user.");
            m_User.WaitsForVisible(PageCommon.ProjectName);
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectName) == Settings["ProjectName"]);

            Log("      Verify the community checking task appears.");
            m_User.WaitsForVisible(PageCommon.CommunityQandA);

            Log("      Verify the book appears in the navigation drawer. ");

            Log("4.  Select a book in the navigation drawer under community checking.");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("5.  Click on the Question");
            m_User.ClicksOn(CheckingBookPage.SelectQuestion(1));

            // Verify that no answers show up:
            Assert.That(m_User.AsksIsVisible(CheckingBookPage.NumAnswersText), Is.False,
                "There should be no answers before we add one.");

            Log("6.  Click on the Add Answer button");
            m_User.ClicksOn(CheckingBookPage.AddAnswerButton);

            Log("7.  Enter the Answer in “Your Answer” field ");
            m_User.FillsInputWith(CheckingBookPage.AnswerTextArea, "This is my final answer");

            Log("8.  Click on the Save Button");
            m_User.ClicksOn(CheckingBookPage.SaveAnswerButton);

            Log("       Verify that the answer shows up:");
            m_User.WaitsForVisible(CheckingBookPage.NumAnswersText);

            Log("9.  Click on the Add a comment button");
            m_User.ClicksOn(CheckingBookPage.AddCommentButton(1));

            Log("10. Enter the “comments” in your comment field");
            string myText = "My wonderful comment.";
            m_User.FillsInputWith(CheckingBookPage.CommentInput, myText);

            Log("11.  Click on the Save Comment button");
            m_User.ClicksOn(CheckingBookPage.SaveCommentButton);

            Log("       Verified the comment is saved successfully and it displayed correctly");
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.CommentText(1)) == myText);

            Log("12. Logout from the Checker or Reviewer user.");
            m_Task.LogsOut();

            Log("#Action Steps");
            Log("1.  Launch the chrome browser.");
            Log("2.  Navigate to the https://qa.scriptureforge.org/ ");
            Log("3.  Click the \"Log in with Paratext\" button.");
            Log("4.  Enter the project admin credentials.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("5.  Navigate to the project page which is already shared with checker/ reviewer users.");
            m_User.WaitsForVisible(PageCommon.ProjectName);
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectName) == Settings["ProjectName"]);

            Log("6.  Verify the community checking task appears.");
            //m_Task.ExpandNavigationTwisty(PageCommon.CommunityCheckingTwisty);
            m_User.WaitsForVisible(PageCommon.CommunityCheckingManageQuestions);
            Log("       Verify the book appears in the navigation drawer. ");
            Log("       Select a book in the navigation drawer under community checking.");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("7.  Select a question that has answers and comments.");
            m_User.ClicksOn(CheckingBookPage.SelectQuestion(1));

            Log("8.  Click on the Delete button under the comment section.");
            m_User.ClicksOn(CheckingBookPage.DeleteCommentButton);
            Log("      Verify a confirmation message with Cancel and Delete buttons");
            m_User.WaitsForVisible(CheckingBookPage.DeleteCommentConfirmTitle);
            Log("      Click on the Delete button ");
            m_User.ClicksOn(CheckingBookPage.DeleteConfirmButton);

            Log("9.  Verified the comment is deleted successfully and it does not display in the comment section.");
            m_User.WaitsFor(() => m_User.AsksIsVisible(CheckingBookPage.CommentText(1)) == false);

            Log("#Cleanup");
            // Done in TearDown

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("TC038_DeleteTheCheckersComment has completed!");
        }

        // Can't Do: The 12/18/23 updates have the checker logging in with a Paratext account.
        // Chrome won't let us log in a different Paratext user.
        /// <testlodgedate>3/31/2023</testlodgedate>
        [Test]
        [Category("Can't Do")]
        public void TC039_NewAnswerIsHighlighted()
        {
            Log("In TC039_NewAnswerIsHighlighted...");

            Log("#Setup");
            Log("As an admin user:");
            Log("1.  Launch the chrome browser.");
            Log("2.  Navigate to the https://qa.scriptureforge.org/ ");
            Log("3.  Click the Login button on the “landing” page.");
            Log("4.  Click the “Log In With Paratext” button.");
            Log("5.  Enter the project admin credentials. ");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.  Select the project which already has a community checker task and transcelelator import dialog.");
            m_Task.SetUpTestCase(true);

            Log("7.  Navigate to the “Manage Questions” page under Community Checking.");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);

            Log("8.  Add two questions by clicking on the “Bulk Import” button.");
            string questionOneText = "The first question?";
            string questionTwoText = "The second question?";
            m_Task.AddQuestion("MAT 2:10", "MAT 2:10", questionOneText);
            m_Task.AddQuestion("MAT 2:12", "MAT 2:13", questionTwoText);

            Log("9.  Go to the “Settings” page.");
            m_User.ClicksOn(PageCommon.Settings);

            Log("10.  Check the \"Allow users to invite others to the project\" option and check the \"Anyone with a link\".");
            m_User.SetCheckedState(SettingsPage.TranslateShareCheckbox, true);
            m_User.SetCheckedState(SettingsPage.CommunityShareCheckbox, true);

            Log("11.  Navigate to the user’s page.");
            m_User.ClicksOn(PageCommon.Users);

            Log("12. Open the Share dialog by clicking the \"Share\" button.");
            Log("13. Click the \"Change\" button and then select \"Community checker or Reviewer\" in the Public.");
            Log("14. Click the \"Change\" button and then select \"Anyone with the link\" in the Group.");
            Log("15. Copy the share URL by clicking the “Copy Link” button.");
            Log("16. Close the share dialog by clicking the \"X\" button.");
            Log("17. Share the \"Copy Link\" URL to the checker or Reviewer user via slack / skype / mail.");
            string link = m_Task.GetLink();

            Log("18. Logout from the Project Administrator.");
            m_Task.LogsOut();

            Log("As a checker or Reviewer user:");
            Log("1.  Paste project URL in the address bar and press enter key.");
            Log("2.  Verify the navigation takes you to the sign or login page.");
            Log("3.  Login as a checker or Reviewer user.");
            m_Task.LogsInWithLink(Settings["CheckerEmail"], link);

            Log("      Verify the project added to the checker user.");
            m_User.WaitsForVisible(PageCommon.ProjectName);
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectName) == Settings["ProjectName"]);

            Log("      Verify the community checking task appears.");
            m_User.WaitsForVisible(PageCommon.CommunityQandA);

            Log("      Verify the book appears in the navigation drawer. ");
            Log("4.  Select a book in the navigation drawer under community checking.");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("5.  Click on the Question");
            m_User.ClicksOn(CheckingBookPage.SelectQuestion(2));

            // Verify that no answers show up:
            Assert.That(m_User.AsksIsVisible(CheckingBookPage.NumAnswersText), Is.False,
                "There should be no answers before we add one.");

            Log("6.  Click on the Add Answer button");
            m_User.ClicksOn(CheckingBookPage.AddAnswerButton);

            Log("7.  Enter the Answer in “Your Answer” field ");
            m_User.FillsInputWith(CheckingBookPage.AnswerTextArea, "This is my final answer");

            Log("8.  Click on the \"Save Answer\" Button.");
            m_User.ClicksOn(CheckingBookPage.SaveAnswerButton);

            Log("       Verify that the answer shows up:");
            m_User.WaitsForVisible(CheckingBookPage.NumAnswersText);

            Log("9.  Click on the Add a comment button");
            m_User.ClicksOn(CheckingBookPage.AddCommentButton(1));

            Log("10. Enter the first “comment” in your comment field.");
            string myFirstText = "My first wonderful comment.";
            m_User.FillsInputWith(CheckingBookPage.CommentInput, myFirstText);

            Log("11.  Click on the Save Comment button");
            m_User.ClicksOn(CheckingBookPage.SaveCommentButton);

            Log("       Verified the comment is saved successfully and it displayed correctly");
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.CommentText(1)) == myFirstText);

            Log("12.  Click on the Add a comment button");
            m_User.ClicksOn(CheckingBookPage.AddCommentButton(1));

            Log("13. Enter the second “comment” in your comment field.");
            string mySecondText = "My second wonderful comment.";
            m_User.FillsInputWith(CheckingBookPage.CommentInput, mySecondText);

            Log("14.  Click on the Save Comment button");
            m_User.ClicksOn(CheckingBookPage.SaveCommentButton);

            Log("       Verified the comment is saved successfully and it displayed correctly");
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.CommentText(2)) == mySecondText);

            Log("15. Logout from the Checker or Reviewer user.");
            m_Task.LogsOut();

            Log("#Action Steps");
            Log("1.  Launch the chrome browser.");
            Log("2.  Navigate to the https://qa.scriptureforge.org/ ");
            Log("3.  Click the \"Log in with Paratext\" button.");
            Log("4.  Enter the project admin credentials.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("5.  Navigate to the project page which is already shared with checker/ reviewer users.");
            m_User.WaitsForVisible(PageCommon.ProjectName);
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectName) == Settings["ProjectName"]);

            Log("6.  Verify the community checking task appears.");
            //m_Task.ExpandNavigationTwisty(PageCommon.CommunityCheckingTwisty);
            m_User.WaitsForVisible(PageCommon.CommunityCheckingManageQuestions);
            Log("       Verify the book appears in the navigation drawer. ");
            Log("       Select a book in the navigation drawer under community checking.");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("7.  Select a question that has answers and comments.");
            m_User.ClicksOn(CheckingBookPage.SelectQuestion(2));

            Log("8.  Verify the question has answers and comments.");
            m_User.WaitsForVisible(CheckingBookPage.AnswerText(1));
            m_User.WaitsForVisible(CheckingBookPage.CommentText(1));
            m_User.WaitsForVisible(CheckingBookPage.CommentText(2));

            Log("9.  Verify the green highlighter appears on the answers and comments.");
            m_User.WaitsForVisible(CheckingBookPage.HighlightedAnswer(1));

            Log("10. Verify the question state turns white into grey color.");
            m_User.WaitsForVisible(CheckingBookPage.QuestionIsSelected(2));

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("TC039_NewAnswerIsHighlighted has completed!");
        }


        // Can't Do: The 12/18/23 updates have the checker logging in with a Paratext account.
        // Chrome won't let us log in a different Paratext user.
        /// <testlodgedate>3/27/2023</testlodgedate>
        [Test]
        [Category("Can't Do")]
        public void TC040_CheckCountsOnMessageIcon()
        {
            Log("In TC040_CheckCountsOnMessageIcon...");

            Log("#Setup");
            Log("1.  Launch the chrome browser.");
            Log("2.  Navigate to the https://qa.scriptureforge.org/ ");
            Log("3.  Click the Login button on the “landing” page.");
            Log("4.  Click the “Log In With Paratext” button.");
            Log("5.  Enter the project admin credentials. ");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.  Select the project which already has a community checker task and transcelelator import dialog.");
            m_Task.SetUpTestCase(true);

            Log("7.  Go to the Overview page under Community Checking.");
            m_User.ClicksOn(PageCommon.TranslateOverview);

            Log("8.  Add two questions by clicking on the “Bulk Import” button.");
            string questionOneText = "The first question?";
            string questionTwoText = "The second question?";
            m_Task.AddQuestion("MAT 2:10", "MAT 2:10", questionOneText);
            m_Task.AddQuestion("MAT 2:12", "MAT 2:13", questionTwoText);

            Log("9.  Go to the “Settings” page.");
            m_User.ClicksOn(PageCommon.Settings);

            Log("10.  Check the \"Allow users to invite others to the project\" option and check the \"Anyone with a link\".");
            m_User.SetCheckedState(SettingsPage.TranslateShareCheckbox, true);
            m_User.SetCheckedState(SettingsPage.CommunityShareCheckbox, true);

            Log("11.  Navigate to the user’s page.");
            m_User.ClicksOn(PageCommon.Users);

            Log("12. Open the Share dialog by clicking the \"Share\" button.");
            Log("13. Click the \"Change\" button and then select \"Community checker or Reviewer\" in the Public.");
            Log("14. Click the \"Change\" button and then select \"Anyone with the link\" in the Group.");
            Log("15. Copy the share URL by clicking the “Copy Link” button.");
            Log("16. Close the share dialog by clicking the \"X\" button.");
            Log("17. Share the \"Copy Link\" URL to the checker or Reviewer user via slack / skype / mail.");
            string link = m_Task.GetLink();

            Log("18. Logout from the Project Administrator.");
            m_Task.LogsOut();

            Log("19.  Paste the project URL from slack/skype/mail in the address bar and press enter key.");
            Log("20.  Verify the navigation takes you to the sign or login page.");
            Log("21.  Login as a checker or Reviewer user.");
            m_Task.LogsInWithLink(Settings["CheckerEmail"], link);

            Log("22.  Select a book in the navigation drawer under community checking.");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("23.  Click on the Question.");
            m_User.ClicksOn(CheckingBookPage.SelectQuestion(2));

            // Verify that no answers show up:
            Assert.That(m_User.AsksIsVisible(CheckingBookPage.NumAnswersText), Is.False,
                "There should be no answers before we add one.");

            Log("24.  Click on the Add Answer button");
            m_User.ClicksOn(CheckingBookPage.AddAnswerButton);

            Log("25.  Enter the Answer in “Your Answer” field ");
            m_User.FillsInputWith(CheckingBookPage.AnswerTextArea, "I dunno!");

            Log("26.  Click on the Save Button");
            m_User.ClicksOn(CheckingBookPage.SaveAnswerButton);

            if (m_User.AsksIsVisible(CheckingBookPage.ConfirmNameTitle))
            {
                m_User.ClicksOn(CheckingBookPage.ConfirmNameButton);
            }

            // Verify that the answer shows up:
            m_User.WaitsForVisible(CheckingBookPage.NumAnswersText);

            Log("27.  Click on the Add a comment button");
            m_User.ClicksOn(CheckingBookPage.AddCommentButton(1));

            Log("28.  Enter the first “comments” in your comment field.");
            string myText = "My first comment.";
            m_User.FillsInputWith(CheckingBookPage.CommentInput, myText);

            Log("29.  Click on the Save Comment button");
            m_User.ClicksOn(CheckingBookPage.SaveCommentButton);

            Log("30.  Click on the Add a comment button");
            m_User.ClicksOn(CheckingBookPage.AddCommentButton(1));

            Log("31. Enter the second “comments” in your comment field.");
            string mySecondText = "My second comment.";
            m_User.FillsInputWith(CheckingBookPage.CommentInput, mySecondText);

            Log("32.  Click on the Save Comment button");
            m_User.ClicksOn(CheckingBookPage.SaveCommentButton);

            Log("33. Logout from Checker user");
            m_Task.LogsOut();

            Log("#Action Steps");
            Log("1.  Navigate to the https://qa.scriptureforge.org/ ");
            Log("2.  Click the Login button on the “landing” page.");
            Log("3.  Click the \"Log in with Paratext\" button.");
            Log("4.  Enter the project admin credentials.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("5.  Navigate to the project page which is already shared with checker/ reviewer users.");
            m_User.WaitsForVisible(PageCommon.ProjectName);
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectName) == Settings["ProjectName"]);

            Log("6.  Verify the community checking task appears.");
            //m_Task.ExpandNavigationTwisty(PageCommon.CommunityCheckingTwisty);
            m_User.WaitsForVisible(PageCommon.CommunityCheckingManageQuestions);
            Log("       Verify the book appears in the navigation drawer. ");
            Log("       Select a book in the navigation drawer under community checking.");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("7.  Navigate to the questions pane.");
            // We are there

            Log("8.  Verify the question has a message icon along with unread answers and comments counts.");
            m_User.WaitsForVisible(CheckingBookPage.QuestionIsUnread(2));
            m_User.WaitsForVisible(CheckingBookPage.QuestionHasAnswers(2));
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.NumberUnreadItems(2)) == "3");

            Log("9.  Select a question that has answers and comments.");
            m_User.ClicksOn(CheckingBookPage.SelectQuestion(2));

            Log("10.  Verify the message icon disappears on the question after reading the questions and comments.");
            m_User.WaitsFor(() => m_User.AsksIsVisible(CheckingBookPage.QuestionHasAnswers(2)) == false);
            m_User.WaitsFor(() => m_User.AsksIsVisible(CheckingBookPage.NumberUnreadItems(2)) == false);

            Log("11.  Verify the question has answers and comments.");
            m_User.WaitsForVisible(CheckingBookPage.AnswerText(1));
            m_User.WaitsForVisible(CheckingBookPage.CommentText(1));
            m_User.WaitsForVisible(CheckingBookPage.CommentText(2));

            Log("12.  Verify the green highlighter appears on the answers and comments.");
            // TODO: Figure out how to do this

            Log("13.  Verify the question state turns from white to grey color");
            m_User.WaitsForVisible(CheckingBookPage.QuestionIsSelected(2));

            Log("#Cleanup");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("TC040_CheckCountsOnMessageIcon has completed!");
        }


        /// <testlodgedate>4/21/2023</testlodgedate>
        [Test]
        [Category("Daily")]
        public void TC041_CreateQforBook2FromBook1()
        {
            Log("In TC041_CreateQforBook2FromBook1...");

            Log("#Setup");
            Log("1.  Launch the chrome browser.");
            Log("2.  Navigate to the https://qa.scriptureforge.org/ ");
            Log("3.  Click the Login button on the “landing” page.");
            Log("4.  Click the “Log In With Paratext” button.");
            Log("5.  Enter the project admin credentials. ");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.  Select the project which already has a community checker task and transcelelator import dialog.");
            m_Task.SetUpTestCase(true);

            Log("7.  Go to the Overview page under Community Checking.");
            m_User.ClicksOn(PageCommon.TranslateOverview);

            Log("8.  Add two questions by clicking on the “Import” button.");
            string questionOneText = "The first question?";
            string questionTwoText = "The second question?";
            m_Task.AddQuestion("MAT 2:10", "MAT 2:10", questionOneText);
            m_Task.AddQuestion("MAT 2:12", "MAT 2:13", questionTwoText);


            Log("#Action steps");
            Log("1.  Navigate to the book page under Community Checking.");
            Log("2.  Select a book 1(e.g. 1PE 1:1) that has a question.");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("3.  Verify the book had a single or some questions.");
            m_User.WaitsForVisible(CheckingBookPage.SelectQuestion(1));
            m_User.WaitsForVisible(CheckingBookPage.SelectQuestion(2));
            string numberQ = m_User.GetsTextOf(CheckingBookPage.NumberQuestions);
            Assert.That(numberQ, Contains.Substring("2"), "There should be 2 questions");

            Log("4. Click on the Add Question Button");
            Thread.Sleep(TimeSpan.FromMilliseconds(3000));
            m_User.ClicksOn(CheckingBookPage.AddQuestionButton);

            Log("5. Verify the New Question dialog box appeared");
            Log("6. Enter the book 2 chapter and verse number(e.g 2PE 1:1) in the \"Scripture reference\" box.");
            m_User.ClicksOn(AddQuestionDialog.StartReferenceControl);
            m_User.SetsTextOfTo(AddQuestionDialog.StartReferenceInput, "MRK 1:2");

            Log("7. Verify there is no error appearing in red color under the box.");
            // Click in question text, wait, check for StartReferenceError is NOT visible
            m_User.ClicksOn(AddQuestionDialog.QuestionText);
            Thread.Sleep(TimeSpan.FromSeconds(1));
            bool visible = m_User.AsksIsVisible(AddQuestionDialog.StartReferenceError);
            Assert.That(visible, Is.False, "Error should not appear");

            Log("8. Enter some text in the \"Question\" box.");
            string desiredQuestionText = "This is a very important question.";
            m_User.ClicksOn(AddQuestionDialog.QuestionText);
            m_User.SetsTextOfTo(AddQuestionDialog.QuestionText, desiredQuestionText);

            Log("9. Verify there is no error appearing in red color under the box.");
            // Click in end ref, wait, check for //mat-error[contains(text(),'Required')] is NOT visible
            m_User.ClicksOn(AddQuestionDialog.EndReferenceControl);
            Thread.Sleep(TimeSpan.FromSeconds(1));
            visible = m_User.AsksIsVisible(AddQuestionDialog.QuestionTextError);
            Assert.That(visible, Is.False, "Error should not appear");

            Log("10. Click the \"Save\" button on the \"New Question\" dialog.");
            m_User.ClicksOn(AddQuestionDialog.SaveButton);

            Log("11. Verify the newly added question for book 2.");
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.BookName) == "Mark");
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.NumberQuestions) == "(1)");
            m_User.WaitsForVisible(CheckingBookPage.SelectQuestion(1));
            visible = m_User.AsksIsVisible(CheckingBookPage.SelectQuestion(2));
            Assert.That(visible, Is.False, "There should not be a second question");

            Log("#Cleanup");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("TC041_CreateQforBook2FromBook1 has completed!");
        }

        // Broken: The "snack bar" message does not appear; the "like" is accepted.
        /// <testlodgedate>3/31/2023</testlodgedate>
        [Test]
        [Category("Broken")]
        public void TC042_CheckMessageWhenClickingLike()
        {
            Log("In TC042_CheckMessageWhenClickingLike...");

            Log("#Setup");
            Log("1.  Launch the chrome browser.");
            Log("2.  Navigate to the https://qa.scriptureforge.org/ ");
            Log("3.  Click the Login button on the “landing” page.");
            Log("4.  Click the “Log In With Paratext” button.");
            Log("5.  Enter the project admin credentials. ");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.  Select the project which already has a community checker task and transcelelator import dialog.");
            m_Task.SetUpTestCase(true);

            Log("7.  Go to the Overview page under Community Checking.");
            m_User.ClicksOn(PageCommon.TranslateOverview);

            Log("8.  Add two questions by clicking on the “Bulk Import” button.");
            string questionOneText = "The first question?";
            string questionTwoText = "The second question?";
            m_Task.AddQuestion("MAT 2:10", "MAT 2:10", questionOneText);
            m_Task.AddQuestion("MAT 2:12", "MAT 2:13", questionTwoText);

            Log("9.  Go to the “Settings” page.");
            m_User.ClicksOn(PageCommon.Settings);

            Log("10.  Check the \"Allow users to invite others to the project\" check box.");
            m_User.SetCheckedState(SettingsPage.TranslateShareCheckbox, true);
            m_User.SetCheckedState(SettingsPage.CommunityShareCheckbox, true);

            Log("11.  Navigate to the user’s page.");
            m_User.ClicksOn(PageCommon.Users);

            Log("12. Open the Share dialog by clicking the \"Share\" button.");
            Log("13. Click the \"Change\" button and then select \"Community checker or Reviewer\" in the Public.");
            Log("14. Click the \"Change\" button and then select \"Anyone with the link\" in the Group.");
            Log("15. Copy the share URL by clicking the “Copy Link” button.");
            Log("16. Close the share dialog by clicking the \"X\" button.");
            Log("17. Share the \"Copy Link\" URL to the checker or Reviewer user via slack / skype / mail.");
            string link = m_Task.GetLink();

            Log("18. Logout from the Project Administrator.");
            m_Task.LogsOut();

            Log("As a checker or Reviewer user:");
            Log("1.  Paste the project URL from slack/skype/mail in the address bar and press enter key.");
            Log("2.  Verify the navigation takes you to the sign or login page.");
            Log("3.  Login as a checker or Reviewer user.");
            m_Task.LogsInWithLink(Settings["CheckerEmail"], link);

            Log("4.  Select a book in the navigation drawer under community checking.");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("5.  Click on the Question");
            m_User.ClicksOn(CheckingBookPage.SelectQuestion(1));

            // Verify that no answers show up:
            Assert.That(m_User.AsksIsVisible(CheckingBookPage.NumAnswersText), Is.False,
                "There should be no answers before we add one.");

            Log("6.  Click on the Add Answer button");
            m_User.ClicksOn(CheckingBookPage.AddAnswerButton);

            Log("7.  Enter the Answer in “Your Answer” field ");
            m_User.FillsInputWith(CheckingBookPage.AnswerTextArea, "This is my best answer");

            Log("8.  Click on the Save Button");
            m_User.ClicksOn(CheckingBookPage.SaveAnswerButton);

            Log("9.  Logout from checker or Reviewer user.");
            m_Task.LogsOut();

            Log("#Action steps");

            Log("1.  Navigate to the https://qa.scriptureforge.org/ ");
            Log("2.  Click the Login button on the “landing” page.");
            Log("3.  Click the “Log In With Paratext” button.");
            Log("4.  Enter the project admin credentials.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("5.  Navigate to the project page.");
            // We are already there

            Log("6.  Select a book 1(e.g. 1PE 1:1) which has a question and answer.");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("7.  Verify the book had a single or some questions.");
            m_User.WaitsForVisible(CheckingBookPage.SelectQuestion(1));

            Log("8.  Select a question that has an answer given by the \"checker user\"");
            m_User.ClicksOn(CheckingBookPage.SelectQuestion(1));

            Log("9.  Click on the Like button.");
            m_User.ClicksOn(CheckingBookPage.AnswerLikeButton(1));

            Log("10.  Verify the snack bar message appears.");
            Log("11.  Verify the snack bar should have text as \"Only community checker can like answers\"");
            m_User.WaitsForVisible(CheckingBookPage.LikeError);

            Log("12.  Logout from Checker user");
            m_Task.LogsOut();

            Log("#Cleanup");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("TC042_CheckMessageWhenClickingLike has completed!");
        }


        /// <testlodgedate>3/31/2023</testlodgedate>
        [Test]
        [Category("Daily")]
        public void TC043_CheckCountsAfterResponses()
        {
            Log("In TC043_CheckCountsAfterResponses...");
            Log("#Setup");
            Log("1.  Launch the chrome browser.");
            Log("2.  Navigate to the https://qa.scriptureforge.org/ ");
            Log("3.  Click the Login button on the “landing” page.");
            Log("4.  Click the “Log In With Paratext” button.");
            Log("5.  Enter the project admin credentials. ");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.  Select the project which already has a community checker task and transcelelator import dialog.");
            m_Task.SetUpTestCase(true);

            Log("7.  Go to the Overview page under Community Checking.");
            m_User.ClicksOn(PageCommon.TranslateOverview);

            Log("8.  Add two questions by clicking on the “Bulk Import” button.");
            string questionOneText = "The first question?";
            string questionTwoText = "The second question?";
            m_Task.AddQuestion("MAT 2:10", "MAT 2:10", questionOneText);
            m_Task.AddQuestion("MAT 2:12", "MAT 2:13", questionTwoText);

            Log("9.  Go to the “Settings” page.");
            m_User.ClicksOn(PageCommon.Settings);

            Log("10.  Check the \"Allow users to invite others to the project\" check box.");
            m_User.SetCheckedState(SettingsPage.TranslateShareCheckbox, true);
            m_User.SetCheckedState(SettingsPage.CommunityShareCheckbox, true);

            Log("11.  Navigate to the user’s page.");
            m_User.ClicksOn(PageCommon.Users);

            Log("12. Open the Share dialog by clicking the \"Share\" button.");
            Log("13. Click the \"Change\" button and then select \"Community checker or Reviewer\" in the Public.");
            Log("14. Click the \"Change\" button and then select \"Anyone with the link\" in the Group.");
            Log("15. Copy the share URL by clicking the “Copy Link” button.");
            Log("16. Close the share dialog by clicking the \"X\" button.");
            Log("17. Share the \"Copy Link\" URL to the checker or Reviewer user via slack / skype / mail.");
            string link = m_Task.GetLink();

            Log("18. Logout from the Project Administrator.");
            m_Task.LogsOut();

            Log("As a checker user 1:");
            Log("1.  Paste the project URL from slack/skype/mail in the address bar and press enter key.");
            Log("2.  Verify the navigation takes you to the sign or login page.");
            Log("3.  Login as a checker user.");
            m_Task.LogsInWithLink(Settings["CheckerEmail"], link);

            Log("4.  Select a book in the navigation drawer under community checking.");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            // We need to show more than chapter 1 (the default?) since our questions are on chapter 2:
            m_User.ClicksOn(CheckingBookPage.QuestionFilterDropdown);
            m_User.ClicksOn(CheckingBookPage.SelectAllBooks);

            Log("5.  Click on the Question");
            m_User.ClicksOn(CheckingBookPage.SelectQuestion(1));

            // Verify that no answers show up:
            Assert.That(m_User.AsksIsVisible(CheckingBookPage.NumAnswersText), Is.False,
                "There should be no answers before we add one.");

            Log("6.  Click on the Add Answer button");
            m_User.ClicksOn(CheckingBookPage.AddAnswerButton);

            Log("7.  Enter the Answer in “Your Answer” field ");
            m_User.FillsInputWith(CheckingBookPage.AnswerTextArea, "This is User One answer");

            Log("8.  Click on the Save Button");
            m_User.ClicksOn(CheckingBookPage.SaveAnswerButton);

            // Verify that the answer shows up:
            m_User.WaitsForVisible(CheckingBookPage.NumAnswersText);

            Log("9.  Click on the Add a comment button");
            m_User.ClicksOn(CheckingBookPage.AddCommentButton(1));

            Log("10.  Enter the first “comments” in your comment field.");
            string myText = "User 1 comment.";
            m_User.FillsInputWith(CheckingBookPage.CommentInput, myText);

            Log("11.  Click on the Save Comment button");
            m_User.ClicksOn(CheckingBookPage.SaveCommentButton);

            Log("     Verify the comment is saved successfully and it displayed correctly");
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.CommentText(1)) == myText);

            Log("12.  Logout from checker user 1.");
            m_Task.LogsOut();

            Log("As a checker user 2:");
            Log("1.  Paste project URL in the address bar and press enter key.");
            Log("2.  Login as a checker user.");
            m_Task.LogsInWithLink(Settings["NonuserEmail"], link);

            Log("3.  Select a book in the navigation drawer under community checking.");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            // We need to show more than chapter 1 (the default?) since our questions are on chapter 2:
            m_User.ClicksOn(CheckingBookPage.QuestionFilterDropdown);
            m_User.ClicksOn(CheckingBookPage.SelectAllBooks);

            Log("4.  Click on the Question which already has an answer by user1.");
            m_User.ClicksOn(CheckingBookPage.SelectQuestion(1));

            // Verify that no answers show up:
            Assert.That(m_User.AsksIsVisible(CheckingBookPage.NumAnswersText), Is.False,
                "There should be no answers before we add one.");

            Log("5.  Click on the Add Answer button");
            m_User.ClicksOn(CheckingBookPage.AddAnswerButton);

            Log("6.  Enter the Answer in “Your Answer” field ");
            m_User.FillsInputWith(CheckingBookPage.AnswerTextArea, "This is User Two answer");

            Log("7.  Click on the Save Button");
            m_User.ClicksOn(CheckingBookPage.SaveAnswerButton);

            // Verify that the answer shows up:
            m_User.WaitsForVisible(CheckingBookPage.NumAnswersText);

            Log("8.  Click on the Add a comment button");
            m_User.ClicksOn(CheckingBookPage.AddCommentButton(1));

            Log("9.  Enter the first “comments” in your comment field.");
            myText = "User 2 comment.";
            m_User.FillsInputWith(CheckingBookPage.CommentInput, myText);

            Log("10.  Click on the Save Comment button");
            m_User.ClicksOn(CheckingBookPage.SaveCommentButton);

            Log("     Verify the comment is saved successfully and it displayed correctly");
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.CommentText(1,1)) == myText);

            Log("11.  Click on the like button for another user's answer.");
            m_User.ClicksOn(CheckingBookPage.AnswerLikeButton(2));

            Log("12.  Logout from checker User2.");
            m_Task.LogsOut();

            Log("#Action Steps");
            Log("1.  Navigate to the https://qa.scriptureforge.org/ ");
            Log("2.  Click the Login button on the “landing” page.");
            Log("3.  Click the “Log In With Paratext” button.");
            Log("4.  Enter the project admin credentials. ");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("X.  Open project");
            m_User.ClicksOn(ProjectsPage.OpenProjectButton(1));
            m_User.WaitsForVisible(PageCommon.ProjectName);

            Log("5.  Navigate to the overview page under the Community Checking task.");
            //m_Task.ExpandNavigationTwisty(PageCommon.CommunityCheckingTwisty);
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);

            Log("6.  Verify that some should appear under the “Project Stats”.");
            Log("7.  Verify the count of 2 questions, 2 answers, 2 comments and 1 like that should appear.");
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.QuestionCount) == "2");
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.AnswerCount) == "2");
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.CommentCount) == "2");
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.LikeCount) == "1");

            Log("8.  Logout from Admin user.");
            // Not doing because we just login in cleanup

            Log("#Cleanup");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("TC043_CheckCountsAfterResponses has completed!");
        }


        /// <testlodgedate>5/2/2023</testlodgedate>
        [Test]
        [Category("Daily")]
        public void TC045_CheckCountsInBookRow()
        {
            Log("In TC045_CheckCountsInBookRow...");
            Log("#Setup");
            Log("1.  Launch the chrome browser.");
            Log("2.  Navigate to the https://qa.scriptureforge.org/ ");
            Log("3.  Click the Login button on the “landing” page.");
            Log("4.  Click the “Log In With Paratext” button.");
            Log("5.  Enter the project admin credentials. ");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.  Select the project which already has a community checker task and transcelelator import dialog.");
            m_Task.SetUpTestCase(true);

            Log("7.  Go to the Overview page under Community Checking.");
            m_User.ClicksOn(PageCommon.TranslateOverview);

            Log("8.  Add two questions by clicking on the “Bulk Import” button.");
            string questionOneText = "The first question?";
            string questionTwoText = "The second question?";
            m_Task.AddQuestion("MAT 2:10", "MAT 2:10", questionOneText);
            m_Task.AddQuestion("MAT 2:12", "MAT 2:13", questionTwoText);

            Log("9.  Go to the “Settings” page.");
            m_User.ClicksOn(PageCommon.Settings);

            Log("10.  Check the \"Allow users to invite others to the project\" check box.");
            m_User.SetCheckedState(SettingsPage.TranslateShareCheckbox, true);
            m_User.SetCheckedState(SettingsPage.CommunityShareCheckbox, true);

            Log("11.  Navigate to the user’s page.");
            m_User.ClicksOn(PageCommon.Users);

            Log("12. Open the Share dialog by clicking the \"Share\" button.");
            Log("13. Click the \"Change\" button and then select \"Community checker or Reviewer\" in the Public.");
            Log("14. Click the \"Change\" button and then select \"Anyone with the link\" in the Group.");
            Log("15. Copy the share URL by clicking the “Copy Link” button.");
            Log("16. Close the share dialog by clicking the \"X\" button.");
            Log("17. Share the \"Copy Link\" URL to the checker or Reviewer user via slack / skype / mail.");
            string link = m_Task.GetLink();

            Log("18. Logout from the Project Administrator.");
            m_Task.LogsOut();

            Log("19.  Paste project URL in the address bar and press enter key.");
            Log("20.  Verify the navigation takes you to the sign or login page.");
            Log("21.  Login as a checker or Reviewer user.");
            m_Task.LogsInWithLink(Settings["CheckerEmail"], link);

            Log("22.  Select a book in the navigation drawer under community checking.");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            // We need to show more than chapter 1 (the default?) since our questions are on chapter 2:
            m_User.ClicksOn(CheckingBookPage.QuestionFilterDropdown);
            m_User.ClicksOn(CheckingBookPage.SelectAllBooks);

            Log("23.  Click on the Question");
            m_User.ClicksOn(CheckingBookPage.SelectQuestion(1));

            // Verify that no answers show up:
            Assert.That(m_User.AsksIsVisible(CheckingBookPage.NumAnswersText), Is.False,
                "There should be no answers before we add one.");

            Log("24.  Click on the Add Answer button");
            m_User.ClicksOn(CheckingBookPage.AddAnswerButton);

            Log("25.  Enter the Answer in “Your Answer” field ");
            m_User.FillsInputWith(CheckingBookPage.AnswerTextArea, "This is my best answer");

            Log("26.  Click on the Save Button");
            m_User.ClicksOn(CheckingBookPage.SaveAnswerButton);

            Log("27.  Click on the Add a comment button");
            m_User.ClicksOn(CheckingBookPage.AddCommentButton(1));

            Log("28.  Enter the first “comments” in your comment field");
            string myText = "User 1 comment.";
            m_User.FillsInputWith(CheckingBookPage.CommentInput, myText);

            Log("29.  Click on the Save Comment button");
            m_User.ClicksOn(CheckingBookPage.SaveCommentButton);

            Log("     Verify the comment is saved successfully and it displayed correctly");
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.CommentText(1)) == myText);

            Log("30.  Logout from checker user 1.");
            m_Task.LogsOut();

            Log("#Action Steps");
            Log("1.  Navigate to the https://qa.scriptureforge.org/ ");
            Log("2.  Click the Login button on the “landing” page.");
            Log("3.  Click the “Log In With Paratext” button.");
            Log("4.  Enter the project admin credentials. ");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("X.  Open project");
            m_User.ClicksOn(ProjectsPage.OpenProjectButton(1));
            m_User.WaitsForVisible(PageCommon.ProjectName);

            Log("5.  Navigate to the project page.");
            // We are already there...

            Log("6.  Navigate to the overview page under the Community Checking task.");
            //m_Task.ExpandNavigationTwisty(PageCommon.CommunityCheckingTwisty);
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);

            Log("7.  Verify that some questions should appear along with answer counts under the “Manage questions”.");

            Log("8.  Navigate to the book row which has an answer.");
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.BookIcon("Matthew"));

            Log("9.  Navigate to the chapter row which has an answer.");
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.ChapterIcon("Matthew", 2));

            string count;
            Log("10.  Verify the question row should show the count of answers(e.g. 1 answers)");
            count = m_User.GetsTextOf(ManageQuestionsPage.QuestionAnswersCount("Matthew", 2, 1));
            Assert.That(count.Contains("1 answer"), "Question has 1 answer");

            Log("11.  Verify the chapter row should show the count of questions and answers(e.g. 2 questions, 1 answer)");
            count = m_User.GetsTextOf(ManageQuestionsPage.ChapterQuestionsCount("Matthew", 2));
            Assert.That(count.Contains("2 questions"), "Chapter has 2 questions");
            count = m_User.GetsTextOf(ManageQuestionsPage.ChapterAnswersCount("Matthew", 2));
            Assert.That(count.Contains("1 answer"), "Chapter has 1 answer");

            Log("12.  Verify the book row should show the count of questions and answers(e.g. 2 questions, 1 answer)");
            count = m_User.GetsTextOf(ManageQuestionsPage.BookQuestionsCount("Matthew"));
            Assert.That(count.Contains("2 questions"), "Book has 2 questions");
            count = m_User.GetsTextOf(ManageQuestionsPage.BookAnswersCount("Matthew"));
            Assert.That(count.Contains("1 answer"), "Book has 1 answer");


            Log("13.  Logout from Admin user.");
            // Not doing because we just login in cleanup


            Log("#Cleanup");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();


            Log("TC045_CheckCountsInBookRow has completed!");
        }


        /// <testlodgedate>4/10/2023</testlodgedate>
        [Test]
        [Category("Daily")]
        public void TC047_RepublishQuestions()
        {
            Log("In TC047_RepublishQuestions...");
            Log("#Setup");
            Log("1.  Launch the chrome browser.");
            Log("2.  Navigate to the https://qa.scriptureforge.org/ ");
            Log("3.  Click the Login button on the “landing” page.");
            Log("4.  Click the “Log In With Paratext” button.");
            Log("5.  Enter the project admin credentials. ");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.  Select the project which already has a community checker task and transcelelator import dialog.");
            m_Task.SetUpTestCase(true);

            Log("7.  Go to the Overview page under Community Checking.");
            m_User.ClicksOn(PageCommon.TranslateOverview);

            Log("8.  Add two questions by clicking on the “Import” button.");
            string questionOneText = "The first question?";
            string questionTwoText = "The second question?";
            m_Task.AddQuestion("MAT 2:10", "MAT 2:10", questionOneText);
            m_Task.AddQuestion("MAT 2:12", "MAT 2:13", questionTwoText);

            Log("9. Logout from the Project Administrator.");
            m_Task.LogsOut();

            Log("#Action steps");
            Log("1.  Navigate to the https://qa.scriptureforge.org/ ");
            Log("2.  Click the Login button on the “landing” page.");
            Log("3.  Click the “Log In With Paratext” button.");
            Log("4.  Enter the project admin credentials. ");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("X.  Open project");
            m_User.ClicksOn(ProjectsPage.OpenProjectButton(1));
            m_User.WaitsForVisible(PageCommon.ProjectName);

            Log("5.  Navigate to the project page.");
            // We are already there

            Log("6.  Navigate to the overview page under the Community Checking task.");
            //m_Task.ExpandNavigationTwisty(PageCommon.CommunityCheckingTwisty);
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);

            Log("7.  Verify that some should appear under the “Project Stats”.");
            // TODO: Find out what this means
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.QuestionCount) == "2");

            Log("8.  Navigate to the book and chapter row");
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.BookIcon("Matthew"));
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.ChapterIcon("Matthew", 2));

            Log("      Verify questions appear");
            m_User.WaitsFor(() => m_User.GetsCountOf(ManageQuestionsPage.QuestionsAreaQuestions("Matthew", 2)) == 2);
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.BookQuestionsCount("Matthew")).Contains("2 questions"));

            Log("9.  Verify the archive button appears.");
            m_User.WaitsForVisible(ManageQuestionsPage.ArchiveBookButton("Matthew"));

            Log("10.  Click the archive button.");
            m_User.ClicksOn(ManageQuestionsPage.ArchiveBookButton("Matthew"));

            Log("     Click the confirm archive button.");
            m_User.ClicksOn(ManageQuestionsPage.ConfirmArchiveButton);

            Log("11.  Verify the question moved in the \"Archived Questions\" pane.");
            m_User.WaitsFor(() => m_User.GetsCountOf(ManageQuestionsPage.QuestionsAreaQuestions("Matthew", 2)) == 0);

            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.ArchivedBookIcon);
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.ArchivedChapterIcon(1));

            m_User.WaitsFor(() => m_User.GetsCountOf(ManageQuestionsPage.ArchivedAreaQuestions) == 2);


            Log("12.  Navigate to the \"Archived Questions\" pane.");
            Log("13.  Navigate to the book and chapter row");
            Log("14.  Verify the republish button appears.");
            m_User.WaitsForVisible(ManageQuestionsPage.RepublishButton(2));

            Log("15.  Click the republish button.");
            m_User.ClicksOn(ManageQuestionsPage.RepublishButton(2));

            Log("16.  Verify the question moved in the \"Manage Questions\" pane.");
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.BookIcon("Matthew"));
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.ChapterIcon("Matthew", 2));

            m_User.WaitsFor(() => m_User.GetsCountOf(ManageQuestionsPage.QuestionsAreaQuestions("Matthew", 2)) == 1);
            m_User.WaitsFor(() => m_User.GetsCountOf(ManageQuestionsPage.ArchivedAreaQuestions) == 1);

            Log("17.  Logout from project admin.");
            // We won't log out since we login in the Cleanup

            Log("#Cleanup");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("TC047_RepublishQuestions has completed!");
        }


        /// <testlodgedate>12/18/2023</testlodgedate>
        [Test]
        [Category("Daily")]
        public void TC049_TranslateTaskWithSourceText()
        {
            Log("In TC049_TranslateTaskWithSourceText...");

            //Prerequisites: PT server should have a project with admin permission for SF users.
            Log("Setup Steps:");
            Log("1.Launch the chrome browser.");
            Log("2.Navigate to the https://qa.scriptureforge.org/");

            Log("Action Steps:");
            Log("1.Click the Login button on the “landing” page.");
            Log("2.Click the “Log In With Paratext” button.");
            Log("3.Enter the project admin credentials.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("4.Verify the URL included as “Connect - Project” or existing “project” page.");
            Log("5.Navigate to the “Connect - Project” page.");
            ConnectProjectPage.NavigateToConnectToProject(m_User);

            Log("6.Select a project from the “Paratext Project” list box.");
            Log("7.Verify the Dropdown list box is displayed with a list of projects.");
            Log("8.Select the Paratext project in the dropdown list box.");
            Log("9.Verify the Project Settings section is displayed.");
            Log("10.Verify the Source text field is displayed.");
            ConnectProjectPage.SelectSourceProject(m_User);

            Log("11.Select the source Project in the Source text field.");
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.ClicksOn(ConnectProjectPage.SourceTextSelector(1));
            Thread.Sleep(TimeSpan.FromSeconds(1));

            Log("12.Verify the “Enable translation suggestions” checkbox is displayed as unchecked.");
            string checkboxClass = m_User.GetsAttributeOf(ConnectProjectPage.TranslationSuggestionsCheckState, "class");
            Assert.That(checkboxClass.Contains("checkbox-checked"), Is.False);

            Log("13.Check the “Enable Translate Suggestion” field checkbox.");
            m_User.ClicksOn(ConnectProjectPage.TranslationSuggestionsClickTarget);

            Log("14.Uncheck the Community Checking check box.");
            checkboxClass = m_User.GetsAttributeOf(ConnectProjectPage.CommunityCheckingCheckbox, "class");
            if (checkboxClass.Contains("checkbox-checked"))
            {
                m_User.ClicksOn(ConnectProjectPage.CommunityCheckingCheckbox);
            }

            Log("15.Click on the Connect button.");
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.ClicksOn(ConnectProjectPage.ConnectProjectButton);

            Log("16.Verify the Paratext project is connected successfully.");
            LocatorTextContentOptions textOptions = new() { Timeout = 300 * 1000 }; // 5 minutes in milliseconds
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectName, null, textOptions).Contains(Settings["ProjectName"]));

            Log("17.Verify the URL changes to the project URL.");
            m_User.WaitsForUrl(ProjectsPage.UrlSuffix, false, 120);

            Log("18.Verify the “Translate” task should have some book in the Navigation drawer.");
            // TODO - Needs to be removed in TestLodge

            Log("19.Verify the “Synchronize, settings, and users” pages should appear in the Navigation drawer.");
            m_User.WaitsForVisible(PageCommon.Synchronize);
            m_User.WaitsForVisible(PageCommon.Settings);
            m_User.WaitsForVisible(PageCommon.Users);

            Log("20.Logout from the Project Administrator.");
            // We won't log out since we login in the Cleanup

            Log("Cleanup steps");
            // Done in TearDown

            Log("TC049_TranslateTaskWithSourceText has completed!");
        }


        /// <testlodgedate>12/18/2024</testlodgedate>
        [Test]
        [Category("Daily")]
        public void TC050_AddingCommunityCheckingTask()
        {
            Log("In TC050_AddingCommunityCheckingTask...");

            Log("Setup Steps:");
            Log("1.Launch the Chrome browser.");
            Log("2.Navigate to the https://qa.scriptureforge.org/");

            Log("Action Steps:");
            Log("1.Click the Login button on the “landing” page");
            Log("2.Click the “Log In With Paratext” button");
            Log("3.Enter the project admin credentials");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("4.Verify the URL included as “Connect - Project” or existing “project” page");
            Log("5.Navigate to the “Connect - Project” page");
            ConnectProjectPage.NavigateToConnectToProject(m_User);

            Log("6.Select a project from the “Paratext Project” list box");
            Log("7.Verify the Dropdown list box is displayed with a list of projects");
            Log("8.Select the Paratext project in the dropdown list box");
            Log("9.Verify the Project Settings section is displayed");
            Log("10.Verify the Source text field is displayed");
            ConnectProjectPage.SelectSourceProject(m_User);

            Log("   Select the source Project in the Source text field");
            m_User.ClicksOn(ConnectProjectPage.SourceTextSelector(1));

            Log("11.Check the Community Checking check box");
            string checkboxClass = m_User.GetsAttributeOf(ConnectProjectPage.CommunityCheckingCheckbox, "class");
            if (false == checkboxClass.Contains("checkbox-checked"))
            {
                m_User.ClicksOn(ConnectProjectPage.CommunityCheckingCheckbox);
            }

            Log("12.Click on the Connect button");
            m_User.ClicksOn(ConnectProjectPage.ConnectProjectButton);

            Log("13.Verify the Paratext project is connected successfully");
            LocatorTextContentOptions textOptions = new() { Timeout = 300 * 1000 }; // 5 minutes in milliseconds
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectName, null, textOptions).Contains(Settings["ProjectName"]));

            Log("14.Verify the URL changes to the project URL");
            m_User.WaitsForUrl(ProjectsPage.UrlSuffix, false, 120);

            Log("15.Verify the “Translate” task should have some book in the Navigation drawer");
            // TODO - Needs to be removed in TestLodge

            Log("16.Verify the “Community Checking” task should appear in the Navigation drawer");
            m_User.WaitsForVisible(PageCommon.CommunityCheckingSection);

            Log("17.Verify the “Synchronize, settings, and users” pages should appear in the Navigation drawer");
            m_User.WaitsForVisible(PageCommon.Synchronize);
            m_User.WaitsForVisible(PageCommon.Settings);
            m_User.WaitsForVisible(PageCommon.Users);

            Log("18.Logout from the Project Administrator");
            // We won't log out since we login in the Cleanup

            Log("Cleanup steps");
            // Done in TearDown

            Log("TC050_AddingCommunityCheckingTask has completed!");
        }


        /// <testlodgedate>12/18/2023</testlodgedate>
        [Test]
        [Category("Daily")]
        public void TC051_EnterVerseInQuillBox()
        {
            Log("In TC051_EnterVerseInQuillBox...");

            //Test steps:
            //Prerequisites: The PT server should have a project with admin permission for SF users.
            Log("Setup Steps:");
            Log("1.Launch the Chrome browser.");
            Log("2.Navigate to the https://qa.scriptureforge.org/");

            Log("Action Steps:");
            Log("1.Click the Login button on the “landing” page.");
            Log("2.Click the “Log In With Paratext” button.");
            Log("3.Enter the project admin credentials.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("4.Verify the URL included as the “Connect - Project” or existing “project” page.");
            Log("5.Navigate to the “Connect - Project” page.");
            ConnectProjectPage.NavigateToConnectToProject(m_User);

            Log("6.Select a project from the “Paratext Project” list box.");
            Log("7.Select the Paratext project in the dropdown list box.");
            Log("8.Verify the Project Settings section is displayed.");
            Log("9.Verify the Source text field is displayed.");
            ConnectProjectPage.SelectSourceProject(m_User);

            Log("10.Select the source Project in the Source text field.");
            m_User.ClicksOn(ConnectProjectPage.SourceTextSelector(1));

            Log("11.Verify the “Enable translation suggestions” checkbox is displayed as unchecked.");
            string checkboxClass = m_User.GetsAttributeOf(ConnectProjectPage.TranslationSuggestionsCheckState, "class");
            Assert.That(checkboxClass.Contains("checkbox-checked"), Is.False);

            Log("12.Check the “Enable Translate Suggestion” field checkbox.");
            m_User.ClicksOn(ConnectProjectPage.TranslationSuggestionsClickTarget);

            Log("13.Check the Community Checking check box.");
            checkboxClass = m_User.GetsAttributeOf(ConnectProjectPage.CommunityCheckingCheckbox, "class");
            if (false == checkboxClass.Contains("checkbox-checked"))
            {
                m_User.ClicksOn(ConnectProjectPage.CommunityCheckingCheckbox);
            }

            Log("14.Click on the Connect button.");
            m_User.ClicksOn(ConnectProjectPage.ConnectProjectButton);

            Log("15.Verify the Paratext project is connected successfully.");
            LocatorTextContentOptions textOptions = new() { Timeout = 300 * 1000 }; // 5 minutes in milliseconds
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectName, null, textOptions).Contains(Settings["ProjectName"]));

            Log("16.Verify the URL changes to the project URL.");
            m_User.WaitsForUrl(ProjectsPage.UrlSuffix, false, 120);

            Log("17.Verify the “Translate” task should have some book in the Navigation drawer.");
            // TODO - Needs to be removed in TestLodge

            Log("18.Verify the “Community Checking” task should appear in the Navigation drawer.");
            m_User.WaitsForVisible(PageCommon.CommunityCheckingSection);

            Log("19.Verify the “Synchronize, settings, and users” pages should appear in the Navigation drawer.");
            m_User.WaitsForVisible(PageCommon.Synchronize);
            m_User.WaitsForVisible(PageCommon.Settings);
            m_User.WaitsForVisible(PageCommon.Users);

            Log("20.Navigate to the “Edit & Review” page under the translation task.");
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);

            Log("21.Select a book by clicking the books list box that has an empty chapter.");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Matthew"));

            Log("22.Select the empty chapter by clicking the list box.");
            // Chapter 1 has some content; Chapter 2 is empty
            m_User.ClicksOn(TranslatePage.ChapterSelector);
            m_User.ClicksOn(TranslatePage.SelectChapter(2));

            // Give JavaScript for the page time to load...
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("23.Enter some text in the empty 1 to 5 verse boxes");
            string[] verses = TranslatePage.EnterVerseText(2, m_User);

            Log("24.Refresh the page by pressing the F5 key.");
            m_User.RefreshesPage();

            Log("25.Verify the entered text saved in the verse boxes.");
            TranslatePage.CheckVerses(m_User, 2, verses);

            Log("26.Navigate to the “Synchronize” page");
            m_User.ClicksOn(PageCommon.Synchronize);
            m_User.WaitsForUrl(SynchronizePage.UrlSuffix);

            Log("27.Click the “Synchronize” button");
            DateTime start = DateTime.Now;
            m_User.ClicksOn(SynchronizePage.SynchronizeButton);

            Log("28.Verify the “Successfully synchronized” message appeared after the sync completes");
            LocatorWaitForOptions options = new();
            options.Timeout = 10 * 60 * 1000;        // 10 minutes in milliseconds
            m_User.WaitsForVisible(SynchronizePage.SynchronizeSuccessMessage, null, options);
            TimeSpan duration = DateTime.Now - start;
            Log($"Synchronization took {duration.TotalSeconds} seconds");

            // Wait for message to go away
            m_User.WaitsFor(() => false == m_User.AsksIsVisible(SynchronizePage.SynchronizeSuccessMessage));

            Log("29.Verify the entered text saved in the verse boxes after sync by navigating to the “Edit & Review” page under the translation task");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl("/translate/");
            TranslatePage.CheckVerses(m_User, 2, verses);

            Log("30.Logout from the Project Administrator");
            //We won't log out since we login in the Cleanup
            // The rest is done in TearDown

            Log("    Restore the project to all empty text.");
            TranslatePage.EnterVerseText(2, m_User, true);

            Log("    Navigate to the “Synchronize” page");
            m_User.ClicksOn(PageCommon.Synchronize);
            m_User.WaitsForUrl(SynchronizePage.UrlSuffix);

            Log("    Click the “Synchronize” button");
            start = DateTime.Now;
            m_User.ClicksOn(SynchronizePage.SynchronizeButton);

            Log("    Verify the “Successfully synchronized” message appeared after the sync completes");
            m_User.WaitsForVisible(SynchronizePage.SynchronizeSuccessMessage, null, options);
            duration = DateTime.Now - start;
            Log($"Synchronization took {duration.TotalSeconds} seconds");

            // Wait for message to go away
            m_User.WaitsFor(() => false == m_User.AsksIsVisible(SynchronizePage.SynchronizeSuccessMessage));


            Log("TC051_EnterVerseInQuillBox has completed!");
        }


        /// <testlodgedate>5/1/2024</testlodgedate>
        [Test]
        [Category("Daily")]
        public void TC052_RetrainSegments()
        {
            Log("In TC052_RetrainSegments...");

            Log("Prerequisites: PT server should have a project with admin permission for SF users.);");
            Log("Setup Steps:");
            Log("1.Launch the chrome browser.");
            Log("2.Navigate to the https://qa.scriptureforge.org/");

            Log("Action Steps:");
            Log("1.Click the Login button on the “landing” page");
            Log("2.Click the “Log In With Paratext” button");
            Log("3.Enter the project admin credentials");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("4.Verify the URL included as “Connect - Project” or existing “project” page");
            Log("5.Navigate to the “Connect - Project” page");
            ConnectProjectPage.NavigateToConnectToProject(m_User);

            Log("6.Select a project from the “Paratext Project” list box");
            Log("7.Verify the Dropdown list box is displayed with a list of projects");
            Log("8.Select the Paratext project in the dropdown list box");
            Log("9.Verify the Project Settings section is displayed");
            Log("10.Verify the Source text field is displayed");
            ConnectProjectPage.SelectSourceProject(m_User);

            Log("11.Select the source Project in the Source text field");
            m_User.ClicksOn(ConnectProjectPage.SourceTextSelector(1));

            Log("12.Verify the translation suggestions checkbox is displayed as unchecked");
            string checkboxClass = m_User.GetsAttributeOf(ConnectProjectPage.TranslationSuggestionsCheckState, "class");
            Assert.That(checkboxClass.Contains("checkbox-checked"), Is.False);

            Log("13.Check the Translate Suggestion field checkbox");
            m_User.ClicksOn(ConnectProjectPage.TranslationSuggestionsClickTarget);

            Log("14.Check the Community Checking check box");
            checkboxClass = m_User.GetsAttributeOf(ConnectProjectPage.CommunityCheckingCheckbox, "class");
            if (false == checkboxClass.Contains("checkbox-checked"))
            {
                m_User.ClicksOn(ConnectProjectPage.CommunityCheckingCheckbox);
            }

            Log("15.Click on the Connect button");
            m_User.ClicksOn(ConnectProjectPage.ConnectProjectButton);

            Log("16.Verify the Paratext project is connected successfully");
            LocatorTextContentOptions textOptions = new() { Timeout = 300 * 1000 }; // 5 minutes in milliseconds
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectName, null, textOptions).Contains(Settings["ProjectName"]));

            Log("17.Verify the URL changes to the project URL");
            m_User.WaitsForUrl(ProjectsPage.UrlSuffix, false, 120);

            Log("18.Verify that the “Translate” task had an \"Edit & Review\" in the Navigation drawer.");
            m_User.WaitsForVisible(PageCommon.TranslateEditAndReview);

            Log("19.Verify the “Community Checking” task should appear in the Navigation drawer");
            m_User.WaitsForVisible(PageCommon.CommunityCheckingSection);

            Log("20.Verify the “Synchronize, settings, and users” pages should appear in the Navigation drawer");
            m_User.WaitsForVisible(PageCommon.Synchronize);
            m_User.WaitsForVisible(PageCommon.Settings);
            m_User.WaitsForVisible(PageCommon.Users);

            Log("21.Navigate to the “Edit & Review” page under the translation task.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);

            Log("22.Select a book by clicking the books list box that has an empty chapter.");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Matthew"));

            Log("23.Select the empty chapter by clicking the list box. ");
            // Chapter 1 has some content; Chapter 2 is empty
            m_User.ClicksOn(TranslatePage.ChapterSelector);
            m_User.ClicksOn(TranslatePage.SelectChapter(2));

            // Give JavaScript for the page time to load...
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("24.Enter some text in the empty 1 to 5 verse boxes");
            string[] verses = TranslatePage.EnterVerseText(2, m_User);

            Log("25.Refresh the page by pressing the F5 key");
            m_User.RefreshesPage();

            Log("26.Verify the entered text saved in the verse boxes");
            TranslatePage.CheckVerses(m_User, 2, verses);

            Log("27.Navigate to the “Overview” page under the translation task");
            m_User.ClicksOn(PageCommon.TranslateOverview);

            Log("28.Verify the trained segments count in the “Suggestion Engine”");
            string trainedSegmentsCount = m_User.GetsTextOf(TranslatePage.TrainedSegmentCount);

            // Sometimes gets stuck training and shows zero trained segments:
            if (trainedSegmentsCount == "0")
            {
                m_User.ClicksOn(PageCommon.TranslateEditAndReview);
                Thread.Sleep(TimeSpan.FromSeconds(1));

                m_User.ClicksOn(PageCommon.TranslateOverview);
                Thread.Sleep(TimeSpan.FromSeconds(1));
            }

            Log("29.Click the “Retrain” button");
            m_User.QuickClicks(TranslatePage.RetrainButton);

            Log("30.Verify the “Progress” appears in the “Suggestion Engine”");
            m_User.WaitsFor(() => m_User.GetsTextOf(TranslatePage.RetrainButton).Contains("Training..."));

            // We may need to go back and forth to get the retraining to complete and show:
            Thread.Sleep(TimeSpan.FromSeconds(5));
            if (m_User.GetsTextOf(TranslatePage.TrainedSegmentCount) == trainedSegmentsCount)
            {
                m_User.ClicksOn(PageCommon.TranslateEditAndReview);
                Thread.Sleep(TimeSpan.FromSeconds(2));

                m_User.ClicksOn(PageCommon.TranslateOverview);
            }

            Log("31.Verify the retrained counts increased in the “Suggestion Engine”");
            try
            {
                m_User.WaitsFor(() => m_User.GetsTextOf(TranslatePage.TrainedSegmentCount) != trainedSegmentsCount, 300);
            }
            catch
            {
                Assert.Fail("The trained counts did not increase when retrained. See SF-2740");
            }

            Log("32.Logout from the Project Administrator");
            // We won't log out since we login in the Cleanup

            Log("Cleanup steps");
            // Done in TearDown

            Log("TC052_RetrainSegments has completed!");
        }

        // Broken: Retrain doesn't work for <10 verses; gets stuck.
        /// <testlodgedate>12/18/2023</testlodgedate>
        [Test]
        [Category("Daily")]
        public void TC053_ProgressOfBookInOverview()
        {
            Log("In TC053_ProgressOfBookInOverview...");

            Log("Prerequisites: The PT server should have a project with admin permission for SF users.");
            Log("Setup Steps:");
            Log("1.Launch the Chrome browser.");
            Log("2.Navigate to the https://qa.scriptureforge.org/");
            
            Log("Action Steps:");
            Log("1.Click the Login button on the “landing” page");
            Log("2.Click the “Log In With Paratext” button");
            Log("3.Enter the project admin credentials");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("4.Verify the URL included as “Connect - Project” or existing “project” page");
            Log("5.Navigate to the “Connect - Project” page");
            ConnectProjectPage.NavigateToConnectToProject(m_User);

            Log("6.Select a project from the “Paratext Project” list box");
            Log("7.Verify the Dropdown list box is displayed with a list of projects");
            Log("8.Select the Paratext project in the dropdown list box");
            Log("9.Verify the Project Settings section is displayed");
            Log("10.Verify the Source text field is displayed");
            ConnectProjectPage.SelectSourceProject(m_User);

            Log("11.Select the source Project in the Source text field");
            m_User.ClicksOn(ConnectProjectPage.SourceTextSelector(1));

            Log("12.Verify the translation suggestions checkbox is displayed as unchecked");
            string checkboxClass = m_User.GetsAttributeOf(ConnectProjectPage.TranslationSuggestionsCheckState, "class");
            Assert.That(checkboxClass.Contains("checkbox-checked"), Is.False);

            Log("13.Check the Translate Suggestion field checkbox");
            m_User.ClicksOn(ConnectProjectPage.TranslationSuggestionsClickTarget);

            Log("14.Check the Community Checking check box");
            checkboxClass = m_User.GetsAttributeOf(ConnectProjectPage.CommunityCheckingCheckbox, "class");
            if (false == checkboxClass.Contains("checkbox-checked"))
            {
                m_User.ClicksOn(ConnectProjectPage.CommunityCheckingCheckbox);
            }

            Log("15.Click on the Connect button");
            m_User.ClicksOn(ConnectProjectPage.ConnectProjectButton);

            Log("16.Verify the Paratext project is connected successfully");
            LocatorTextContentOptions textOptions = new() { Timeout = 300 * 1000 }; // 5 minutes in milliseconds
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectName, null, textOptions).Contains(Settings["ProjectName"]));

            Log("17.Verify the URL changes to the project URL");
            m_User.WaitsForUrl(ProjectsPage.UrlSuffix, false, 120);

            Log("18.Verify the “Translate” task should have some book in the Navigation drawer");
            //  TODO: TestLodge needs to be updated.

            Log("19.Verify the “Community Checking” task should appear in the Navigation drawer");
            m_User.WaitsForVisible(PageCommon.CommunityCheckingSection);

            Log("20.Verify the “Synchronize, settings, and users” pages should appear in the Navigation drawer");
            m_User.WaitsForVisible(PageCommon.Synchronize);
            m_User.WaitsForVisible(PageCommon.Settings);
            m_User.WaitsForVisible(PageCommon.Users);

            Log("21.Navigate to the “Edit & Review” page under the translation task.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);

            Log("22.Select a book by clicking the books list box that has an empty chapter.");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Matthew"));

            Log("23.Select the empty chapter by clicking the list box.");
            // Chapter 1 has some content; Chapter 2 is empty
            m_User.ClicksOn(TranslatePage.ChapterSelector);
            m_User.ClicksOn(TranslatePage.SelectChapter(2));

            // Give JavaScript for the page time to load...
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("24.Enter some text in the empty 1 to 5 verse boxes");
            m_User.ClicksOn(TranslatePage.TargetVerseText(2, 1));
            Thread.Sleep(TimeSpan.FromSeconds(2));
            m_User.PressKeysOn(TranslatePage.TargetVerseText(2, 1), "Verse One");
            m_User.ClicksOn(TranslatePage.TargetVerseText(2, 2));
            m_User.PressKeysOn(TranslatePage.TargetVerseText(2, 2), "Verse Two");
            m_User.ClicksOn(TranslatePage.TargetVerseText(2, 3));
            m_User.PressKeysOn(TranslatePage.TargetVerseText(2, 3), "Verse Three");
            m_User.ClicksOn(TranslatePage.TargetVerseText(2, 4));
            m_User.PressKeysOn(TranslatePage.TargetVerseText(2, 4), "Verse Four");
            m_User.ClicksOn(TranslatePage.TargetVerseText(2, 5));
            m_User.PressKeysOn(TranslatePage.TargetVerseText(2, 5), "Verse Five");

            Log("25.Refresh the page by pressing the F5 key");
            m_User.RefreshesPage();

            Log("26.Verify the entered text saved in the verse boxes");
            string text;
            text = m_User.GetsTextOf(TranslatePage.TargetVerseText(2, 1));
            Assert.That(text.Contains("Verse One"), $"Text should be 'Verse One' not '{text}'.");
            text = m_User.GetsTextOf(TranslatePage.TargetVerseText(2, 2));
            Assert.That(text.Contains("Verse Two"), $"Text should be 'Verse Two' not '{text}'.");
            text = m_User.GetsTextOf(TranslatePage.TargetVerseText(2, 3));
            Assert.That(text.Contains("Verse Three"), $"Text should be 'Verse Three' not '{text}'.");
            text = m_User.GetsTextOf(TranslatePage.TargetVerseText(2, 4));
            Assert.That(text.Contains("Verse Four"), $"Text should be 'Verse Four' not '{text}'.");
            text = m_User.GetsTextOf(TranslatePage.TargetVerseText(2, 5));
            Assert.That(text.Contains("Verse Five"), $"Text should be 'Verse Five' not '{text}'.");

            Log("27.Navigate to the “Overview” page under the translation task.");
            m_User.ClicksOn(PageCommon.TranslateOverview);

            Log("28.Verify the trained segments count in the “Suggestion Engine”.");
            string trainedSegmentsCount = m_User.GetsTextOf(TranslatePage.TrainedSegmentCount);

            // Sometimes gets stuck training and shows zero trained segments:
            if (trainedSegmentsCount == "0")
            {
                m_User.ClicksOn(PageCommon.TranslateEditAndReview);
                Thread.Sleep(TimeSpan.FromSeconds(1));

                m_User.ClicksOn(PageCommon.TranslateOverview);
                Thread.Sleep(TimeSpan.FromSeconds(1));
            }

            Log("29.Observe the edited book count segment in the “Progress” pane.");
            string countText = m_User.GetsTextOf(TranslatePage.BookStatus(1));

            Log("30.Observe the progress circle range in the book.");
            // TODO

            Log("31.Click the “Retrain” button.");
            m_User.QuickClicks(TranslatePage.RetrainButton);

            Log("32.Verify the “Progress” appeared in the “Suggestion Engine”.");
            m_User.WaitsFor(() => m_User.GetsTextOf(TranslatePage.RetrainButton).Contains("Training..."));

            // We may need to go back and forth to get the retraining to complete and show:
            Thread.Sleep(TimeSpan.FromSeconds(5));
            if (m_User.GetsTextOf(TranslatePage.TrainedSegmentCount) == trainedSegmentsCount)
            {
                m_User.ClicksOn(PageCommon.TranslateEditAndReview);
                Thread.Sleep(TimeSpan.FromSeconds(2));

                m_User.ClicksOn(PageCommon.TranslateOverview);
            }

            Log("33.Verify the retrained counts increased in the “Suggestion Engine”.");
            try
            {
                m_User.WaitsFor(() => m_User.GetsTextOf(TranslatePage.TrainedSegmentCount) != trainedSegmentsCount, 300);
            }
            catch
            {
                Assert.Fail("The trained counts did not increase when retrained. See SF-2740");
            }

            Log("34.Verify the edited book count segment in the “Progress” pane.");
            Assert.That(m_User.GetsTextOf(TranslatePage.BookStatus(1)), Is.EqualTo(countText), "Progress should match after retraining");

            Log("35.Verify the progress circle range in the book.");
            // TODO

            Log("36.Log out from the Project administrator.");
            // We won't log out since we login in the Cleanup

            Log("Cleanup steps");
            // Done in TearDown

            Log("TC053_ProgressOfBookInOverview has completed!");
        }


        /// <testlodgedate>12/18/2023</testlodgedate>
        [Test]
        [Category("Daily")]
        public void TC057_RemovingTranslateSuggestion()
        {
            Log("In TC057_RemovingTranslateSuggestion...");

            Log("Prerequisites: The PT server should have a project with admin permission for SF users.");
            Log("Setup Steps:");
            Log("1.Launch the Chrome browser.");
            Log("2.Navigate to the https://qa.scriptureforge.org/");
            Log("Action Steps:");
            Log("1.Click the Login button on the “landing” page");
            Log("2.Click the “Log In With Paratext” button");
            Log("3.Enter the project admin credentials");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("4.Verify the URL included as “Connect - Project” or existing “project” page");
            Log("5.Navigate to the “Connect - Project” page");
            ConnectProjectPage.NavigateToConnectToProject(m_User);

            Log("6.Select a project from the “Paratext Project” list box");
            Log("7.Verify the Dropdown list box is displayed with a list of projects");
            Log("8.Select the Paratext project in the dropdown list box.");
            Log("9.Verify the Project Settings section is displayed.");
            Log("10.Verify the Source text field is displayed.");
            ConnectProjectPage.SelectSourceProject(m_User);

            Log("11.Select the source Project in the Source text field.");
            m_User.ClicksOn(ConnectProjectPage.SourceTextSelector(1));

            Log("12.Verify the “Enable translation suggestions” checkbox is displayed as unchecked.");
            string checkboxClass = m_User.GetsAttributeOf(ConnectProjectPage.TranslationSuggestionsCheckState, "class");
            Assert.That(checkboxClass.Contains("checkbox-checked"), Is.False);

            Log("13.Check the “Enable Translate Suggestion” field checkbox.");
            m_User.ClicksOn(ConnectProjectPage.TranslationSuggestionsClickTarget);

            Log("14.Check the Community Checking check box.");
            checkboxClass = m_User.GetsAttributeOf(ConnectProjectPage.CommunityCheckingCheckbox, "class");
            if (false == checkboxClass.Contains("checkbox-checked"))
            {
                m_User.ClicksOn(ConnectProjectPage.CommunityCheckingCheckbox);
            }

            Log("15.Click on the Connect button");
            m_User.ClicksOn(ConnectProjectPage.ConnectProjectButton);

            Log("16.Verify the Paratext project is connected successfully");
            //LocatorTextContentOptions textOptions = new() { Timeout = 300 * 1000 }; // 5 minutes in milliseconds
            //m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectName, null, textOptions).Contains(Settings["ProjectName"]));
            Assert.That(ConnectProjectPage.VerifyProjectConnected(m_User, Settings["ProjectName"]), Is.True, "Should successfully connect");

            Log("17.Verify the URL changes to the project URL");
            m_User.WaitsForUrl(ProjectsPage.UrlSuffix, false, 120);

            Log("18.Verify the “Translate” task should have some book in the Navigation drawer");
            //  TODO: TestLodge needs to be updated.

            Log("19.Verify the “Community Checking” task should appear in the Navigation drawer");
            m_User.WaitsForVisible(PageCommon.CommunityCheckingSection);

            Log("20.Verify the “Synchronize, settings, and users” pages should appear in the Navigation drawer");
            m_User.WaitsForVisible(PageCommon.Synchronize);
            m_User.WaitsForVisible(PageCommon.Settings);
            m_User.WaitsForVisible(PageCommon.Users);

            Log("21.Navigate to the “Edit & Review” page under the translation task.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);

            Log("22.Select a book by clicking the books list box that has a text chapter.");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Matthew"));

            // Chapter 1 has some content
            m_User.ClicksOn(TranslatePage.ChapterSelector);
            m_User.ClicksOn(TranslatePage.SelectChapter(1));

            Log("23.Click in the verse box which has text");
            m_User.ClicksOn(TranslatePage.TargetVerseText(1, 1));
            // Sometimes a notification pops up; I couldn't catch it, so I will just wait long enough for it to go away.
            Thread.Sleep(TimeSpan.FromSeconds(10));

            Log("24.Remove the all words in the verse box");
            m_User.PressKeysOn(TranslatePage.TargetVerseText(1, 1), "");

            Log("25.Refresh the page by pressing the F5 key");
            m_User.RefreshesPage();

            Log("26.Verify the word or sentence removed in the verse box");
            string text;
            text = m_User.GetsTextOf(TranslatePage.TargetVerseText(1, 1));
            Assert.That(text.Contains(""), "Text should be the same as what was entered");

            Log("27.Logout from the Project Administrator");
            // We won't log out since we login in the Cleanup

            Log("Cleanup steps");
            // Done in TearDown

            Log("TC057_RemovingTranslateSuggestion has completed!");
        }


        /// <testlodgedate>12/18/2023</testlodgedate>
        [Test]
        [Category("Daily")]
        public void TC058_VerifyLocalization()
        {
            Log("In TC058_VerifyLocalization...");

            Log("Prerequisites: The PT server should have a project with admin permission for SF users.");
            Log("Setup Steps:");
            Log("1.Launch the Chrome browser.");
            Log("2.Navigate to the https://qa.scriptureforge.org/");
            
            Log("Action Steps:");
            Log("1.Click the Login button on the “landing” page");
            Log("2.Click the “Log In With Paratext” button");
            Log("3.Enter the project admin credentials");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("4.Verify the URL included as “Connect - Project” or existing “project” page");
            Log("5.Navigate to the “Connect - Project” page");
            ConnectProjectPage.NavigateToConnectToProject(m_User);

            Log("6.Select a project from the “Paratext Project” list box");
            Log("7.Verify the Dropdown list box is displayed with a list of projects");
            Log("8.Select the Paratext project in the dropdown list box");
            Log("9.Verify the Project Settings section is displayed");
            Log("10.Verify the Source text field is displayed");
            ConnectProjectPage.SelectSourceProject(m_User);

            Log("11.Select the source Project in the Source text field");
            m_User.ClicksOn(ConnectProjectPage.SourceTextSelector(1));

            Log("12.Verify the “Enable translation suggestions” checkbox is displayed as unchecked");
            string checkboxClass = m_User.GetsAttributeOf(ConnectProjectPage.TranslationSuggestionsCheckState, "class");
            Assert.That(checkboxClass.Contains("checkbox-checked"), Is.False);

            Log("13.Check the “Enable Translate Suggestions” field checkbox");
            m_User.ClicksOn(ConnectProjectPage.TranslationSuggestionsClickTarget);

            Log("14.Check the Community Checking check box");
            checkboxClass = m_User.GetsAttributeOf(ConnectProjectPage.CommunityCheckingCheckbox, "class");
            if (false == checkboxClass.Contains("checkbox-checked"))
            {
                m_User.ClicksOn(ConnectProjectPage.CommunityCheckingCheckbox);
            }

            Log("15.Click on the Connect button");
            m_User.ClicksOn(ConnectProjectPage.ConnectProjectButton);

            Log("16.Verify the Paratext project is connected successfully");
            LocatorTextContentOptions textOptions = new() { Timeout = 300 * 1000 }; // 5 minutes in milliseconds
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectName, null, textOptions).Contains(Settings["ProjectName"]));

            Log("17.Verify the URL changes to the project URL");
            m_User.WaitsForUrl(ProjectsPage.UrlSuffix, false, 120);

            Log("18.Verify the “Translate” task should have some book in the Navigation drawer");
            //  TODO: TestLodge needs to be updated.

            Log("19.Verify the “Community Checking” task should appear in the Navigation drawer");
            m_User.WaitsForVisible(PageCommon.CommunityCheckingSection);

            Log("20.Verify the “Synchronize, settings, and users” pages should appear in the Navigation drawer");
            m_User.WaitsForVisible(PageCommon.Synchronize);
            m_User.WaitsForVisible(PageCommon.Settings);
            m_User.WaitsForVisible(PageCommon.Users);

            Log("21.Navigate to the “Edit & Review” page under the translation task.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);

            Log("22.Click the “Language” icon on the header pane");
            m_User.ClicksOn(PageCommon.LanguageMenu);

            Log("23.Verify the language list box should appear");
            m_User.WaitsForVisible(PageCommon.Spanish);

            Log("24.Select another UI language");
            m_User.ClicksOn(PageCommon.Spanish);

            Log("25.Verify the selected UI language should be reflected to the project admin");
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.Synchronize).Contains("Sincronizar"));

            Log("26.Verify the Translator or community checking name turned into the selected language");
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.TranslateSection).Contains("Traducir"));
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.CommunityCheckingSection).Contains("Comprobación por la comunidad"));

            Log("27.Logout from the Project Administrator");
            // We won't log out since we login in the Cleanup

            Log("Cleanup steps");
            Log("   Restore the UI language to English");
            m_User.ClicksOn(PageCommon.LanguageMenu);
            m_User.ClicksOn(PageCommon.EnglishUS);

            // Done in TearDown

            Log("TC058_VerifyLocalization has completed!");
        }



        /// <testlodgedate>12/18/2023</testlodgedate>
        [Test]
        [Category("Daily")]
        public void TC059_PageNotFound()
        {
            Log("In TC059_PageNotFound...");
            Log("Setup:");
            Log("1.Open the Chrome browser");
            Log("2.Enter the invalid URL like(https://qa.scriptureforge.org/project)");
            Log("3.Press enter key");
            m_User.GoesToUrl("https://qa.scriptureforge.org/project", false);

            Log("4.Verify that the \"Page not found\" message appeared");
            m_User.WaitsForVisible(PageCommon.PageNotFound);

            Log("   Wait for URL to get forwarded");
            m_User.WaitsFor(() => 
                m_User.CurrentUrl == UrlBase ||     // Not already logged in
                m_User.CurrentUrl.Contains(ProjectsPage.UrlSuffix)  // Already logged in
                );

            Log("Action steps:");
            Log("1.Click the Login button.");
            Log("2.Verify that Login credential boxes appear.");
            Log("3.Click on the Login with Paratext button.");
            Log("4.Verify that the paratext Login credential boxes appear.");
            Log("5.Enter the project admin credentials");
            Log("6.Click the \"Log in\" button.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("7.Verify the page navigates to the Project page successfully");
            m_User.WaitsForUrl(ProjectsPage.UrlSuffix, false, 120);

            Log("TC059_PageNotFound has completed!");
        }

        /// <dokimiondate>10/4/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void TC063_SyncCancel()
        {
            // Dokimion ID 3

            Log("In TC063_SyncCancel...");

            Log("Setup:");
            Log("1.Open the Paratext application.");
            Log("2.Create a new project as “FrenchProj” by clicking the Project/ New Project.");
            Log("3.Create a new book by clicking the \"Project/Manage Books/Create books\"");
            Log("4.Choose the book “Matthew” from the Create Books dialog");
            Log("5.Select the “Create with all chapters and verse numbers” option");
            Log("6.Click Ok button");
            Log("7.Verify that the newly created book(Matthew) has been added to the paratext application");
            Log("8.Sync with the PT server by clicking the project menu / Send-Receive this project.");
            Log("9.Verify that the progress bar is loading with the cancel button");
            Log("10.Verify that the “Changes sent and Received” dialog box  appeared after the successful sync");
            Log("11.Verify that the dialog box has the message “Paratext sent the entire project” ");
            Log("12.Close the dialog box by clicking the “Close” button");
            Log("   Automation does none of the above and uses an existing project");

            Log("Action steps:");
            Log("As project admin: dinakaran @ecgroup-intl.com");
            Log("1.Launch the Chrome browser.");
            Log("2.Navigate to the https://qa.scriptureforge.org/");
            Log("3.Click the Login button on the “landing” page.");
            Log("4.Click the “Log In With Paratext” button.");
            Log("5.Enter the project admin credentials.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.Navigate to the “Connect - Project” page");
            ConnectProjectPage.NavigateToConnectToProject(m_User);

            Log("7.Verify the Dropdown list box is displayed with a list of projects");
            Log("8.Select a \"FrenchProj\" project from the “Paratext Project” list box.");
            Log("9.Verify the Project Settings section is displayed");
            Log("10.Verify the Source text field is displayed");
            ConnectProjectPage.SelectSourceProject(m_User);

            Log("11.Select the source Project in the Source text field");
            m_User.ClicksOn(ConnectProjectPage.SourceTextSelector(1));

            Log("12.Verify the translation suggestions checkbox is displayed as unchecked");
            m_User.WaitsForVisible(ConnectProjectPage.CommunityCheckingCheckbox);
            string checkboxClass = m_User.GetsAttributeOf(ConnectProjectPage.CommunityCheckingCheckbox, "class");
            Assert.That(checkboxClass.Contains("checkbox-checked"), Is.True, "Community Checking check box is enabled");

            Log("13.Check the Translate Suggestion field checkbox");
            m_User.WaitsForVisible(ConnectProjectPage.TranslationSuggestionsClickTarget);
            m_User.ClicksOn(ConnectProjectPage.TranslationSuggestionsClickTarget);

            Log("14.Check the Community Checking check box");
            checkboxClass = m_User.GetsAttributeOf(ConnectProjectPage.CommunityCheckingCheckbox, "class");
            if (false == checkboxClass.Contains("checkbox-checked"))
            {
                m_User.ClicksOn(ConnectProjectPage.CommunityCheckingCheckbox);
            }

            Log("15.Click on the Connect button");
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.ClicksOn(ConnectProjectPage.ConnectProjectButton);

            Log("16.Verify the Paratext project is connected successfully");
            LocatorTextContentOptions textOptions = new() { Timeout = 300 * 1000 }; // 5 minutes in milliseconds
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectName, null, textOptions).Contains(Settings["ProjectName"]));

            Log("17.Verify the URL changes to the project URL");
            m_User.WaitsForUrl(ProjectsPage.UrlSuffix, false, 120);

            Log("18.Click on the “Edit & review” section from the navigation menu");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);

            Log("19.Select the book and chapter from the dropdown in the header");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Matthew"));
            m_User.ClicksOn(TranslatePage.ChapterSelector);
            m_User.ClicksOn(TranslatePage.SelectChapter(1));

            // Give JavaScript for the page time to load...
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("20.Click on the empty verse");
            Log("21.Enter some text in the empty verse boxes(v5 to v15)");
            string[] verses = { "This is verse 1.", "This is verse two." };
            m_User.ClicksOn(TranslatePage.TargetVerseText(1, 1));
            Thread.Sleep(TimeSpan.FromSeconds(1));
            // There might be existing text left over from a previous test, so clear it:
            m_User.ClearTextOf(TranslatePage.TargetVerseText(1, 1));
            m_User.PressKeysOn(TranslatePage.TargetVerseText(1, 1), verses[0]);

            m_User.ClicksOn(TranslatePage.TargetVerseText(1, 2));
            Thread.Sleep(TimeSpan.FromSeconds(1));
            // There might be existing text left over from a previous test, so clear it:
            m_User.ClearTextOf(TranslatePage.TargetVerseText(1, 2));
            m_User.PressKeysOn(TranslatePage.TargetVerseText(1, 2), verses[1]);

            Log("22.Verify the text saved in the verse boxes when moving the mouse cursor in empty verse boxes");
            m_User.ClicksOn(TranslatePage.TargetVerseText(1, 3));
            Thread.Sleep(TimeSpan.FromSeconds(1));
            TranslatePage.CheckVerses(m_User, 1, verses);

            Log("23.Navigate to the Synchronize page");
            m_User.ClicksOn(PageCommon.Synchronize);
            m_User.WaitsForUrl(SynchronizePage.UrlSuffix);

            Log("24.Click on the Synchronize button");
            DateTime start = DateTime.Now;
            m_User.ClicksOn(SynchronizePage.SynchronizeButton);

            Log("25.Verify the progress bar is running");
            m_User.WaitsForVisible(SynchronizePage.SyncProgressBar);

            Log("26.Verify the message is displayed as “Your project is being synchronized”");
            m_User.WaitsFor(() => m_User.GetsTextOf(SynchronizePage.SynchronizeMessage).Contains("Your project is being synchronized"));

            Log("27.Verify the cancel button is displayed");
            m_User.WaitsForVisible(SynchronizePage.CancelButton);

            Log("28.Verify the message appeared as “Successfully synchronized FrenchProj with Paratext.” after synchronized");
            LocatorWaitForOptions options = new();
            options.Timeout = 10 * 60 * 1000;        // 10 minutes in milliseconds
            m_User.WaitsForVisible(SynchronizePage.SynchronizeSuccessMessage, null, options);
            TimeSpan duration = DateTime.Now - start;
            Log($"Synchronization took {duration.TotalSeconds} seconds");

            Log("Cleanup Steps:");
            // Done in TearDown

            Log("TC063_SyncCancel has completed!");
        }




        /// <testlodgedate>2/27/2024</testlodgedate>
        [Test]
        [Category("Daily")]
        public void TC088_CheckSettingsAfterNavigaton()
        {
            Log("In TC088_CheckSettingsAfterNavigaton...");
            Log("Setup:");
            Log("1.Open the Paratext application");
            Log("2.Create a new project as “TamilTest5” by clicking the Project/ New Project.");
            Log("3.Create a new book by clicking the \"Project/Manage Books/Create books\"");
            Log("4.Choose the books “Matthew” and “1 Peter” from the Create Books dialog");
            Log("5.Select the “Create with all chapters and verse numbers” option");
            Log("6.Click Ok button");
            Log("7.Verify that the newly created book(“Matthew” and “1 Peter”) has been added to the paratext application");
            Log("8.Sync with the PT server by clicking the project menu / Send - Receive this project.");
            Log("9.Verify that the progress bar is loading with the cancel button");
            Log("10.Verify that the “Changes sent and Received” dialog box  appeared after the successful sync");
            Log("11.Verify that the dialog box has the message “Paratext sent the entire project” ");
            Log("12.Close the dialog box by clicking the “Close” button");
            Log("   Automation does none of the above and uses an existing project");

            Log("Action Steps:");
            Log("1.Launch the Chrome browser.");
            Log("2.Navigate to the https://qa.scriptureforge.org/");
            Log("3.Click the Login button on the “landing” page.");
            Log("4.Click the “Log In With Paratext” button.");
            Log("5.Enter the project admin credentials.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.Navigate to the “Connect - Project” page");
            ConnectProjectPage.NavigateToConnectToProject(m_User);

            Log("7.Verify the Dropdown list box is displayed with a list of projects");
            Log("8.Select the Paratext project in the dropdown list box");
            Log("9.Verify the Source text field is displayed");
            ConnectProjectPage.SelectSourceProject(m_User);

            Log("10.Select the source Project in the Source text field");
            m_User.ClicksOn(ConnectProjectPage.SourceTextSelector(1));

            Log("11.Check the \"Enable translation suggestions\" check box");
            string checkboxClass = m_User.GetsAttributeOf(ConnectProjectPage.TranslationSuggestionsCheckState, "class");
            if (false == checkboxClass.Contains("checkbox-checked"))
            {
                m_User.ClicksOn(ConnectProjectPage.TranslationSuggestionsClickTarget);
            }

            Log("12.Verify the Community Checking check box is enabled by default.");
            checkboxClass = m_User.GetsAttributeOf(ConnectProjectPage.CommunityCheckingCheckbox, "class");
            Assert.That(checkboxClass.Contains("checkbox-checked"), "Verify the Community Checking check box is enabled by default.");

            Log("13.Click on the Connect button");
            m_User.ClicksOn(ConnectProjectPage.ConnectProjectButton);

            Log("14.Verify the Paratext project is connected successfully");
            LocatorTextContentOptions textOptions = new() { Timeout = 300 * 1000 }; // 5 minutes in milliseconds
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectName, null, textOptions).Contains(Settings["ProjectName"]));

            Log("15.Verify the URL changes to the project URL");
            m_User.WaitsForUrl(ProjectsPage.UrlSuffix, false, 120);

            Log("16.Navigate to the “Settings” page");
            Thread.Sleep(TimeSpan.FromSeconds(2));
            m_User.ClicksOn(PageCommon.Settings);

            Log("17.Verify the \"Source text(optional)\" list appeared");
            m_User.WaitsForVisible(SettingsPage.SourceTextInput);

            Log("18.Verify the “Enable Translation suggestions” check box appeared if the \"Source text(optional)\" list has a project");
            m_User.WaitsForVisible(SettingsPage.TranslationSuggestionsCheckbox);

            Log("19.Verify the “Enable Biblical Terms” check box appeared if the \"Source text(optional)\" list has a project");
            m_User.WaitsForVisible(SettingsPage.EnableBiblicalTermsCheckbox);

            Log("20.Verify the “Allow users of Translate to invite others” and “Allow users of Community Checking to invite others” appear as a disabled state by default under the “User Invites” task");
            m_User.WaitsFor(() => false == m_User.AsksIsChecked(SettingsPage.CommunityShareCheckbox));
            m_User.WaitsFor(() => false == m_User.AsksIsChecked(SettingsPage.UserTranslateInviteCheckbox));

            Log("21.Verify the “Community Checking” appeared as an enabled state by default");
            m_User.WaitsFor(() => m_User.AsksIsChecked(SettingsPage.CommunityCheckingCheckbox));

            Log("22.Verify that the “Hide Scripture text” section is disabled state by default");
            m_User.WaitsFor(() => false == m_User.AsksIsChecked(SettingsPage.CommunityHideScriptureCheckbox));

            Log("23.Verify the “Allow checkers to see each other's answers and comments” appeared as an enabled state by default under the “Community Checking” task.");
            m_User.WaitsFor(() => m_User.AsksIsChecked(SettingsPage.CommunitySeeOthersCheckbox));

            Log("24. Verify the \"Set which answers will be exported as comments when syncing with Paratext.\" pane appeared.");
            Log("25.Verify the \"Answers flagged for review\" radio appeared enabled by default.");
            m_User.WaitsFor(() => m_User.AsksIsChecked(SettingsPage.FlaggedForReviewRadioButton));

            Log("26.Verify the “Danger Zone” pane appeared with the “Delete this project” button.");
            m_User.WaitsForVisible(SettingsPage.DeleteProjectButton);

            Log("#Cleanup");
            // Done in TearDown

            Log("TC088_CheckSettingsAfterNavigaton has completed!");
        }

        /// <testlodgedate>2/27/2024</testlodgedate>
        [Test]
        [Category("Daily")]
        public void TC089_TaskStateWhenSettingsChange()
        {
            Log("In TC089_TaskStateWhenSettingsChange...");

            Log("Setup:");
            Log("1.Open the Paratext application");
            Log("2.Create a new project as “TestProj5” by clicking the Project/ New Project.");
            Log("3.Create a new book by clicking the \"Project/Manage Books/Create books\"");
            Log("4.Choose the books “Matthew” and “1 Peter” from the Create Books dialog");
            Log("5.Select the “Create with all chapters and verse numbers” option");
            Log("6.Click Ok button");
            Log("7.Verify that the newly created book(“Matthew” and “1 Peter”) has been added to the paratext application");
            Log("8.Sync with the PT server by clicking the project menu / Send - Receive this project.");
            Log("9.Verify that the progress bar is loading with the cancel button");
            Log("10.Verify that the “Changes sent and Received” dialog box  appeared after the successful sync");
            Log("11.Verify that the dialog box has the message “Paratext sent the entire project” ");
            Log("12.Close the dialog box by clicking the “Close” button");
            Log("   Automation does none of the above and uses an existing project");

            Log("Action Steps:");
            Log("1.Launch the Chrome browser.");
            Log("2.Navigate to the https://qa.scriptureforge.org/");
            Log("3.Click the Login button on the “landing” page.");
            Log("4.Click the “Log In With Paratext” button.");
            Log("5.Enter the project admin credentials.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.Navigate to the “Connect - Project” page");
            ConnectProjectPage.NavigateToConnectToProject(m_User);

            Log("7.Verify the Dropdown list box is displayed with a list of projects");
            Log("8.Select the Paratext project in the dropdown list box");
            ConnectProjectPage.SelectSourceProject(m_User);
            m_User.ClicksOn(ConnectProjectPage.SourceTextSelector(1));

            Log("9.Verify the Source text field is displayed");
            ConnectProjectPage.SelectSourceProject(m_User);

            Log("10.Select the source Project in the Source text field");
            m_User.ClicksOn(ConnectProjectPage.SourceTextSelector(1));

            Log("11.Check the \"Enable translation suggestions\" check box");
            string checkboxClass = m_User.GetsAttributeOf(ConnectProjectPage.TranslationSuggestionsCheckState, "class");
            if (false == checkboxClass.Contains("checkbox-checked"))
            {
                m_User.ClicksOn(ConnectProjectPage.TranslationSuggestionsClickTarget);
            }

            Log("12.Verify the Community Checking check box is enabled by default.");
            checkboxClass = m_User.GetsAttributeOf(ConnectProjectPage.CommunityCheckingCheckbox, "class");
            Assert.That(checkboxClass.Contains("checkbox-checked"), "Verify the Community Checking check box is enabled by default.");

            Log("13.Click on the Connect button");
            m_User.ClicksOn(ConnectProjectPage.ConnectProjectButton);

            Log("14.Verify the Paratext project is connected successfully");
            LocatorTextContentOptions textOptions = new() { Timeout = 300 * 1000 }; // 5 minutes in milliseconds
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectName, null, textOptions).Contains(Settings["ProjectName"]));

            Log("15.Verify the URL changes to the project URL");
            m_User.WaitsForUrl(ProjectsPage.UrlSuffix, false, 120);

            Log("16.Navigate to the “Settings” page");
            m_User.ClicksOn(PageCommon.Settings);

            Log("17. Verify the \"Source text(optional)\" list box has a project.");
            string projectName = m_User.GetsInputValueOf(SettingsPage.SourceTextInput);
            Assert.That(string.IsNullOrEmpty(projectName), Is.False, "Source text contains project name");

            Log("18.Uncheck the \"Enable Translation Suggestions\" task under the translate task.");
            m_User.SetCheckedState(SettingsPage.TranslateShareCheckbox, false);

            Log("19.Remove the project from the \"Source text(optional)\" list box.");
            m_User.SetsTextOfTo(SettingsPage.SourceTextInput, "");
            // Put dropdown for source text away by clicking somewhere else:
            m_User.ClicksOn(SettingsPage.Title);

            Log("20.Verify the green tick appeared beside the \"Enable Translation Suggestions\" checkbox");
            m_User.WaitsForVisible(SettingsPage.SourceTextTickMark);

            Log("21.Click on the “Edit & review” section from the navigation menu");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);

            Log("22.Verify the dropdown menu in the header should have a book");
            Log("23.Navigate to the book page");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Matthew"));

            Log("24.Verify the sourcebook pane should not appear and that the target book pane only appeared");
            m_User.WaitsFor(() => false == m_User.AsksIsVisible(TranslatePage.SourcePane));
            m_User.WaitsForVisible(TranslatePage.TargetPane);

            Log("25.Navigate to the “Settings” page.");
            m_User.ClicksOn(PageCommon.Settings);
            m_User.WaitsForUrl(SettingsPage.UrlSuffix);

            Log("26.Uncheck the \"Enable Community Checking\" task.");
            // If we try to click too soon, it doesn't take.
            m_User.WaitsForVisible(SettingsPage.CommunityCheckingCheckbox);
            Thread.Sleep(TimeSpan.FromSeconds(2));
            m_User.SetCheckedState(SettingsPage.CommunityCheckingCheckbox, false);

            Log("27.Verify the green tick appeared beside the \"Enable Community Checking\" task.");
            m_User.WaitsForVisible(SettingsPage.CommunityCheckingTickMark);

            Log("28.Verify the \"Community Checking\" task disappeared from the navigation drawer.");
            m_User.WaitsFor(() => false == m_User.AsksIsVisible(PageCommon.CommunityCheckingSection));

            Log("#Cleanup");
            // Done in TearDown

            Log("TC089_TaskStateWhenSettingsChange has completed!");
        }


        /// <testlodgedate>2/27/2024</testlodgedate>
        [Test]
        [Category("Daily")]
        public void TC090_SelectSourceProject()
        {
            Log("In TC090_SelectSourceProject...");

            Log("Setup:");
            Log("1.Open the Paratext application");
            Log("2.Create a new project as “ProjTest” by clicking the Project/ New Project.");
            Log("3.Create a new book by clicking the \"Project/Manage Books/Create books\"");
            Log("4.Choose the books “Matthew” and “1 Peter” from the Create Books dialog");
            Log("5.Select the “Create with all chapters and verse numbers” option");
            Log("6.Click Ok button");
            Log("7.Verify that the newly created book(“Matthew” and “1 Peter”) has been added to the paratext application");
            Log("8.Sync with the PT server by clicking the project menu / Send - Receive this project.");
            Log("9.Verify that the progress bar is loading with the cancel button");
            Log("10.Verify that the “Changes sent and Received” dialog box  appeared after the successful sync");
            Log("11.Verify that the dialog box has the message “Paratext sent the entire project” ");
            Log("12.Close the dialog box by clicking the “Close” button");
            Log("   Automation does none of the above and uses an existing project");

            Log("Action Steps:");
            Log("1.Launch the Chrome browser.");
            Log("2.Navigate to the https://qa.scriptureforge.org/");
            Log("3.Click the Login button on the “landing” page.");
            Log("4.Click the “Log In With Paratext” button.");
            Log("5.Enter the project admin credentials.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.Navigate to the “Connect - Project” page");
            ConnectProjectPage.NavigateToConnectToProject(m_User);

            Log("7.Verify the Dropdown list box is displayed with a list of projects");
            Log("8.Select the Paratext project in the dropdown list box");
            Log("9.Verify the Project Settings section is displayed");
            Log("10.Verify the Source text field is displayed");
            ConnectProjectPage.SelectSourceProject(m_User, false);

            Log("11.Verify the Community Checking check box is enabled by default.");
            string checkboxClass = m_User.GetsAttributeOf(ConnectProjectPage.CommunityCheckingCheckbox, "class");
            Assert.That(checkboxClass.Contains("checkbox-checked"), Is.True, "Community Checking check box is enabled");

            Log("12.Click on the Connect button");
            m_User.ClicksOn(ConnectProjectPage.ConnectProjectButton);

            Log("13.Verify the Paratext project is connected successfully");
            LocatorTextContentOptions textOptions = new() { Timeout = 300 * 1000 }; // 5 minutes in milliseconds
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectName, null, textOptions).Contains(Settings["ProjectName"]));

            Log("14.Verify the URL changes to the project URL");
            m_User.WaitsForUrl(ProjectsPage.UrlSuffix, false, 120);

            Log("15.Navigate to the “Settings” page");
            m_User.ClicksOn(PageCommon.Settings);

            Log("16.Select a non-DBL project in the \"Source text(optional)\" list box.");
            ConnectProjectPage.GetSourceProjectDropdownReady(m_User);
            m_User.ClicksOn(ConnectProjectPage.SourceTextSelector(1));

            Log("17.Verify the green tick appeared at the end of the \"Source text(optional)\" list box");
            m_User.WaitsForVisible(SettingsPage.SourceTextTickMark);

            Log("18.Verify the selected project added in the project list box");
            string projectName = m_User.GetsInputValueOf(SettingsPage.SourceTextInput);
            Assert.That(string.IsNullOrEmpty(projectName), Is.False, "Source text contains project name");

            Log("19.Verify the “Enable Translation Suggestion” check box appeared");
            m_User.WaitsForVisible(SettingsPage.TranslationSuggestionsCheckbox);

            Log("20.Checked the “Enable Translation Suggestion” box.");
            m_User.SetCheckedState(SettingsPage.TranslationSuggestionsCheckbox, true);

            Log("23.Navigate to the synchronize page.");
            DateTime start = DateTime.Now;
            m_User.ClicksOn(PageCommon.Synchronize);

            Log("24.Verify the synchronize in progress with the newly selected project.");
            m_User.WaitsForVisible(SynchronizePage.SyncProgressBar);

            Log("25.Verify the synchronize is complete and that a success message appeared in the snack bar.");
            LocatorWaitForOptions options = new LocatorWaitForOptions();
            options.Timeout = 10 * 60 * 1000;         // 10 minutes in milliseconds
            m_User.WaitsForVisible(SynchronizePage.SynchronizeSuccessMessage, null, options);
            TimeSpan duration = DateTime.Now - start;
            Log($"Synchronization took {duration.TotalSeconds} seconds");

            // Wait for message to go away
            m_User.WaitsFor(() => false ==  m_User.AsksIsVisible(SynchronizePage.SynchronizeSuccessMessage));

            Log("26.Click on the “ Draft & review” section from the navigation menu");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);

            Log("27.Verify the dropdown menu in the header should have a book");
            Log("28.Navigate to the book page");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Matthew"));

            Log("29.Verify the source project pane appeared on the left side of the browser screen.");
            m_User.WaitsForVisible(TranslatePage.SourcePane);

            Log("30.Verify the source project content appeared in the source quill box.");
            string text = m_User.GetsTextOf(TranslatePage.SourceVerseText(1, 1));
            Assert.That(string.IsNullOrEmpty(text), Is.False, "Source project has content");

            Log("#Cleanup");
            Log("   Done in TearDown");

            Log("TC090_SelectSourceProject has completed!");
        }


        /// <testlodgedate>12/18/23</testlodgedate>
        [Test]
        [Category("Daily")]
        public void TC093_SeeOthersAnswers()
        {
            Log("In TC093_SeeOthersAnswers...");

            //1.Open the Paratext application");
            Log("2.Create a new project as “TamilProj7” by clicking the Project/ New Project.");
            Log("3.Create a new book by clicking the \"Project/Manage Books/Create books\"");
            Log("4.Choose the books “Matthew” and “1 Peter” from the Create Books dialog");
            Log("5.Select the “Create with all chapters and verse numbers” option");
            Log("6.Click Ok button");
            Log("7.Verify that the newly created book(“Matthew” and “1 Peter”) has been added to the paratext application");
            Log("8.Sync with the PT server by clicking the project menu / Send - Receive this project.");
            Log("9.Verify that the progress bar is loading with the cancel button");
            Log("10.Verify that the “Changes sent and Received” dialog box  appeared after the successful sync");
            Log("11.Verify that the dialog box has the message “Paratext sent the entire project” ");
            Log("12.Close the dialog box by clicking the “Close” button");
            Log("   Automation does none of the above and uses an existing project");

            Log("Actions:");
            Log("As project admin: dinakaran @ecgroup-intl.com");
            Log("1.Launch the Chrome browser.");
            Log("2.Navigate to the https://qa.scriptureforge.org/");
            Log("3.Click the Login button on the “landing” page.");
            Log("4.Click the “Log In With Paratext” button.");
            Log("5.Enter the project admin credentials.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.Navigate to the “Connect - Project” page");
            ConnectProjectPage.NavigateToConnectToProject(m_User);

            Log("7.Verify the Dropdown list box is displayed with a list of projects");
            Log("8.Select the Paratext project in the dropdown list box");
            Log("9.Verify the Project Settings section is displayed");
            Log("10.Verify the Source text field is displayed");
            ConnectProjectPage.SelectSourceProject(m_User);

            Log("11.Select the source Project in the Source text field");
            m_User.ClicksOn(ConnectProjectPage.SourceTextSelector(1));

            Log("12.Verify the translation suggestions checkbox is displayed as unchecked");
            m_User.WaitsForVisible(ConnectProjectPage.CommunityCheckingCheckbox);
            string checkboxClass = m_User.GetsAttributeOf(ConnectProjectPage.CommunityCheckingCheckbox, "class");
            Assert.That(checkboxClass.Contains("checkbox-checked"), Is.True, "Community Checking check box is enabled");

            Log("13.Check the Translate Suggestion field checkbox");
            m_User.WaitsForVisible(ConnectProjectPage.TranslationSuggestionsClickTarget);
            m_User.ClicksOn(ConnectProjectPage.TranslationSuggestionsClickTarget);

            Log("14.Check the Community Checking check box");
            checkboxClass = m_User.GetsAttributeOf(ConnectProjectPage.CommunityCheckingCheckbox, "class");
            if (false == checkboxClass.Contains("checkbox-checked"))
            {
                m_User.ClicksOn(ConnectProjectPage.CommunityCheckingCheckbox);
            }

            Log("15.Click on the Connect button");
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.ClicksOn(ConnectProjectPage.ConnectProjectButton);

            Log("16.Verify the Paratext project is connected successfully");
            LocatorTextContentOptions textOptions = new() { Timeout = 300 * 1000 }; // 5 minutes in milliseconds
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectName, null, textOptions).Contains(Settings["ProjectName"]));

            Log("17.Verify the URL changes to the project URL");
            m_User.WaitsForUrl(ProjectsPage.UrlSuffix, false, 120);

            Log("18.Verify the “Community Checking” task should appear in the Navigation drawer");
            m_User.WaitsForVisible(PageCommon.CommunityCheckingSection);

            Log("19.Navigate to the \"Manage Questions\" page under the \"Community checking\" task");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);

            Log("20.Verify the \"Add question\" button appeared.");
            m_User.WaitsForVisible(ManageQuestionsPage.AddQuestionButton);

            Log("21.Create two or three questions by clicking \"Add Question\" for a book.");
            string questionOneText = "The first question?";
            string questionTwoText = "The second question?";
            m_Task.AddQuestion("MAT 2:10", "MAT 2:10", questionOneText);
            m_Task.AddQuestion("MAT 2:12", "MAT 2:13", questionTwoText);

            Log("22.Navigate to the \"Settings\" page.");
            m_User.ClicksOn(PageCommon.Settings);

            Log("23.Verify the \"Allow checkers to see each other's answers and comments\" check box should enable the state");
            m_User.WaitsFor(() => m_User.AsksIsChecked(SettingsPage.CommunitySeeOthersCheckbox));

            Log("24.Check the \"Allow users of Community Checking to invite others\" box under the User Invites task");
            Log("25.Verify the green tick appeared.");
            m_User.SetCheckedState(SettingsPage.TranslateShareCheckbox, true);
            m_User.SetCheckedState(SettingsPage.CommunityShareCheckbox, true);

            Log("26.Navigate to the \"Users\" page.");
            m_User.ClicksOn(PageCommon.Users);

            Log("27.Open the Share dialog by clicking the \"Share\" button");
            Log("28.Click the \"Change\" button and then select \"Community Checker\" in the Public.");
            Log("29.Click the \"Change\" button and then select \"Anyone with the link\" in the Group");
            Log("30.Copy the shared URL by clicking the “Copy Link” button");
            Log("31.Close the share dialog by clicking the \"X\" button");
            Log("32.Share the \"Copy Link\" URL to the checker user");
            string link = m_Task.GetLink();

            Log("33.Log out from the Project Administrator.");
            m_Task.LogsOut();


            Log("As checker user1: testscriptureforge3@yahoo.com");
            Log("Open the Firefox browser");
            Log("We will keep using Chrome");

            Log("Paste the project - sharing link in the address bar");
            Log("Verify the page directed to the Join a Project page");
            Log("Click on the login button on the Join a Project page");
            Log("Verify that the page is redirected to the login page");
            Log("Enter the checker credentials and then click the \"Log in\" button. (e.g.testscriptureforge3@yahoo.com)");
            m_Task.LogsInWithLink(Settings["CheckerName"], link);

            Log("Verify the project added to the checker user.");
            m_User.WaitsForVisible(PageCommon.ProjectName);
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectName) == Settings["ProjectName"]);

            Log("Verify the “Community Checking” task should appear in the Navigation drawer.");
            m_User.WaitsForVisible(PageCommon.CommunityQandA);

            Log("Click on the “ Questions & answers ” section in the Navigation drawer.");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("Verify that the questions added by the admin user appear in the question pane");
            m_User.WaitsForVisible(CheckingBookPage.SelectQuestion(1));

            Log("Select a question and add a text answer by clicking the \"Add Answer\" button.");
            m_User.ClicksOn(CheckingBookPage.SelectQuestion(1));
            m_User.ClicksOn(CheckingBookPage.AddAnswerButton);
            m_User.FillsInputWith(CheckingBookPage.AnswerTextArea, "This is my final answer");
            m_User.ClicksOn(CheckingBookPage.SaveAnswerButton);
            m_User.WaitsForVisible(CheckingBookPage.NumAnswersText);

            Log("Logout from the checker user");
            m_Task.LogsOut();

            Log("As checker user2: testscriptureforge2@yahoo.com");
            Log("Open the Chromium browser");
            Log("Paste the project - sharing link in the address bar");
            Log("Verify the page directed to the Join a Project page");
            Log("Click on the login button on the Join a Project page");
            Log("Verify that the page is redirected to the login page");
            Log("Enter the checker credentials and then click the \"Log in\" button. (e.g.testscriptureforge2@yahoo.com)");
            m_Task.LogsInWithLink(Settings["NonuserName"], link);

            Log("Verify the project added to the checker user2");
            m_User.WaitsForVisible(PageCommon.ProjectName);
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectName) == Settings["ProjectName"]);

            Log("Verify the “Community Checking” task should appear in the Navigation drawer.");
            m_User.WaitsForVisible(PageCommon.CommunityQandA);

            Log("Click on the “ Questions & answers ” section in the Navigation drawer.");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("Verify that the questions added by the admin user appear in the question pane");
            m_User.WaitsForVisible(CheckingBookPage.SelectQuestion(1));

            Log("Select a question and add a text answer by clicking the \"Add Answer\" button.");
            m_User.ClicksOn(CheckingBookPage.SelectQuestion(1));
            m_User.ClicksOn(CheckingBookPage.AddAnswerButton);
            m_User.FillsInputWith(CheckingBookPage.AnswerTextArea, "This is my best answer");
            m_User.ClicksOn(CheckingBookPage.SaveAnswerButton);

            Log("Verify green highlighter appeared on the other user's answers.");
            // It goes away too fast to catch the XPath.

            Log("Verify there are two answers");
            m_User.WaitsForVisible(CheckingBookPage.NumAnswersText);
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.NumAnswersText).Contains("2 Answers"));

            Log("Verify the checker user1 answer appeared.");
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.AnswerAuthor(1)).Contains("Me"));

            Log("Verify the checker user2 answer appeared.");
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.AnswerAuthor(2)).Contains(Settings["CheckerName"]));

            Log("Logout from the checker user2");
            m_Task.LogsOut();

            Log("Cleanup steps::");
            Log("   Done in TearDown");


            Log("TC093_SeeOthersAnswers has completed!");
        }


        /// <testlodgedate>12/18/23</testlodgedate>
        [Test]
        [Category("Daily")]
        public void TC096_BulkImport()
        {
            Log("In TC096_BulkImport");

            Log("#Action steps");
            Log("1. Launch the Chrome browser.");
            Log("2. Navigate to the https://qa.scriptureforge.org/");
            Log("3. Click the Login button on the “landing” page.");
            Log("4. Click the “Log In With Paratext” button.");
            Log("5. Enter the project admin credentials.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6. Navigate to the “Connect-Project” page");
            ConnectProjectPage.NavigateToConnectToProject(m_User);

            Log("7. Verify the Dropdown list box is displayed with a list of projects");
            Log("8. Select the Paratext project in the dropdown list box");
            Log("9. Verify the Project Settings section is displayed");
            Log("10. Verify the Source text field is displayed");
            ConnectProjectPage.SelectSourceProject(m_User);

            Log("11. Select the source Project in the Source text field");
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.ClicksOn(ConnectProjectPage.SourceTextSelector(1));
            Thread.Sleep(TimeSpan.FromSeconds(1));

            Log("12. Verify the translation suggestions checkbox is displayed as unchecked");
            string checkboxClass = m_User.GetsAttributeOf(ConnectProjectPage.TranslationSuggestionsCheckState, "class");
            Assert.That(checkboxClass.Contains("checkbox-checked"), Is.False);

            Log("13. Check the Translate Suggestion field checkbox");
            m_User.ClicksOn(ConnectProjectPage.TranslationSuggestionsClickTarget);

            Log("14. Check the Community Checking check box");
            checkboxClass = m_User.GetsAttributeOf(ConnectProjectPage.CommunityCheckingCheckbox, "class");
            if (false == checkboxClass.Contains("checkbox-checked"))
            {
                m_User.ClicksOn(ConnectProjectPage.CommunityCheckingCheckbox);
            }

            Log("15. Click on the Connect button");
            m_User.ClicksOn(ConnectProjectPage.ConnectProjectButton);

            Log("16. Verify the Paratext project is connected successfully");
            LocatorTextContentOptions textOptions = new() { Timeout = 300 * 1000 }; // 5 minutes in milliseconds
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectName, null, textOptions).Contains(Settings["ProjectName"]));

            Log("17. Verify the URL changes to the project URL");
            m_User.WaitsForUrl(ProjectsPage.UrlSuffix, false, 120);

            Log("18. Click on the “Manage questions” section under the community checking task");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);

            Log("19. Click on the “Bulk Import” button");
            m_User.ClicksOn(ManageQuestionsPage.ImportButton);

            Log("20. Verify the dialog box opened for “Import Questions”");
            m_User.WaitsForVisible(ImportDialog.Title);

            Log("21. Verify the dialog should have “Import from Transcelerator” and “Import from CSV” file buttons");
            m_User.WaitsForVisible(ImportDialog.ImportFromTransceleratorButton);

            Log("22. Verify the “Learn More” and link button appeared on the dialog");
            m_User.WaitsForVisible(ImportDialog.TransceleratorLearnMore);
            m_User.WaitsForVisible(ImportDialog.SpreadsheetLearnMore);

            Log("23. Verify the dialog should close when clicking outside of the dialog");
            m_User.ClicksOn(ImportDialog.CloseButton);
            m_User.WaitsFor(() => false == (m_User.AsksIsVisible(ImportDialog.Title)));

            Log("TC096_BulkImport has completed!");
        }


        /// <testlodgedate>12/31/2001</testlodgedate>
        //[Test]
        [Category("Old")]
        public void TCxxx_FailingTest()
        {
            Log("In TCxxx_FailingTest...");

            Assert.Fail("This test is designed to fail to make sure failures are properly reported");
            Assert.Fail("This test is incomplete");

            Log("TCxxx_FailingTest has completed!");
        }


    }
}
