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
        public static string ProjectGuid = "";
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
#pragma warning disable CS8601 // Possible null reference assignment.
                // We verify that "Settings" is not null below so we can ignore this warning.
                Settings = JsonConvert.DeserializeObject<Dictionary<string, string>>(json);
#pragma warning restore CS8601 // Possible null reference assignment.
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

            ProjectGuid = Settings["ProjectGuid"];
            if (ProjectGuid == null)
            {
                throw new Exception($"Must specify a ProjectGuid in the settings file.");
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
            Log("Exiting OneTimeTearDown()");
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
            Log("Saving the trace");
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
            // Don't delete so project remains for others to look at it after test has completed.
            // TryToDeleteCurrentProject();
            Log("Exiting TeardownAfterEachTest()");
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


        [Test]
        [Category("Quick")]
        // TestLodge needs to be updated around Action Step 6.
        public void DOK000_Quick()
        {
            Log("In DOK000_Quick...");


            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/  ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the project \"Project SIL\".");
            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select the DBL resources or any project as the Source project.");
            Log("10.Verify that the \"Community Checking\" checkbox is checked.");
            Log("11.Click on the “Connect” button");
            Log("12.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true);

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK000_Quick has completed!");
        }

        /// <dokimiondate>12/2/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK161_EditCommentUnderAnswer()
        {
            // Was TestLodge TC17
            Log("In DOK161_EditCommentUnderAnswer...");

            Log("Setup steps:");
            Log("1.Open the Paratext application.");
            Log("2.Click on the hamburger(menu) icon.");
            Log("3.Click on the “Switch to full menu” arrow.");
            Log("4.Click on ‘New Project.’");
            Log("5.Verify that the project properties dialog box appeared.");
            Log("6.Click on the “Edit” button in the Short Name.");
            Log("7.Verify that the “Edit full name” dialog box appeared.");
            Log("8.Enter the Project name as ‘Project SIL’ in the full name field.");
            Log("9.Click on the Ok button.");
            Log("10.Verify that the “Edit full name” dialog box disappeared.");
            Log("11.Select “French” as a project language in the Language dropdown.");
            Log("12.Select the project type as ‘Standard Translation’ in the Type of the project.");
            Log("13.Click the Register online button.");
            Log("14.Verify that the user is redirected to the registry page.");
            Log("15.Enter the details of the project and click ‘Register’.");
            Log("16.Verify that the project is registered successfully.");
            Log("17.Click on the project hamburger icon in the Paratext application.");
            Log("18.Click on the “Switch to full menu” arrow.");
            Log("19.Click on ‘Manage Books’ -> ‘Create Books’.");
            Log("20.Select the books(Genesis, Mathew, Ruth, etc.) to be created in the project and click ‘OK’.");
            Log("21.Verify that all the selected books have been created in the project.");
            Log("22.Click on the hamburger icon in the Paratext application.");
            Log("23.Click on ‘Send / Receive Projects’.");
            Log("24.Verify that the dialog box has the message “Paratext sent the entire project”.");
            Log("25.Close the dialog box by clicking the “Close” button.");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps:");

            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/  ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the project \"Project SIL\".");
            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select the DBL resources or any project as the Source project.");
            Log("10.Verify that the \"Community Checking\" checkbox is checked.");
            Log("11.Click on the “Connect” button");
            Log("12.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["DraftingProjectName"]);

            Log("13.Click on Settings page");
            m_User.ClicksOn(PageCommon.Settings);

            Log("14.Check the Translation Suggestions check box");
            string checkboxClass = m_User.GetsAttributeOf(SettingsPage.TranslationSuggestionsCheckbox, "class");
            Assert.That(checkboxClass.Contains("checkbox--selected"), Is.False);
            m_User.ClicksOn(SettingsPage.TranslationSuggestionsCheckbox);

            Log("15.Verify that the Translation suggestions enable for the project");
            checkboxClass = m_User.GetsAttributeOf(SettingsPage.TranslationSuggestionsCheckbox, "class");
            Assert.That(checkboxClass.Contains("checkbox--selected"), Is.True);

            Log("16.Click on “Questions & Answers” from Navigation drawer");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("17.Click on the “Add Question” button");
            Thread.Sleep(TimeSpan.FromMilliseconds(3000));
            m_User.ClicksOn(CheckingBookPage.AddQuestionButton);

            Log("18.Select the Book, Chapter and verse from the drop-down");
            m_User.SetsTextOfTo(AddQuestionDialog.StartReferenceInput, "MAT 1:1");

            Log("19.Add a text question and Click Save button");
            string desiredQuestionText = "This is my question.";
            m_User.ClicksOn(AddQuestionDialog.QuestionText);
            m_User.SetsTextOfTo(AddQuestionDialog.QuestionText, desiredQuestionText);

            m_User.ClicksOn(AddQuestionDialog.SaveButton);
            m_User.WaitsFor(() => m_User.AsksIsVisible(AddQuestionDialog.QuestionText) == false);

            Log("20.Verify that the Question has been saved successfully");
            string questionFromSf = m_User.GetsTextOf(CheckingBookPage.QuestionText(1));
            Assert.That(questionFromSf, Is.EqualTo(desiredQuestionText), "Question matches what was set.");

            Log("21.Select the Question from the question list");
            m_User.ClicksOn(CheckingBookPage.SelectQuestion(1));

            Log("22.Click on the Add answers button");
            m_User.ClicksOn(CheckingBookPage.AddAnswerButton);

            Log("23.Add a text answer and Click Save button");
            string desiredAnswerText = "This is my final answer";
            m_User.SetsTextOfTo(CheckingBookPage.AnswerTextArea, desiredAnswerText);
            m_User.ClicksOn(CheckingBookPage.SaveAnswerButton);

            Log("24.Verify that the answer has been saved");
            string answerFromSf = m_User.GetsTextOf(CheckingBookPage.AnswerText(1));
            Assert.That(answerFromSf, Is.EqualTo(desiredAnswerText), "Answer matches what was set.");

            Log("25.Verify that the “Add comment” option appears below the answer");
            m_User.WaitsForVisible(CheckingBookPage.AddCommentButton(1));

            Log("26.Click on the “Add Comment” button");
            m_User.ClicksOn(CheckingBookPage.AddCommentButton(1));

            Log("27.Verify that the Add comment dialog box appears");
            Log("28.Add a text comment and Click save button");
            string myText = "My wonderful comment.";
            m_User.SetsTextOfTo(CheckingBookPage.CommentInput, myText);

            m_User.ClicksOn(CheckingBookPage.SaveCommentButton);

            Log("29.Verify that the comment has been saved successfully");
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.CommentText(1)) == myText);
 
            Log("30.Verify that the Edit and Delete button appears below the comment");
            m_User.WaitsForVisible(CheckingBookPage.EditCommentButton);
            m_User.WaitsForVisible(CheckingBookPage.DeleteCommentButton);

            Log("31.Click on the Edit comment button");
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            m_User.ClicksOn(CheckingBookPage.EditCommentButton);

            Log("32.Edit the text comment added before");
            string newCommentText = "My improved comment.";
            m_User.WaitsForVisible(CheckingBookPage.EditCommentInput);
            m_User.SetsTextOfTo(CheckingBookPage.EditCommentInput, newCommentText);

            Log("33.Click save button");
            m_User.ClicksOn(CheckingBookPage.SaveCommentButton);

            Log("34.Verify that the comment has been edited and saved successfully");
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.CommentText(1)) == newCommentText);

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK161_EditCommentUnderAnswer has completed!");
        }

        /// <dokimiondate>12/2/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK162_DeleteCommentUnderAnswer()
        {
            // Was TestLodge TC18
            Log("In DOK162_DeleteCommentUnderAnswer...");

            Log("Setup steps:");
            Log("1.Open the Paratext application.");
            Log("2.Click on the hamburger(menu) icon.");
            Log("3.Click on the “Switch to full menu” arrow.");
            Log("4.Click on ‘New Project.’");
            Log("5.Verify that the project properties dialog box appeared.");
            Log("6.Click on the “Edit” button in the Short Name.");
            Log("7.Verify that the “Edit full name” dialog box appeared.");
            Log("8.Enter the Project name as ‘Project SIL’ in the full name field.");
            Log("9.Click on the Ok button.");
            Log("10.Verify that the “Edit full name” dialog box disappeared.");
            Log("11.Select “French” as a project language in the Language dropdown.");
            Log("12.Select the project type as ‘Standard Translation’ in the Type of the project.");
            Log("13.Click the Register online button.");
            Log("14.Verify that the user is redirected to the registry page.");
            Log("15.Enter the details of the project and click ‘Register’.");
            Log("16.Verify that the project is registered successfully.");
            Log("17.Click on the project hamburger icon in the Paratext application.");
            Log("18.Click on the “Switch to full menu” arrow.");
            Log("19.Click on ‘Manage Books’ -> ‘Create Books’.");
            Log("20.Select the books(Genesis, Mathew, Ruth, etc.) to be created in the project and click ‘OK’.");
            Log("21.Verify that all the selected books have been created in the project.");
            Log("22.Click on the hamburger icon in the Paratext application.");
            Log("23.Click on ‘Send / Receive Projects’.");
            Log("24.Verify that the dialog box has the message “Paratext sent the entire project”.");
            Log("25.Close the dialog box by clicking the “Close” button.");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps:");

            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/ ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the project \"Project SIL\".");
            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select the DBL resources or any project as the Source project.");
            Log("10.Verify that the \"Community Checking\" checkbox is checked.");
            Log("11.Click on the “Connect” button");
            Log("12.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["DraftingProjectName"]);

            Log("13.Click on Settings page");
            m_User.ClicksOn(PageCommon.Settings);

            Log("14.Check the Translation Suggestions check box");
            string checkboxClass = m_User.GetsAttributeOf(SettingsPage.TranslationSuggestionsCheckbox, "class");
            Assert.That(checkboxClass.Contains("checkbox--selected"), Is.False);
            m_User.ClicksOn(SettingsPage.TranslationSuggestionsCheckbox);

            Log("15.Verify that the Translation suggestions enable for the project");
            checkboxClass = m_User.GetsAttributeOf(SettingsPage.TranslationSuggestionsCheckbox, "class");
            Assert.That(checkboxClass.Contains("checkbox--selected"), Is.True);

            Log("16.Click on “Questions & Answers” from Navigation drawer");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("17.Click on the “Add Question” button");
            Thread.Sleep(TimeSpan.FromMilliseconds(3000));
            m_User.ClicksOn(CheckingBookPage.AddQuestionButton);

            Log("18.Select the Book, Chapter and verse from the drop-down");
            m_User.SetsTextOfTo(AddQuestionDialog.StartReferenceInput, "MAT 1:1");

            Log("19.Add a text question and Click Save button");
            string desiredQuestionText = "This is my question.";
            m_User.ClicksOn(AddQuestionDialog.QuestionText);
            m_User.SetsTextOfTo(AddQuestionDialog.QuestionText, desiredQuestionText);

            m_User.ClicksOn(AddQuestionDialog.SaveButton);
            m_User.WaitsFor(() => m_User.AsksIsVisible(AddQuestionDialog.QuestionText) == false);

            Log("20.Verify that the Question has been saved successfully");
            string questionFromSf = m_User.GetsTextOf(CheckingBookPage.QuestionText(1));
            Assert.That(questionFromSf, Is.EqualTo(desiredQuestionText), "Question matches what was set.");

            Log("21.Select the Question from the question list");
            m_User.ClicksOn(CheckingBookPage.SelectQuestion(1));

            Log("22.Click on the Add answers button");
            m_User.ClicksOn(CheckingBookPage.AddAnswerButton);

            Log("23.Add a text answer and Click Save button");
            string desiredAnswerText = "This is my final answer";
            m_User.SetsTextOfTo(CheckingBookPage.AnswerTextArea, desiredAnswerText);
            m_User.ClicksOn(CheckingBookPage.SaveAnswerButton);

            Log("24.Verify that the answer has been saved");
            string answerFromSf = m_User.GetsTextOf(CheckingBookPage.AnswerText(1));
            Assert.That(answerFromSf, Is.EqualTo(desiredAnswerText), "Answer matches what was set.");

            Log("25.Verify that the “Add comment” option appears below the answer");
            m_User.WaitsForVisible(CheckingBookPage.AddCommentButton(1));

            Log("26.Click on the “Add Comment” button");
            m_User.ClicksOn(CheckingBookPage.AddCommentButton(1));

            Log("27.Verify that the Add comment dialog box appears");
            Log("28.Add a text comment and Click save button");
            string myText = "My wonderful comment.";
            m_User.SetsTextOfTo(CheckingBookPage.CommentInput, myText);

            m_User.ClicksOn(CheckingBookPage.SaveCommentButton);

            Log("29.Verify that the comment has been saved successfully");
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.CommentText(1)) == myText);

            Log("30.Verify that the Edit and Delete button appears below the comment");
            m_User.WaitsForVisible(CheckingBookPage.EditCommentButton);
            m_User.WaitsForVisible(CheckingBookPage.DeleteCommentButton);

            Log("31.Click on the Delete button");
            m_User.ClicksOn(CheckingBookPage.DeleteCommentButton);

            Log("32.Verify that the Delete confirmation message appears");
            m_User.WaitsForVisible(CheckingBookPage.DeleteCommentConfirmTitle);

            Log("33.Click on the Delete button");
            m_User.ClicksOn(CheckingBookPage.DeleteConfirmButton);

            Log("34.Verify that the comment has been deleted successfully");
            m_User.WaitsFor(() => m_User.AsksIsVisible(CheckingBookPage.CommentText(1)) == false);


            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK162_DeleteCommentUnderAnswer has completed!");
        }

        /// <dokimiondate>12/2/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK164_LikeUnlikeOtherUserAnswer()
        {
            // Was TestLodge TC20
            Log("In DOK164_LikeUnlikeOtherUserAnswer...");

            Log("Setup steps:");
            Log("1.Open the Paratext application.");
            Log("2.Click on the hamburger(menu) icon.");
            Log("3.Click on the “Switch to full menu” arrow.");
            Log("4.Click on ‘New Project.’");
            Log("5.Verify that the project properties dialog box appeared.");
            Log("6.Click on the “Edit” button in the Short Name.");
            Log("7.Verify that the “Edit full name” dialog box appeared.");
            Log("8.Enter the Project name as ‘Project SIL’ in the full name field.");
            Log("9.Click on the Ok button.");
            Log("10.Verify that the “Edit full name” dialog box disappeared.");
            Log("11.Select “French” as a project language in the Language dropdown.");
            Log("12.Select the project type as ‘Standard Translation’ in the Type of the project.");
            Log("13.Click the Register online button.");
            Log("14.Verify that the user is redirected to the registry page.");
            Log("15.Enter the details of the project and click ‘Register’.");
            Log("16.Verify that the project is registered successfully.");
            Log("17.Click on the project hamburger icon in the Paratext application.");
            Log("18.Click on the “Switch to full menu” arrow.");
            Log("19.Click on ‘Manage Books’ -> ‘Create Books’.");
            Log("20.Select the books(Genesis, Mathew, Ruth, etc.) to be created in the project and click ‘OK’.");
            Log("21.Verify that all the selected books have been created in the project.");
            Log("22.Click on the hamburger icon in the Paratext application.");
            Log("23.Click on ‘Send / Receive Projects’.");
            Log("24.Verify that the dialog box has the message “Paratext sent the entire project”.");
            Log("25.Close the dialog box by clicking the “Close” button.");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps");
            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/  ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the project \"Project SIL\".");
            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select the DBL resources or any project as the Source project.");
            Log("10.Verify that the \"Community Checking\" checkbox is checked.");
            Log("11.Click on the “Connect” button");
            Log("12.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["DraftingProjectName"]);

            Log("13.Click on Settings page");
            m_User.ClicksOn(PageCommon.Settings);

            Log("14.Check the Translation Suggestions check box");
            string checkboxClass = m_User.GetsAttributeOf(SettingsPage.TranslationSuggestionsCheckbox, "class");
            Assert.That(checkboxClass.Contains("checkbox--selected"), Is.False);
            m_User.ClicksOn(SettingsPage.TranslationSuggestionsCheckbox);

            Log("15.Verify that the Translation suggestions enable for the project");
            checkboxClass = m_User.GetsAttributeOf(SettingsPage.TranslationSuggestionsCheckbox, "class");
            Assert.That(checkboxClass.Contains("checkbox--selected"), Is.True);

            Log("16.Click on “Questions & Answers” from Navigation drawer");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("17.Click on the “Add Question” button");
            Thread.Sleep(TimeSpan.FromMilliseconds(3000));
            m_User.ClicksOn(CheckingBookPage.AddQuestionButton);

            Log("18.Select the Book, Chapter and verse from the drop-down");
            m_User.SetsTextOfTo(AddQuestionDialog.StartReferenceInput, "MAT 1:1");

            Log("19.Add a text question and Click Save button");
            string desiredQuestionText = "This is my question.";
            m_User.ClicksOn(AddQuestionDialog.QuestionText);
            m_User.SetsTextOfTo(AddQuestionDialog.QuestionText, desiredQuestionText);

            m_User.ClicksOn(AddQuestionDialog.SaveButton);
            m_User.WaitsFor(() => m_User.AsksIsVisible(AddQuestionDialog.QuestionText) == false);

            Log("20.Verify that the Question has been saved successfully");
            string questionFromSf = m_User.GetsTextOf(CheckingBookPage.QuestionText(1));
            Assert.That(questionFromSf, Is.EqualTo(desiredQuestionText), "Question matches what was set.");

            Log("21.Select the Question from the question list");
            m_User.ClicksOn(CheckingBookPage.SelectQuestion(1));

            Log("22.Click on the Add answers button");
            m_User.ClicksOn(CheckingBookPage.AddAnswerButton);

            Log("23.Add a text answer and Click Save button");
            string desiredAnswerText = "This is my final answer";
            m_User.SetsTextOfTo(CheckingBookPage.AnswerTextArea, desiredAnswerText);
            m_User.ClicksOn(CheckingBookPage.SaveAnswerButton);

            Log("24.Verify that the answer has been saved");
            string answerFromSf = m_User.GetsTextOf(CheckingBookPage.AnswerText(1));
            Assert.That(answerFromSf, Is.EqualTo(desiredAnswerText), "Answer matches what was set.");

            Log("25.Click on the Users from navigation drawer");
            m_User.ClicksOn(PageCommon.Users);

            Log("26.Click on the share button");
            Log("Select the share invite language (e.g. English)");
            Log("Copy the invite URL for commenter role (default role)");
            Log("Verify that the invite URL has been copied");
            string link = m_Task.GetLink();

            Log("    Since we share one browser instance, logout from Project administrator");
            m_Task.LogsOut();
            Thread.Sleep(TimeSpan.FromSeconds(10));

            Log("As a Commenter User");

            Log("1.Open the different browser (e.g. Firefox)");
            Log("   (We reuse the same browser instance)");
            Log("2. Paste the URL copied by the admin");
            Log("3. Verify that the join button appears");
            Log("4. Add a name (e.g. Commenter user)");
            Log("5. Click on the Join button");
            m_Task.LogsInWithLink(Settings["CheckerName"], link);

            Log("6. Verify that the user has been redirected to the Questions & Answers page");
            //m_User.WaitsForUrl(CheckingBookPage.???);

            Log("7. Verify that the Question and added by the admin appears");
            questionFromSf = m_User.GetsTextOf(CheckingBookPage.QuestionText(1));
            Assert.That(questionFromSf, Is.EqualTo(desiredQuestionText), "Question matches what was set.");

            Log("8.  Click on the Add Answer button");
            m_User.ClicksOn(CheckingBookPage.AddAnswerButton);

            Log("9. Add a text answer");
            m_User.SetsTextOfTo(CheckingBookPage.AnswerTextArea, "That is a good question.");

            Log("10.  Click save");
            m_User.ClicksOn(CheckingBookPage.SaveAnswerButton);

            Log("11.    Verify that the answer has been saved successfully");
            m_User.WaitsForVisible(CheckingBookPage.NumAnswersText);

            Log("12.    Verify that the answer added by the admin appears");
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.NumAnswersText).Contains("2 Answers"));

            // Note: My answer is first, the admin's answer is second.
            //       We are not allowed to like our own answer, so work with answer 2.
            Log("13.    Verify the like button appears before the answer");
            m_User.WaitsForVisible(CheckingBookPage.AnswerLikeButton(2));
            
            Log("14.    Click on the like button of answer saved by the admin");
            m_User.ClicksOn(CheckingBookPage.AnswerLikeButton(2));

            Log("15.    Verify that the like button turns to blue color");
            m_User.WaitsFor(() => m_User.GetsAttributeOf(CheckingBookPage.AnswerLikeButton(2), "class").Contains("liked"));

            Log("16.    Verify that the like count update to 1 (count +1)");
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.AnswerLikeCounts(2)) == "1");

            Log("17.    Click on the like button again");
            m_User.ClicksOn(CheckingBookPage.AnswerLikeButton(2));

            Log("18.    Like button color turns to gray color");
            m_User.WaitsFor(() => false == m_User.GetsAttributeOf(CheckingBookPage.AnswerLikeButton(2), "class").Contains("liked"));

            Log("19.    Verify that the like count update to 0 (count - 1)");
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.AnswerLikeCounts(2)) == "0");

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK164_LikeUnlikeOtherUserAnswer has completed!");
        }


        /// <dokimiondate>12/2/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK172_AddAndEditQuestionOnOverviewPage()
        {
            // Was TestLodge TC28
            Log("In DOK172_AddAndEditQuestionOnOverviewPage...");

            Log("Setup steps:");
            Log("1.Open the Paratext application.");
            Log("2.Click on the hamburger(menu) icon.");
            Log("3.Click on the “Switch to full menu” arrow.");
            Log("4.Click on ‘New Project.’");
            Log("5.Verify that the project properties dialog box appeared.");
            Log("6.Click on the “Edit” button in the Short Name.");
            Log("7.Verify that the “Edit full name” dialog box appeared.");
            Log("8.Enter the Project name as ‘Project SIL’ in the full name field.");
            Log("9.Click on the Ok button.");
            Log("10.Verify that the “Edit full name” dialog box disappeared.");
            Log("11.Select “French” as a project language in the Language dropdown.");
            Log("12.Select the project type as ‘Standard Translation’ in the Type of the project.");
            Log("13.Click the Register online button.");
            Log("14.Verify that the user is redirected to the registry page.");
            Log("15.Enter the details of the project and click ‘Register’.");
            Log("16.Verify that the project is registered successfully.");
            Log("17.Click on the project hamburger icon in the Paratext application.");
            Log("18.Click on the “Switch to full menu” arrow.");
            Log("19.Click on ‘Manage Books’ -> ‘Create Books’.");
            Log("20.Select the books(Genesis, Mathew, Ruth, etc.) to be created in the project and click ‘OK’.");
            Log("21.Verify that all the selected books have been created in the project.");
            Log("22.Click on the hamburger icon in the Paratext application.");
            Log("23.Click on ‘Send / Receive Projects’.");
            Log("24.Verify that the dialog box has the message “Paratext sent the entire project”.");
            Log("25.Close the dialog box by clicking the “Close” button.");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps");
            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/  ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the project \"Project SIL\".");
            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select the DBL resources or any project as the Source project.");
            Log("10.Verify that the \"Community Checking\" checkbox is checked.");
            Log("11.Click on the “Connect” button");
            Log("12.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["DraftingProjectName"]);

            Log("13.Click on Settings page");
            m_User.ClicksOn(PageCommon.Settings);

            Log("14.Check the Translation Suggestions check box");
            string checkboxClass = m_User.GetsAttributeOf(SettingsPage.TranslationSuggestionsCheckbox, "class");
            Assert.That(checkboxClass.Contains("checkbox--selected"), Is.False);
            m_User.ClicksOn(SettingsPage.TranslationSuggestionsCheckbox);

            Log("15.Verify that the Translation suggestions enable for the project");
            checkboxClass = m_User.GetsAttributeOf(SettingsPage.TranslationSuggestionsCheckbox, "class");
            Assert.That(checkboxClass.Contains("checkbox--selected"), Is.True);

            Log("16.Click on “Questions & Answers” from Navigation drawer");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("17.Click on the “Add Question” button");
            Thread.Sleep(TimeSpan.FromMilliseconds(3000));
            m_User.ClicksOn(CheckingBookPage.AddQuestionButton);

            Log("18.Select the Book, Chapter and verse from the drop-down");
            m_User.SetsTextOfTo(AddQuestionDialog.StartReferenceInput, "MAT 1:1");

            Log("19.Add a text question and Click Save button");
            string desiredQuestionText = "This is my question.";
            m_User.ClicksOn(AddQuestionDialog.QuestionText);
            m_User.SetsTextOfTo(AddQuestionDialog.QuestionText, desiredQuestionText);

            m_User.ClicksOn(AddQuestionDialog.SaveButton);
            m_User.WaitsFor(() => m_User.AsksIsVisible(AddQuestionDialog.QuestionText) == false);

            Log("20.Click on the Manage Questions from the navigation drawer");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);

            Log("21.Verify that the question created is appeared");
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.QuestionCount) == "1");

            Log("22.Click on the book in which the question created");
            m_User.ClicksOn(ManageQuestionsPage.BookIcon("Matthew"));
            m_User.ClicksOn(ManageQuestionsPage.ChapterIcon("Matthew", 1));

            Log("23.Verify that the question created in the book appears");
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.QuestionText("Matthew", 1, 1)).Contains(desiredQuestionText));

            Log("24.Click on the edit icon");
            m_User.ClicksOn(ManageQuestionsPage.EditQuestionButton("Matthew", 1, 1));

            Log("25.Verify that the user is able to edit the text question");
            // Add and Edit dialogs seem to be the same
            m_User.WaitsFor(() => m_User.AsksIsEnabled(AddQuestionDialog.QuestionText) == true);

            Log("26.Edit the text question and click Save");
            LocatorFillOptions fillOptions = new LocatorFillOptions();
            string newText = "The new version of the question?";
            m_User.SetsTextOfTo(AddQuestionDialog.QuestionText, newText);

            m_User.ClicksOn(AddQuestionDialog.SaveButton);

            Log("27.Verify that the question has been edited");
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.QuestionText("Matthew", 1, 1)).Contains(newText));

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK172_AddAndEditQuestionOnOverviewPage has completed!");
        }

        /// <dokimiondate>12/13/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK174_ArchivedQuestionsOnOverviewPage()
        {
            // Was TestLodge TC30
            Log("In DOK174_ArchivedQuestionsOnOverviewPage...");

            Log("Setup steps:");
            Log("1.Open the Paratext application.");
            Log("2.Click on the hamburger(menu) icon.");
            Log("3.Click on the “Switch to full menu” arrow.");
            Log("4.Click on ‘New Project.’");
            Log("5.Verify that the project properties dialog box appeared.");
            Log("6.Click on the “Edit” button in the Short Name.");
            Log("7.Verify that the “Edit full name” dialog box appeared.");
            Log("8.Enter the Project name as ‘Project SIL’ in the full name field.");
            Log("9.Click on the Ok button.");
            Log("10.Verify that the “Edit full name” dialog box disappeared.");
            Log("11.Select “French” as a project language in the Language dropdown.");
            Log("12.Select the project type as ‘Standard Translation’ in the Type of the project.");
            Log("13.Click the Register online button.");
            Log("14.Verify that the user is redirected to the registry page.");
            Log("15.Enter the details of the project and click ‘Register’.");
            Log("16.Verify that the project is registered successfully.");
            Log("17.Click on the project hamburger icon in the Paratext application.");
            Log("18.Click on the “Switch to full menu” arrow.");
            Log("19.Click on ‘Manage Books’ -> ‘Create Books’.");
            Log("20.Select the books(Genesis, Mathew, Ruth, etc.) to be created in the project and click ‘OK’.");
            Log("21.Verify that all the selected books have been created in the project.");
            Log("22.Click on the hamburger icon in the Paratext application.");
            Log("23.Click on ‘Send / Receive Projects’.");
            Log("24.Verify that the dialog box has the message “Paratext sent the entire project”.");
            Log("25.Close the dialog box by clicking the “Close” button.");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps:");
            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/  ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the project \"Project SIL\".");
            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select the DBL resources or any project as the Source project.");
            Log("10.Verify that the \"Community Checking\" checkbox is checked.");
            Log("11.Click on the “Connect” button");
            Log("12.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true);

            Log("13.Click on the Manage Questions from the navigation drawer");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);

            Log("14.Add a question by clicking on the “Add Question” button");
            Thread.Sleep(TimeSpan.FromMilliseconds(3000));
            m_User.ClicksOn(ManageQuestionsPage.AddQuestionButton);

            Log("   Select the Book, Chapter and verse from the drop-down");
            m_User.SetsTextOfTo(AddQuestionDialog.StartReferenceInput, "MAT 1:1");

            Log("   Add a text question and Click Save button");
            string desiredQuestionText = "This is my question.";
            m_User.ClicksOn(AddQuestionDialog.QuestionText);
            m_User.SetsTextOfTo(AddQuestionDialog.QuestionText, desiredQuestionText);

            m_User.ClicksOn(AddQuestionDialog.SaveButton);
            m_User.WaitsFor(() => m_User.AsksIsVisible(AddQuestionDialog.QuestionText) == false);

            Log("15.Verify that the question created is appeared in the manage questions page");
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.QuestionCount) == "1");

            Log("   Click on the book in which the question created");
            m_User.ClicksOn(ManageQuestionsPage.BookIcon("Matthew"));
            m_User.ClicksOn(ManageQuestionsPage.ChapterIcon("Matthew", 1));

            Log("16.    Click on the “Archive” button for the newly created question");
            m_User.ClicksOn(ManageQuestionsPage.ArchiveQuestionButton("Matthew", 1, 1));

            Log("17.Verify that the Archive confirmation message appears");
            ;       // I sent email to Santhosh saying there is no confirmation.

            Log("18.Click on the Archive button");
            ;

            Log("19.Verify that the Question has been moved to the Archived section at the bottom");
            // We need to expand the twisties to see the question:
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.ArchivedBookIcon);
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.ArchivedChapterIcon(1));
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.ArchivedQuestionText(1, 1)) == desiredQuestionText);

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK174_ArchivedQuestionsOnOverviewPage has completed!");
        }


        /// <dokimiondate>12/2/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK178_AddAndEditQuestionOnBookPage()
        {
            // Was TestLodge TC34
            Log("In DOK178_AddAndEditQuestionOnBookPage...");

            Log("Setup steps:");
            Log("1.Open the Paratext application.");
            Log("2.Click on the hamburger(menu) icon.");
            Log("3.Click on the “Switch to full menu” arrow.");
            Log("4.Click on ‘New Project.’");
            Log("5.Verify that the project properties dialog box appeared.");
            Log("6.Click on the “Edit” button in the Short Name.");
            Log("7.Verify that the “Edit full name” dialog box appeared.");
            Log("8.Enter the Project name as ‘Project SIL’ in the full name field.");
            Log("9.Click on the Ok button.");
            Log("10.Verify that the “Edit full name” dialog box disappeared.");
            Log("11.Select “French” as a project language in the Language dropdown.");
            Log("12.Select the project type as ‘Standard Translation’ in the Type of the project.");
            Log("13.Click the Register online button.");
            Log("14.Verify that the user is redirected to the registry page.");
            Log("15.Enter the details of the project and click ‘Register’.");
            Log("16.Verify that the project is registered successfully.");
            Log("17.Click on the project hamburger icon in the Paratext application.");
            Log("18.Click on the “Switch to full menu” arrow.");
            Log("19.Click on ‘Manage Books’ -> ‘Create Books’.");
            Log("20.Select the books(Genesis, Mathew, Ruth, etc.) to be created in the project and click ‘OK’.");
            Log("21.Verify that all the selected books have been created in the project.");
            Log("22.Enter the some text in verse for the book Genesis (GEN 1:1) ");
            Log("23.Click on the hamburger icon in the Paratext application.");
            Log("24.Click the “Switch to full menu” arrow.");
            Log("25.Click Project Settings > User Permissions.");
            Log("26.Verify that the User Setup dialog box opens.");
            Log("27.Select the “Select All” checkbox, then click the OK button.");
            Log("28.Click the OK button in the User Permissions dialog box.");
            Log("29.Click on the hamburger icon in the Paratext application.");
            Log("30.Click on ‘Send / Receive Projects’.");
            Log("31.Verify that the dialog box has the message “Paratext sent the entire project”.");
            Log("32.Close the dialog box by clicking the “Close” button.");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps");
            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/  ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the project \"Project SIL\".");
            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select the DBL resources or any project as the Source project.");
            Log("10.Verify that the \"Community Checking\" checkbox is checked.");
            Log("11.Click on the “Connect” button");
            Log("12.Wait for a few minutes ");
            Log("13.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["DraftingProjectName"]);

            Log("14. Navigate to the “Manage Questions” page under Community Checking.");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);

            Log("15. Click on the Add Question Button");
            // We need to wait some time or else the dialog doesn't know what books are in the project.
            Thread.Sleep(TimeSpan.FromMilliseconds(3000));
            m_User.ClicksOn(ManageQuestionsPage.AddQuestionButton);

            Log("16. Verify the New Question dialog box appeared");
            m_User.WaitsForVisible(AddQuestionDialog.StartReferenceInput);

            Log("17. Select the Scripture Reference and Choose the Book");
            m_User.ClicksOn(AddQuestionDialog.StartReferenceControl);

            Log("18. Choose any Chapter and Verse");
            m_User.SetsTextOfTo(AddQuestionDialog.StartReferenceInput, "MAT 1:1");

            Log("19. Choose “End Verse”");
            m_User.ClicksOn(AddQuestionDialog.EndReferenceControl);
            m_User.SetsTextOfTo(AddQuestionDialog.EndReferenceInput, "MAT 1:2");

            Log("20. Enter the Question Text or click the record button to record audio in the Question field");
            string desiredQuestionText = "This is my question.";
            m_User.ClicksOn(AddQuestionDialog.QuestionText);
            m_User.SetsTextOfTo(AddQuestionDialog.QuestionText, desiredQuestionText);

            Log("21. Click on the Save button");
            m_User.ClicksOn(AddQuestionDialog.SaveButton);

            Log("22. Verify the Question is added with text in the overview page without any issues");
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.BookIcon("Matthew"));
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.ChapterIcon("Matthew", 1));

            string questionFromSf = m_User.GetsTextOf(ManageQuestionsPage.QuestionText("Matthew", 1, 1));
            Assert.That(questionFromSf, Is.EqualTo(desiredQuestionText), "Question matches what was set.");

            Log("23. Navigate to the “Questions & Answers” page.");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("24. Click on the Add Question Button");
            m_User.ClicksOn(CheckingBookPage.AddQuestionButton);

            Log("25. Select the Scripture reference dropdown listbox");
            m_User.ClicksOn(AddQuestionDialog.StartReferenceControl);

            Log("26. Choose Book, Chapter and Verse");
            m_User.SetsTextOfTo(AddQuestionDialog.StartReferenceInput, "MAT 1:3");

            Log("27. Choose “End Verse”");
            m_User.ClicksOn(AddQuestionDialog.EndReferenceControl);
            m_User.SetsTextOfTo(AddQuestionDialog.EndReferenceInput, "MAT 1:3");

            Log("28. Enter the Question Text in Question field");
            desiredQuestionText = "This is my other question.";
            m_User.ClicksOn(AddQuestionDialog.QuestionText);
            m_User.SetsTextOfTo(AddQuestionDialog.QuestionText, desiredQuestionText);

            Log("29. Click on the Save button");
            m_User.ClicksOn(AddQuestionDialog.SaveButton);

            Log("30. Verify the Question is added with text in the Book page without any issues");
            questionFromSf = m_User.GetsTextOf(CheckingBookPage.QuestionText(2));
            Assert.That(questionFromSf, Is.EqualTo(desiredQuestionText), "Question matches what was set.");

            Log("31. Navigate to the Question that is added recently on the book page");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            m_User.ClicksOn(CheckingBookPage.QuestionText(2));

            Log("32. Click on the Edit button under question(that is added recently on the book page)");
            m_User.ClicksOn(CheckingBookPage.EditQuestionButton);

            Log("33. Edit the Question text by adding some more text in the question field");
            string addedText = " More questioning.";
            m_User.AddsTextTo(AddQuestionDialog.QuestionText, addedText);
            desiredQuestionText += addedText;

            Log("34. Click on the Save button");
            m_User.ClicksOn(AddQuestionDialog.SaveButton);

            Log("35. Verify the Question is added with the updated text in the Book or Overview page without any issues");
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

            Log("DOK178_AddAndEditQuestionOnBookPage has completed!");
        }


        /// <dokimiondate>12/2/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK179_ArchivedQuestionsOnBookPage()
        {
            // Was TestLodge TC35
            Log("In DOK179_ArchivedQuestionsOnBookPage...");

            Log("Setup steps:");
            Log("1.Open the Paratext application.");
            Log("2.Click on the hamburger(menu) icon.");
            Log("3.Click on the “Switch to full menu” arrow.");
            Log("4.Click on ‘New Project.’");
            Log("5.Verify that the project properties dialog box appeared.");
            Log("6.Click on the “Edit” button in the Short Name.");
            Log("7.Verify that the “Edit full name” dialog box appeared.");
            Log("8.Enter the Project name as ‘Project SIL’ in the full name field.");
            Log("9.Click on the Ok button.");
            Log("10.Verify that the “Edit full name” dialog box disappeared.");
            Log("11.Select “French” as a project language in the Language dropdown.");
            Log("12.Select the project type as ‘Standard Translation’ in the Type of the project.");
            Log("13.Click the Register online button.");
            Log("14.Verify that the user is redirected to the registry page.");
            Log("15.Enter the details of the project and click ‘Register’.");
            Log("16.Verify that the project is registered successfully.");
            Log("17.Click on the project hamburger icon in the Paratext application.");
            Log("18.Click on the “Switch to full menu” arrow.");
            Log("19.Click on ‘Manage Books’ -> ‘Create Books’.");
            Log("20.Select the books(Genesis, Mathew, Ruth, etc.) to be created in the project and click ‘OK’.");
            Log("21.Verify that all the selected books have been created in the project.");
            Log("22.Enter the some text in verse for the book Genesis (GEN 1:1) ");
            Log("23.Click on the hamburger icon in the Paratext application.");
            Log("24.Click the “Switch to full menu” arrow.");
            Log("25.Click Project Settings > User Permissions.");
            Log("26.Verify that the User Setup dialog box opens.");
            Log("27.Select the “Select All” checkbox, then click the OK button.");
            Log("28.Click the OK button in the User Permissions dialog box.");
            Log("29.Click on the hamburger icon in the Paratext application.");
            Log("30.Click on ‘Send / Receive Projects’.");
            Log("31.Verify that the dialog box has the message “Paratext sent the entire project”.");
            Log("32.Close the dialog box by clicking the “Close” button.");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps");
            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/  ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the project \"Project SIL\".");
            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select the DBL resources or any project as the Source project.");
            Log("10.Verify that the \"Community Checking\" checkbox is checked.");
            Log("11.Click on the “Connect” button");
            Log("12.Wait for a few minutes ");
            Log("13.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["DraftingProjectName"]);

            Log("14. Select the project which already has a community checker task and transcelelator import dialog.");
            m_Task.SetUpTestCase(true);

            Log("Action Steps:");
            Log("15. Navigate to the “Manage Questions” page under Community Checking.");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);

            Log("16. Click on the Add Question Button");
            // We need to wait some time or else the dialog doesn't know what books are in the project.
            Thread.Sleep(TimeSpan.FromMilliseconds(3000));
            m_User.ClicksOn(ManageQuestionsPage.AddQuestionButton);

            Log("17. Verify the New Question dialog box appeared");
            m_User.WaitsForVisible(AddQuestionDialog.StartReferenceInput);

            Log("18. Select the Scripture Reference and Choose the Book");
            m_User.ClicksOn(AddQuestionDialog.StartReferenceControl);

            Log("19. Choose any Chapter and Verse");
            m_User.SetsTextOfTo(AddQuestionDialog.StartReferenceInput, "MAT 1:1");

            Log("20. Choose “End Verse”");
            m_User.ClicksOn(AddQuestionDialog.EndReferenceControl);
            m_User.SetsTextOfTo(AddQuestionDialog.EndReferenceInput, "MAT 1:2");

            Log("21. Enter the Question Text in Question field");
            string desiredQuestionText = "This is my question.";
            m_User.ClicksOn(AddQuestionDialog.QuestionText);
            m_User.SetsTextOfTo(AddQuestionDialog.QuestionText, desiredQuestionText);

            Log("22. Click on the Save button");
            m_User.ClicksOn(AddQuestionDialog.SaveButton);

            Log("23. Verify the Question is added with text in the overview page without any issues");
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.BookIcon("Matthew"));
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.ChapterIcon("Matthew", 1));

            string questionFromSf = m_User.GetsTextOf(ManageQuestionsPage.QuestionText("Matthew", 1, 1));
            Assert.That(questionFromSf, Is.EqualTo(desiredQuestionText), "Question matches what was set.");

            Log("24. Click the “Questions & Answers” in the navigation drawer.");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("25.Verify some questions appear in the questions pane.");
            questionFromSf = m_User.GetsTextOf(CheckingBookPage.QuestionText(1));
            Assert.That(questionFromSf, Is.EqualTo(desiredQuestionText), "Question matches what was set.");

            Log("26. Click on the Add Question Button");
            // Sometimes the Add Question dialog didn't know we had a book.
            Thread.Sleep(TimeSpan.FromMilliseconds(3000));
            m_User.ClicksOn(CheckingBookPage.AddQuestionButton);

            Log("27. Select the Scripture reference dropdown listbox");
            m_User.ClicksOn(AddQuestionDialog.StartReferenceControl);

            Log("28. Choose Book, Chapter and Verse");
            m_User.SetsTextOfTo(AddQuestionDialog.StartReferenceInput, "MAT 1:1");

            Log("29. Choose “End Verse”");
            m_User.ClicksOn(AddQuestionDialog.EndReferenceControl);
            m_User.SetsTextOfTo(AddQuestionDialog.EndReferenceInput, "MAT 1:2");

            Log("30. Enter the Question Text in Question field");
            desiredQuestionText = "This is my second question.";
            m_User.ClicksOn(AddQuestionDialog.QuestionText);
            m_User.SetsTextOfTo(AddQuestionDialog.QuestionText, desiredQuestionText);

            Log("31. Click on the Save button");
            m_User.ClicksOn(AddQuestionDialog.SaveButton);

            Log("32. Verify the Question is added with text in the book page without any issues");
            questionFromSf = m_User.GetsTextOf(CheckingBookPage.QuestionText(2));
            Assert.That(questionFromSf, Is.EqualTo(desiredQuestionText), "Question matches what was set.");

            Log("33. Click on the Archive button under the question. (that is created recently on the book page)");
            m_User.ClicksOn(CheckingBookPage.ArchiveQuestionButton);

            Log("34. Verify that the question is archived and moved to the \"Archived Questions\" on the Overview page.");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);
            // We need to expand the twisties to see the question:
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.ArchivedBookIcon);
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.ArchivedChapterIcon(1));

            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.ArchivedQuestionText(1, 1)) == desiredQuestionText);

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK179_ArchivedQuestionsOnBookPage has completed!");
        }


        /// <dokimiondate>12/2/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK185_CreateQforBook2FromBook1()
        {
            // Was TestLodge TC41
            Log("In DOK185_CreateQforBook2FromBook1...");

            Log("Setup steps:");
            Log("1.Open the Paratext application.");
            Log("2.Click on the hamburger(menu) icon.");
            Log("3.Click on the “Switch to full menu” arrow.");
            Log("4.Click on ‘New Project.’");
            Log("5.Verify that the project properties dialog box appeared.");
            Log("6.Click on the “Edit” button in the Short Name.");
            Log("7.Verify that the “Edit full name” dialog box appeared.");
            Log("8.Enter the Project name as ‘Project SIL’ in the full name field.");
            Log("9.Click on the Ok button.");
            Log("10.Verify that the “Edit full name” dialog box disappeared.");
            Log("11.Select “French” as a project language in the Language dropdown.");
            Log("12.Select the project type as ‘Standard Translation’ in the Type of the project.");
            Log("13.Click the Register online button.");
            Log("14.Verify that the user is redirected to the registry page.");
            Log("15.Enter the details of the project and click ‘Register’.");
            Log("16.Verify that the project is registered successfully.");
            Log("17.Click on the project hamburger icon in the Paratext application.");
            Log("18.Click on the “Switch to full menu” arrow.");
            Log("19.Click on ‘Manage Books’ -> ‘Create Books’.");
            Log("20.Select the books(Genesis, Mathew, Ruth, etc.) to be created in the project and click ‘OK’.");
            Log("21.Verify that all the selected books have been created in the project.");
            Log("22.Click on the hamburger icon in the Paratext application.");
            Log("23.Click on ‘Send / Receive Projects’.");
            Log("24.Verify that the dialog box has the message “Paratext sent the entire project”.");
            Log("25.Close the dialog box by clicking the “Close” button.");
            Log("   Automation does none of the above; it uses an existing Paratext project.");



            Log("Action Steps");
            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/  ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the project \"Project SIL\".");
            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select the DBL resources or any project as the Source project.");
            Log("10.Verify that the \"Community Checking\" checkbox is checked.");
            Log("11.Click on the “Connect” button");
            Log("12.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["DraftingProjectName"]);

            Log("13.Navigate to the “Manage Questions” page under Community Checking.");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);

            Log("14.Add two questions by clicking on the “Add Question” button.");
            string questionOneText = "The first question?";
            string questionTwoText = "The second question?";
            m_Task.AddQuestion("MAT 2:10", "MAT 2:10", questionOneText);
            m_Task.AddQuestion("MAT 2:12", "MAT 2:13", questionTwoText);

            Log("15.  Click the “Questions & Answers” in the navigation drawer.");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("16.Verify that the questions created in the “Manage Questions” page appeared");
            m_User.WaitsForVisible(CheckingBookPage.SelectQuestion(1));
            m_User.WaitsForVisible(CheckingBookPage.SelectQuestion(2));
            string numberQ = m_User.GetsTextOf(CheckingBookPage.NumberQuestions);
            Assert.That(numberQ, Contains.Substring("2"), "There should be 2 questions");

            Log("17. Click on the Add Question Button");
            Thread.Sleep(TimeSpan.FromMilliseconds(3000));
            m_User.ClicksOn(CheckingBookPage.AddQuestionButton);

            Log("18. Verify the New Question dialog box appeared");
            Log("19. Enter the book 2 chapter and verse number(e.g 2PE 1:1) in the \"Scripture reference\" box.");
            m_User.ClicksOn(AddQuestionDialog.StartReferenceControl);
            m_User.SetsTextOfTo(AddQuestionDialog.StartReferenceInput, "MRK 1:2");

            Log("20. Verify there is no error appearing in red color under the box.");
            // Click in question text, wait, check for StartReferenceError is NOT visible
            m_User.ClicksOn(AddQuestionDialog.QuestionText);
            Thread.Sleep(TimeSpan.FromSeconds(1));
            bool visible = m_User.AsksIsVisible(AddQuestionDialog.StartReferenceError);
            Assert.That(visible, Is.False, "Error should not appear");

            Log("21. Enter some text in the \"Question\" box.");
            string desiredQuestionText = "This is a very important question.";
            m_User.ClicksOn(AddQuestionDialog.QuestionText);
            m_User.SetsTextOfTo(AddQuestionDialog.QuestionText, desiredQuestionText);

            Log("22. Verify there is no error appearing in red color under the box.");
            // Click in end ref, wait, check for //mat-error[contains(text(),'Required')] is NOT visible
            m_User.ClicksOn(AddQuestionDialog.EndReferenceControl);
            Thread.Sleep(TimeSpan.FromSeconds(1));
            visible = m_User.AsksIsVisible(AddQuestionDialog.QuestionTextError);
            Assert.That(visible, Is.False, "Error should not appear");

            Log("23. Click the \"Save\" button on the \"New Question\" dialog.");
            m_User.ClicksOn(AddQuestionDialog.SaveButton);

            Log("24. Verify the newly added question for book 2 (e.g 1JN 1:1) appeared in the question pane.");
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.BookName) == "Mark");
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.NumberQuestions) == "(1)");
            m_User.WaitsForVisible(CheckingBookPage.SelectQuestion(1));
            visible = m_User.AsksIsVisible(CheckingBookPage.SelectQuestion(2));
            Assert.That(visible, Is.False, "There should not be a second question");

            Log("#Cleanup");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK185_CreateQforBook2FromBook1 has completed!");
        }


        /// <dokimiondate>12/2/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK190_RepublishQuestions()
        {
            // Was TestLodge TC47
            Log("In DOK190_RepublishQuestions...");

            Log("Setup steps:");
            Log("1.Open the Paratext application.");
            Log("2.Click on the hamburger(menu) icon.");
            Log("3.Click on the “Switch to full menu” arrow.");
            Log("4.Click on ‘New Project.’");
            Log("5.Verify that the project properties dialog box appeared.");
            Log("6.Click on the “Edit” button in the Short Name.");
            Log("7.Verify that the “Edit full name” dialog box appeared.");
            Log("8.Enter the Project name as ‘Project SIL’ in the full name field.");
            Log("9.Click on the Ok button.");
            Log("10.Verify that the “Edit full name” dialog box disappeared.");
            Log("11.Select “French” as a project language in the Language dropdown.");
            Log("12.Select the project type as ‘Standard Translation’ in the Type of the project.");
            Log("13.Click the Register online button.");
            Log("14.Verify that the user is redirected to the registry page.");
            Log("15.Enter the details of the project and click ‘Register’.");
            Log("16.Verify that the project is registered successfully.");
            Log("17.Click on the project hamburger icon in the Paratext application.");
            Log("18.Click on the “Switch to full menu” arrow.");
            Log("19.Click on ‘Manage Books’ -> ‘Create Books’.");
            Log("20.Select the books(Genesis, Mathew, Ruth, etc.) to be created in the project and click ‘OK’.");
            Log("21.Verify that all the selected books have been created in the project.");
            Log("22.Click on the hamburger icon in the Paratext application.");
            Log("23.Click on ‘Send / Receive Projects’.");
            Log("24.Verify that the dialog box has the message “Paratext sent the entire project”.");
            Log("25.Close the dialog box by clicking the “Close” button.");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps");
            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/  ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the project \"Project SIL\".");
            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select the DBL resources or any project as the Source project.");
            Log("10.Verify that the \"Community Checking\" checkbox is checked.");
            Log("11.Click on the “Connect” button");
            Log("12.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["DraftingProjectName"]);

            Log("13.  Navigate to the “Manage Questions” page under Community Checking.");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);

            Log("14.Add two questions by clicking on the “Add Question” button.");
            string questionOneText = "The first question?";
            string questionTwoText = "The second question?";
            m_Task.AddQuestion("MAT 2:10", "MAT 2:10", questionOneText);
            m_Task.AddQuestion("MAT 2:12", "MAT 2:13", questionTwoText);

            Log("15.    Verify that the added questions appeared under the “Manage Questions”");
            string locator = ManageQuestionsPage.BookQuestionsCount("Matthew");
            m_User.WaitsFor(() => m_User.GetsTextOf(locator).Contains("2 questions"));

            Log("16.  Navigate to the book and chapter row");
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.BookIcon("Matthew"));
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.ChapterIcon("Matthew", 2));

            Log("      Verify questions appear");
            m_User.WaitsFor(() => m_User.GetsCountOf(ManageQuestionsPage.QuestionsAreaQuestions("Matthew", 2)) == 2);

            Log("17.  Verify the archive button appears.");
            m_User.WaitsForVisible(ManageQuestionsPage.ArchiveBookButton("Matthew"));
            m_User.WaitsForVisible(ManageQuestionsPage.ArchiveQuestionButton("Matthew", 2, 1));
            m_User.WaitsForVisible(ManageQuestionsPage.ArchiveQuestionButton("Matthew", 2, 2));

            Log("18.  Click the archive button.");
            m_User.ClicksOn(ManageQuestionsPage.ArchiveBookButton("Matthew"));

            Log("     Click the confirm archive button.");
            m_User.ClicksOn(ManageQuestionsPage.ConfirmArchiveButton);

            Log("19.  Verify the question moved in the \"Archived Questions\" pane.");
            m_User.WaitsFor(() => m_User.GetsCountOf(ManageQuestionsPage.QuestionsAreaQuestions("Matthew", 2)) == 0);

            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.ArchivedBookIcon);
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.ArchivedChapterIcon(1));

            m_User.WaitsFor(() => m_User.GetsCountOf(ManageQuestionsPage.ArchivedAreaQuestions) == 2);

            Log("20.  Navigate to the \"Archived Questions\" pane.");
            // We are there already

            Log("21.  Navigate to the book and chapter row");
            // We are there already

            Log("22.  Verify the republish button appears.");
            m_User.WaitsForVisible(ManageQuestionsPage.RepublishButton(2));

            Log("23.  Click the republish button.");
            m_User.ClicksOn(ManageQuestionsPage.RepublishButton(2));

            Log("24.  Verify the question moved in the \"Manage Questions\" pane.");
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.BookIcon("Matthew"));
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.ChapterIcon("Matthew", 2));

            m_User.WaitsFor(() => m_User.GetsCountOf(ManageQuestionsPage.QuestionsAreaQuestions("Matthew", 2)) == 1);
            m_User.WaitsFor(() => m_User.GetsCountOf(ManageQuestionsPage.ArchivedAreaQuestions) == 1);


            Log("#Cleanup");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK190_RepublishQuestions has completed!");
        }


        /// <dokimiondate>10/4/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK192_TranslateTaskWithSourceText()
        {
            // Was TestLodge TC49
            Log("In DOK192_TranslateTaskWithSourceText...");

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

            Log("DOK192_TranslateTaskWithSourceText has completed!");
        }


        /// <dokimiondate>10/4/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK193_AddingCommunityCheckingTask()
        {
            // Was TestLodge TC50
            Log("In DOK193_AddingCommunityCheckingTask...");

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

            Log("DOK193_AddingCommunityCheckingTask has completed!");
        }


        /// <dokimiondate>10/4/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK194_EnterVerseInQuillBox()
        {
            // Was TestLodge TC51
            Log("In DOK194_EnterVerseInQuillBox...");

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

            Log("6.Verify the Dropdown list box is displayed with a list of projects");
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

            Log("23.Enter some text in the empty 1 to 15 verse boxes");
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

            Log("DOK194_EnterVerseInQuillBox has completed!");
        }


        /// <dokimiondate>10/4/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK195_RetrainSegments()
        {
            // Was TestLodge TC52
            Log("In DOK195_RetrainSegments...");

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

            Log("6.Verify the Dropdown list box is displayed with a list of projects");
            Log("7.Select the Paratext project in the dropdown list box");
            Log("8.Verify the Project Settings section is displayed");
            Log("9.Verify the Source text field is displayed");
            ConnectProjectPage.SelectSourceProject(m_User);

            Log("10.Select the source Project in the Source text field");
            m_User.ClicksOn(ConnectProjectPage.SourceTextSelector(1));

            Log("11.Verify the translation suggestions checkbox is displayed as unchecked");
            string checkboxClass = m_User.GetsAttributeOf(ConnectProjectPage.TranslationSuggestionsCheckState, "class");
            Assert.That(checkboxClass.Contains("checkbox-checked"), Is.False);

            Log("12.Check the Translate Suggestion field checkbox");
            m_User.ClicksOn(ConnectProjectPage.TranslationSuggestionsClickTarget);

            Log("13.Check the Community Checking check box");
            checkboxClass = m_User.GetsAttributeOf(ConnectProjectPage.CommunityCheckingCheckbox, "class");
            if (false == checkboxClass.Contains("checkbox-checked"))
            {
                m_User.ClicksOn(ConnectProjectPage.CommunityCheckingCheckbox);
            }

            Log("14.Click on the Connect button");
            m_User.ClicksOn(ConnectProjectPage.ConnectProjectButton);

            Log("15.Verify the Paratext project is connected successfully");
            LocatorTextContentOptions textOptions = new() { Timeout = 300 * 1000 }; // 5 minutes in milliseconds
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectName, null, textOptions).Contains(Settings["ProjectName"]));

            Log("16.Verify the URL changes to the project URL");
            m_User.WaitsForUrl(ProjectsPage.UrlSuffix, false, 120);

            Log("17.Verify that the “Translate” task had an \"Edit & Review\" in the Navigation drawer.");
            m_User.WaitsForVisible(PageCommon.TranslateEditAndReview);

            Log("18.Verify the “Community Checking” task should appear in the Navigation drawer");
            m_User.WaitsForVisible(PageCommon.CommunityCheckingSection);

            Log("19.Verify the “Synchronize, settings, and users” pages should appear in the Navigation drawer");
            m_User.WaitsForVisible(PageCommon.Synchronize);
            m_User.WaitsForVisible(PageCommon.Settings);
            m_User.WaitsForVisible(PageCommon.Users);

            Log("20.Navigate to the “Edit & Review” page under the translation task.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);

            Log("21.Select a book by clicking the books list box that has an empty chapter.");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Matthew"));

            Log("22.Select the empty chapter by clicking the list box. ");
            // Chapter 1 has some content; Chapter 2 is empty
            m_User.ClicksOn(TranslatePage.ChapterSelector);
            m_User.ClicksOn(TranslatePage.SelectChapter(2));

            // Give JavaScript for the page time to load...
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("23.Enter some text in the empty 1 to 15 verse boxes");
            string[] verses = TranslatePage.EnterVerseText(2, m_User);

            Log("24.Refresh the page by pressing the F5 key");
            m_User.RefreshesPage();

            Log("25.Verify the entered text saved in the verse boxes");
            TranslatePage.CheckVerses(m_User, 2, verses);

            Log("26.Navigate to the “Overview” page under the translation task");
            m_User.ClicksOn(PageCommon.TranslateOverview);

            Log("27.Verify the trained segments count in the “Suggestion Engine”");
            string trainedSegmentsCount = m_User.GetsTextOf(TranslatePage.TrainedSegmentCount);

            // Sometimes gets stuck training and shows zero trained segments:
            if (trainedSegmentsCount == "0")
            {
                Log("Trained count was zero, so going to different page and back again");
                m_User.ClicksOn(PageCommon.TranslateEditAndReview);
                Thread.Sleep(TimeSpan.FromSeconds(1));

                m_User.ClicksOn(PageCommon.TranslateOverview);
                Thread.Sleep(TimeSpan.FromSeconds(1));
            }

            Log("28.Click the “Retrain” button");
            m_User.QuickClicks(TranslatePage.RetrainButton);

            Log("29.Verify the “Progress” appears in the “Suggestion Engine”");
            m_User.WaitsFor(() => m_User.GetsTextOf(TranslatePage.RetrainButton).Contains("Training..."));

            // We may need to go back and forth to get the retraining to complete and show:
            Thread.Sleep(TimeSpan.FromSeconds(5));
            if (m_User.GetsTextOf(TranslatePage.TrainedSegmentCount) == trainedSegmentsCount)
            {
                Log("Trained count didn't change, so going to different page and back again");
                m_User.ClicksOn(PageCommon.TranslateEditAndReview);
                Thread.Sleep(TimeSpan.FromSeconds(2));

                m_User.ClicksOn(PageCommon.TranslateOverview);
            }

            Log("30.Verify the retrained counts increased in the “Suggestion Engine”");
            try
            {
                m_User.WaitsFor(() => m_User.GetsTextOf(TranslatePage.TrainedSegmentCount) != trainedSegmentsCount, 300);
            }
            catch
            {
                Assert.Fail("The trained counts did not increase when retrained. See SF-2740");
            }

            Log("31.Logout from the Project Administrator");
            // We won't log out since we login in the Cleanup

            Log("Cleanup steps");
            // Done in TearDown

            Log("DOK195_RetrainSegments has completed!");
        }

        /// <dokimiondate>10/4/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK196_ProgressOfBookInOverview()
        {
            // Was TestLodge TC53
            Log("In DOK196_ProgressOfBookInOverview...");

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

            Log("6.Verify the Dropdown list box is displayed with a list of projects");
            Log("7.Select the Paratext project in the dropdown list box");
            Log("8.Verify the Project Settings section is displayed");
            Log("9.Verify the Source text field is displayed");
            ConnectProjectPage.SelectSourceProject(m_User);

            Log("10.Select the source Project in the Source text field");
            m_User.ClicksOn(ConnectProjectPage.SourceTextSelector(1));

            Log("11.Verify the translation suggestions checkbox is displayed as unchecked");
            string checkboxClass = m_User.GetsAttributeOf(ConnectProjectPage.TranslationSuggestionsCheckState, "class");
            Assert.That(checkboxClass.Contains("checkbox-checked"), Is.False);

            Log("12.Check the Translate Suggestion field checkbox");
            m_User.ClicksOn(ConnectProjectPage.TranslationSuggestionsClickTarget);

            Log("13.Check the Community Checking check box");
            checkboxClass = m_User.GetsAttributeOf(ConnectProjectPage.CommunityCheckingCheckbox, "class");
            if (false == checkboxClass.Contains("checkbox-checked"))
            {
                m_User.ClicksOn(ConnectProjectPage.CommunityCheckingCheckbox);
            }

            Log("14.Click on the Connect button");
            m_User.ClicksOn(ConnectProjectPage.ConnectProjectButton);

            Log("15.Verify the Paratext project is connected successfully");
            LocatorTextContentOptions textOptions = new() { Timeout = 300 * 1000 }; // 5 minutes in milliseconds
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectName, null, textOptions).Contains(Settings["ProjectName"]));

            Log("16.Verify the URL changes to the project URL");
            m_User.WaitsForUrl(ProjectsPage.UrlSuffix, false, 120);

            Log("17.Verify that the “Translate” task had an \"Edit & Review\" in the Navigation drawer.");
            m_User.WaitsForVisible(PageCommon.TranslateEditAndReview);

            Log("18.Verify the “Community Checking” task should appear in the Navigation drawer");
            m_User.WaitsForVisible(PageCommon.CommunityCheckingSection);

            Log("19.Verify the “Synchronize, settings, and users” pages should appear in the Navigation drawer");
            m_User.WaitsForVisible(PageCommon.Synchronize);
            m_User.WaitsForVisible(PageCommon.Settings);
            m_User.WaitsForVisible(PageCommon.Users);

            Log("20.Navigate to the “Edit & Review” page under the translation task.");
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

            Log("23.Enter some text in the empty 1 to 15 verse boxes");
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

            Log("24.Refresh the page by pressing the F5 key");
            m_User.RefreshesPage();

            Log("25.Verify the entered text saved in the verse boxes");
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

            Log("26.Navigate to the “Overview” page under the translation task.");
            m_User.ClicksOn(PageCommon.TranslateOverview);

            Log("27.Verify the trained segments count in the “Suggestion Engine”.");
            string trainedSegmentsCount = m_User.GetsTextOf(TranslatePage.TrainedSegmentCount);

            // Sometimes gets stuck training and shows zero trained segments:
            if (trainedSegmentsCount == "0")
            {
                m_User.ClicksOn(PageCommon.TranslateEditAndReview);
                Thread.Sleep(TimeSpan.FromSeconds(1));

                m_User.ClicksOn(PageCommon.TranslateOverview);
                Thread.Sleep(TimeSpan.FromSeconds(1));
            }

            Log("28.Observe the edited book count segment in the “Progress” pane.");
            string countText = m_User.GetsTextOf(TranslatePage.BookStatus(1));

            Log("29.Observe the progress circle range in the book.");
            // TODO

            Log("30.Click the “Retrain” button.");
            LocatorClickOptions options = new LocatorClickOptions { Timeout = 5 * 60 * 1000 };
            m_User.QuickClicks(TranslatePage.RetrainButton, null, options);

            Log("31.Verify the “Progress” appeared in the “Suggestion Engine”.");
            m_User.WaitsFor(() => m_User.GetsTextOf(TranslatePage.RetrainButton).Contains("Training..."));

            // We may need to go back and forth to get the retraining to complete and show:
            Thread.Sleep(TimeSpan.FromSeconds(5));
            if (m_User.GetsTextOf(TranslatePage.TrainedSegmentCount) == trainedSegmentsCount)
            {
                m_User.ClicksOn(PageCommon.TranslateEditAndReview);
                Thread.Sleep(TimeSpan.FromSeconds(2));

                m_User.ClicksOn(PageCommon.TranslateOverview);
            }

            Log("322.Verify the retrained counts increased in the “Suggestion Engine”.");
            try
            {
                m_User.WaitsFor(() => m_User.GetsTextOf(TranslatePage.TrainedSegmentCount) != trainedSegmentsCount, 300);
            }
            catch
            {
                Assert.Fail("The trained counts did not increase when retrained. See SF-2740");
            }

            Log("33.Verify the edited book count segment in the “Progress” pane.");
            Assert.That(m_User.GetsTextOf(TranslatePage.BookStatus(1)), Is.EqualTo(countText), "Progress should match after retraining");

            Log("34.Verify the progress circle range increased in the book.");
            // TODO

            Log("35.Log out from the Project administrator.");
            // We won't log out since we login in the Cleanup

            Log("Cleanup steps");
            // Done in TearDown

            Log("DOK196_ProgressOfBookInOverview has completed!");
        }


        /// <dokimiondate>10/4/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK200_RemovingTranslateSuggestion()
        {
            // Was TestLodge TC57
            Log("In DOK200_RemovingTranslateSuggestion...");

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

            Log("DOK200_RemovingTranslateSuggestion has completed!");
        }


        /// <dokimiondate>8/23/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK201_VerifyLocalization()
        {
            // Was TestLodge TC58
            Log("In DOK201_VerifyLocalization...");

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

            Log("DOK201_VerifyLocalization has completed!");
        }



        /// <dokimiondate>8/23/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK202_PageNotFound()
        {
            // Was TestLodge TC59
            Log("In DOK202_PageNotFound...");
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

            Log("DOK202_PageNotFound has completed!");
        }


        /// <dokimiondate>8/23/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK213_CheckSettingsAfterNavigaton()
        {
            // Was TestLodge TC88
            Log("In DOK213_CheckSettingsAfterNavigaton...");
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

            Log("DOK213_CheckSettingsAfterNavigaton has completed!");
        }

        /// <dokimiondate>8/23/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK214_TaskStateWhenSettingsChange()
        {
            // Was TestLodge TC89
            Log("In DOK214_TaskStateWhenSettingsChange...");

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

            Log("DOK214_TaskStateWhenSettingsChange has completed!");
        }


        /// <dokimiondate>8/23/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK215_SelectSourceProject()
        {
            // Was TestLodge TC90
            Log("In DOK215_SelectSourceProject...");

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

            Log("DOK215_SelectSourceProject has completed!");
        }


        /// <dokimiondate>10/4/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK216_SeeOthersAnswers()
        {
            // Was TestLodge TC93
            Log("In DOK216_SeeOthersAnswers...");

            Log("1.Open the Paratext application");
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
            // We do not do the login, but use the link as a guest.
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
            m_User.SetsTextOfTo(CheckingBookPage.AnswerTextArea, "This is my final answer");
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
            // We do not do the login, but use the link as a guest.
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
            m_User.SetsTextOfTo(CheckingBookPage.AnswerTextArea, "This is my best answer");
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


            Log("DOK216_SeeOthersAnswers has completed!");
        }


        /// <dokimiondate>10/4/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK219_BulkImport()
        {
            // Was TestLodge TC96
            Log("In DOK219_BulkImport");

            Log("1.Open the Paratext application");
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

            Log("DOK219_BulkImport has completed!");
        }

        /// <dokimiondate>10/4/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK226_CancelInvite()
        {
            // Was TestLodge TC106
            Log("In DOK226_CancelInvite...");

            Log("Setup");
            Log("1.Open the Paratext application");
            Log("2.Create a new project as “GermanyProj” by clicking the Project/ New Project.");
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

            Log("Action steps");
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

            Log("18.Navigate to the Users page by clicking on the Users menu");
            m_User.ClicksOn(PageCommon.Users);

            Log("19.Enter the email id of the checker user in the Email box under the “Invite people” section");
            m_User.SetsTextOfTo(UsersPage.EmailInput, "foo@example.com");

            Log("20.Select the “Community checker” in the “Role” list box");
            m_User.ClicksOn(UsersPage.RoleSelector);
            m_User.ClicksOn(UsersPage.ChooseCommChecker);

            Log("21.Select the language as English in the “Invitation language” list box");
            m_User.ClicksOn(UsersPage.InviteLanguage);
            m_User.ClicksOn(UsersPage.ChooseEnglish);

            Log("22.Click on the Send button");
            m_User.ClicksOn(UsersPage.SendButton);

            Log("23.Verify the message “An invitation email has been sent to “Email address” is displayed on the “snack bar”");
            m_User.WaitsForVisible(UsersPage.SnackBar);
            Assert.That(m_User.GetsTextOf(UsersPage.SnackBar), Contains.Substring("An invitation email has been sent"), "Invite sent message should be sent");

            Log("24.Verify the user’s status is displayed as “Awaiting response from “Email address” has added in the user’s list");
            m_User.WaitsFor(() => m_User.GetsTextOf(UsersPage.NewUserStatus).Contains("Awaiting response"));

            Log("25.Verify the user’s role is displayed as “Community checker”");
            m_User.WaitsFor(() => m_User.GetsTextOf(UsersPage.NewUserRole).Contains("Community Checker"));

            Log("26.Click on the three - dot menu option");
            m_User.ClicksOn(UsersPage.NewUserOptions);

            Log("27.Verify the Cancel Invite button is displayed");
            m_User.WaitsForVisible(UsersPage.NewUserCancelInvite);

            Log("28.Click on the Cancel button for invited users");
            m_User.ClicksOn(UsersPage.NewUserCancelInvite);

            Log("29.Verify the Invitation has been removed for the checker user from the User’s page");
            m_User.WaitsFor(() => m_User.GetsCountOf(UsersPage.UserRows) == 1);

            Log("30.Logout from the Project Administrator");
            // Don't; we use Administrator to do the cleanup in TearDown

            Log("Cleanup steps");
            Log(" Done in TearDown");

            Log("DOK226_CancelInvite has completed!");
        }


        /// <dokimiondate>8/23/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK229_FilterUsers()
        {
            // Was TestLodge TC110
            
            Log("In DOK229_FilterUsers...");
            
            Log("# Setup");
            Log("1.Launch the chrome browser.");
            Log("2.Navigate to the https://qa.scriptureforge.org/");
            // Done in Setup

            Log("3.Click the Login button on the “landing” page.");
            Log("4.Click the “Log In With Paratext” button.");
            Log("5.Enter the project admin credentials.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.Select the Paratext project which already has a community checker task and Translate task feature.");
            m_Task.SetUpTestCase(true);

            Log("#Action steps");
            Log("1.Navigate to the Users page by clicking on the Users menu.");
            m_User.ClicksOn(PageCommon.Users);

            Log("2.Move to the “Users” pane.");
            Log("3.Click on the “All” tab.");
            m_User.ClicksOn(UsersPage.AllTab);

            Log("4.Observe the existing users under the “Filter Users” text box.");
            Log("5.Enter the username in the “Filter users” box which users have already added to the project.");
            m_User.SetsTextOfTo(UsersPage.FilterInput, "TesterA");
            // For some reason, SF doesn't process the filter when automation enters it
            m_User.PressKeysOn(UsersPage.FilterInput, "\r");

            Log("6.Verify the username displayed under the “Filter users” box.");
            m_User.WaitsFor(() => m_User.GetsCountOf(UsersPage.UserRows) == 1);
            m_User.WaitsFor(() => m_User.GetsTextOf(UsersPage.OldUserName).Contains(Settings["AdminName"]));

            Log("7.Enter the username in the “Filter users” box which users do not add to the project.");
            m_User.SetsTextOfTo(UsersPage.FilterInput, "TesterB");
            // For some reason, SF doesn't process the filter when automation enters it
            m_User.PressKeysOn(UsersPage.FilterInput, "\r");

            Log("8.Verify the username does not display under the “Filter users” box.");
            m_User.WaitsFor(() => m_User.GetsCountOf(UsersPage.UserRows) == 0);

            Log("Cleanup steps");
            Log(" Done in TearDown");

            Log("DOK229_FilterUsers has completed!");
        }


        /// <dokimiondate>10/4/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK230_ShareFeatureTranslator()
        {
            // Was TestLodge TC111
            Log("In DOK230_ShareFeatureTranslator...");
            Log("Setup");
            Log("1.Open the Paratext application.");
            Log("2.Create a new project as “ProjectTamil” by clicking the Project/ New Project.");
            Log("3.Create a new book by clicking the \"Project/Manage Books/Create books\"");
            Log("4.Choose the book “Matthew” from the Create Books dialog");
            Log("5.Select the “Create with all chapters and verse numbers” option");
            Log("6.Click Ok button");
            Log("7.Verify that the newly created book(Matthew) has been added to the paratext application");
            Log("8.Sync with the PT server by clicking the project menu / Send - Receive this project.");
            Log("9.Verify that the progress bar is loading with the cancel button");
            Log("10.Verify that the “Changes sent and Received” dialog box appeared after the successful sync");
            Log("11.Verify that the dialog box has the message “Paratext sent the entire project”");
            Log("12.Close the dialog box by clicking the “Close” button");
            Log("   Automation does none of the above and uses an existing project");

            Log("Action steps");
            Log("1.Launch the Chrome browser.");
            Log("2.Navigate to the https://qa.scriptureforge.org/");
            Log("3.Click the Login button on the “landing” page.");
            Log("4.Click the “Log In With Paratext” button.");
            Log("5.Enter the project admin credentials.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.Navigate to the “Connect - Project” page");
            ConnectProjectPage.NavigateToConnectToProject(m_User);

            Log("7.Verify the Dropdown list box is displayed with a list of projects");
            Log("8.Select a \"ProjectTamil\" project from the “Paratext Project” list box.");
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

            Log("18.Navigate to the Setting page.");
            m_User.ClicksOn(PageCommon.Settings);

            Log("19.Check the “Allow users of Translate to invite others” box under “User Invites” section");
            m_User.ClicksOn(SettingsPage.UserTranslateInviteCheckbox);

            Log("20.Verify the green tick mark is displayed.");
            m_User.WaitsForVisible(SettingsPage.UserTranslateInviteCheckboxTickMark);

            Log("21.Navigate to the Users page by clicking on the Users menu.");
            m_User.ClicksOn(PageCommon.Users);

            Log("22.Open the Share dialog by clicking the \"Share\" button.");
            m_User.ClicksOn(UsersPage.ShareLinkButton);
            m_User.WaitsForVisible(ShareDialog.DialogTitle);
            // If I fly through these steps, sometimes the link can't be used by multiple people
            Thread.Sleep(TimeSpan.FromMilliseconds(500));

            Log("23.Click the \"Change\" button and then select \"Viewer\" in the Public.");
            m_User.ClicksOn(ShareDialog.ChangeRoleButton);
            m_User.WaitsForVisible(ShareDialog.ViewerChoice);
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            m_User.ClicksOn(ShareDialog.ViewerChoice);

            Log("24.Click the \"Change\" button and then select \"Anyone with the link\" in the Group.");
            m_User.ClicksOn(ShareDialog.ChangeNumLinkUsersButton);
            m_User.WaitsForVisible(ShareDialog.AnyoneChoice);
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            m_User.ClicksOn(ShareDialog.AnyoneChoice);

            Log("25.Verify the “App notice” message should not appear about the URL information");
            m_User.WaitsFor(() => m_User.AsksIsVisible(ShareDialog.AppNotice) == false);

            Log("26.Click the \"Change\" button and then select \"only the recipient\" in the Group.");
            m_User.ClicksOn(ShareDialog.ChangeNumLinkUsersButton);
            m_User.WaitsForVisible(ShareDialog.OnlyRecipientChoice);
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            m_User.ClicksOn(ShareDialog.OnlyRecipientChoice);

            Log("27.Verify the “App notice” message should appear about the URL information");
            m_User.WaitsForVisible(ShareDialog.AppNotice);

            Log("28.Close the share dialog by clicking the \"X\" button.");
            m_User.ClicksOn(ShareDialog.CloseButton);

            Log("Cleanup steps");
            Log(" Done in TearDown");

            Log("DOK230_ShareFeatureTranslator has completed!");
        }


        // BROKEN: Action step #34: The change button is enabled.  #35: What is "Public"?  #36: What "group"?
        /// <dokimiondate>10/4/24</dokimiondate>
        [Test]
        [Category("Broken")]
        public void DOK231_ShareFeatureCommunity()
        {
            // Was TestLodge TC112
            Log("In DOK231_ShareFeatureCommunity...");

            Log("Setup");
            Log("1.Open the Paratext application.");
            Log("2.Create a new project as “ProjectTest” by clicking the Project/ New Project.");
            Log("3.Create a new book by clicking the \"Project/Manage Books/Create books\"");
            Log("4.Choose the book “Matthew” from the Create Books dialog");
            Log("5.Select the “Create with all chapters and verse numbers” option");
            Log("6.Click Ok button");
            Log("7.Verify that the newly created book(Matthew) has been added to the paratext application");
            Log("8.Sync with the PT server by clicking the project menu / Send - Receive this project.");
            Log("9.Verify that the progress bar is loading with the cancel button");
            Log("10.Verify that the “Changes sent and Received” dialog box  appeared after the successful sync");
            Log("11.Verify that the dialog box has the message “Paratext sent the entire project” ");
            Log("12.Close the dialog box by clicking the “Close” button");
            Log("   Automation does none of the above and uses an existing project");

            Log("Action steps");
            Log("1.Launch the Chrome browser.");
            Log("2.Navigate to the https://qa.scriptureforge.org/");
            Log("3.Click the Login button on the “landing” page.");
            Log("4.Click the “Log In With Paratext” button.");
            Log("5.Enter the project admin credentials.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.Navigate to the “Connect - Project” page");
            ConnectProjectPage.NavigateToConnectToProject(m_User);

            Log("7.Verify the Dropdown list box is displayed with a list of projects");
            Log("8.Select a \"ProjectTest\" project from the “Paratext Project” list box.");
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

            Log("18.Navigate to the Setting page.");
            m_User.ClicksOn(PageCommon.Settings);

            Log("19.Check the “Allow users of Community Checking to invite others” box under “User Invites” section");
            m_User.ClicksOn(SettingsPage.CommunityShareCheckbox);

            Log("20.Verify the green tick mark is displayed.");
            m_User.WaitsForVisible(SettingsPage.CommunityShareCheckboxTickMark);

            Log("21.Navigate to the Users page by clicking on the Users menu.");
            m_User.ClicksOn(PageCommon.Users);

            Log("22.Open the Share dialog by clicking the \"Share\" button.");
            m_User.ClicksOn(UsersPage.ShareLinkButton);
            m_User.WaitsForVisible(ShareDialog.DialogTitle);
            // If I fly through these steps, sometimes the link can't be used by multiple people
            Thread.Sleep(TimeSpan.FromMilliseconds(500));

            Log("23.Click the \"Change\" button and then select \"Community checker\" in the Public.");
            m_User.ClicksOn(ShareDialog.ChangeRoleButton);
            m_User.WaitsForVisible(ShareDialog.CheckerChoice);
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            m_User.ClicksOn(ShareDialog.CheckerChoice);

            Log("24.Click the \"Change\" button and then select \"Anyone with the link\" in the Group.");
            m_User.ClicksOn(ShareDialog.ChangeNumLinkUsersButton);
            m_User.WaitsForVisible(ShareDialog.AnyoneChoice);
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            m_User.ClicksOn(ShareDialog.AnyoneChoice);

            Log("25.Verify the “App notice” message should not appear about the URL information");
            m_User.WaitsFor(() => m_User.AsksIsVisible(ShareDialog.AppNotice) == false);

            Log("26.Click the \"Change\" button and then select \"only the recipient\" in the Group.");
            m_User.ClicksOn(ShareDialog.ChangeNumLinkUsersButton);
            m_User.WaitsForVisible(ShareDialog.OnlyRecipientChoice);
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            m_User.ClicksOn(ShareDialog.OnlyRecipientChoice);

            Log("27.Verify the “App notice” message should appear about the URL information");
            m_User.WaitsForVisible(ShareDialog.AppNotice);

            Log("28.Close the share dialog by clicking the \"X\" button.");
            m_User.ClicksOn(ShareDialog.CloseButton);

            Log("29.Navigate to the Setting page.");
            m_User.ClicksOn(PageCommon.Settings);

            Log("30.Uncheck the “Allow users of Community Checking to invite others” box under “User Invites” section");
            m_User.ClicksOn(SettingsPage.CommunityShareCheckbox);

            Log("31.Verify the green tick mark is displayed");
            m_User.WaitsForVisible(SettingsPage.CommunityShareCheckboxTickMark);

            Log("32.Navigate to the Users page by clicking on the Users menu.");
            m_User.ClicksOn(PageCommon.Users);

            Log("33.Open the Share dialog by clicking the \"Share\" button");
            m_User.ClicksOn(UsersPage.ShareLinkButton);
            m_User.WaitsForVisible(ShareDialog.DialogTitle);
            // If I fly through these steps, sometimes the link can't be used by multiple people
            Thread.Sleep(TimeSpan.FromMilliseconds(500));

            Log("34.Verify the “(Change)” button should not appear after the “Link can be used by only the recipient”");
            m_User.WaitsFor(() => m_User.AsksIsVisible(ShareDialog.ChangeNumLinkUsersButton) == false);

            Log("35.Click the \"Change\" button and then select  \"Community Checker\" in the Public");
            ;

            Log("36.Verify the “only the recipient can” appeared in the group");
            ;

            Log("37.Verify the “App notice” message should appear about the URL information");
            m_User.WaitsForVisible(ShareDialog.AppNotice);

            Log("38.Close the share dialog by clicking the \"X\" button.");
            m_User.ClicksOn(ShareDialog.CloseButton);

            Log("Cleanup steps");
            Log(" Done in TearDown");

            Log("DOK231_ShareFeatureCommunity has completed!");
        }


        // BROKEN: I need a definition of "Canonical".  Questions sent to Santhosh on 10/18/24
        /// <dokimiondate>10/4/24</dokimiondate>
        [Test]
        [Category("Broken")]
        public void DOK232_SortQuestions()
        {
            // Was TestLodge TC114
            Log("In DOK232_SortQuestions...");

            Log("Set up:");
            Log("1.Open the Paratext application.");
            Log("2.Create a new project as “ProjectTest15” by clicking the Project/ New Project.");
            Log("3.Create a new book by clicking the \"Project/Manage Books/Create books\"");
            Log("4.Choose the book “Matthew” from the Create Books dialog");
            Log("5.Select the “Create with all chapters and verse numbers” option");
            Log("6.Click Ok button");
            Log("7.Verify that the newly created book(Matthew) has been added to the paratext application");
            Log("8.Sync with the PT server by clicking the project menu / Send - Receive this project.");
            Log("9.Verify that the progress bar is loading with the cancel button");
            Log("10.Verify that the “Changes sent and Received” dialog box  appeared after the successful sync");
            Log("11.Verify that the dialog box has the message “Paratext sent the entire project” ");
            Log("12.Close the dialog box by clicking the “Close” button");
            Log("   Automation does none of the above and uses an existing project");

            Log("Action steps:");
            Log("1.Launch the Chrome browser.");
            Log("2.Navigate to the https://qa.scriptureforge.org/");
            Log("3.Click the Login button on the “landing” page.");
            Log("4.Click the “Log In With Paratext” button.");
            Log("5.Enter the project admin credentials.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.Navigate to the “Connect - Project” page");
            ConnectProjectPage.NavigateToConnectToProject(m_User);

            Log("7.Verify the Dropdown list box is displayed with a list of projects");
            Log("8.Select a \"ProjectTest\" project from the “Paratext Project” list box.");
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

            Log("18.Click on the “Manage questions” section under the community checking task");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);

            Log("19.Click on the Add Question icon");
            Log("20.Verify the question dialog is displayed");
            Log("21.Create 3 different questions by selecting the same book, chapter, and verse in the Scripture reference dropdown box");
            Log("22.Enter the question text in the text box");
            Log("23.Click on the save button in the question dialog box");
            string questionOneText = "The first question?";
            string questionTwoText = "The second question?";
            string questionThreeText = "The third question?";
            m_Task.AddQuestion("MAT 2:10", "MAT 2:10", questionOneText);
            m_Task.AddQuestion("MAT 2:10", "MAT 2:10", questionTwoText);
            m_Task.AddQuestion("MAT 2:10", "MAT 2:10", questionThreeText);

            Log("24.Verify that the 3 sets of questions are sorted in canonical order");
            ;

            Log("25.Verify the 3 sets of questions are displayed in ascending order as a group");
            ;

            Log("26.Click on the Add Question icon");
            Log("27.Verify the question dialog is displayed");
            Log("28.Add 1 more question in the same verse as a 4th question");
            string questionFourText = "The fourth question?";
            m_Task.AddQuestion("MAT 2:10", "MAT 2:10", questionFourText);

            Log("29.Verify the 4th question are displayed under the 3 sets of question as a group");
            ;

            Log("30.Click on the Add Question icon");
            Log("31.Question dialog is displayed");
            Log("32.Again Add 1 more question in a different chapter as a 5th question");
            string questionFiveText = "The fifth question?";
            m_Task.AddQuestion("MAT 3:1", "MAT 3:1", questionFiveText);

            Log("33.Verify the 5th question should not be placed under the 4 sets of question");
            ;

            Log("Cleanup steps");
            Log(" Done in TearDown");

            Assert.Fail("This test is incomplete");

            Log("DOK232_SortQuestions has completed!");
        }


        /// <dokimiondate>8/23/24</dokimiondate>
        [Test]
        [Category("New")]
        public void DOK233_CheckManageQuestionsCounts()
        {
            // Was TestLodge TC115
            Log("In DOK233_CheckManageQuestionsCounts...");




            Log("Test steps");
            Log("#Setup for the admin user");
            Log("1.Launch the chrome browser.");
            Log("2.Navigate to the https://qa.scriptureforge.org/");
            Log("3.Click the Login button on the “landing” page.");
            Log("4.Click the “Log In With Paratext” button.");
            Log("5.Enter the project admin credentials.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.Select the project which already has a community checker task and transcelerator import dialog.");
            m_Task.SetUpTestCase(true);

            Log("7.Navigate to the “Manage Questions” page under Community Checking.");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);

            Log("8.Add five questions by clicking on the “Bulk Import”/”Import from transcelerator” buttons.");
            string questionOneText = "The first question?";
            string questionTwoText = "The second question?";
            string questionThreeText = "The third question?";
            string questionFourText = "The fourth question?";
            string questionFiveText = "The fifth question?";
            m_Task.AddQuestion("MAT 2:10", "MAT 2:10", questionOneText);
            m_Task.AddQuestion("MAT 2:11", "MAT 2:11", questionTwoText);
            m_Task.AddQuestion("MAT 2:12", "MAT 2:12", questionThreeText);
            m_Task.AddQuestion("MAT 2:13", "MAT 2:13", questionFourText);
            m_Task.AddQuestion("MAT 2:14", "MAT 2:14", questionFiveText);

            Log("9.Navigate to the “Settings” page.");
            m_User.ClicksOn(PageCommon.Settings);

            Log("10.Enable the “Allow users of Community Checking to invite others to help” check box.");
            m_User.SetCheckedState(SettingsPage.CommunityShareCheckbox, true);

            Log("11.Navigate to the user’s page.");
            m_User.ClicksOn(PageCommon.Users);

            Log("12.Open the Share dialog by clicking the \"Share\" button.");
            Log("13.Click the \"Change\" button and then select \"Anyone with the link\" in the Group.");
            Log("14.Click the \"Change\" button and then select \"Community checker\" in the Public.");
            Log("15.Copy the share URL by clicking the “Copy Link” button.");
            Log("16.Close the share dialog by clicking the \"X\" button.");
            Log("17.Share the \"Copy Link\" URL to the checker 1 & 2 users via Slack / skype / mail.");
            string link = m_Task.GetLink();

            Log("18.Log out from the Project Administrator.");
            m_Task.LogsOut();

            Log("Action steps:");
            Log("Setup for checker user1:");
            Log("1.Launch the Chromium browser.");
            Log("2.Paste the project URL in the address bar and press enter key.");
            Log("3.Verify the navigation takes you to the sign or login page.");
            Log("4.Login as a checker 1 user.");
            m_Task.LogsInWithLink(Settings["CheckerEmail"], link);

            Log("5.Verify the project added to the checker user.");
            m_User.WaitsForVisible(PageCommon.ProjectName);
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectName) == Settings["ProjectName"]);

            Log("6.Verify the community checking task appeared.");
            m_User.WaitsForVisible(PageCommon.CommunityQandA);

            Log("7.Verify the book appeared in the navigation drawer.");
            ;

            Log("8.Click the “Questions & Answers” in the navigation drawer under community checking.");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("9.Select a book by clicking the book list box that has a question.");
            m_User.ClicksOn(CheckingBookPage.QuestionFilterDropdown);
            m_User.ClicksOn(CheckingBookPage.SelectAllBooks);

            Log("10.Select the chapter by clicking the “Chapter” list box.");
            // Since all my questions are in the same chapter, this is not selectable.

            Log("11.Verify some questions appear in the questions pane.");
            int numQs = m_User.GetsCountOf(CheckingBookPage.QuestionListItems);
            Assert.That(numQs, Is.EqualTo(5), "We should see the 5 questions we entered.");

            Log("12.Verify the question turns grey color into white color.");
            // Can't see colors.  We can see CSS classes, but we don't know if the class is colored correctly.

            Log("13.Click the “Add answer” button.");
            m_User.ClicksOn(CheckingBookPage.AddAnswerButton);

            Log("14.Enter some text in the “Your answer” text box.");
            m_User.SetsTextOfTo(CheckingBookPage.AnswerTextArea, "The answer to the first question");

            Log("15.Verify there is no error appearing after entering the text.");
            // TODO

            Log("16.Click the \"Save answer\" button.");
            m_User.ClicksOn(CheckingBookPage.SaveAnswerButton);

            Log("17.Verify the “Confirm your name” dialog box appeared. (This dialog appeared if the user is adding an answer for the first time)");
            m_User.WaitsForVisible(CheckingBookPage.ConfirmNameTitle);

            Log("18.Click the “Confirm” button.");
            m_User.ClicksOn(CheckingBookPage.SaveAnswerButton);

            Log("19.Verify the “Confirm your name” dialog box should close.");
            m_User.WaitsFor( () => m_User.AsksIsVisible(CheckingBookPage.ConfirmNameTitle) == false);

            Log("20.Verify the highlighter appeared in green color for the answer background.");
            // TODO

            Log("21.Verify the “1 answer” text appeared under the question.");
            ;

            Log("22.Click on the Add a comment button.");
            m_User.ClicksOn(CheckingBookPage.AddCommentButton(1));

            Log("23.Enter the “comments” in your comment field.");
            m_User.SetsTextOfTo(CheckingBookPage.CommentText(1), "The answer seems good to me!");

            Log("24.Click on the Save Comment button.");
            m_User.ClicksOn(CheckingBookPage.SaveCommentButton);

            Log("25.Verified the comment is saved successfully and displayed correctly.");
            ;


            Log("Setup for checker user2:");
            Log("1.Launch the Firefox browser.");
            Log("2.Paste the project URL in the address bar and press enter key.");
            Log("3.Verify the navigation takes you to the sign or login page.");
            Log("4.Login as a checker 2 user.");
            Log("5.Verify the project added to the checker user.");
            Log("6.Verify the community checking task appeared.");
            Log("7.Verify the book appeared in the navigation drawer.");
            Log("8.Click the “Questions & Answers” in the navigation drawer.");
            Log("9.Select a book by clicking the book list box that has a question.");
            Log("10.Verify some questions appear in the questions pane.");
            Log("11.Verify the question turns from grey color into white color.");
            Log("12.Click the “Add answer” button.");
            Log("13.Verify the focus moves to the “Answer” tab.");
            Log("14.Verify the “Your answer” text box appeared");
            Log("15.Enter some text in the “Your answer” text box.");
            Log("16.Verify there is no error appearing after entering the text.");
            Log("17.Click the “Save Answer” button.");
            Log("18.Verify the “Confirm your name” dialog box appeared. (This dialog appeared if the user is adding an answer for the first time)");
            Log("19.Click the “Confirm” button.");
            Log("20.Verify the “Confirm your name” dialog box should close.");
            Log("21.Verify the highlighter appeared in green color for the answer background.");
            Log("22.Verify the “2 answers” text appeared under the question.");
            Log("23.Verify the green color appeared on the progress circle.");
            Log("24.Verify the green color appeared as a vertical bar on the question.");
            Log("25.Click on the Add a comment button.");
            Log("26.Enter the “comments” in your comment field.");
            Log("27.Click on the Save Comment button.");
            Log("28.Verified the comment is saved successfully and displayed correctly.");
            Log("29.Click the Like button on other users' answers.");
            Log("30.Verify It turned into a blue color.");
            Log("31.Mouse hover on the liked icon");
            Log("32.Verify the like icon appeared in green color when the mouse hovers.");
            Log("33.Navigate to the “Manage Questions” page under Community Checking.");
            Log("34.Verify the question count displays more than 1 count.");
            Log("35.Verify the comments count displays more than 1 count.");
            Log("36.Verify the answer count displays more than 1 count.");
            Log("37.Verify the likes count displays more than 1 count.");






            Assert.Fail("This test is incomplete");

            Log("DOK233_CheckManageQuestionsCounts has completed!");
        }


        /// <dokimiondate>1/1/01</dokimiondate>
        [Test]
        [Category("Drafting")]
        public void DOK998_UseCase2()
        {
            Log("In DOK998_UseCase2...");

            // To enable "mixed sources"...
            //Nathaniel Paulus
            //5 minutes ago
            //It's not available for users yet, so it's hidden behind a feature flag.
            //You can enable it programtically:
            //Run localStorage.setItem('SF_FEATURE_FLAG_AllowAdditionalTrainingSource', true)
            //Refresh the page
            //Or via the UI:
            //Click on the help menu(top right corner)
            //Click the build version 7 times
            //"Developer settings" appears in the menu. Click it
            //A dialog opens.Check the checkbox "Allow mixing in an additional training source"

            Log("Setup Steps:");
            Log("We will use a pre-configured Paratext project that is already on the Paratext server:");
            Log("Delete our project so we start clean");
            m_Task.DeleteCurrentProject(Settings["TargetCProjectName"]);
            m_Task.DeleteCurrentProject(Settings["SourceAProjectName"]);
            m_Task.DeleteCurrentProject(Settings["SourceBProjectName"]);

            Log("Action Steps:");
            Log("1.Launch the Chrome browser.");
            Log("2.Navigate to the https://qa.scriptureforge.org/");
            Log("3.Click the Login button on the “landing” page.");
            Log("4.Click the “Log In With Paratext” button.");
            Log("5.Enter the project admin credentials.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login");
            m_User.WaitsFor(() => m_User.CurrentUrl.EndsWith(ProjectsPage.UrlSuffix));

            Log("7.Click on the connect button on the “Ayta Abellen” project");
            //Wait for "Connect" button to show
            LocatorWaitForOptions waitOptions = new () { Timeout = 5 * 60 * 1000 };
            m_User.WaitsForVisible(ProjectsPage.ConnectOtherProjectButton(Settings["TargetCProjectGuid"]), null, waitOptions);
            //Click the "Connect" button
            m_User.ClicksOn(ProjectsPage.ConnectOtherProjectButton(Settings["TargetCProjectGuid"]));

            Log("8.Verify the navigation takes to the to the “Connect - Project” page");
            m_User.WaitsForUrl(ConnectProjectPage.UrlSuffix);

            Log("9.Verify the Project Settings section is displayed");
            m_User.WaitsFor(() => m_User.GetsTextOf(ConnectProjectPage.ProjectSettingsHeader) == "Project Settings");

            Log("10.Verify the Source text field is displayed");
            m_User.WaitsForVisible(ConnectProjectPage.SourceTextInput);

            Log("11.Select the “Tagalog” DBL project in the dropdown list box");
            m_User.SetsTextOfTo(ConnectProjectPage.SourceTextInput, Settings["SourceAProjectName"]);
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.ClicksOn(ConnectProjectPage.SourceTextSelector(1));
            Thread.Sleep(TimeSpan.FromSeconds(1));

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

            Log("16.Verify that the page redirected to the “Ayta Abellen” project page");
            LocatorTextContentOptions textOptions = new() { Timeout = 10 * 60 * 1000 }; // 10 minutes in milliseconds
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectName, null, textOptions).Contains(Settings["TargetCProjectName"]));
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("17.Navigate to the settings page");
            m_User.ClicksOn(PageCommon.Settings);

            Log("18.Scroll down and verify that “Translation draft generation” section appeared");
            m_User.WaitsForVisible(SettingsPage.DifferentSourceDraftingCheckbox);

            Log("19.Enable the “Use a different source for training”");
            m_User.ClicksOn(SettingsPage.DifferentSourceTrainingCheckbox);
            m_User.WaitsForVisible(SettingsPage.AlternateTrainingSourceEnabledTick);

            Log("20.Verify that a dropdown box appeared with the list of projects");
            m_User.WaitsForVisible(SettingsPage.AlternateTrainingSourceText);

            Log("21.Select the “AytaSourceTwo” project as a alternate drafting source text");
            m_User.ClicksOn(SettingsPage.AlternateTrainingSourceText);
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.ClicksOn(SettingsPage.SelectProject("UC2SB"));

            Log("22.Verify a green tick appeared after selecting the project");
            m_User.WaitsForVisible(SettingsPage.AlternateTrainingSourceTick);

            Log("23.Navigate to the “Sync with Paratext” page");
            m_User.ClicksOn(PageCommon.Synchronize);
            m_User.WaitsForUrl(SynchronizePage.UrlSuffix);

            // It seems that an automatic sync isn't happening, so let's click on the button
            m_User.ClicksOn(SynchronizePage.SynchronizeButton);

            Log("24.Verify a snackbar appeared with a message “Successfully synchronized FrenchTarget with Paratext.” upon successful synchronization");
            LocatorWaitForOptions options = new LocatorWaitForOptions { Timeout = 10 * 60 * 1000 };     // 10 minutes in milliseconds.
            m_User.WaitsForVisible(SynchronizePage.SynchronizeSuccessMessage, null, options);

            Log("25.Navigate to the Generate draft page");
            m_User.ClicksOn(PageCommon.TranslateGenerateDraft);

            Log("26.Verify that the \"Sign up for drafting\" button appeared");
            m_User.WaitsForVisible(DraftGenerationPage.SignUpForDraftingButton);
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("   Click on the “Serval Administration” dropdown.");
            m_User.ClicksOn(DraftGenerationPage.ServalAdministrationToggle);
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("   Verify that the “Pre - Translation Drafting Enabled” checkbox is not checked.");
            checkboxClass = m_User.GetsAttributeOf(DraftGenerationPage.PreTranslationDraftingEnabledCheckbox, "class");
            Assert.That(checkboxClass.Contains("checkbox-checked"), Is.False);

            Log("   Click the “Pre - Translation Drafting Enabled” checkbox so it is now checked.");
            m_User.ClicksOn(DraftGenerationPage.PreTranslationDraftingEnabledCheckbox);
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("30.Verify that the Generate draft button appeared after the approval");
            m_User.WaitsForVisible(DraftGenerationPage.GenerateDraftButton);
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("31.Click on the Generate draft button");
            m_User.ClicksOn(DraftGenerationPage.GenerateDraftButton);
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("32.Verify that all books in the “Ayta Abellen” project appeared");
            string[] newTestament =
            {
                "Matthew",
                "Mark",
                "Luke",
                "John",
                "Acts",
                "Romans",
                "1 Corinthians",
                "2 Corinthians",
                "Galatians",
                "Ephesians",
                "Philippians",
                "Colossians",
                "1 Thessalonians",
                "2 Thessalonians",
                "1 Timothy",
                "2 Timothy",
                "Titus",
                "Philemon",
                "Hebrews",
                "James",
                "1 Peter",
                "2 Peter",
                "1 John",
                "2 John",
                "3 John",
                "Jude",
                "Revelation"
            };

            m_User.WaitsForVisible(DraftGenerationPage.BookButton("Genesis"));
            foreach (string book in newTestament)
            {
                m_User.WaitsForVisible(DraftGenerationPage.BookButton(book));
            }

            Log("33.Verify that “Back” and “Next” buttons are appeared");
            m_User.WaitsForVisible(DraftGenerationPage.BackButton);
            m_User.WaitsForVisible(DraftGenerationPage.NextButton);

            Log("34.Select the GEN book from drafting section to translate");
            m_User.ClicksOn(DraftGenerationPage.BookButton("Genesis"));

            Log("35.Click on the “Next” button");
            m_User.ClicksOn(DraftGenerationPage.NextButton);

            Log("36.Verify that the page redirected to the training page");
            m_User.WaitsFor(() => m_User.GetsTextOf(DraftGenerationPage.PageTitle).Contains("Select books to train on"));

            Log("37.Verify that only NT books appeared not GEN book");
            foreach (string book in newTestament)
            {
                m_User.WaitsForVisible(DraftGenerationPage.BookButton(book));
            }
            Assert.That(m_User.AsksIsVisible(DraftGenerationPage.BookButton("Genesis")), Is.False, "Genesis should not be visible");

            Log("38.Select NT books for training");
            m_User.ClicksOn(DraftGenerationPage.NewTestamentTrainingCheckBox);

            Log("39.Click on the “Generate draft” button");
            m_User.ClicksOn(DraftGenerationPage.GenerateDraftButton);

            Log("40.Verify that the spin wheel loading with a Cancel button");
            m_User.WaitsForVisible(DraftGenerationPage.SpinningWheels);
            m_User.WaitsForVisible(DraftGenerationPage.CancelButton);

            Log("41.Wait until the draft completed");
            options.Timeout = 24 * 60 * 60 * 1000; // 24 hours
            m_User.WaitsForVisible(DraftGenerationPage.DraftReady, null, options);
            m_User.WaitsFor(() => m_User.GetsTextOf(DraftGenerationPage.DraftReady).Contains("draft is ready"));

            Log("42.Verify that the draft is generated Successfully for GEN book");
            m_User.WaitsForVisible(DraftGenerationPage.ShowFirstBook);
            m_User.WaitsFor(() => m_User.GetsTextOf(DraftGenerationPage.ShowFirstBook).Contains("Genesis"));
            m_User.ClicksOn(DraftGenerationPage.ShowFirstBook);
            m_User.WaitsForUrl("/translate/GEN/1?draft-active=true");

            Log("Cleanup Steps:");
            // Done in Teardown

            Log("DOK998_UseCase2 has completed!");
        }


        /// <dokimiondate>1/1/01</dokimiondate>
        [Test]
        [Category("Drafting")]
        public void DOK999_UseCase1()
        {
            Log("In DOK999_UseCase1...");

            Log("Setup Steps:");
            Log("We will use a pre-configured Paratext project that is already on the Paratext server:");
            Log("Delete our project so we start clean");
            m_Task.DeleteCurrentProject(Settings["TargetCProjectName"]);
            m_Task.DeleteCurrentProject("SourceAProjectName");

            Log("Action Steps:");
            Log("1.Launch the Chrome browser.");
            Log("2.Navigate to the https://qa.scriptureforge.org/");
            Log("3.Click the Login button on the “landing” page.");
            Log("4.Click the “Log In With Paratext” button.");
            Log("5.Enter the project admin credentials.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login");
            m_User.WaitsFor(() => m_User.CurrentUrl.EndsWith(ProjectsPage.UrlSuffix));

            Log("7.Click on the connect button on the “Ayta Abellen” project");
            //Wait for "Connect" button to show
            m_User.WaitsForVisible(ProjectsPage.ConnectOtherProjectButton(Settings["TargetCProjectGuid"]));
            //Click the "Connect" button
            m_User.ClicksOn(ProjectsPage.ConnectOtherProjectButton(Settings["TargetCProjectGuid"]));

            Log("8.Verify the navigation takes to the to the “Connect - Project” page");
            m_User.WaitsForUrl(ConnectProjectPage.UrlSuffix);

            Log("9.Verify the Project Settings section is displayed");
            m_User.WaitsFor(() => m_User.GetsTextOf(ConnectProjectPage.ProjectSettingsHeader) == "Project Settings");

            Log("10.Verify the Source text field is displayed");
            m_User.WaitsForVisible(ConnectProjectPage.SourceTextInput);

            Log("11.Select the “Tagalog” DBL project in the dropdown list box");
            m_User.SetsTextOfTo(ConnectProjectPage.SourceTextInput, "SourceAProjectName");
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.ClicksOn(ConnectProjectPage.SourceTextSelector(1));
            Thread.Sleep(TimeSpan.FromSeconds(1));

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

            Log("16.Verify that the page redirected to the “Ayta Abellen” project page");
            LocatorTextContentOptions textOptions = new() { Timeout = 10 * 60 * 1000 }; // 10 minutes in milliseconds
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectName, null, textOptions).Contains(Settings["TargetCProjectName"]));
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("17.Navigate to the Generate draft page");
            m_User.ClicksOn(PageCommon.TranslateGenerateDraft);

            Log("18.Verify that the \"Sign up for drafting\" button appeared");
            m_User.WaitsForVisible(DraftGenerationPage.SignUpForDraftingButton);
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("19.Click on the “Serval Administration” dropdown.");
            m_User.ClicksOn(DraftGenerationPage.ServalAdministrationToggle);
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("20.Verify that the “Pre - Translation Drafting Enabled” checkbox is not checked.");
            checkboxClass = m_User.GetsAttributeOf(DraftGenerationPage.PreTranslationDraftingEnabledCheckbox, "class");
            Assert.That(checkboxClass.Contains("checkbox-checked"), Is.False);

            Log("21.Click the “Pre - Translation Drafting Enabled” checkbox so it is now checked.");
            m_User.ClicksOn(DraftGenerationPage.PreTranslationDraftingEnabledCheckbox);
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("22.Verify that the Generate draft button appeared after the approval");
            m_User.WaitsForVisible(DraftGenerationPage.GenerateDraftButton);
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("23.Click on the Generate draft button");
            m_User.ClicksOn(DraftGenerationPage.GenerateDraftButton);
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("24.Verify that all books in the “Ayta Abellen” project appeared");
            string[] newTestament =
            {
                "Matthew",
                "Mark",
                "Luke",
                "John",
                "Acts",
                "Romans",
                "1 Corinthians",
                "2 Corinthians",
                "Galatians",
                "Ephesians",
                "Philippians",
                "Colossians",
                "1 Thessalonians",
                "2 Thessalonians",
                "1 Timothy",
                "2 Timothy",
                "Titus",
                "Philemon",
                "Hebrews",
                "James",
                "1 Peter",
                "2 Peter",
                "1 John",
                "2 John",
                "3 John",
                "Jude",
                "Revelation"
            };

            m_User.WaitsForVisible(DraftGenerationPage.BookButton("Genesis"));
            foreach (string book in newTestament)
            {
                m_User.WaitsForVisible(DraftGenerationPage.BookButton(book));
            }

            Log("25.Verify that “Back” and “Next” buttons are appeared");
            m_User.WaitsForVisible(DraftGenerationPage.BackButton);
            m_User.WaitsForVisible(DraftGenerationPage.NextButton);

            Log("26.Select the GEN book from drafting section to translate");
            m_User.ClicksOn(DraftGenerationPage.BookButton("Genesis"));

            Log("27.Click on the “Next” button");
            m_User.ClicksOn(DraftGenerationPage.NextButton);

            Log("28.Verify that the page redirected to the training page");
            m_User.WaitsFor(() => m_User.GetsTextOf(DraftGenerationPage.PageTitle).Contains("Select books to train on"));

            Log("29.Verify that only NT books appeared not GEN book");
            foreach (string book in newTestament)
            {
                m_User.WaitsForVisible(DraftGenerationPage.BookButton(book));
            }
            Assert.That(m_User.AsksIsVisible(DraftGenerationPage.BookButton("Genesis")), Is.False, "Genesis should not be visible");

            Log("30.Select NT books for training");
            m_User.ClicksOn(DraftGenerationPage.NewTestamentTrainingCheckBox);

            Log("31.Click on the “Generate draft” button");
            m_User.ClicksOn(DraftGenerationPage.GenerateDraftButton);

            Log("32.Verify that the spin wheel loading with a Cancel button");
            m_User.WaitsForVisible(DraftGenerationPage.SpinningWheels);
            m_User.WaitsForVisible(DraftGenerationPage.CancelButton);

            Log("33.Wait until the draft completed");
            LocatorWaitForOptions options = new() { Timeout = 24 * 60 * 60 * 1000 }; // 24 hours
            m_User.WaitsForVisible(DraftGenerationPage.DraftReady, null, options);
            m_User.WaitsFor(() => m_User.GetsTextOf(DraftGenerationPage.DraftReady).Contains("draft is ready"));

            Log("34.Verify that the draft is generated Successfully for GEN book");
            m_User.WaitsForVisible(DraftGenerationPage.ShowFirstBook);
            m_User.WaitsFor(() => m_User.GetsTextOf(DraftGenerationPage.ShowFirstBook).Contains("Genesis"));
            m_User.ClicksOn(DraftGenerationPage.ShowFirstBook);
            m_User.WaitsForUrl("/translate/GEN/1?draft-active=true");

            Log("Cleanup Steps:");
            // Done in Teardown

            Log("DOK999_UseCase1 has completed!");
        }


        /// <dokimiondate>1/1/01</dokimiondate>
        //[Test]
        [Category("Old")]
        public void DOKxxx_FailingTest()
        {
            // Was TestLodge TCxxx
            Log("In TCxxx_FailingTest...");

            Assert.Fail("This test is designed to fail to make sure failures are properly reported");
            Assert.Fail("This test is incomplete");

            Log("TCxxx_FailingTest has completed!");
        }


    }
}
