// #define PLAYWRIGHT_TRACING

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

using TextCopy;     // For ClipboardService

namespace SFTests
{
    public class SFTests
    {
        public static string UrlBase = "";
        public static string ProjectName = "";
        public static string ProjectGuid = "";
        public static Dictionary<string, string> Settings = new();

        private BrowserTypeLaunchPersistentContextOptions BrowserOptions;
        private IBrowserContext m_Context;

        // Our "user"
        private IPage m_Page;
        private User m_User;
        private Task m_Task;

#if PLAYWRIGHT_TRACING
        private bool m_TracingActive;
#endif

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
            Log("Start up Playwright");
            IPlaywright playwright = Playwright.CreateAsync().Result;

            BrowserOptions = new BrowserTypeLaunchPersistentContextOptions
            {
                Headless = false,
                //SlowMo = 1000, 
                Channel = "chrome",
                Permissions = new[] {"clipboard-write", "clipboard-read"},
                Args = ["--disable-features=DevToolsDebuggingRestrictions"]
            };
            BrowserOptions.ViewportSize = new ViewportSize();
            BrowserOptions.ViewportSize.Width = 1500;
            BrowserOptions.ViewportSize.Height = 700;

            // Get the context, which is needed for the "Tracing" capability

            // The ChromeConfig setting needs to point to the user data for the Admin user.
            // This allows you to re-use the user data so Chrome doesn't think this is an "untrusted app".
            // For linux, this was "/home/vagrant/.config/google-chrome"
            // For Windows, this was "C:\\Users\\Mike\\AppData\\Local\\Google\\Chrome\\User Data"
            Log("Launch browser");
            m_Context = playwright.Chromium.LaunchPersistentContextAsync(
                Settings["ChromeConfig"],
                BrowserOptions).Result;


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

#if PLAYWRIGHT_TRACING
            // Start the tracing capability
            Log("Start Tracing");
            m_Context.Tracing.StartAsync(new()
                {
                    Screenshots = true,
                    Snapshots = true,
                    Sources = true
                }).Wait();
            m_TracingActive = false;
#endif

            // Set up our user
            Log("Open Page");
            m_Page = m_Context.NewPageAsync().Result;
            m_User = new User(m_Page);
            m_Task = new Task(m_User);

            m_SavedVersion = false;

            Log("Constructor completed.");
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

#if PLAYWRIGHT_TRACING
            // Start new trace for setup:
            m_Context.Tracing.StartChunkAsync().Wait();
            m_TracingActive = true;
#endif
            // log in so we can do some initial cleanup
            try
            {
                m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);
            }
            catch
            {
                Assert.Fail("Unable to log into Scripture Forge");
            }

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

            // If we have a project already open (due to failing to delete it last run), delete it
            TryToDeleteCurrentProject();

            // Save the setup trace
#if PLAYWRIGHT_TRACING
            if (m_TracingActive)
            {
                m_Context.Tracing.StopChunkAsync(new()
                {
                    Path = "Setup.zip"
                }).Wait();
                m_TracingActive = false;
            }
#endif
        }

        [OneTimeTearDown]
        public void OneTimeTearDown()
        {
            Log("In OneTimeTearDown()");

            // If someone's trace didn't get saved, save it for them
#if PLAYWRIGHT_TRACING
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
#endif
            // Close the browser pages we've been using
            m_Page.CloseAsync().Wait();
            m_Context.CloseAsync().Wait();
            Log("Exiting OneTimeTearDown()");
        }

        [SetUp]
        public void SetupForEachTest()
        {
            // Put a blank line between tests:
            Log("");
            Log($"In SetupForEachTest() for {TestContext.CurrentContext.Test.Name}");

            // Close the browser pages we've been using
            Log("Closing browser");
            m_Page.CloseAsync().Wait();
            m_Context.CloseAsync().Wait();

            Log("Start up Playwright");
            IPlaywright playwright = Playwright.CreateAsync().Result;

            Log("Launch browser");
            m_Context = playwright.Chromium.LaunchPersistentContextAsync(
                Settings["ChromeConfig"],
                BrowserOptions).Result;

            // Set up our user
            Log("Open Page");
            m_Page = m_Context.NewPageAsync().Result;
            m_User = new User(m_Page);
            m_Task = new Task(m_User);
            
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
#if PLAYWRIGHT_TRACING
            m_Context.Tracing.StartChunkAsync().Wait();
            m_TracingActive = true;
#endif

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

            Log("Looking for a notice of failure with a Try Again button...");
            // If there is some dialog up with a close button on it, close it.
            if (m_User.AsksIsVisible(PageCommon.TryAgainButton))
            {
                    Log("There is something with a 'Try Again' button showing; we will try to close it...");
                    m_User.ClicksOn(PageCommon.TryAgainButton);
                    // Give dialog time to close before we continue
                    Thread.Sleep(TimeSpan.FromSeconds(2));
            }
        }

        private void SetUiLanguageToEnglish()
        {
            // Check if language is English
            Thread.Sleep(TimeSpan.FromSeconds(2));
            if (m_User.AsksIsVisible(PageCommon.LanguageMenu))
            {
                m_User.ClicksOn(PageCommon.LanguageMenu);
                m_User.WaitsForVisible(PageCommon.EnglishUS);
                Thread.Sleep(TimeSpan.FromSeconds(1));
                m_User.ClicksOn(PageCommon.EnglishUS);
                m_User.WaitsFor(() => false == m_User.AsksIsVisible(PageCommon.EnglishUS));
            }
            //if (m_User.AsksIsVisible(PageCommon.TranslateSection))
            //{
            //    string currentLanguage = m_User.GetsTextOf(PageCommon.TranslateSection);
            //    if (false == currentLanguage.Contains("Translate"))
            //    {
            //        // if not, set it to English
            //        Log($"Changing UI language from {currentLanguage} to US English");
            //        m_User.ClicksOn(PageCommon.LanguageMenu);
            //        m_User.WaitsForVisible(PageCommon.EnglishUS);
            //        Thread.Sleep(TimeSpan.FromSeconds(1));
            //        m_User.ClicksOn(PageCommon.EnglishUS);
            //        m_User.WaitsFor(() => false == m_User.AsksIsVisible(PageCommon.EnglishUS));
            //    }
            //}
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

            // Restore language to English if it wasn't already.
            SetUiLanguageToEnglish();

            // Save the trace for this test case
#if PLAYWRIGHT_TRACING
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
#endif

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


        /// <dokimiondate>7/25/25</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK003_CancelSync()
        {
            // Was TestLodge TC63
            Log("In DOK003_CancelSync...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click the 'Login' button.");
            Log("4.Click on the 'Login with Paratext' on the login page.");
            Log("4.Enter the Paratext credentials and click 'Login'.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("10.Verify that the user lands on the 'My projects' page upon successful login.");
            Log("11.Click 'Connect' on the project 'Sample French'.");
            Log("12.Verify that the page is redirected to the 'Connect Paratext Project' page.");
            Log("13.Select the DBL resources or any project from the Source text(optional) dropdown list.");
            Log("14.Verify that the 'Enable Community Checking' checkbox is checked.");
            Log("15.Click the “Connect” button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("17.Click on the “Edit & review” section from the navigation menu");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl("/translate/");

            Log("18.Select the book and chapter from the dropdown in the header");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Matthew"));

            m_User.ClicksOn(TranslatePage.ChapterSelector);
            m_User.ClicksOn(TranslatePage.SelectChapter(1));

            Log("19.Enter some text content in the empty verse boxes from verse 1 to verse 5.");
            // At least some of these Sleeps are necessary for the text to be
            // correct when we read it back after the refresh.  I didn't take the 
            // time to figure out which ones and for how long.  But these were 
            // enough for the test to pass fairly consistently.
            m_User.ClicksOn(TranslatePage.TargetVerseText(1, 1));
            Thread.Sleep(TimeSpan.FromSeconds(1));

            // There might be existing text left over from a previous test, so clear it:
            m_User.ClearTextOf(TranslatePage.TargetVerseText(1, 1));
            Thread.Sleep(TimeSpan.FromSeconds(2));

            m_User.PressKeysOn(TranslatePage.TargetVerseText(1, 1), "This is my text.");
            Thread.Sleep(TimeSpan.FromSeconds(2));

            m_User.ClearTextOf(TranslatePage.TargetVerseText(1, 2));
            Thread.Sleep(TimeSpan.FromSeconds(2));

            m_User.PressKeysOn(TranslatePage.TargetVerseText(1, 2), "This is more text for verse two.");
            Thread.Sleep(TimeSpan.FromSeconds(2));

            m_User.ClearTextOf(TranslatePage.TargetVerseText(1, 3));
            Thread.Sleep(TimeSpan.FromSeconds(2));

            m_User.PressKeysOn(TranslatePage.TargetVerseText(1, 3), "This is my final text for verse three.");
            Thread.Sleep(TimeSpan.FromSeconds(2));

            // Click somewhere else to indicate we are done with verse 3:
            m_User.ClicksOn(TranslatePage.TargetVerseText(1, 4));

            Log("20.Reload the webpage");

            m_User.RefreshesPage();

            // Give a chance for the old page to go away and a new one appear:
            Thread.Sleep(TimeSpan.FromSeconds(10));

            Log("21.Verify that the text content entered in the previous step persists after page refresh");
            string text = m_User.GetsTextOf(TranslatePage.TargetVerseText(1, 1));
            Assert.That(text, Is.EqualTo("This is my text."));
            text = m_User.GetsTextOf(TranslatePage.TargetVerseText(1, 2));
            Assert.That(text, Is.EqualTo("This is more text for verse two."));
            text = m_User.GetsTextOf(TranslatePage.TargetVerseText(1, 3));
            Assert.That(text, Is.EqualTo("This is my final text for verse three."));

            Log("22.Navigate to the Sync with Paratext page from the navigation drawer.");
            m_User.ClicksOn(PageCommon.Synchronize);
            m_User.WaitsForUrl(SynchronizePage.UrlSuffix);

            Log("23.Click on the Sync with Paratext button");
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.QuickClicks(SynchronizePage.SynchronizeButton);

            Log("24.Verify the progress bar is running");
            // We need to wait for the actual project synching, not just the initial steps
            m_User.WaitsFor(() =>
            {
                string headerText = m_User.GetsTextOf(SynchronizePage.ProgressDialogHeader);
                return headerText.Contains("Scripture Forge Test Project1");
            }, 300, "Wait for project name to show in progress");

            Log("25.Click the cancel button.");
            m_User.ClicksOn(SynchronizePage.CancelButton);

            Log("26.Verify that the Sync is cancelled and displayed with this message, “Something went wrong the last time Scripture Forge attempted to synchronize the project with Paratext.If it still doesn't work after you try again, please report the problem by writing to help@scriptureforge.org.”");
            m_User.WaitsForVisible(SynchronizePage.SynchronizeFailureMessage);

            Log("27.Click on the Sync with Paratext button");
            m_User.ClicksOn(SynchronizePage.SynchronizeButton);

            Log("28.Verify the message appeared as “Successfully synchronized Sample French with Paratext.” after synchronization.");
            LocatorWaitForOptions options = new();
            options.Timeout = 10 * 60 * 1000;        // 10 minutes in milliseconds
            m_User.WaitsForVisible(SynchronizePage.SynchronizeSuccessMessage, null, options);

            Log("   Wait for message to go away");
            m_User.WaitsFor(() => false == m_User.AsksIsVisible(SynchronizePage.SynchronizeSuccessMessage));

            Log("Clean - up Steps:");
            Log("Delete our text and re-sync");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl("/translate/");
            m_User.ClicksOn(TranslatePage.TargetVerseText(1, 1));
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.ClearTextOf(TranslatePage.TargetVerseText(1, 1));
            m_User.ClicksOn(TranslatePage.TargetVerseText(1, 2));
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.ClearTextOf(TranslatePage.TargetVerseText(1, 2));
            m_User.ClicksOn(TranslatePage.TargetVerseText(1, 3));
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.ClearTextOf(TranslatePage.TargetVerseText(1, 3));

            m_User.ClicksOn(PageCommon.Synchronize);
            m_User.WaitsForUrl(SynchronizePage.UrlSuffix);
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.ClicksOn(SynchronizePage.SynchronizeButton);
            m_User.WaitsForVisible(SynchronizePage.SynchronizeSuccessMessage, null, options);

            Log("   Wait for message to go away");
            m_User.WaitsFor(() => false == m_User.AsksIsVisible(SynchronizePage.SynchronizeSuccessMessage));

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK003_CancelSync has completed!");
        }


        /// <dokimiondate>12/1/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK029_BookOrder()
        {
            // Was TestLodge TC151
            Log("In DOK029_BookOrder...");

            Log("Setup steps:");
            Log("1.Open the Paratext application.");
            Log("2.Click on the hamburger(menu) icon.");
            Log("3.Click on the “Switch to full menu” arrow.");
            Log("4.Click on ‘New Project.’");
            Log("5.Verify that the project properties dialog box appeared.");
            Log("6.Click on the “Edit” button in the Short Name.");
            Log("7.Verify that the “Edit full name” dialog box appeared.");
            Log("8.Enter the Project name as ‘Hindi Project’ in the full name field.");
            Log("9.Click on the Ok button.");
            Log("10.Verify that the “Edit full name” dialog box disappeared.");
            Log("11.Select “Hindi” as a project language in the Language dropdown.");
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
            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/. ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("7.Click \"Connect\" on the project ‘Hindi Project’ ");
            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select the DBL resources or any project as the Source project.");
            Log("10.Verify that the \"Community Checking\" checkbox is checked.");
            Log("11.Click on the “Connect” button");
            Log("12.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("13.Click on the “Edit & review” section from the navigation menu");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl("/translate/");

            Log("14.Verify the drop-down menu in the header should have the added books");
            m_User.ClicksOn(TranslatePage.BookSelector);
            string bookName = m_User.GetsTextOf(TranslatePage.BookInDropDown(1));
            Assert.That(bookName, Is.EqualTo("Matthew"), "First book should be Matthew");
            bookName = m_User.GetsTextOf(TranslatePage.BookInDropDown(2));
            Assert.That(bookName, Is.EqualTo("Mark"), "Second book should be Mark");
            // Close the dropdown:
            m_User.ClicksOn(TranslatePage.SelectBook("Matthew"));

            Log("15.Navigate to the “Manage Questions” page under the “Community Checking” task");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);
            m_User.WaitsForUrl("/checking");

            Log("16.Click on the Add Question Button and add a question for two books");
            Thread.Sleep(TimeSpan.FromMilliseconds(3000));

            m_User.ClicksOn(ManageQuestionsPage.AddQuestionButton);
            m_User.WaitsForVisible(AddQuestionDialog.StartReferenceInput);
            m_User.ClicksOn(AddQuestionDialog.StartReferenceControl);
            m_User.SetsTextOfTo(AddQuestionDialog.StartReferenceInput, "MRK 1:1");
            m_User.ClicksOn(AddQuestionDialog.EndReferenceControl);
            m_User.SetsTextOfTo(AddQuestionDialog.EndReferenceInput, "MRK 1:2");
            string desiredQuestionText1 = "This is my question on Mark.";
            m_User.ClicksOn(AddQuestionDialog.QuestionText);
            m_User.SetsTextOfTo(AddQuestionDialog.QuestionText, desiredQuestionText1);
            m_User.ClicksOn(AddQuestionDialog.SaveButton);

            m_User.ClicksOn(ManageQuestionsPage.AddQuestionButton);
            m_User.WaitsForVisible(AddQuestionDialog.StartReferenceInput);
            m_User.ClicksOn(AddQuestionDialog.StartReferenceControl);
            m_User.SetsTextOfTo(AddQuestionDialog.StartReferenceInput, "MAT 1:1");
            m_User.ClicksOn(AddQuestionDialog.EndReferenceControl);
            m_User.SetsTextOfTo(AddQuestionDialog.EndReferenceInput, "MAT 1:2");
            string desiredQuestionText2 = "This is my question on Matthew.";
            m_User.ClicksOn(AddQuestionDialog.QuestionText);
            m_User.SetsTextOfTo(AddQuestionDialog.QuestionText, desiredQuestionText2);
            m_User.ClicksOn(AddQuestionDialog.SaveButton);

            Log("17.Navigate to the “Questions & answers” page");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("18.Click on the dropdown above the quill box");
            m_User.ClicksOn(CheckingBookPage.BookDropdown);

            Log("19.Observe the book order in the dropdown list");
            Log("20.Verify the dropdown list book order should match the book order in the “ Edit & review” section");
            bookName = m_User.GetsTextOf(CheckingBookPage.BookInDropDown(1));
            Assert.That(bookName, Is.EqualTo("Matthew"), "First book should be Matthew");
            bookName = m_User.GetsTextOf(CheckingBookPage.BookInDropDown(2));
            Assert.That(bookName, Is.EqualTo("Mark"), "Second book should be Mark");
            // Close the dropdown:
            m_User.ClicksOn(CheckingBookPage.BookInDropDown(1));

            Log("Clean - up Steps:");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK029_BookOrder has completed!");
        }

        // Can't do Action step 22
        /// <dokimiondate>7/25/25</dokimiondate>
        [Test]
        [Category("Can't Do")]
        public void DOK030_DetectDuplicateNotes()
        {
            // Was TestLodge TC152
            Log("In DOK030_DetectDuplicateNotes...");

            //Setup steps:");
            Log("1.Open the Paratext application.");
            Log("2.Click on the hamburger(menu) icon.");
            Log("3.Click on the “Switch to full menu” arrow.");
            Log("4.Click on ‘New Project.’");
            Log("5.Verify that the project properties dialog box appeared.");
            Log("6.Click on the “Edit” button in the Short Name.");
            Log("7.Verify that the “Edit full name” dialog box appeared.");
            Log("8.Enter the Project name as ‘TestProject’ in the full name field.");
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
            Log("22.Select the book(Eg: Genesis )");
            Log("23.Select a verse and add some text(Eg: Verse 2 )");
            Log("24.Insert a SF note(star) icon in a particular word in the verse by clicking the Insert menu / Project note");
            Log("25.Insert a to-do note(flag) icon on another word by clicking the Insert menu/ Project note");
            Log("26.Click on the hamburger icon in the Paratext application.");
            Log("27.Click on ‘Send / Receive Projects’.");
            Log("28.Verify that the dialog box has the message “Paratext sent the entire project”.");
            Log("29.Close the dialog box by clicking the “Close” button");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps:");
            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/. ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the project “TestProject”");
            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select the DBL resources or any project as the Source project.");
            Log("10.Verify that the \"Community Checking\" checkbox is checked.");
            Log("11.Click on the “Connect” button");
            Log("12.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("13.Navigate to the “Edit & Review” page under the translation task");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl("/translate/");

            Log("14.Select a book by clicking the book's list box that has a note icon.");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Matthew"));
            m_User.ClicksOn(TranslatePage.ChapterSelector);
            m_User.ClicksOn(TranslatePage.SelectChapter(1));

            Log("15.Verify the note icon appeared on the word");
            string text = m_User.GetsTextOf(TranslatePage.TargetVerseText(1, 16));
            Assert.That(text, Contains.Substring("DOK030"), "Word is present");

            string note = m_User.GetsTextOf(TranslatePage.TargetVerseNote(1, 16));

            Log("16.Verify the note icon type which is selected in the PT");
            string noteStyle = m_User.GetsAttributeOf(TranslatePage.TargetVerseNote(1, 16), "style");
            Assert.That(noteStyle, Contains.Substring("flag"), "Note has right icon");

            Log("17.Select the note icon along with its content");
            m_User.ClicksOn(TranslatePage.TargetVerseNote(1, 16));
            m_User.PressKey("End", "Shift");

            Log("18.Press the delete key on the keyboard Or Press the backspace key on the keyboard");
            m_User.PressKey("Delete");

            Log("19.Verify the word disappeared that has the note icon");
            text = m_User.GetsTextOf(TranslatePage.TargetVerseText(1, 16));
            Assert.That(text.Contains("DOK030"), Is.False, "Word is deleted.");

            Log("21.Undo the changes by pressing CTRL + Z");
            m_User.PressKey("z", "Control");

            Log("22.Verify the deleted word should reappeared in the same position before deleting its content");
            // Getting text fails because there are multiple usx-segment with [@data-segment='verse_1_16']
            // Also, we can't get the order of items selected by XPaths.
            text = m_User.GetsTextOf(TranslatePage.TargetVerseText(1, 16));
            Assert.That(text, Contains.Substring("DOK030"), "Word is present");

            Log("24.Navigate to the “Sync With Paratext”  page");
            m_User.ClicksOn(PageCommon.Synchronize);

            Log("25.Sync the project by clicking on the “Sync With Paratext” button");
            Thread.Sleep(TimeSpan.FromSeconds(1));
            DateTime start = DateTime.Now;
            m_User.ClicksOn(SynchronizePage.SynchronizeButton);
            LocatorWaitForOptions options = new();
            options.Timeout = 10 * 60 * 1000;        // 10 minutes in milliseconds
            m_User.WaitsForVisible(SynchronizePage.SynchronizeSuccessMessage, null, options);
            TimeSpan duration = DateTime.Now - start;
            Log($"Synchronization took {duration.TotalSeconds} seconds");

            Log("   Wait for message to go away");
            m_User.WaitsFor(() => false == m_User.AsksIsVisible(SynchronizePage.SynchronizeSuccessMessage));

            Log("26.Navigate to the “Edit & review” page after successful synchronization");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);

            Log("27.Verify that the note position should appeared in the same position before deleting its content");


            Log("Clean - up Steps:");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK030_DetectDuplicateNotes has completed!");
        }

        /// <dokimiondate>4/17/25</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK031_QuestionIcons()
        {
            // Was TestLodge TC153
            Log("In DOK031_QuestionIcons...");

            Log("Setup steps:");
            Log("1.Open the Paratext application.");
            Log("2.Click on the hamburger(menu) icon.");
            Log("3.Click on the “Switch to full menu” arrow.");
            Log("4.Click on ‘New Project.’");
            Log("5.Verify that the project properties dialog box appeared.");
            Log("6.Click on the “Edit” button in the Short Name.");
            Log("7.Verify that the “Edit full name” dialog box appeared.");
            Log("8.Enter the Project name as ‘French Target’ in the full name field.");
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
            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/. ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the project \"French target\"");
            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select the DBL resources or any project as the Source project.");
            Log("10.Verify that the \"Community Checking\" checkbox is checked.");
            Log("11.Click on the “Connect” button");
            Log("12.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("13.Navigate to the “Manage Questions” page under Community Checking.");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);

            Log("14.Click on the Add Question button.");
            Log("15.Verify that the New Question dialog box appeared.");
            Log("16.Select the book and chapter(Eg: Gen 1:1) from the scripture reference dropdown.");
            Log("17.Type \"Question 1\" in the Question field.");
            Log("18.Click on the Save button.");
            string q1 = "Question on Matthew 3:1?";
            ManageQuestionsPage.AddQuestion(m_User, "MAT", 3, 1, q1);

            Log("19.Verify that the newly added question appeared in the Manage Questions section.");
            string count = m_User.GetsTextOf(ManageQuestionsPage.BookQuestionsCount("Matthew"));
            Assert.That(count, Contains.Substring("1 question"));
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.BookIcon("Matthew"));
            count = m_User.GetsTextOf(ManageQuestionsPage.ChapterQuestionsCount("Matthew", 3));
            Assert.That(count, Contains.Substring("1 question"));
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.ChapterIcon("Matthew", 3));
            string text = m_User.GetsTextOf(ManageQuestionsPage.QuestionText("Matthew", 3, 1));
            Assert.That(text, Contains.Substring(q1));

            Log("20.Click on the Add Question button.");
            Log("21.Verify that the New Question dialog box appeared");
            Log("22.Select the book and chapter(Eg: Gen 2:1) from the scripture reference dropdown.");
            Log("23.Type \"Question 2\" in the Question field.");
            Log("24.Click on the Save button.");
            string q2 = "Question on Matthew 4:2?";
            ManageQuestionsPage.AddQuestion(m_User, "MAT", 4, 2, q2);

            Log("25.Verify that the newly added question appeared in the Manage Questions section.");
            count = m_User.GetsTextOf(ManageQuestionsPage.BookQuestionsCount("Matthew"));
            Assert.That(count, Contains.Substring("2 question"));
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.BookIcon("Matthew"));
            count = m_User.GetsTextOf(ManageQuestionsPage.ChapterQuestionsCount("Matthew", 4));
            Assert.That(count, Contains.Substring("1 question"));
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.ChapterIcon("Matthew", 4));
            text = m_User.GetsTextOf(ManageQuestionsPage.QuestionText("Matthew", 4, 1));
            Assert.That(text, Contains.Substring(q2));


            Log("26.Click on the Add Question button.");
            Log("27.Verify that the New Question dialog box appeared");
            Log("28.Select the book and chapter(Eg: Gen 4:1)from the scripture reference dropdown.");
            Log("29.Type \"Question 3\" in the Question field.");
            Log("30.Click on the Save button.");
            string q3 = "Question on Matthew 5:3?";
            ManageQuestionsPage.AddQuestion(m_User, "MAT", 5, 3, q3);

            Log("31.Verify that the newly added question appeared in the Manage Questions section.");
            count = m_User.GetsTextOf(ManageQuestionsPage.BookQuestionsCount("Matthew"));
            Assert.That(count, Contains.Substring("3 questions"));
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.BookIcon("Matthew"));
            count = m_User.GetsTextOf(ManageQuestionsPage.ChapterQuestionsCount("Matthew", 5));
            Assert.That(count, Contains.Substring("1 question"));
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.ChapterIcon("Matthew", 5));
            text = m_User.GetsTextOf(ManageQuestionsPage.QuestionText("Matthew", 5, 1));
            Assert.That(text, Contains.Substring(q3));

            Log("32.Click on the “Questions & Answers” in the navigation drawer under the Community Checking task");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("33.Click on the book selection dropdown from the header");
            m_User.ClicksOn(CheckingBookPage.BookDropdown);

            Log("34.Select the book that has three questions(Eg: Genesis )");
            m_User.ClicksOn(CheckingBookPage.SelectBook("Matthew"));

            Log("35.Click on the questions filter button");
            m_User.ClicksOn(CheckingBookPage.FilterButton);

            Log("36.Select the “Current book” filter from the list");
            m_User.ClicksOn(CheckingBookPage.CurrentBookButton);

            Log("37.Verify that the three added questions are displayed under the \"Questions\" pane.");
            string questionFromSf = m_User.GetsTextOf(CheckingBookPage.QuestionText(1));
            Assert.That(questionFromSf, Is.EqualTo(q1));
            questionFromSf = m_User.GetsTextOf(CheckingBookPage.QuestionText(2));
            Assert.That(questionFromSf, Is.EqualTo(q2));
            questionFromSf = m_User.GetsTextOf(CheckingBookPage.QuestionText(3));
            Assert.That(questionFromSf, Is.EqualTo(q3));

            Log("38.Click on the second question(Eg: Gen 2:1)");
            m_User.ClicksOn(CheckingBookPage.QuestionText(2));

            Log("39.Verify that the verse related to that question is highlighted in the quill box with question icon");
            string attribute = m_User.GetsAttributeOf(CheckingBookPage.Verse(4, 2), "class");
            Assert.That(attribute, Contains.Substring("highlight-segment"));
            Assert.That(attribute, Contains.Substring("question-segment"));

            Log("40.Click on the questions filter button");
            m_User.ClicksOn(CheckingBookPage.FilterButton);

            Log("41.Select “Current Chapter” filter from the list");
            m_User.ClicksOn(CheckingBookPage.CurrentChapterButton);

            Log("42.Verify that the Chapter selection dropdown is enabled in the header");
            m_User.WaitsFor(() => m_User.AsksIsEnabled(CheckingBookPage.ChapterSelect));

            Log("43.Click on the Chapter selection dropdown");
            m_User.ClicksOn(CheckingBookPage.ChapterSelect);

            Log("44.Select the chapter number that has a third question(Eg: Chapter 4 )");
            m_User.ClicksOn(CheckingBookPage.SelectChapter(5));

            Log("45.Verify that the verse related to that question is highlighted in the quill box with question icon");
            attribute = m_User.GetsAttributeOf(CheckingBookPage.Verse(5, 3), "class");
            Assert.That(attribute, Contains.Substring("highlight-segment"));
            Assert.That(attribute, Contains.Substring("question-segment"));

            Log("46.Navigate back to the chapter that has a second question(Eg: Chapter 2)");
            m_User.ClicksOn(CheckingBookPage.ChapterSelect);
            m_User.ClicksOn(CheckingBookPage.SelectChapter(4));

            Log("47.Verify that question is displayed with question icon in the quill box");
            attribute = m_User.GetsAttributeOf(CheckingBookPage.Verse(4, 2), "class");
            Assert.That(attribute, Contains.Substring("highlight-segment"));
            Assert.That(attribute, Contains.Substring("question-segment"));


            Log("Clean-up Steps:");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK031_QuestionIcons has completed!");
        }


        /// <dokimiondate>12/1/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK036_FailedSyncShownInMenu()
        {
            // Was TestLodge TC158
            // Was not in TestLodge
            Log("In DOK036_FailedSyncShownInMenu...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps:");

            Log("1.Open the URL https://qa.scriptureforge.org/ in any browser.");
            Log("2.Click the \"Login button.");
            Log("3.Click \"Login with Paratext\" on the login page.");
            Log("4.Enter your Paratext credentials and click \"Login.\"");
            Log("5.Verify that the user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the \"Sample French\" project.");
            Log("8.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select \"DBL resources\" or any project from the \"Source Text (optional)\" dropdown list.");
            Log("10.Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("11.Click the \"Connect\" button.");
            Log("12.Wait for a few minutes");
            Log("13.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("14.Click on the “ Edit & review” section from the navigation menu");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl("/translate/");

            Log("15.Verify the dropdown menu in the header should have a book");
            string book = m_User.GetsTextOf(TranslatePage.BookSelector);
            Assert.That(book, Is.EqualTo("Matthew"), "The book dropdown contains our book");


            // Add some text so there is something to sync.
            Log("   Select the book and chapter from the dropdown in the header");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Matthew"));

            m_User.ClicksOn(TranslatePage.ChapterSelector);
            m_User.ClicksOn(TranslatePage.SelectChapter(1));

            Log("   Enter some text");
            m_User.ClicksOn(TranslatePage.TargetVerseText(1, 1));
            Thread.Sleep(TimeSpan.FromSeconds(1));

            // There might be existing text left over from a previous test, so clear it:
            m_User.ClearTextOf(TranslatePage.TargetVerseText(1, 1));

            m_User.PressKeysOn(TranslatePage.TargetVerseText(1, 1), "This is some different text.");

            m_User.ClearTextOf(TranslatePage.TargetVerseText(1, 2));

            m_User.PressKeysOn(TranslatePage.TargetVerseText(1, 2), "This is more different text for verse two.");

            m_User.ClearTextOf(TranslatePage.TargetVerseText(1, 3));

            m_User.PressKeysOn(TranslatePage.TargetVerseText(1, 3), "This is my final different text for verse three.");


            Log("16.Navigate to the “Sync with Paratext” page.");
            m_User.ClicksOn(PageCommon.Synchronize);
            m_User.WaitsForUrl(SynchronizePage.UrlSuffix);

            Log("17.Click the “Sync with Paratext” button.");
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.QuickClicks(SynchronizePage.SynchronizeButton);

            Log("18.Verify the progress is started to sync with PT.");
            // We need to wait for the actual project synching, not just the initial steps
            m_User.WaitsFor(() =>
            {
                string headerText = m_User.GetsTextOf(SynchronizePage.ProgressDialogHeader);
                return headerText.Contains("Scripture Forge Test Project1");
            }, 300, "Wait for project name to show in progress");

            Log("19.Click the cancel button.");
            m_User.ClicksOn(SynchronizePage.CancelButton);

            Log("20.Verify the error icon displayed on the Sync with paratext menu in the navigation drawer.");
            m_User.WaitsFor(() =>
            {
                string iconClass = m_User.GetsAttributeOf(PageCommon.SyncIcon, "class");
                return false == iconClass.Contains("mat-badge-hidden");
            });

            Log("21.Log out from the SF administrator.");
            Log("   We don't so we can delete the project.");

            Log("Clean - up Steps:");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK036_FailedSyncShownInMenu has completed!");
        }


        /// <dokimiondate>12/1/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK038_InformWhenLackingPermission()
        {
            // Was TestLodge TC161
            Log("In DOK038_InformWhenLackingPermission...");

            Log("Setup steps");
            Log("1.Open the Paratext application.");
            Log("2.Click on the hamburger(menu) icon.");
            Log("3.Click on the “Switch to full menu” arrow.");
            Log("4.Click on ‘New Project’.");
            Log("5.Verify that the Project Properties dialog box appears.");
            Log("6.Click the “Edit” button next to the Short Name.");
            Log("7.Verify that the “Edit Full Name” dialog box appears.");
            Log("8.Enter ‘Sample French’ as the project name in the Full Name field.");
            Log("9.Click the OK button.");
            Log("10.Verify that the “Edit Full Name” dialog box disappears.");
            Log("11.In the Language dropdown, select “French” as the project language.");
            Log("12.In the Type of Project dropdown, select ‘Back Translation’ as the project type.");
            Log("13.Select any available project from the Based On dropdown.");
            Log("14.Verify that the red alert disappears once the base project is selected.");
            Log("15.Verify that the registration message states: “This type of project inherits the registration of its base project.”");
            Log("16.Click the OK button.");
            Log("17.Verify that a Paratext dialog opens with the Create USFM 3 / Create USFM 2 button options.");
            Log("18.Click the Create USFM 3 button.");
            Log("19.Verify that the project is successfully created and a new window opens.");
            Log("20.Click on the project hamburger icon in the Paratext application.");
            Log("21.Click on the “Switch to full menu” arrow.");
            Log("22.Click on the project hamburger icon again in the Paratext application.");
            Log("23.Click on ‘Manage Books’ → ‘Create Books’.");
            Log("24.Verify that the Create Book(s) dialog box opens.");
            Log("25.Click the Choose button.");
            Log("26.Verify that the Book to Create dialog box opens.");
            Log("27.Select the books(e.g., Genesis, Matthew, Ruth, etc.) to be created in the project.");
            Log("28.Click the OK button.");
            Log("29.Verify that all selected books are created in the project.");
            Log("30.Click on the project hamburger icon in the Paratext application.");
            Log("31.Click on the “Switch to full menu” arrow.");
            Log("32.Click Project Settings > User Permissions.");
            Log("33.Verify that the User Setup dialog box opens.");
            Log("34.Select the Select All checkbox, then click the OK button.");
            Log("35.Click the OK button in the User Permissions dialog box.");
            Log("36.Click on the hamburger icon in the Paratext application.");
            Log("37.Click  ‘Project Settings’ → ‘User permissions’ → Book Permissions.");
            Log("38.Uncheck some of the book permission((e.g., Genesis, Matthew) from the Book Permission dialog box.");
            Log("39.Click the \"OK\" button.");
            Log("40.Click the \"Other Permission\"  button.");
            Log("41.Uncheck the permission for the user from the Other Permission dialog box.");
            Log("42.Click the \"OK\" button.");
            Log("43.Click on the hamburger icon in the Paratext application.");
            Log("44.Click on ‘Send / Receive Projects’.");
            Log("45.Verify that the dialog box displays the message: “Paratext sent the entire project.”");
            Log("46.Close the dialog box by clicking the Close button.");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps:");
            Log("1.Open the URL https://qa.scriptureforge.org/ in any browser.");
            Log("2.Click the \"Login\" button.");
            Log("3.Click \"Login with Paratext\" on the login page.");
            Log("4.Enter your Paratext credentials and click \"Login.\"");
            Log("5.Verify that the user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the \"Sample French\" project.");
            Log("8.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select \"DBL resources\" or any project from the \"Source Text (optional)\" dropdown list.");
            Log("10.Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("11.Click the \"Connect\" button.");
            Log("12.Wait for a few minutes");
            Log("13.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("14.Navigate to the “Edit & Review” page.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl("/translate/");

            Log("15.Select a book by clicking the list box for a book that does not have permission.");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Acts"));

            Log("16.Select the chapter by clicking the list box for a chapter that the book does not have permission to access");
            Log("17.Verify all chapters do not have permission to edit the text.");
            Log("18.Verify the warning message should appear above the quill box");
            Log("19.Verify the warning message should have “ You don't have permission to edit this chapter, even though you have the Administrator role. Permissions can only be changed in Paratext ” text.");
            string desired = "You don't have permission to edit this chapter, even though you have the Administrator role. Permissions can only be changed in Paratext";
            for (int chapter = 1; chapter <= 28; chapter++)
            {
                m_User.ClicksOn(TranslatePage.ChapterSelector);
                m_User.ClicksOn(TranslatePage.SelectChapter(chapter));
                // Give the warning a chance to go away for the new chapter:
                Thread.Sleep(TimeSpan.FromSeconds(1));
                m_User.WaitsForVisible(TranslatePage.WarningNotice);
                string actual = m_User.GetsTextOf(TranslatePage.WarningNotice);
                Assert.That(actual, Contains.Substring(desired), "Warning matches expected.");
            }

            Log("20.Log out from the SF administrator.");
            Log("We don't log out so the Admin can delete the project.");


            Log("Clean - up Steps:");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();


            Log("DOK038_InformWhenLackingPermission has completed!");
        }


        // Incomplete: There are no books at Action step 14.
        /// <dokimiondate>12/1/24</dokimiondate>
        [Test]
        [Category("Incomplete")]
        public void DOK044_BooksShowWhenChangeLanguage()
        {
            // Was TestLodge TC167
            Log("In DOK044_BooksShowWhenChanceLanguage...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps:");
            Log("1.Open the URL https://qa.scriptureforge.org/ in any browser.");
            Log("2.Click the \"Login\" button.");
            Log("3.Click \"Login with Paratext\" on the login page.");
            Log("4.Enter your Paratext credentials and click \"Login.\"");
            Log("5.Verify that the user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the \"Sample French\" project.");
            Log("8.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select \"DBL resources\" or any project from the \"Source Text (optional)\" dropdown list.");
            Log("10.Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("11.Click the \"Connect\" button.");
            Log("12.Wait for a few minutes");
            Log("13.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("14.Verify the “Translate and community checking” task should have some book in the Navigation drawer.");
            ;

            Log("15.Click the language icon.");
            m_User.ClicksOn(PageCommon.LanguageMenu);

            Log("16.Verify the \"Language\" list should appear.");
            m_User.WaitsForVisible(PageCommon.Spanish);

            Log("17.Select any language(e.g Spanish) from the list box.");
            m_User.ClicksOn(PageCommon.Spanish);

            Log("18.Verify delay should not appear to show navigation drawer items after selecting a language.");
            ;

            Log("19.Verify the language switchover should happen within seconds.");
            Thread.Sleep(TimeSpan.FromSeconds(2));
            Assert.That(m_User.AsksIsVisible(PageCommon.TranslateOverviewSpanish), Is.True);
            Assert.That(m_User.AsksIsVisible(PageCommon.TranslateEditAndReviewSpanish), Is.True);
            Assert.That(m_User.AsksIsVisible(PageCommon.TranslateGenerateDraftSpanish), Is.True);
            Assert.That(m_User.AsksIsVisible(PageCommon.CommunityCheckingManageQuestionsSpanish), Is.True);
            Assert.That(m_User.AsksIsVisible(PageCommon.CommunityQandASpanish), Is.True);

            Log("20.Logout from the Project administrator.");
            Log("We don't log out so the Admin can delete the project.");

            Log("Cleanup steps:");
            Log("     Restore English UI");
            m_User.ClicksOn(PageCommon.LanguageMenu);
            m_User.WaitsForVisible(PageCommon.EnglishUS);
            m_User.ClicksOn(PageCommon.EnglishUS);
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Assert.Fail("This test is incomplete");

            Log("DOK044_BooksShowWhenChanceLanguage has completed!");
        }


        /// <dokimiondate>12/1/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK045_QuestionHighlightsVerse()
        {
            // Was TestLodge TC168
            Log("In DOK045_QuestionHighlightsVerse...");

            Log("Setup steps:");
            Log("1.Open the Paratext application.");
            Log("2.Click on the hamburger(menu) icon.");
            Log("3.Click on the “Switch to full menu” arrow.");
            Log("4.Click on ‘New Project.’");
            Log("5.Verify that the project properties dialog box appeared.");
            Log("6.Click on the “Edit” button in the Short Name.");
            Log("7.Verify that the “Edit full name” dialog box appeared.");
            Log("8.Enter the Project name as ‘Hindi Project’ in the full name field.");
            Log("9.Click on the Ok button.");
            Log("10.Verify that the “Edit full name” dialog box disappeared.");
            Log("11.Select “Hindi” as a project language in the Language dropdown.");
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
            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/. ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("7.Click \"Connect\" on the project ‘Hindi Project’ ");
            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select the DBL resources or any project as the Source project.");
            Log("10.Verify that the \"Community Checking\" checkbox is checked.");
            Log("11.Click on the “Connect” button");
            Log("12.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("13.Navigate to the “Manage Questions” page under Community Checking");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);

            Log("14.Verify the \"Add question\" button should appear");
            m_User.WaitsForVisible(ManageQuestionsPage.AddQuestionButton);

            Log("15.Click the \"Add question\" button");
            m_User.ClicksOn(ManageQuestionsPage.AddQuestionButton);

            Log("16.Verify the \"New question\" dialog should appear");
            m_User.WaitsForVisible(AddQuestionDialog.StartReferenceInput);

            Log("17.Enter the chapter &verse number in the \"Scripture reference\" box.(e.g. 1PE 1:22)");
            m_User.ClicksOn(AddQuestionDialog.StartReferenceControl);
            m_User.SetsTextOfTo(AddQuestionDialog.StartReferenceInput, $"ACT 2:40");

            Log("18.Verify the yellow highlight appeared for reference passages");
            Log("19.Verify the auto - scrolling happened and highlights the specific verse");
            m_User.WaitsFor(() => m_User.GetsAttributeOf(AddQuestionDialog.Verse(2, 40), "class").Contains("highlight-segment"));

            Log("     Close the Add Question dialog.");
            m_User.ClicksOn(AddQuestionDialog.CancelButton);

            Log("     Wait for the Add Question dialog to close.");
            m_User.WaitsFor(() => m_User.AsksIsVisible(AddQuestionDialog.StartReferenceInput) == false);

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK045_QuestionHighlightsVerse has completed!");
        }


        /// <dokimiondate>5/16/25</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK049_HelpLinksOnFooter()
        {
            // Was TestLodge TC172
            Log("In DOK049_HelpLinksOnFooter...");

            m_Task.LogsOut();

            Log("Action Steps:");

            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/.");
            m_User.GoesToUrl(SFTests.UrlBase);

            Log("2.Verify that the user navigated to Scripture forge application");
            m_User.WaitsForUrl(SFTests.UrlBase, true);

            Log("3.Scroll down to the footer");
            Log("4.Verify that the ‘Help’, ‘Terms’, ‘Privacy’, ‘Learn more’, ‘Community support’ links available on the footer");
            m_User.WaitsForVisible(LoginPages.HelpButton);
            m_User.WaitsForVisible(LoginPages.TermsButton);
            m_User.WaitsForVisible(LoginPages.PrivacyButton);
            m_User.WaitsForVisible(LoginPages.LearnMoreButton);
            m_User.WaitsForVisible(LoginPages.CommunitySupportButton);

            Log("5.Click on the ‘Help’ link");
            m_User.ClicksOn(LoginPages.HelpButton);

            Log("6.Verify that the user redirected to https://help.scriptureforge.org/ ");
            // The help link opens a new tab, so get a list of pages to see if the correct one opened.
            bool found = FindPage("https://help.scriptureforge.org");
            Assert.That(found, "The correct page was opened.");

            Log("7.Click on the ‘Privacy’ link");
            m_User.ClicksOn(LoginPages.PrivacyButton);

            Log("8.Verify that the user redirected to https://qa.scriptureforge.org/Privacy ");
            m_User.WaitsForUrl("https://qa.scriptureforge.org/Privacy", true);

            Log("     Go back to home page.");
            m_Page.GoBackAsync().Wait();

            Log("9.Click on the ‘Terms’ link");
            m_User.ClicksOn(LoginPages.TermsButton);

            Log("10.Verify that the user redirected to https://qa.scriptureforge.org/Terms ");
            m_User.WaitsForUrl("https://qa.scriptureforge.org/Terms", true);

            Log("     Go back to home page.");
            m_Page.GoBackAsync().Wait();

            Log("11.Click on the ‘Learn more’ link");
            m_User.ClicksOn(LoginPages.LearnMoreButton);

            Log("12.Verify that the user redirected to https://qa.scriptureforge.org/learn-more ");
            m_User.WaitsForUrl("https://help.scriptureforge.org/", true);

            Log("     Go back to home page.");
            m_Page.GoBackAsync().Wait();

            Log("13.Click on the ‘Community support’ link");
            m_User.ClicksOn(LoginPages.CommunitySupportButton);

            Log("14.Verify that the user redirected to https://community.scripture.software.sil.org/c/scripture-forge/ ");
            // The community support link opens a new tab, so get a list of pages to see if the correct one opened.
            found = FindPage("https://community.scripture.software.sil.org/c/scripture-forge");
            Assert.That(found, "The correct page was opened.");

            Log("15.Click on the ‘SIL International’");
            m_User.ClicksOn(LoginPages.Copyright);

            Log("16.Verify that the user is redirected to https://www.sil.org/ ");
            // The copyright link opens a new tab, so get a list of pages to see if the correct one opened.
            found = FindPage("https://www.sil.org/");
            Assert.That(found, "The correct page was opened.");

            Log("17.Verify all the links in the footer in Arabic UI");
            //  TODO?

            Log("     Log back in");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("DOK049_HelpLinksOnFooter has completed!");
        }

        private bool FindPage(string target)
        {
            Thread.Sleep(TimeSpan.FromSeconds(5));
            IReadOnlyList<IPage> pages = m_Context.Pages;
            bool found = false;
            foreach (var page in pages)
            {
                Log("Candidate Url: " + page.Url);
                if (page.Url.ToLower().Contains(target))
                {
                    found = true;
                    page.CloseAsync().Wait();
                    break;
                }
            }
            return found;
        }


        /// <dokimiondate>12/1/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK052_SyncPortuguese()
        {
            // Was TestLodge TC177
            Log("In DOK052_SyncPortuguese...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");
            Log("1.Open the URL https://qa.scriptureforge.org/  in any browser.");
            Log("2.Click the \"Login\" button.");
            Log("3.Click \"Login with Paratext\" on the login page.");
            Log("4.Enter your Paratext credentials and click \"Login.\"");
            Log("5.Verify that the user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the \"Sample French\" project.");
            Log("8.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select \"DBL resources\" or any project from the \"Source Text (optional)\" dropdown list.");
            Log("10.Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("11.Click the \"Connect\" button.");
            Log("12.Wait for a few minutes");
            Log("13.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("14.Verify the “Community checking” task should have some book in the Navigation drawer.");
            ;   // TODO: Dokimion needs to be updated; it isn't there...

            Log("15.Click the “Questions & Answers” in the navigation drawer under the \"Community checking\" task.");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("16.Change the UI from English to Portuguese by clicking the language icon.");
            Log("   Click the language icon.");
            m_User.ClicksOn(PageCommon.LanguageMenu);

            Log("   Verify the \"Language\" list should appear.");
            m_User.WaitsForVisible(PageCommon.Portuguese);

            Log("   Select any language(e.g Spanish) from the list box.");
            m_User.ClicksOn(PageCommon.Portuguese);

            Log("17.Verify the UI component changes to Portuguese.");
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.TranslateSection).Contains("Traduzir"));

            Log("18.Navigate to the \"Syn with Paratext\" page.");
            m_User.ClicksOn(PageCommon.Synchronize);
            m_User.WaitsForUrl(SynchronizePage.UrlSuffix);

            Log("19.Verify the \"Syn with Paratext\" button appeared");
            m_User.WaitsForVisible(SynchronizePage.SynchronizeButton);

            Log("20.Click the \"Sync with Paratext\" button.");
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.QuickClicks(SynchronizePage.SynchronizeButton);

            Log("21.Verify the green \"Progress\" start.");
            // We need to wait for the actual project synching, not just the initial steps
            m_User.WaitsFor(() =>
            {
                string headerText = m_User.GetsTextOf(SynchronizePage.ProgressDialogHeader);
                return headerText.Contains("Scripture Forge Test Project1");
            }, 300, "Wait for project name to show in progress");

            Log("22.Click the cancel button when the sync state is in progress.");
            m_User.ClicksOn(SynchronizePage.CancelButton);

            Log("23.Verify email address appeared for the sync failed message for Portuguese UI.");
            m_User.WaitsFor(() => m_User.GetsTextOf(SynchronizePage.SynchronizeFailureMessage).Contains("help@scriptureforge.org"));

            Log("Cleanup steps");
            Log("    Restore the UI language to English");
            SetUiLanguageToEnglish();

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK052_SyncPortuguese has completed!");
        }


        /// <dokimiondate>12/1/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK055_SendReceiveTimestamp()
        {
            // Was TestLodge TC180
            Log("In DOK055_SendReceiveTimestamp...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps:");
            
            Log("1.Open the URL https://qa.scriptureforge.org/  in any browser.");
            Log("2.Click the \"Login\" button.");
            Log("3.Click \"Login with Paratext\" on the login page.");
            Log("4.Enter your Paratext credentials and click \"Login.\"");
            Log("5.Verify that the user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the \"Sample French\" project.");
            Log("8.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select \"DBL resources\" or any project from the \"Source Text (optional)\" dropdown list.");
            Log("10.Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("11.Click the \"Connect\" button.");
            Log("12.Wait for a few minutes");
            Log("13.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("14.Verify the \"Translator\" and “Community Checking” tasks should appear in the Navigation drawer.");
            m_User.WaitsForVisible(PageCommon.TranslateSection);
            m_User.WaitsForVisible(PageCommon.CommunityCheckingSection);

            Log("15.Navigate to the \"Sync with Paratext\" page.");
            m_User.ClicksOn(PageCommon.Synchronize);
            m_User.WaitsForUrl(SynchronizePage.UrlSuffix);

            Log("16.Verify the \"Sync with Paratext\" button appeared");
            m_User.WaitsForVisible(SynchronizePage.SynchronizeButton);

            Log("17.Click the \"Sync with Paratext\" button.");
            Thread.Sleep(TimeSpan.FromSeconds(1));
            DateTime start = DateTime.Now;
            m_User.ClicksOn(SynchronizePage.SynchronizeButton);

            Log("18.Verify the green \"Progress\" start.");
            m_User.WaitsForVisible(SynchronizePage.SyncProgressBar);

            Log("19.Verify the synchronization is complete and a successful message appeared on the snack bar.");
            LocatorWaitForOptions options = new();
            options.Timeout = 10 * 60 * 1000;        // 10 minutes in milliseconds
            m_User.WaitsForVisible(SynchronizePage.SynchronizeSuccessMessage, null, options);
            TimeSpan duration = DateTime.Now - start;
            Log($"Synchronization took {duration.TotalSeconds} seconds");

            Log("20.Verify the updated timestamp appeared.");
            string timestamp = m_User.GetsTextOf(SynchronizePage.LastSyncTimestamp);
            string today = DateTime.Today.ToString("MMM d, yyyy");
            Assert.That(timestamp, Contains.Substring(today));

            Log("    Wait for message to go away");
            m_User.WaitsFor(() => false == m_User.AsksIsVisible(SynchronizePage.SynchronizeSuccessMessage));

            Log("Cleanup steps");
            Log("   Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK055_SendReceiveTimestamp has completed!");
        }


        /// <dokimiondate>12/1/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK057_RefreshAndSync()
        {
            // Was TestLodge TC186
            Log("In DOK057_RefreshAndSync...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps:");
            
            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/. ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the project \"Project Alpha\".");
            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select the DBL resources or any project as the Source project.");
            Log("10.Verify that the \"Community Checking\" checkbox is checked.");
            Log("11.Click on the “Connect” button");
            Log("12.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true);

            Log("13.Click on Edit and Review");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl("/translate/");

            Log("14.Enter text content in the verses");
            Log("   Select a book by clicking the books list box that has an empty chapter.");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Matthew"));

            Log("   Select the empty chapter by clicking the list box. ");
            // Chapter 1 has some content; Chapter 2 is empty
            m_User.ClicksOn(TranslatePage.ChapterSelector);
            m_User.ClicksOn(TranslatePage.SelectChapter(2));

            // Give JavaScript for the page time to load...
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("   Remove any existing text");
            TranslatePage.EnterVerseText(2, m_User, true);

            Log("   Enter the text");
            string[] verses = TranslatePage.EnterVerseText(2, m_User);

            // Give scripture forge a chance to digest the text...
            Thread.Sleep(TimeSpan.FromSeconds(10));

            Log("15.Refresh the webpage");
            m_User.RefreshesPage();

            Log("16.Verify that the text content in the verses are saved after the page reload");
            TranslatePage.CheckVerses(m_User, 2, verses);

            Log("17.Click on ‘Sync with Paratext’");
            m_User.ClicksOn(PageCommon.Synchronize);

            Log("18.Verify that the user navigates to the Synchronize page");
            m_User.WaitsForUrl(SynchronizePage.UrlSuffix);

            Log("19.Click on  ‘Sync with Paratext’ button");
            Thread.Sleep(TimeSpan.FromSeconds(1));
            DateTime start = DateTime.Now;
            m_User.ClicksOn(SynchronizePage.SynchronizeButton);

            Log("20.Verify that the synchronization starts and completes successfully");
            LocatorWaitForOptions options = new();
            options.Timeout = 10 * 60 * 1000;        // 10 minutes in milliseconds
            m_User.WaitsForVisible(SynchronizePage.SynchronizeSuccessMessage, null, options);
            TimeSpan duration = DateTime.Now - start;
            Log($"Synchronization took {duration.TotalSeconds} seconds");

            // Wait for message to go away
            m_User.WaitsFor(() => false == m_User.AsksIsVisible(SynchronizePage.SynchronizeSuccessMessage));

            Log("Cleanup:");
            Log("   Remove entered text.");
            Log("   Click on Edit and Review");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl("/translate/");
            Log("   Select a book by clicking the books list box that has an empty chapter.");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Matthew"));

            Log("   Select the empty chapter by clicking the list box. ");
            // Chapter 1 has some content; Chapter 2 is empty
            m_User.ClicksOn(TranslatePage.ChapterSelector);
            m_User.ClicksOn(TranslatePage.SelectChapter(2));

            // Give JavaScript for the page time to load...
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("   Remove the text");
            TranslatePage.EnterVerseText(2, m_User, true);

            Log("   Resync with removed text.");
            Log("   Click on ‘Sync with Paratext’");
            m_User.ClicksOn(PageCommon.Synchronize);

            Log("   Verify that the user navigates to the Synchronize page");
            m_User.WaitsForUrl(SynchronizePage.UrlSuffix);

            Log("   Click on  ‘Sync with Paratext’ button");
            Thread.Sleep(TimeSpan.FromSeconds(1));
            start = DateTime.Now;
            m_User.ClicksOn(SynchronizePage.SynchronizeButton);

            Log("   Verify that the synchronization starts and completes successfully");
            options = new();
            options.Timeout = 10 * 60 * 1000;        // 10 minutes in milliseconds
            m_User.WaitsForVisible(SynchronizePage.SynchronizeSuccessMessage, null, options);
            duration = DateTime.Now - start;
            Log($"   Synchronization took {duration.TotalSeconds} seconds");

            // Wait for message to go away
            m_User.WaitsFor(() => false == m_User.AsksIsVisible(SynchronizePage.SynchronizeSuccessMessage));

            Log("   Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK057_RefreshAndSync has completed!");
        }


        /// <dokimiondate>12/1/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK060_AddingCheckerUser()
        {
            // Was TestLodge TC191
            // Was not in TestLodge
            Log("In DOK060_AddingCheckerUser...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps:");
            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/. ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the project \"Project Alpha\".");
            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select the DBL resources or any project as the Source project.");
            Log("10.Verify that the \"Community Checking\" checkbox is checked.");
            Log("11.Click on the “Connect” button");
            Log("12.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("13.Click on the Users page in the Navigation drawer");
            m_User.ClicksOn(PageCommon.Users);

            Log("14.Click on the Share button");
            Log("15.Select the role as ‘Community checker’");
            Log("16.Select the invite language as English");
            Log("17.Click on the ‘copy link’ button");
            Log("18.Verify that the invite link is copied to the clipboard");
            string link = m_Task.GetLink();

            Log("    Since we share one browser instance, logout from Project administrator");
            m_Task.LogsOut();
            Thread.Sleep(TimeSpan.FromSeconds(10));

            Log("19.Launch Firefox browser");
            Log("20.Paste the URL");
            Log("21.Verify that the user(checker user) redirected to the join page");
            Log("22.Enter the name of the checker user(e.g.Tom Cruise)");
            Log("23.Click on the “Join” button");
            m_Task.LogsInWithLink(Settings["CheckerName"], link);

            Log("24.Verify that the user joins the project as a checker user");
            // Checking user should see these:
            m_User.WaitsForVisible(PageCommon.CommunityCheckingSection);
            m_User.WaitsForVisible(PageCommon.CommunityCheckingMyProgress);
            m_User.WaitsForVisible(PageCommon.CommunityQandA);
            // Checking user should not see these:
            Assert.That(m_User.AsksIsVisible(PageCommon.TranslateOverview), Is.False, "Translate, Overview should not appear");
            Assert.That(m_User.AsksIsVisible(PageCommon.TranslateEditAndReview), Is.False, "Translate, Edit and Review should not appear");
            Assert.That(m_User.AsksIsVisible(PageCommon.TranslateGenerateDraft), Is.False, "Translate, Generate Draft should not appear");

            Log("25.Verify that no error message thrown for the checker user");
            // Done in TearDown

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK060_AddingCheckerUser has completed!");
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
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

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

            Log("Cleanup steps:");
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
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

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
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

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
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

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

        /// <dokimiondate>1/9/25</dokimiondate>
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
            Log("8.Enter the Project name as ‘Project Alpha’ in the full name field.");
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
            Log("7.Click \"Connect\" on the project \"Project Alpha\".");
            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select the DBL resources or any project as the Source project.");
            Log("10.Verify that the \"Community Checking\" checkbox is checked.");
            Log("11.Click on the “Connect” button");
            Log("12.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("13.Navigate to the Manage Questions from the navigation drawer");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);

            Log("14.Click on the “Add Question” button");
            Thread.Sleep(TimeSpan.FromMilliseconds(3000));
            m_User.ClicksOn(ManageQuestionsPage.AddQuestionButton);

            Log("Verify that the “New Question” dialog appeared");
            m_User.WaitsForVisible(AddQuestionDialog.QuestionText);

            Log("16.Select the Book, Chapter and verse from the drop-down");
            m_User.SetsTextOfTo(AddQuestionDialog.StartReferenceInput, "MAT 1:1");

            Log("17.Enter the question in the “Question” text box");
            string desiredQuestionText = "This is my question.";
            m_User.ClicksOn(AddQuestionDialog.QuestionText);
            m_User.SetsTextOfTo(AddQuestionDialog.QuestionText, desiredQuestionText);

            Log("18.Click on the “Save” button");
            m_User.ClicksOn(AddQuestionDialog.SaveButton);
            m_User.WaitsFor(() => m_User.AsksIsVisible(AddQuestionDialog.QuestionText) == false);

            Log("19.Verify that the question created is appeared in the manage questions page");
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.QuestionCount) == "1");

            Log("20.Click on the “Archive” button on the book row");
            m_User.ClicksOn(ManageQuestionsPage.ArchiveBookButton("Matthew"));

            Log("21.Verify that confirmation dialog box appeared with “Archive” and “Cancel” buttons");
            m_User.WaitsForVisible(ManageQuestionsPage.ConfirmArchiveButton);

            Log("22.Click on the Cancel button");
            m_User.ClicksOn(ManageQuestionsPage.CancelButton);

            Log("23.Click on the expansion button in the book and chapter row");
            m_User.ClicksOn(ManageQuestionsPage.BookIcon("Matthew"));
            m_User.ClicksOn(ManageQuestionsPage.ChapterIcon("Matthew", 1));

            Log("24.Verify that the question appeaerd after clicking on the chapter row expansion button");
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.QuestionText("Matthew", 1, 1)).Contains(desiredQuestionText));

            Log("25.Click on the “Archive” button on the question row");
            m_User.ClicksOn(ManageQuestionsPage.ArchiveQuestionButton("Matthew", 1, 1));

            Log("26.Verify that the Question has been moved to the Archived section at the bottom");
            // We need to expand the twisties to see the question:
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.ArchivedBookIcon);
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.ArchivedChapterIcon(1));
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.ArchivedQuestionText(1, 1)).Contains(desiredQuestionText));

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
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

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


        /// <dokimiondate>1/9/25</dokimiondate>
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
            Log("8.Enter the Project name as ‘Sample French’ in the full name field.");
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
            Log("7.Click \"Connect\" on the project \"Sample French\".");
            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select the DBL resources or any project as the Source project.");
            Log("10.Verify that the \"Community Checking\" checkbox is checked.");
            Log("11.Click on the “Connect” button");
            Log("12.Wait for a few minutes ");
            Log("13.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true);

            Log("Action Steps:");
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

            Log("18. Choose the Chapter and Verse");
            m_User.SetsTextOfTo(AddQuestionDialog.StartReferenceInput, "MAT 1:1");

            Log("    Choose “End Verse”");
            m_User.ClicksOn(AddQuestionDialog.EndReferenceControl);
            m_User.SetsTextOfTo(AddQuestionDialog.EndReferenceInput, "MAT 1:2");

            Log("19. Enter the Question Text in Question field");
            string desiredQuestionText = "This is my question.";
            m_User.ClicksOn(AddQuestionDialog.QuestionText);
            m_User.SetsTextOfTo(AddQuestionDialog.QuestionText, desiredQuestionText);

            Log("20. Click on the Save button");
            m_User.ClicksOn(AddQuestionDialog.SaveButton);

            Log("21. Verify the Question is added with text in the overview page without any issues");
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.BookIcon("Matthew"));
            m_Task.ExpandSelectionTwisty(ManageQuestionsPage.ChapterIcon("Matthew", 1));

            string questionFromSf = m_User.GetsTextOf(ManageQuestionsPage.QuestionText("Matthew", 1, 1));
            Assert.That(questionFromSf, Is.EqualTo(desiredQuestionText), "Question matches what was set.");

            Log("22. Click the “Questions & Answers” in the navigation drawer.");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("23.Verify some questions appear in the questions pane.");
            questionFromSf = m_User.GetsTextOf(CheckingBookPage.QuestionText(1));
            Assert.That(questionFromSf, Is.EqualTo(desiredQuestionText), "Question matches what was set.");

            Log("24. Click on the Add Question Button");
            // Sometimes the Add Question dialog didn't know we had a book.
            Thread.Sleep(TimeSpan.FromMilliseconds(3000));
            m_User.ClicksOn(CheckingBookPage.AddQuestionButton);

            Log("25. Select the Scripture reference dropdown listbox");
            m_User.ClicksOn(AddQuestionDialog.StartReferenceControl);

            Log("26. Choose Book, Chapter and Verse");
            m_User.SetsTextOfTo(AddQuestionDialog.StartReferenceInput, "MAT 1:1");

            Log("27. Choose “End Verse”");
            m_User.ClicksOn(AddQuestionDialog.EndReferenceControl);
            m_User.SetsTextOfTo(AddQuestionDialog.EndReferenceInput, "MAT 1:2");

            Log("28. Enter the Question Text in Question field");
            desiredQuestionText = "This is my second question.";
            m_User.ClicksOn(AddQuestionDialog.QuestionText);
            m_User.SetsTextOfTo(AddQuestionDialog.QuestionText, desiredQuestionText);

            Log("29. Click on the Save button");
            m_User.ClicksOn(AddQuestionDialog.SaveButton);

            Log("30. Verify the Question is added with text in the book page without any issues");
            questionFromSf = m_User.GetsTextOf(CheckingBookPage.QuestionText(2));
            Assert.That(questionFromSf, Is.EqualTo(desiredQuestionText), "Question matches what was set.");

            Log("31. Click on the Archive button under the question. (that is created recently on the book page)");
            m_User.ClicksOn(CheckingBookPage.ArchiveQuestionButton);

            Log("Navigate to the “Manage Questions” page under Community Checking.");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);

            Log("Verify that the question is archived and moved to the \"Archived Questions\" section");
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
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("13.Navigate to the “Manage Questions” page under Community Checking.");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);

            Log("14.Add two questions by clicking on the “Add Question” button.");
            string questionOneText = "The first question?";
            string questionTwoText = "The second question?";
            m_Task.AddQuestion("MAT 2:10", "MAT 2:10", questionOneText);
            m_Task.AddQuestion("MAT 2:12", "MAT 2:13", questionTwoText);

            Log("15.  Click the “Questions & Answers” in the navigation drawer.");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("   Make sure all questions show up");
            m_User.ClicksOn(CheckingBookPage.FilterButton);
            m_User.ClicksOn(CheckingBookPage.CurrentBookButton);
            m_User.ClicksOn(CheckingBookPage.FilterButton);
            m_User.ClicksOn(CheckingBookPage.ShowAllButton);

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
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.SelectedBookName) == "Mark");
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
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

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


        /// <dokimiondate>12/2/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK194_EnterVerseInQuillBox()
        {
            // Was TestLodge TC51
            Log("In DOK194_EnterVerseInQuillBox...");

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
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("13.Navigate to the “Edit & Review” page");
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);

            Log("14.Select a book by clicking the books list box that has an empty chapter.");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Matthew"));

            Log("    Select the empty chapter by clicking the list box.");
            // Chapter 1 has some content; Chapter 2 is empty
            m_User.ClicksOn(TranslatePage.ChapterSelector);
            m_User.ClicksOn(TranslatePage.SelectChapter(2));

            // Give JavaScript for the page time to load...
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("15.Enter some text in the empty 1 to 15 verse boxes");
            string[] verses = TranslatePage.EnterVerseText(2, m_User);

            Log("16.Refresh the page by pressing the F5 key.");
            m_User.RefreshesPage();

            Log("17.Verify the entered text saved in the verse boxes.");
            TranslatePage.CheckVerses(m_User, 2, verses);

            Log("18.Navigate to the “Sync with Paratext” page");
            m_User.ClicksOn(PageCommon.Synchronize);
            m_User.WaitsForUrl(SynchronizePage.UrlSuffix);

            Log("27.Click the “Sync with Paratext” button");
            Thread.Sleep(TimeSpan.FromSeconds(1));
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

            Log("    Navigate to the “Edit & Review” page ");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl("/translate/");
            Log("    Verify the entered text saved in the verse boxes after sync");
            TranslatePage.CheckVerses(m_User, 2, verses);

            Log("    Restore the project to all empty text.");
            TranslatePage.EnterVerseText(2, m_User, true);

            Log("    Navigate to the “Synchronize” page");
            m_User.ClicksOn(PageCommon.Synchronize);
            m_User.WaitsForUrl(SynchronizePage.UrlSuffix);

            Log("    Click the “Synchronize” button");
            Thread.Sleep(TimeSpan.FromSeconds(1));
            start = DateTime.Now;
            m_User.QuickClicks(SynchronizePage.SynchronizeButton);

            Log("    Verify the “Successfully synchronized” message appeared after the sync completes");
            m_User.WaitsForVisible(SynchronizePage.SynchronizeSuccessMessage, null, options);
            duration = DateTime.Now - start;
            Log($"Synchronization took {duration.TotalSeconds} seconds");

            // Wait for message to go away
            m_User.WaitsFor(() => false == m_User.AsksIsVisible(SynchronizePage.SynchronizeSuccessMessage));

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK194_EnterVerseInQuillBox has completed!");
        }


        /// <dokimiondate>12/2/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK195_RetrainSegments()
        {
            // Was TestLodge TC52
            Log("In DOK195_RetrainSegments...");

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
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("13.Navigate to the Settings page");
            m_User.ClicksOn(PageCommon.Settings);

            Log("14.Check the “Enable Translation Suggestions” option in the Translate section");
            string checkboxClass = m_User.GetsAttributeOf(SettingsPage.TranslationSuggestionsCheckbox, "class");
            Assert.That(checkboxClass.Contains("checkbox--selected"), Is.False);
            m_User.ClicksOn(SettingsPage.TranslationSuggestionsCheckbox);

            Log("    Verify that the Translation suggestions enable for the project");
            checkboxClass = m_User.GetsAttributeOf(SettingsPage.TranslationSuggestionsCheckbox, "class");
            Assert.That(checkboxClass.Contains("checkbox--selected"), Is.True);

            Log("15.Navigate to the “Edit & Review” page ");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl("/translate/");

            Log("16.Select a book by clicking the books list box that has an empty chapter.");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Matthew"));

            Log("   Select the empty chapter by clicking the list box. ");
            // Chapter 1 has some content; Chapter 2 is empty
            m_User.ClicksOn(TranslatePage.ChapterSelector);
            m_User.ClicksOn(TranslatePage.SelectChapter(2));

            // Give JavaScript for the page time to load...
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("17.Enter some text in the empty 1 to 15 verse boxes");
            string[] verses = TranslatePage.EnterVerseText(2, m_User);

            Log("18.Refresh the page by pressing the F5 key");
            m_User.RefreshesPage();

            Log("19.Verify the entered text saved in the verse boxes");
            TranslatePage.CheckVerses(m_User, 2, verses);

            Log("20.Navigate to the “Overview” page under the translation task");
            m_User.ClicksOn(PageCommon.TranslateOverview);

            Log("21.Observe the trained segments count in the “Suggestion Engine”");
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

            Log("22.Verify that the “Retrain” button appeared on the suggestion engine section");
            m_User.WaitsForVisible(TranslatePage.RetrainButton);

            Log("23.Click the “Retrain” button");
            m_User.QuickClicks(TranslatePage.RetrainButton);

            Log("24.Verify the “Progress” appears in the “Suggestion Engine”");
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

            Log("25.Verify the retrained counts increased in the “Suggestion Engine”");
            try
            {
                m_User.WaitsFor(() => m_User.GetsTextOf(TranslatePage.TrainedSegmentCount) != trainedSegmentsCount, 300);
            }
            catch
            {
                Assert.Fail("The trained counts did not increase when retrained. See SF-2740");
            }

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK195_RetrainSegments has completed!");
        }

        /// <dokimiondate>12/2/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK196_ProgressOfBookInOverview()
        {
            // Was TestLodge TC53
            Log("In DOK196_ProgressOfBookInOverview...");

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
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);


            Log("Additional setup: Clear out the chapter we will be adding text to...");
            Log("   Navigate to the “Edit & Review” page ");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl("/translate/");
            Log("   Select a book by clicking the books list box that has an empty chapter.");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Matthew"));
            Log("   Select the empty chapter by clicking the list box. ");
            // Chapter 1 has some content; Chapter 2 is empty
            m_User.ClicksOn(TranslatePage.ChapterSelector);
            m_User.ClicksOn(TranslatePage.SelectChapter(2));
            // Give JavaScript for the page time to load...
            Thread.Sleep(TimeSpan.FromSeconds(2));
            Log("   Enter some text in the empty 1 to 15 verse boxes");
            TranslatePage.EnterVerseText(2, m_User, erase: true);
            Log("   Navigate to the Sync with Paratext page");
            m_User.ClicksOn(PageCommon.Synchronize);
            m_User.WaitsForUrl(SynchronizePage.UrlSuffix);
            Log("   Click on the Sync with Paratext button");
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.ClicksOn(SynchronizePage.SynchronizeButton);
            Log("   Verify the message appeared as “Successfully synchronized Sample French with Paratext.” after synchronization.");
            LocatorWaitForOptions locatorWaitForOptions = new();
            locatorWaitForOptions.Timeout = 10 * 60 * 1000;        // 10 minutes in milliseconds
            m_User.WaitsForVisible(SynchronizePage.SynchronizeSuccessMessage, null, locatorWaitForOptions);
            Log("   Wait for message to go away");
            m_User.WaitsFor(() => false == m_User.AsksIsVisible(SynchronizePage.SynchronizeSuccessMessage));


            Log("13.Navigate to the Settings page");
            m_User.ClicksOn(PageCommon.Settings);

            Log("14.Check the “Enable Translation Suggestions” option in the Translate section");
            string checkboxClass = m_User.GetsAttributeOf(SettingsPage.TranslationSuggestionsCheckbox, "class");
            Assert.That(checkboxClass.Contains("checkbox--selected"), Is.False);
            m_User.ClicksOn(SettingsPage.TranslationSuggestionsCheckbox);

            Log("    Verify that the Translation suggestions enable for the project");
            checkboxClass = m_User.GetsAttributeOf(SettingsPage.TranslationSuggestionsCheckbox, "class");
            Assert.That(checkboxClass.Contains("checkbox--selected"), Is.True);

            Log("15.Navigate to the “Edit & Review” page ");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl("/translate/");

            Log("16.Select a book by clicking the books list box that has an empty chapter.");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Matthew"));

            Log("17.Select the empty chapter by clicking the list box. ");
            // Chapter 1 has some content; Chapter 2 is empty
            m_User.ClicksOn(TranslatePage.ChapterSelector);
            m_User.ClicksOn(TranslatePage.SelectChapter(2));

            // Give JavaScript for the page time to load...
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("18.Enter some text in the empty 1 to 15 verse boxes");
            string[] verses = TranslatePage.EnterVerseText(2, m_User);

            Log("19.Refresh the page by pressing the F5 key");
            m_User.RefreshesPage();

            Log("20.Verify the entered text saved in the verse boxes");
            TranslatePage.CheckVerses(m_User, 2, verses);

            Log("21.Navigate to the “Overview” page under the translation task");
            m_User.ClicksOn(PageCommon.TranslateOverview);

            Log("22.Observe the trained segments count in the “Suggestion Engine”");
            string trainedSegmentsCount = m_User.GetsTextOf(TranslatePage.TrainedSegmentCount);
            Log($"The trained segments count is {trainedSegmentsCount}");

            // Sometimes gets stuck training and shows zero trained segments:
            if (trainedSegmentsCount == "0")
            {
                Log("Trained count was zero, so going to different page and back again");
                m_User.ClicksOn(PageCommon.TranslateEditAndReview);
                Thread.Sleep(TimeSpan.FromSeconds(1));

                m_User.ClicksOn(PageCommon.TranslateOverview);
                Thread.Sleep(TimeSpan.FromSeconds(1));
            }

            Log("23.Observe the edited book count segment in the “Progress” pane.");
            string countText = m_User.GetsTextOf(TranslatePage.BookStatus(1));

            Log("24.Observe the progress circle range in the book.");
            // TODO

            Log("25.Click the “Retrain” button.");
            LocatorClickOptions options = new LocatorClickOptions { Timeout = 5 * 60 * 1000 };  // 5 minutes in milliseconds
            m_User.QuickClicks(TranslatePage.RetrainButton, null, options);

            Log("26.Verify the “Progress” appeared in the “Suggestion Engine”.");
            m_User.WaitsFor(() => m_User.GetsTextOf(TranslatePage.RetrainButton).Contains("Training..."));

            // We may need to go back and forth to get the retraining to complete and show:
            Thread.Sleep(TimeSpan.FromSeconds(5));
            if (m_User.GetsTextOf(TranslatePage.TrainedSegmentCount) == trainedSegmentsCount)
            {
                m_User.ClicksOn(PageCommon.TranslateEditAndReview);
                Thread.Sleep(TimeSpan.FromSeconds(2));

                m_User.ClicksOn(PageCommon.TranslateOverview);
            }

            Log("27.Verify the retrained counts increased in the “Suggestion Engine”.");
            try
            {
                m_User.WaitsFor(() => m_User.GetsTextOf(TranslatePage.TrainedSegmentCount) != trainedSegmentsCount, 300);
            }
            catch
            {
                Assert.Fail("The trained counts did not increase when retrained. See SF-2740");
            }
            Log($"The trained segments count is now {trainedSegmentsCount}");

            Log("28.Verify the edited book count segment in the “Progress” pane.");
            Assert.That(m_User.GetsTextOf(TranslatePage.BookStatus(1)), Is.EqualTo(countText), "Progress should match after retraining");

            Log("29.Verify the progress circle range increased in the book.");
            // TODO

            Log("Additional cleanup: Clear out the chapter so other tests can use it.");
            Log("   Navigate to the “Edit & Review” page ");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl("/translate/");
            Log("   Select a book by clicking the books list box that has an empty chapter.");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Matthew"));
            Log("   Select the empty chapter by clicking the list box. ");
            // Chapter 1 has some content; Chapter 2 is empty
            m_User.ClicksOn(TranslatePage.ChapterSelector);
            m_User.ClicksOn(TranslatePage.SelectChapter(2));
            // Give JavaScript for the page time to load...
            Thread.Sleep(TimeSpan.FromSeconds(2));
            Log("   Enter some text in the empty 1 to 15 verse boxes");
            TranslatePage.EnterVerseText(2, m_User, erase: true);
            Log("   Navigate to the Sync with Paratext page");
            m_User.ClicksOn(PageCommon.Synchronize);
            m_User.WaitsForUrl(SynchronizePage.UrlSuffix);
            Log("   Click on the Sync with Paratext button");
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.ClicksOn(SynchronizePage.SynchronizeButton);
            Log("   Verify the message appeared as “Successfully synchronized Sample French with Paratext.” after synchronization.");
            m_User.WaitsForVisible(SynchronizePage.SynchronizeSuccessMessage, null, locatorWaitForOptions);
            Log("   Wait for message to go away");
            m_User.WaitsFor(() => false == m_User.AsksIsVisible(SynchronizePage.SynchronizeSuccessMessage));


            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK196_ProgressOfBookInOverview has completed!");
        }


        /// <dokimiondate>12/2/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK200_RemovingTranslateSuggestion()
        {
            // Was TestLodge TC57
            Log("In DOK200_RemovingTranslateSuggestion...");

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
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("13.Navigate to the Settings page");
            m_User.ClicksOn(PageCommon.Settings);

            Log("14.Check the “Enable Translation Suggestions” option in the Translate section");
            string checkboxClass = m_User.GetsAttributeOf(SettingsPage.TranslationSuggestionsCheckbox, "class");
            Assert.That(checkboxClass.Contains("checkbox--selected"), Is.False);
            m_User.ClicksOn(SettingsPage.TranslationSuggestionsCheckbox);

            Log("15.Verify that the Translation suggestions enable for the project");
            checkboxClass = m_User.GetsAttributeOf(SettingsPage.TranslationSuggestionsCheckbox, "class");
            Assert.That(checkboxClass.Contains("checkbox--selected"), Is.True);

            Log("16.Click on the Overview page");
            m_User.ClicksOn(PageCommon.TranslateOverview);

            Log("17.Verify that the suggestion engine is available");
            m_User.WaitsForVisible(TranslatePage.TrainedSegmentCount);

            Log("18.Click on the “Edit and Review” from navigation drawer");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);

            Log("19.verify that the Translation settings icon is available");
            m_User.WaitsForVisible(TranslatePage.TranslatorSettings);

            Log("20.Click on the Settings");
            m_User.ClicksOn(PageCommon.Settings);

            Log("21.Uncheck the Translation Suggestions check box");
            m_User.ClicksOn(SettingsPage.TranslationSuggestionsCheckbox);

            Log("22.Click on the Overview page");
            m_User.ClicksOn(PageCommon.TranslateOverview);

            Log("23.Verify that the suggestion engine is disappeared");
            Thread.Sleep(TimeSpan.FromSeconds(2));
            m_User.WaitsFor(() => m_User.AsksIsVisible(TranslatePage.TrainedSegmentCount) == false);

            Log("24.Click on the “Edit and Review” from navigation drawer");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);

            Log("25.verify that the Translation settings icon is not available");
            Thread.Sleep(TimeSpan.FromSeconds(2));
            m_User.WaitsFor(() => m_User.AsksIsVisible(TranslatePage.TranslatorSettings) == false);

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK200_RemovingTranslateSuggestion has completed!");
        }


        /// <dokimiondate>12/2/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK201_VerifyLocalization()
        {
            // Was TestLodge TC58
            Log("In DOK201_VerifyLocalization...");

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
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("13.Navigate to the Settings page");
            m_User.ClicksOn(PageCommon.Settings);

            Log("14.Check the “Enable Translation Suggestions” option in the Translate section");
            string checkboxClass = m_User.GetsAttributeOf(SettingsPage.TranslationSuggestionsCheckbox, "class");
            Assert.That(checkboxClass.Contains("checkbox--selected"), Is.False);
            m_User.ClicksOn(SettingsPage.TranslationSuggestionsCheckbox);

            Log("15.Verify that the Translation suggestions enable for the project");
            checkboxClass = m_User.GetsAttributeOf(SettingsPage.TranslationSuggestionsCheckbox, "class");
            Assert.That(checkboxClass.Contains("checkbox--selected"), Is.True);

            Log("16.Click the “Language” icon on the header pane");
            m_User.ClicksOn(PageCommon.LanguageMenu);

            Log("17.Verify the language list box should appear");
            m_User.WaitsForVisible(PageCommon.Spanish);

            Log("18.Select another UI language");
            m_User.ClicksOn(PageCommon.Spanish);

            Log("19.Click on the Overview page");
            m_User.ClicksOn(PageCommon.TranslateOverviewSpanish);

            Log("20.Verify that all the components have been translated to the selected language.");
            // Don't do this; it times out waiting for training to complete:
            //m_User.WaitsFor(() => m_User.GetsTextOf(TranslatePage.RetrainButtonLabel).Contains("Volver a entrenar"));

            m_User.WaitsFor(() => m_User.GetsTextOf(TranslatePage.BookName(1)).Contains("Mateo"));
            m_User.WaitsFor(() => m_User.GetsTextOf(TranslatePage.BookName(2)).Contains("Marco"));

            Log("21.Navigate to the “Edit & Review” page under the translation task.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReviewSpanish);

            Log("22.    Verify that all the components have been translated to the selected language.");
            m_User.WaitsFor(() => m_User.GetsTextOf(TranslatePage.SelectedBookName).Contains("Mateo"));

            Log("23.    Click on the Manage Questions");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestionsSpanish);

            Log("24.    Verify that all the components have been translated to the selected language.");
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.ManageQuestionsAreaHeader).Contains("Administrar preguntas"));
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.ProjectStatsAreaHeader).Contains("Estadísticas del proyecto"));
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.ArchiveQuestionsAreaHeader).Contains("Preguntas archivadas"));

            Log("25.    Click on the Questions & Answers");
            m_User.ClicksOn(PageCommon.CommunityQandASpanish);

            Log("26.    Verify that all the components have been translated to the selected language.");
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.Header).Contains("Preguntas"));
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.AddQuestionButtonLabel).Contains("Agregar pregunta"));

            Log("27.    Click on the Generate draft");
            m_User.ClicksOn(PageCommon.TranslateGenerateDraftSpanish);

            Log("28.    Verify that all the components have been translated to the selected language.");
            m_User.WaitsFor(() => m_User.GetsTextOf(DraftGenerationPage.Header).Contains("Generar borradores de traducción"));

            Log("29.    Click on the Sync with Paratext");
            m_User.ClicksOn(PageCommon.Synchronize);

            Log("30.    Verify that all the components have been translated to the selected language.");
            m_User.WaitsFor(() => m_User.GetsTextOf(SynchronizePage.Header).Contains("Sincronizar"));
            m_User.WaitsFor(() => m_User.GetsTextOf(SynchronizePage.Header).Contains("con Paratext"));
            m_User.WaitsFor(() => m_User.GetsTextOf(SynchronizePage.SynchronizeButtonLabel).Contains("Sincronizar"), 600);

            Log("31.    Click on the Users");
            m_User.ClicksOn(PageCommon.UsersSpanish);

            Log("32.    Verify that all the components have been translated to the selected language.");
            m_User.WaitsFor(() => m_User.GetsTextOf(UsersPage.Header).Contains("Usuarios"));
            m_User.WaitsFor(() => m_User.GetsTextOf(UsersPage.SendButtonLabel).Contains("Enviar"));
            m_User.WaitsFor(() => m_User.GetsTextOf(UsersPage.ShareLinkButtonLabel).Contains("Compartir"));

            Log("33.    Click on the Settings");
            m_User.ClicksOn(PageCommon.SettingsSpanish);

            Log("34.    Verify that all the components have been translated to the selected language.");
            m_User.WaitsFor(() => m_User.GetsTextOf(SettingsPage.DeleteProjectButtonLabel).Contains("Borrar este proyecto"));

            Log("Cleanup steps");
            Log("    Restore the UI language to English");
            SetUiLanguageToEnglish();

            Log("    Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK201_VerifyLocalization has completed!");
        }



        /// <dokimiondate>12/2/24</dokimiondate>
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

            Log("5.Verify that the loading bar appears with a message “Redirecting in a few moments...”");
            m_User.WaitsForVisible(PageCommon.RedirectingMessage);
            m_User.WaitsForVisible(PageCommon.RedirectBar);

            Log("6.Verify that the page redirected to https://qa.scriptureforge.org ");
            m_User.WaitsFor(() => 
                m_User.CurrentUrl == UrlBase ||     // Not already logged in
                m_User.CurrentUrl.Contains(ProjectsPage.UrlSuffix)  // Already logged in
                );

            // Pause to let SF settle down
            Thread.Sleep(TimeSpan.FromSeconds(5));

            Log("Action steps:");
            Log("1.Click the Login button.");
            Log("2.Click on the Login with Paratext button.");
            Log("3.Enter the Paratext admin credentials and click \"Login\"");
            Log("4.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("5.Verify that the user lands on the \"My Projects\" page upon successful login.");
            m_User.WaitsForUrl(ProjectsPage.UrlSuffix, false, 120);

            Log("6.Click \"Connect\" on the project \"French target\".");
            Log("7.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("8.Select the DBL resources or any project as the Source project.");
            Log("9.Verify that the \"Community Checking\" checkbox is checked.");
            Log("10.Click on the “Connect” button");
            Log("11.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true);

            Log("Cleanup steps");
            Log("    Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK202_PageNotFound has completed!");
        }


        /// <dokimiondate>1/9/25</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK213_CheckSettingsAfterNavigation()
        {
            // Was TestLodge TC88
            Log("In DOK213_CheckSettingsAfterNavigation...");

            Log("Setup steps:");
            Log("1.Open the Paratext application.");
            Log("2.Click on the hamburger(menu) icon.");
            Log("3.Click on the “Switch to full menu” arrow.");
            Log("4.Click on ‘New Project.’");
            Log("5.Verify that the project properties dialog box appeared.");
            Log("6.Click on the “Edit” button in the Short Name.");
            Log("7.Verify that the “Edit full name” dialog box appeared.");
            Log("8.Enter the Project name as ‘French Target’ in the full name field.");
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
            Log("7.Click \"Connect\" on the project \"French Target\".");
            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select the DBL resources or any project as the Source project.");
            Log("10.Verify that the \"Community Checking\" checkbox is checked.");
            Log("11.Click on the “Connect” button");
            Log("12.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("13.Navigate to the “Settings” page");
            Thread.Sleep(TimeSpan.FromSeconds(2));
            m_User.ClicksOn(PageCommon.Settings);

            Log("14.    Verify the \"Source text\" textbox appeared with the project selected on step 9 ");
            m_User.WaitsForVisible(SettingsPage.SourceTextInput);

            Log("15.Verify the “Enable Translation suggestions” check box appeared");
            m_User.WaitsForVisible(SettingsPage.TranslationSuggestionsCheckbox);

            Log("16.Verify the “Enable Biblical Terms” check box appeared");
            m_User.WaitsForVisible(SettingsPage.EnableBiblicalTermsCheckbox);

            Log("17.Verify the “Community Checking” is checked by default");
            m_User.WaitsFor(() => m_User.AsksIsChecked(SettingsPage.CommunityCheckingCheckbox));

            Log("18.Verify the “Allow checkers to see each other's answers and comments” is checked by default under the “Community Checking” task.");
            m_User.WaitsFor(() => m_User.AsksIsChecked(SettingsPage.CommunitySeeOthersCheckbox));

            Log("19.Verify that the “Hide Scripture text” section is unchecked by default");
            m_User.WaitsFor(() => false == m_User.AsksIsChecked(SettingsPage.CommunityHideScriptureCheckbox));

            Log("20. Verify the \"Set which answers will be exported as comments when syncing with Paratext.\" pane appeared.");
            Log("21.Verify the \"Answers flagged for review\" radio button selected by default");
            m_User.WaitsFor(() => m_User.AsksIsChecked(SettingsPage.FlaggedForReviewRadioButton));

            Log("22.Scroll down to Sharing Setting section");
            Log("23.Verify that the “Allow translators to invite any guest role” check box appeared ");
            m_User.WaitsForVisible(SettingsPage.AllowTranslatorsToInviteAnyGuestRole);

            Log("24.Verify that the Checkbox appeared for the Scripture Forge guests user");
            // What is this?

            Log("25.Verify that the “Allow community checkers to invite community checkers” check box appeared ");
            m_User.WaitsForVisible(SettingsPage.AllowCheckersToInviteCheckers);

            Log("26.Verify that the “Allow commenters to invite commenters” checkbox appeared");
            m_User.WaitsForVisible(SettingsPage.AllowCommentersToInviteCommenters);

            Log("27.Verify that the “Allow viewers to invite viewers” checkbox appeared");
            m_User.WaitsForVisible(SettingsPage.AllowViewersToInviteViewers);

            Log("23.Verify the “Danger Zone” section appears with the “Delete this project” button.");
            m_User.WaitsForVisible(SettingsPage.DeleteProjectButton);

            Log("Cleanup Steps:");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK213_CheckSettingsAfterNavigation has completed!");
        }

        /// <dokimiondate>12/2/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK214_TaskStateWhenSettingsChange()
        {
            // Was TestLodge TC89
            Log("In DOK214_TaskStateWhenSettingsChange...");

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
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("13.Click on Settings page");
            m_User.ClicksOn(PageCommon.Settings);

            Log("14.Check the Translation Suggestions check box");
            string checkboxClass = m_User.GetsAttributeOf(SettingsPage.TranslationSuggestionsCheckbox, "class");
            Assert.That(checkboxClass.Contains("checkbox--selected"), Is.False);
            m_User.ClicksOn(SettingsPage.TranslationSuggestionsCheckbox);

            Log("15.Verify that the Translation suggestions enable for the project");
            checkboxClass = m_User.GetsAttributeOf(SettingsPage.TranslationSuggestionsCheckbox, "class");
            Assert.That(checkboxClass.Contains("checkbox--selected"), Is.True);

            Log("16.Click on the Source text field");
            m_User.ClicksOn(SettingsPage.SourceTextInput);

            Log("17.Remove the source from the project");
            m_User.SetsTextOfTo(SettingsPage.SourceTextInput, "");
            // Put dropdown for source text away by clicking somewhere else:
            m_User.ClicksOn(SettingsPage.Title);

            Log("18.Verify that the green tick appeared");
            m_User.WaitsForVisible(SettingsPage.SourceTextTickMark);

            Log("19.Click on the Edit and Review from navigation drawer");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);

            Log("20.Verify that the source pane is not present");
            m_User.WaitsFor(() => false == m_User.AsksIsVisible(TranslatePage.SourcePane));
            m_User.WaitsForVisible(TranslatePage.TargetPane);

            Log("21.Click on the Settings from the navigation drawer");
            m_User.ClicksOn(PageCommon.Settings);

            Log("22.Uncheck the Enable Community checking option");
            // If we try to click too soon, it doesn't take.
            m_User.WaitsForVisible(SettingsPage.CommunityCheckingCheckbox);
            Thread.Sleep(TimeSpan.FromSeconds(2));
            m_User.SetCheckedState(SettingsPage.CommunityCheckingCheckbox, false);

            Log("23.Verify that the green tick appeared");
            m_User.WaitsForVisible(SettingsPage.CommunityCheckingTickMark);

            Log("24.Verify that the Community checking disappeared in the navigation drawer");
            m_User.WaitsFor(() => false == m_User.AsksIsVisible(PageCommon.CommunityCheckingSection));


            Log("Cleanup Steps:");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();


            Log("DOK214_TaskStateWhenSettingsChange has completed!");
        }

        /// <dokimiondate>3/24/25</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK215_SelectSourceProject()
        {
            // Was TestLodge TC90
            Log("In DOK215_SelectSourceProject...");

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
            Log("7.Click \"Connect\" on the project \"Project Alpha\".");
            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Click on the “Connect” button");
            Log("10.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("11.Navigate to the “Settings” page");
            m_User.ClicksOn(PageCommon.Settings);

            Log("12.Click on the “Source Text” field");
            m_User.ClicksOn(SettingsPage.SourceTextInput);

            Log("13.Select the DBL resource (“EASY - Easy English Bible 2018”) as the Source project.");
            m_User.SetsTextOfTo(SettingsPage.SourceTextInput, Settings["SourceProjectName"]);
            m_User.PressKey((char)ConsoleKey.Enter);
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.ClicksOn(ConnectProjectPage.SourceTextSelector(1));
            Thread.Sleep(TimeSpan.FromSeconds(1));

            Log("14.Check the “Translation Suggestion” box.");
            m_User.SetCheckedState(SettingsPage.TranslationSuggestionsCheckbox, true);

            Log("15.Verify that the Translation suggestions enable for the project");
            Thread.Sleep(TimeSpan.FromSeconds(0.5));
            string checkboxClass = m_User.GetsAttributeOf(SettingsPage.TranslationSuggestionsCheckbox, "class");
            Assert.That(checkboxClass.Contains("checkbox--selected"), Is.True);

            Log("16.Verify that the project is synchronized with PT server");
            int tries = 0;
            while (m_User.GetsAttributeOf(PageCommon.SyncIcon, "class").Contains("sync-in-progress"))
            {
                tries++;
                SFTests.Log($"   Waiting for sync to finish, try {tries}");
                Thread.Sleep(TimeSpan.FromSeconds(10));
                if (tries > 60)     // 10 minutes at 10 seconds per try
                    break;
            }

            Log("17.Click on the Edit and Review from the navigation drawer");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);

            Log("18.Verify that the source project appears on the left pane");
            m_User.WaitsForVisible(TranslatePage.SourcePane);

            Log("19.Verify that the source tab appears on the mobile UI");
            // We are not on a mobile device.

            Log("Cleanup Steps:");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK215_SelectSourceProject has completed!");
        }


        /// <dokimiondate>12/2/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK216_SeeOthersAnswers()
        {
            // Was TestLodge TC93
            Log("In DOK216_SeeOthersAnswers...");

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
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("13.Click on “Questions & Answers” from Navigation drawer");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("14.Click on the “Add Question” button");
            Thread.Sleep(TimeSpan.FromMilliseconds(3000));
            m_User.ClicksOn(CheckingBookPage.AddQuestionButton);

            Log("   Select the Book, Chapter and verse from the drop-down");
            m_User.SetsTextOfTo(AddQuestionDialog.StartReferenceInput, "MAT 1:1");

            Log("15.Add question and click save");
            string desiredQuestionText = "This is my question.";
            m_User.ClicksOn(AddQuestionDialog.QuestionText);
            m_User.SetsTextOfTo(AddQuestionDialog.QuestionText, desiredQuestionText);

            m_User.ClicksOn(AddQuestionDialog.SaveButton);
            m_User.WaitsFor(() => m_User.AsksIsVisible(AddQuestionDialog.QuestionText) == false);

            Log("16.Click on “Questions & Answers” in Community checking section");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("17.Verify that the Questions created in the above steps are listed in Questions & Answers");
            m_User.WaitsForVisible(CheckingBookPage.SelectQuestion(1));

            Log("18.Click on the Users from Navigation bar");
            m_User.ClicksOn(PageCommon.Users);

            Log("19.Click on the share button");
            Log("20.Select the invitation language");
            Log("21.Click on the Copy button");
            string link = m_Task.GetLink();

            Log("    Log out from the Project Administrator.");
            m_Task.LogsOut();

            Log("As a Community checker 1...");
            Log("22.Open the Browser (Firefox) and paste URL from clipboard");
            // We will continue to use Chrome...
            Log("23.Verify that the user redirected to the Join page");
            Log("24.Enter the name (Checker 1) and Click on the Join button");
            Log("25.Verify that the Checker user joined the project successfully");
            // We do not do the login, but use the link as a guest.
            m_Task.LogsInWithLink(Settings["CheckerName"], link);

            Log("   Verify the project added to the checker user.");
            m_User.WaitsForVisible(PageCommon.ProjectName);
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectName) == Settings["ProjectName"]);

            Log("26.Click on the “Questions & answers” section in the Navigation drawer.");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("   Verify that the questions added by the admin user appear in the question pane");
            m_User.WaitsForVisible(CheckingBookPage.SelectQuestion(1));

            Log("27.Navigate to the book in which the question is created by the admin");

            Log("28.Click on the Question and Click “Add answer” button");
            m_User.ClicksOn(CheckingBookPage.SelectQuestion(1));
            m_User.ClicksOn(CheckingBookPage.AddAnswerButton);

            Log("29.Enter the text answer and click on the save button");
            m_User.SetsTextOfTo(CheckingBookPage.AnswerTextArea, "This is my final answer");
            m_User.ClicksOn(CheckingBookPage.SaveAnswerButton);

            Log("30.Verify the “Confirm your name” dialog box appeared. (This dialog appeared if the user is adding an answer for the first time)");
            Log("31.Click the “Confirm” button.");
            Log("32.Verify the “Confirm your name” dialog box closed.");
            ;

            Log("33.Verify that the added answer appeared under the question");
            m_User.WaitsForVisible(CheckingBookPage.NumAnswersText);

            Log("   Logout from the checker user");
            m_Task.LogsOut();

            Log("As a Community checker 2");
            Log("34.Open the Browser (Brave) and paste URL from clipboard");
            Log("35.Verify that the user redirected to the Join page");
            Log("36.Enter the name (Checker 2) and Click on the Join button");
            // We do not do the login, but use the link as a guest.
            m_Task.LogsInWithLink(Settings["NonuserName"], link);

            Log("37.Verify that the Checker user joined the project successfully");
            m_User.WaitsForVisible(PageCommon.ProjectName);
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectName) == Settings["ProjectName"]);

            Log("38.Click on the Questions and answers");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("39.Navigate to the book in which the question is created by the admin");
            Log("   Verify that the questions added by the admin user appear in the question pane");
            m_User.WaitsForVisible(CheckingBookPage.SelectQuestion(1));

            Log("40.Click on the Question and Click “Add answer” button");
            m_User.ClicksOn(CheckingBookPage.SelectQuestion(1));
            m_User.ClicksOn(CheckingBookPage.AddAnswerButton);

            Log("41.Enter the text answer and click on the save button");
            m_User.SetsTextOfTo(CheckingBookPage.AnswerTextArea, "This is my best answer");
            m_User.ClicksOn(CheckingBookPage.SaveAnswerButton);

            Log("42.Verify the “Confirm your name” dialog box appeared. (This dialog appeared if the user is adding an answer for the first time)");
            Log("43.Click the “Confirm” button.");
            Log("44.Verify the “Confirm your name” dialog box closed.");
            ;

            Log("45.Verify that the added answer appeared under the question");
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.AnswerAuthor(2)).Contains(Settings["CheckerName"]));

            Log("46.Verify the answer added by the community checker 1 user appears");
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.AnswerAuthor(1)).Contains("Me"));

            Log("Logout from the checker user2");
            m_Task.LogsOut();

            Log("Cleanup steps:");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK216_SeeOthersAnswers has completed!");
        }


        /// <dokimiondate>12/2/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK219_BulkImport()
        {
            // Was TestLodge TC96
            Log("In DOK219_BulkImport");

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
            Log("23.    Click the “Switch to full menu” arrow.");
            Log("24.Click Project Settings > User Permissions.");
            Log("25.    Verify that the User Setup dialog box opens.");
            Log("26.    Select the “Select All” checkbox, then click the OK button.");
            Log("27.    Click the OK button in the User Permissions dialog box.");
            Log("28.    Click on the hamburger icon in the Paratext application.");
            Log("29.Click on ‘Send / Receive Projects’.");
            Log("30.Verify that the dialog box has the message “Paratext sent the entire project”.");
            Log("31.Close the dialog box by clicking the “Close” button.");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("#Action steps");
            Log("1. Open the URL https://qa.scriptureforge.org/ in any browser.");
            Log("2. Click the Login button on the “landing” page.");
            Log("3. Click the “Log In With Paratext” button.");
            Log("4. Enter the project admin credentials.");
            Log("5.    Verify that the user is logged in successfully.");
            Log("6.    Verify that the user lands on the \"My Projects\" page upon successful login.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("   Navigate to the “Connect-Project” page");
            ConnectProjectPage.NavigateToConnectToProject(m_User);

            Log("7.    Click \"Connect\" on the \"Sample French\" project.");
            Log("8.    Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("9.    Select \"DBL resources\" or any project from the \"Source Text (optional)\" dropdown list.");
            Log("10.    Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("11.    Click the \"Connect\" button.");
            Log("12.    Wait for a few minutes ");
            Log("13.    Verify that the project is connected successfully");
            m_Task.SetUpTestCase(true);

            Log("14. Click on the “Manage questions” section under the community checking task");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);

            Log("15. Click on the “Bulk Import” button");
            m_User.ClicksOn(ManageQuestionsPage.ImportButton);

            Log("26. Verify the dialog box opened for “Import Questions”");
            m_User.WaitsForVisible(ImportDialog.Title);

            Log("17. Verify the dialog should have “Import from Transcelerator” and “Import from CSV” file buttons");
            m_User.WaitsForVisible(ImportDialog.ImportFromTransceleratorButton);

            Log("18. Verify the “Learn More” and link button appeared on the dialog");
            m_User.WaitsForVisible(ImportDialog.TransceleratorLearnMore);
            m_User.WaitsForVisible(ImportDialog.SpreadsheetLearnMore);

            Log("19. Verify the dialog should close when clicking outside of the dialog");
            m_User.ClicksAt(ImportDialog.Background, 10, 10);
            m_User.WaitsFor(() => false == (m_User.AsksIsVisible(ImportDialog.Title)));

            Log("Cleanup steps:");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK219_BulkImport has completed!");
        }

        /// <dokimiondate>12/2/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK226_CancelInvite()
        {
            // Was TestLodge TC106
            Log("In DOK226_CancelInvite...");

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

            Log("Action steps");
            Log("1. Open the URL https://qa.scriptureforge.org/ in any browser.");
            Log("2. Click the Login button on the “landing” page.");
            Log("3. Click the “Log In With Paratext” button.");
            Log("4. Enter the project admin credentials.");
            Log("5. Verify that the user is logged in successfully.");
            Log("6. Verify that the user lands on the \"My Projects\" page upon successful login.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("   Navigate to the “Connect-Project” page");
            ConnectProjectPage.NavigateToConnectToProject(m_User);

            Log("7. Click \"Connect\" on the \"Sample French\" project.");
            Log("8. Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("9. Select \"DBL resources\" or any project from the \"Source Text (optional)\" dropdown list.");
            Log("10. Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("11. Click the \"Connect\" button.");
            Log("12. Verify that the project is connected successfully");
            m_Task.SetUpTestCase(true);

            Log("13.Navigate to the Users page by clicking on the Users menu");
            m_User.ClicksOn(PageCommon.Users);

            Log("14.Enter the email id of the checker user in the Email box under the “Invite people” section");
            m_User.SetsTextOfTo(UsersPage.EmailInput, "foo@example.com");

            Log("15.Select the “Community checker” in the “Role” list box");
            m_User.ClicksOn(UsersPage.RoleSelector);
            m_User.ClicksOn(UsersPage.ChooseCommChecker);

            Log("16.Select the language as English in the “Invitation language” list box");
            m_User.ClicksOn(UsersPage.InviteLanguage);
            m_User.ClicksOn(UsersPage.ChooseEnglish);

            Log("17.Click on the Send button");
            m_User.ClicksOn(UsersPage.SendButton);

            Log("18.Verify the message “An invitation email has been sent to “Email address” is displayed on the “snack bar”");
            m_User.WaitsForVisible(UsersPage.SnackBar);
            Assert.That(m_User.GetsTextOf(UsersPage.SnackBar), Contains.Substring("An invitation email has been sent"), "Invite sent message should be sent");

            Log("19.Verify the user’s status is displayed as “Awaiting response from “Email address” has added in the user’s list");
            m_User.WaitsFor(() => m_User.GetsTextOf(UsersPage.NewUserStatus).Contains("Awaiting response"));

            Log("20.Verify the user’s role is displayed as “Community checker”");
            m_User.WaitsFor(() => m_User.GetsTextOf(UsersPage.NewUserRole).Contains("Community Checker"));

            Log("21.Click on the three - dot menu option");
            m_User.ClicksOn(UsersPage.NewUserOptions);

            Log("22.Verify the Cancel Invite button is displayed");
            m_User.WaitsForVisible(UsersPage.NewUserCancelInvite);

            Log("23.Click on the Cancel button for invited users");
            m_User.ClicksOn(UsersPage.NewUserCancelInvite);

            Log("24.Verify the Invitation has been removed for the checker user from the User’s page");
            m_User.WaitsFor(() => m_User.GetsCountOf(UsersPage.UserRows) == 1);

            Log("Cleanup steps:");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK226_CancelInvite has completed!");
        }


        /// <dokimiondate>12/2/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK229_FilterUsers()
        {
            // Was TestLodge TC110
            
            Log("In DOK229_FilterUsers...");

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

            Log("Action steps");
            Log("1. Open the URL https://qa.scriptureforge.org/ in any browser.");
            Log("2. Click the Login button on the “landing” page.");
            Log("3. Click the “Log In With Paratext” button.");
            Log("4. Enter the project admin credentials.");
            Log("5. Verify that the user is logged in successfully.");
            Log("6. Verify that the user lands on the \"My Projects\" page upon successful login.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("   Navigate to the “Connect-Project” page");
            ConnectProjectPage.NavigateToConnectToProject(m_User);

            Log("7. Click \"Connect\" on the \"Sample French\" project.");
            Log("8. Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("9. Select \"DBL resources\" or any project from the \"Source Text (optional)\" dropdown list.");
            Log("10. Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("11. Click the \"Connect\" button.");
            Log("12. Verify that the project is connected successfully");
            m_Task.SetUpTestCase(true);

            Log("13.Navigate to the Users page by clicking on the Users menu");
            m_User.ClicksOn(PageCommon.Users);

            Log("14.Move to the “Users” pane.");
            Log("15.Click on the “All” tab.");
            m_User.ClicksOn(UsersPage.AllTab);

            Log("16.Observe the existing users under the “Filter Users” text box.");
            Log("17.Enter the username in the “Filter users” box which users have already added to the project.");
            m_User.SetsTextOfTo(UsersPage.FilterInput, "TesterA");
            // For some reason, SF doesn't process the filter when automation enters it
            m_User.PressKeysOn(UsersPage.FilterInput, "\r");

            Log("18.Verify the username alone displayed under the “Filter users” box.");
            m_User.WaitsFor(() => m_User.GetsCountOf(UsersPage.UserRows) == 1);
            m_User.WaitsFor(() => m_User.GetsTextOf(UsersPage.OldUserName).Contains(Settings["AdminName"]));

            Log("19.Enter the username in the “Filter users” box which users do not add to the project.");
            m_User.SetsTextOfTo(UsersPage.FilterInput, "TesterB");
            // For some reason, SF doesn't process the filter when automation enters it
            m_User.PressKeysOn(UsersPage.FilterInput, "\r");

            Log("20.Verify the username does not display under the “Filter users” box.");
            m_User.WaitsFor(() => m_User.GetsCountOf(UsersPage.UserRows) == 0);

            Log("Cleanup steps:");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK229_FilterUsers has completed!");
        }


        // BROKEN: Dokimion needs to be updated per changes to product.
        /// <dokimiondate>12/2/24</dokimiondate>
        [Test]
        [Category("Broken")]
        public void DOK230_ShareFeatureTranslator()
        {
            // Was TestLodge TC111
            Log("In DOK230_ShareFeatureTranslator...");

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

            Log("Action steps");
            Log("1. Open the URL https://qa.scriptureforge.org/ in any browser.");
            Log("2. Click the Login button on the “landing” page.");
            Log("3. Click the “Log In With Paratext” button.");
            Log("4. Enter the project admin credentials.");
            Log("5. Verify that the user is logged in successfully.");
            Log("6. Verify that the user lands on the \"My Projects\" page upon successful login.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("   Navigate to the “Connect-Project” page");
            ConnectProjectPage.NavigateToConnectToProject(m_User);

            Log("7. Click \"Connect\" on the \"Sample French\" project.");
            Log("8. Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("9. Select \"DBL resources\" or any project from the \"Source Text (optional)\" dropdown list.");
            Log("10. Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("11. Click the \"Connect\" button.");
            Log("12. Verify that the project is connected successfully");
            m_Task.SetUpTestCase(true);

            Log("13.Navigate to the Setting page.");
            m_User.ClicksOn(PageCommon.Settings);

            Log("14.Check the “Allow users of Translate to invite others” box under “User Invites” section");
//            m_User.ClicksOn(SettingsPage.UserTranslateInviteCheckbox);

            Log("15.Verify the green tick mark is displayed.");
//            m_User.WaitsForVisible(SettingsPage.UserTranslateInviteCheckboxTickMark);

            Log("16.Navigate to the Users page by clicking on the Users menu.");
            m_User.ClicksOn(PageCommon.Users);

            Log("17.Open the Share dialog by clicking the \"Share\" button.");
            m_User.ClicksOn(UsersPage.ShareLinkButton);
            m_User.WaitsForVisible(ShareDialog.DialogTitle);
            // If I fly through these steps, sometimes the link can't be used by multiple people
            Thread.Sleep(TimeSpan.FromMilliseconds(500));

            Log("18.Click the \"Change\" button and then select \"Viewer\" in the Public.");
            m_User.ClicksOn(ShareDialog.ChangeRoleButton);
            m_User.WaitsForVisible(ShareDialog.ViewerChoice);
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            m_User.ClicksOn(ShareDialog.ViewerChoice);

            Log("19.Click the \"Change\" button and then select \"Anyone with the link\" in the Group.");
            m_User.ClicksOn(ShareDialog.ChangeNumLinkUsersButton);
            m_User.WaitsForVisible(ShareDialog.AnyoneChoice);
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            m_User.ClicksOn(ShareDialog.AnyoneChoice);

            Log("20.Verify the “App notice” message should not appear about the URL information");
            m_User.WaitsFor(() => m_User.AsksIsVisible(ShareDialog.AppNotice) == false);

            Log("21.Click the \"Change\" button and then select \"only the recipient\" in the Group.");
            m_User.ClicksOn(ShareDialog.ChangeNumLinkUsersButton);
            m_User.WaitsForVisible(ShareDialog.OnlyRecipientChoice);
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            m_User.ClicksOn(ShareDialog.OnlyRecipientChoice);

            Log("22.Verify the “App notice” message should appear about the URL information");
            m_User.WaitsForVisible(ShareDialog.AppNotice);

            Log("23.Close the share dialog by clicking the \"X\" button.");
            m_User.ClicksOn(ShareDialog.CloseButton);

            Log("Cleanup steps:");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK230_ShareFeatureTranslator has completed!");
        }

        // BROKEN: Invitations have changed
        // OLD: BROKEN: Action step #34: The change button is enabled.  #35: What is "Public"?  #36: What "group"?
        /// <dokimiondate>12/2/24</dokimiondate>
        [Test]
        [Category("Broken")]
        public void DOK231_ShareFeatureCommunity()
        {
            // Was TestLodge TC112
            Log("In DOK231_ShareFeatureCommunity...");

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

            Log("Action steps");
            Log("1. Open the URL https://qa.scriptureforge.org/ in any browser.");
            Log("2. Click the Login button on the “landing” page.");
            Log("3. Click the “Log In With Paratext” button.");
            Log("4. Enter the project admin credentials.");
            Log("5. Verify that the user is logged in successfully.");
            Log("6. Verify that the user lands on the \"My Projects\" page upon successful login.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("   Navigate to the “Connect-Project” page");
            ConnectProjectPage.NavigateToConnectToProject(m_User);

            Log("7. Click \"Connect\" on the \"Sample French\" project.");
            Log("8. Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("9. Select \"DBL resources\" or any project from the \"Source Text (optional)\" dropdown list.");
            Log("10. Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("11. Click the \"Connect\" button.");
            Log("12. Verify that the project is connected successfully");
            m_Task.SetUpTestCase(true);

            Log("13.Navigate to the Setting page.");
            m_User.ClicksOn(PageCommon.Settings);

            Log("19.Check the “Allow users of Community Checking to invite others” box under “User Invites” section");
//            m_User.ClicksOn(SettingsPage.CommunityShareCheckbox);

            Log("20.Verify the green tick mark is displayed.");
//            m_User.WaitsForVisible(SettingsPage.CommunityShareCheckboxTickMark);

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
//            m_User.ClicksOn(SettingsPage.CommunityShareCheckbox);

            Log("31.Verify the green tick mark is displayed");
//            m_User.WaitsForVisible(SettingsPage.CommunityShareCheckboxTickMark);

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


        /// <dokimiondate>1/9/25</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK232_SortQuestions()
        {
            // Was TestLodge TC114
            Log("In DOK232_SortQuestions...");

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

            Log("Action steps");
            Log("1. Open the URL https://qa.scriptureforge.org/ in any browser.");
            Log("2. Click the Login button on the “landing” page.");
            Log("3. Click the “Log In With Paratext” button.");
            Log("4. Enter the project admin credentials.");
            Log("5. Verify that the user is logged in successfully.");
            Log("6. Verify that the user lands on the \"My Projects\" page upon successful login.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("   Navigate to the “Connect-Project” page");
            ConnectProjectPage.NavigateToConnectToProject(m_User);

            Log("7. Click \"Connect\" on the \"Project SIL\" project.");
            Log("8. Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("9. Select the DBL resource (“EASY - Easy English Bible 2018”) as the Source project.");
            Log("10. Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("11. Click the \"Connect\" button.");
            Log("12. Verify that the project is connected successfully");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("13.Navigate to the Setting page.");
            m_User.ClicksOn(PageCommon.Settings);

            Log("14.Check the “Enable Translation Suggestion” box.");
            m_User.SetCheckedState(SettingsPage.TranslationSuggestionsCheckbox, true);

            Log("15.Verify that the Translation suggestions enable for the project");
            Thread.Sleep(TimeSpan.FromSeconds(0.5));
            string checkboxClass = m_User.GetsAttributeOf(SettingsPage.TranslationSuggestionsCheckbox, "class");
            Assert.That(checkboxClass.Contains("checkbox--selected"), Is.True);

            Log("16.Click on the “Manage questions” section under the community checking task");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);

            Log("17.    Click on “Add Questions” button");
            Log("18.    Select the book “Ruth”, chapter 1, and 4th verse from the drop-down");
            // I will use Matthew instead of Ruth
            Log("19.    Add a text question (“Question 1”)");
            Log("20.    Click on the Save button");
            string questionOneText = "The first question?";
            m_Task.AddQuestion("MAT 1:4", "MAT 1:4", questionOneText);

            Log("21.    Add 2 more questions on the same book, same chapter and same verse");
            string questionTwoText = "The second question?";
            string questionThreeText = "The third question?";
            m_Task.AddQuestion("MAT 1:4", "MAT 1:4", questionTwoText);
            m_Task.AddQuestion("MAT 1:4", "MAT 1:4", questionThreeText);

            Log("22.Verify that the 3 sets of questions are sorted in canonical order");
            m_User.ClicksOn(ManageQuestionsPage.BookIcon("Matthew"));
            m_User.ClicksOn(ManageQuestionsPage.ChapterIcon("Matthew", 1));
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.QuestionText("Matthew", 1, 1)).Contains(questionOneText));
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.QuestionText("Matthew", 1, 2)).Contains(questionTwoText));
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.QuestionText("Matthew", 1, 3)).Contains(questionThreeText));


            Log("23.Click on the Add Question icon");
            Log("24.Verify the question dialog is displayed");
            Log("25.Add a question (“Question 4”) on the 5th verse of the book “Ruth” (i.e. RUT 1:5)");
            string questionFourText = "The fourth question?";
            m_Task.AddQuestion("MAT 1:5", "MAT 1:5", questionFourText);

            Log("26.Verify that the added question appears below the previous questions in the canonical order (i.e. at the bottom of list)");
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.QuestionText("Matthew", 1, 4)).Contains(questionFourText));

            Log("27.Click on the Add Question icon");
            Log("28.Add a text question (“Question 5”) on the 4th verse (i.e. RUT 1:4)");
            string questionFiveText = "The fifth question?";
            m_Task.AddQuestion("MAT 1:4", "MAT 1:4", questionFiveText);

            Log("29.Verify that the newly created question is added before the previously created question (i.e. last but one) and appeared below the three questions on the same verse");
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.QuestionText("Matthew", 1, 1)).Contains(questionOneText));
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.QuestionText("Matthew", 1, 2)).Contains(questionTwoText));
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.QuestionText("Matthew", 1, 3)).Contains(questionThreeText));
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.QuestionText("Matthew", 1, 4)).Contains(questionFiveText));
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.QuestionText("Matthew", 1, 5)).Contains(questionFourText));

            Log("Cleanup Steps:");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK232_SortQuestions has completed!");
        }

        //BROKEN: Dokimion needs to be updated per changes to product.
        /// <dokimiondate>12/2/24</dokimiondate>
        [Test]
        [Category("Broken")]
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
//            m_User.SetCheckedState(SettingsPage.CommunityShareCheckbox, true);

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


        /// <dokimiondate>12/2/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK234_VerifyNoteIcon()
        {
            // Was TestLodge TC116
            Log("In DOK234_VerifyNoteIcon...");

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
            Log("22.    Open the book “Ruth”");
            Log("23.    Right click on any of the verse");
            Log("24.    Click on the Insert note");
            Log("25.    Verify that the note dialog appeared");
            Log("26.    Enter the text note in note dialog and click ok");
            Log("27.    Verify that the note icon appears on the verse");
            Log("28.Click on the hamburger icon in the Paratext application.");
            Log("29.Click on ‘Send / Receive Projects’.");
            Log("30.Verify that the dialog box has the message “Paratext sent the entire project”.");
            Log("31.Close the dialog box by clicking the “Close” button.");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action steps");
            Log("1. Open the URL https://qa.scriptureforge.org/ in any browser.");
            Log("2. Click the Login button on the “landing” page.");
            Log("3. Click the “Log In With Paratext” button.");
            Log("4. Enter the project admin credentials.");
            Log("5. Verify that the user is logged in successfully.");
            Log("6. Verify that the user lands on the \"My Projects\" page upon successful login.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("   Navigate to the “Connect-Project” page");
            ConnectProjectPage.NavigateToConnectToProject(m_User);

            Log("7. Click \"Connect\" on the \"Sample French\" project.");
            Log("8. Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("9. Select \"DBL resources\" or any project from the \"Source Text (optional)\" dropdown list.");
            Log("10. Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("11. Click the \"Connect\" button.");
            Log("12. Verify that the project is connected successfully");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("13.    Click on “Edit and Review” in the navigation bar");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);

            Log("14.    Select the book “Ruth” from the drop-down menu");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Mark"));

            Log("15.    Verify that the note created in the Paratext appears");
            m_User.WaitsForVisible(TranslatePage.TargetVerseNote(1, 1));

            Log("16.    Verify the same note symbol that selected in PT appeared");
            // TODO

            Log("17.    Click on the note icon");
            m_User.ClicksOn(TranslatePage.TargetVerseNote(1, 1));

            Log("18.    Verify that the text added in the PT appeared");
            m_User.WaitsForVisible(TranslatePage.NoteTextText);
            string noteText = m_User.GetsTextOf(TranslatePage.NoteTextText);
            Assert.That(noteText, Contains.Substring("This is a note on Mark 1:1."), "Note should have correct contents.");

            Log("    Close the note");
            m_User.ClicksOn(PageCommon.CloseButton);

            Log("Cleanup Steps:");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK234_VerifyNoteIcon has completed!");
        }


        /// <dokimiondate>12/2/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK236_VerifyNoteComment()
        {
            // Was TestLodge TC118
            Log("In DOK236_VerifyNoteComment...");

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
            Log("22.    Open the book “Ruth”");
            Log("23.    Right click on any of the verse");
            Log("24.    Click on the Insert note");
            Log("25.    Verify that the note dialog appeared");
            Log("26.    Enter the text note in note dialog and click ok");
            Log("27.    Verify that the note icon appears on the verse");
            Log("28.Click on the hamburger icon in the Paratext application.");
            Log("29.Click on ‘Send / Receive Projects’.");
            Log("30.Verify that the dialog box has the message “Paratext sent the entire project”.");
            Log("31.Close the dialog box by clicking the “Close” button.");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action steps");
            Log("1. Open the URL https://qa.scriptureforge.org/ in any browser.");
            Log("2. Click the Login button on the “landing” page.");
            Log("3. Click the “Log In With Paratext” button.");
            Log("4. Enter the project admin credentials.");
            Log("5. Verify that the user is logged in successfully.");
            Log("6. Verify that the user lands on the \"My Projects\" page upon successful login.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("   Navigate to the “Connect-Project” page");
            ConnectProjectPage.NavigateToConnectToProject(m_User);

            Log("7. Click \"Connect\" on the \"Sample French\" project.");
            Log("8. Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("9. Select \"DBL resources\" or any project from the \"Source Text (optional)\" dropdown list.");
            Log("10. Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("11. Click the \"Connect\" button.");
            Log("12. Wait a few minutes");
            Log("13. Verify that the project is connected successfully");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("14.    Click on “Edit and Review” in the navigation bar");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);

            Log("15.    Select the book and chapter from the dropdown in the header that has a note icon");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Mark"));

            Log("16.    Verify the note icon appeared on the word");
            m_User.WaitsForVisible(TranslatePage.TargetVerseNote(1, 1));

            Log("17.    Verify the note icon type that is selected in the PT");
            ;       // TODO

            Log("18.    Verify the note icon appeared in an unread state");
            m_User.WaitsFor(() =>
            {
                string noteClass = m_User.GetsAttributeOf(TranslatePage.TargetVerseNote(1, 1), "class");
                return noteClass.Contains("note-thread-highlight");
            });

            Log("19.    Click on the note icon");
            m_User.ClicksOn(TranslatePage.TargetVerseNote(1, 1));

            Log("20.    Verify the note dialog appeared");
            m_User.WaitsForVisible(TranslatePage.NotesDialog);

            Log("21.    Verify the comment appeared along with the username and timestamp");
            m_User.WaitsForVisible(TranslatePage.NoteCommentText);
            string text = m_User.GetsTextOf(TranslatePage.NoteCommentText);
            Assert.That(text, Contains.Substring("A comment on the note."), "Note should have correct comment.");
            text = m_User.GetsTextOf(TranslatePage.NoteCommentUserName);
            Assert.That(text, Contains.Substring("Michael Pelley"), "Note should have correct username.");
            text = m_User.GetsTextOf(TranslatePage.NoteCommentDate);
            Assert.That(text, Contains.Substring("Jan 6, 2025"), "Note should have correct date.");

            Log("22.    Close the note dialog by clicking the \"Close\" button");
            m_User.ClicksOn(PageCommon.CloseButton);

            Log("23.    Verify the note icon appeared in a read state");
            m_User.WaitsFor(() =>
            {
                string noteClass = m_User.GetsAttributeOf(TranslatePage.TargetVerseNote(1, 1), "class");
                return false == noteClass.Contains("note-thread-highlight");
            });

            Log("24.    Logout from the Project Administrator");
            Log("We don't log out so the Admin can delete the project.");

            Log("Cleanup Steps:");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK236_VerifyNoteComment has completed!");
        }


        /// <dokimiondate>12/2/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK246_VerifyShowNoteChanges()
        {
            // Was TestLodge TC128
            Log("In DOK246_VerifyShowNoteChanges...");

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
            Log("22.    Open the book “Ruth”");
            Log("23.    Right click on any of the verse");
            Log("24.    Click on the Insert note");
            Log("25.    Verify that the note dialog appeared");
            Log("26.    Enter the text note in note dialog and click ok");
            Log("27.    Verify that the note icon appears on the verse");
            Log("28.Click on the hamburger icon in the Paratext application.");
            Log("29.Click on ‘Send / Receive Projects’.");
            Log("30.Verify that the dialog box has the message “Paratext sent the entire project”.");
            Log("31.Close the dialog box by clicking the “Close” button.");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action steps");
            Log("1. Open the URL https://qa.scriptureforge.org/ in any browser.");
            Log("2. Click the Login button on the “landing” page.");
            Log("3. Click the “Log In With Paratext” button.");
            Log("4. Enter the project admin credentials.");
            Log("5. Verify that the user is logged in successfully.");
            Log("6. Verify that the user lands on the \"My Projects\" page upon successful login.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("   Navigate to the “Connect-Project” page");
            ConnectProjectPage.NavigateToConnectToProject(m_User);

            Log("7. Click \"Connect\" on the \"Sample French\" project.");
            Log("8. Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("9. Select \"DBL resources\" or any project from the \"Source Text (optional)\" dropdown list.");
            Log("10. Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("11. Click the \"Connect\" button.");
            Log("12. Verify that the project is connected successfully");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("13.    Click on “Edit and Review” in the navigation bar");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);

            Log("14.    Select the book from the dropdown that has a created PT note icon");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Mark"));

            Log("       Verify that the note created in the Paratext appears");
            m_User.WaitsForVisible(TranslatePage.TargetVerseNote(1, 1));

            Log("15.    Verify that the PT note icon appears in the unread state");
            m_User.WaitsFor(() =>
            {
                string noteClass = m_User.GetsAttributeOf(TranslatePage.TargetVerseNote(1, 1), "class");
                return noteClass.Contains("note-thread-highlight");
            });

            Log("16.    Verify the note icon type that is selected in the PT");
            ;       // TODO

            Log("17.    Click on the note icon");
            m_User.ClicksOn(TranslatePage.TargetVerseNote(1, 1));

            Log("18.    Verify the note dialog appeared.");
            m_User.WaitsForVisible(TranslatePage.NotesDialog);

            Log("19.    Click on the three-dot button below \"Unassigned\"(top of right corner)");
            m_User.ClicksOn(TranslatePage.NotesMenu);

            Log("20.    Verify the \"Show changes\" appeared.");
            m_User.WaitsForVisible(TranslatePage.NotesShowChangesMenuItem);

            Log("21.    Click the \"Show changes\".");
            m_User.ClicksOn(TranslatePage.NotesShowChangesMenuItem);

            Log("22.    Verify the original sentence that appeared below to underline.");
            int parts = m_User.GetsCountOf(TranslatePage.NotesVerseParts);
            Assert.That(parts, Is.EqualTo(2), "There should be two parts, current and original.");

            Log("23.    Click on the three-dot button below \"Unassigned\"(top of right corner)");
            m_User.ClicksOn(TranslatePage.NotesMenu);

            Log("24.    Verify the \"Hide changes\" appeared.");
            m_User.WaitsForVisible(TranslatePage.NotesHideChangesMenuItem);

            Log("25.    Click the \"Hide changes\".");
            m_User.ClicksOn(TranslatePage.NotesHideChangesMenuItem);

            Log("26.    Verify the original sentence disappeared below to underline.");
            parts = m_User.GetsCountOf(TranslatePage.NotesVerseParts);
            Assert.That(parts, Is.EqualTo(1), "There should be one part, current.");

            Log("27.    Close the note dialog by clicking the \"Close\" button.");
            m_User.ClicksOn(PageCommon.CloseButton);

            Log("28.    Verify the note icon appeared in a read state.");
            m_User.WaitsFor(() =>
            {
                string noteClass = m_User.GetsAttributeOf(TranslatePage.TargetVerseNote(1, 1), "class");
                return false == noteClass.Contains("note-thread-highlight");
            });

            Log("Cleanup Steps:");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK246_VerifyShowNoteChanges has completed!");
        }


        /// <dokimiondate>12/2/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK253_RoleDescription()
        {
            // Was TestLodge TC182
            Log("In DOK253_RoleDescription...");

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
            Log("22.    Open the book “Ruth”");
            Log("23.    Right click on any of the verse");
            Log("24.    Click on the Insert note");
            Log("25.    Verify that the note dialog appeared");
            Log("26.    Enter the text note in note dialog and click ok");
            Log("27.    Verify that the note icon appears on the verse");
            Log("28.Click on the hamburger icon in the Paratext application.");
            Log("29.Click on ‘Send / Receive Projects’.");
            Log("30.Verify that the dialog box has the message “Paratext sent the entire project”.");
            Log("31.Close the dialog box by clicking the “Close” button.");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action steps");
            Log("1. Open the URL https://qa.scriptureforge.org/ in any browser.");
            Log("2. Click the Login button on the “landing” page.");
            Log("3. Click the “Log In With Paratext” button.");
            Log("4. Enter the project admin credentials.");
            Log("5. Verify that the user is logged in successfully.");
            Log("6. Verify that the user lands on the \"My Projects\" page upon successful login.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("   Navigate to the “Connect-Project” page");
            ConnectProjectPage.NavigateToConnectToProject(m_User);

            Log("7. Click \"Connect\" on the \"Sample French\" project.");
            Log("8. Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("9. Select \"DBL resources\" or any project from the \"Source Text (optional)\" dropdown list.");
            Log("10. Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("11. Click the \"Connect\" button.");
            Log("12. Verify that the project is connected successfully");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("13.    Navigate to the \"Users\" page.");
            m_User.ClicksOn(PageCommon.Users);

            Log("14.    Verify the \"Invite People\" pane appeared");
            m_User.WaitsForVisible(UsersPage.RoleSelector);

            Log("15. Move to the \"Send a link\" pane.");
            Log("16. Click the \"Role\" list box.");
            m_User.ClicksOn(UsersPage.RoleSelector);

            Log("17. Verify the role list box appeared with different SF user roles");
            m_User.WaitsForVisible(UsersPage.RoleOptionName(1));

            Log("18. Verify the Community checker has the description \"Answer questions - comment on answers\"");
            m_User.WaitsFor(() => m_User.GetsTextOf(UsersPage.RoleOptionName(2)).Contains("Community Checker"));
            m_User.WaitsFor(() => m_User.GetsTextOf(UsersPage.RoleOptionDescription(2)).Contains("Answer questions • comment on answers"));

            Log("19. Verify the Viewer has the description as \"View translation - view notes\"");
            m_User.WaitsFor(() => m_User.GetsTextOf(UsersPage.RoleOptionName(3)).Contains("Viewer"));
            m_User.WaitsFor(() => m_User.GetsTextOf(UsersPage.RoleOptionDescription(3)).Contains("View translation • view notes"));

            Log("20. Verify the Commenter has the description as \"View translation - add notes\"");
            m_User.WaitsFor(() => m_User.GetsTextOf(UsersPage.RoleOptionName(1)).Contains("Commenter"));
            m_User.WaitsFor(() => m_User.GetsTextOf(UsersPage.RoleOptionDescription(1)).Contains("View translation • add notes"));

            Log("    Click an option to close the list.");
            m_User.ClicksOn(UsersPage.RoleOptionName(1));

            Log("Cleanup Steps:");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK253_RoleDescription has completed!");
        }

        // BROKEN: Step 16 - There is no such button and no such section.
        /// <dokimiondate>12/2/24</dokimiondate>
        [Test]
        [Category("Broken")]
        public void DOK257_ConfirmBeforeDeleteAnswer()
        {
            // Was TestLodge TCxxx
            Log("In DOK257_ConfirmBeforeDeleteAnswer...");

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

            Log("Action steps");
            Log("1. Open the URL https://qa.scriptureforge.org/ in any browser.");
            Log("2. Click the Login button on the “landing” page.");
            Log("3. Click the “Log In With Paratext” button.");
            Log("4. Enter the project admin credentials.");
            Log("5. Verify that the user is logged in successfully.");
            Log("6. Verify that the user lands on the \"My Projects\" page upon successful login.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("   Navigate to the “Connect-Project” page");
            ConnectProjectPage.NavigateToConnectToProject(m_User);

            Log("7. Click \"Connect\" on the \"Project SIL\" project.");
            Log("8. Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("9. Select the DBL resource (“EASY - Easy English Bible 2018”) as the Source project.");
            Log("10. Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("11. Click the \"Connect\" button.");
            Log("12. Verify that the project is connected successfully");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("13.Click on the “Manage questions” section under the community checking task");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);

            Log("14.Add two questions by clicking on the “Add Question” button.");
            string questionOneText = "The first question?";
            string questionTwoText = "The second question?";
            m_Task.AddQuestion("MAT 2:10", "MAT 2:10", questionOneText);
            m_Task.AddQuestion("MAT 2:12", "MAT 2:13", questionTwoText);

            Log("15.Navigate to the Settings page");
            m_User.ClicksOn(PageCommon.Settings);

            Log("16.Check the “ Allow users of Community Checking to invite others” box under the User Invites section");
            // There is no such button and no such section.

            Log("DOK257_ConfirmBeforeDeleteAnswer has completed!");
        }


        /// <dokimiondate>12/2/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK296_VerifyHideScripture()
        {
            // Was TestLodge TC248
            Log("In DOK296_VerifyHideScripture...");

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

            Log("Action steps");
            Log("1. Open the URL https://qa.scriptureforge.org/ in any browser.");
            Log("2. Click the Login button on the “landing” page.");
            Log("3. Click the “Log In With Paratext” button.");
            Log("4. Enter the project admin credentials.");
            Log("5. Verify that the user is logged in successfully.");
            Log("6. Verify that the user lands on the \"My Projects\" page upon successful login.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("   Navigate to the “Connect-Project” page");
            ConnectProjectPage.NavigateToConnectToProject(m_User);

            Log("7. Click \"Connect\" on the \"Project SIL\" project.");
            Log("8. Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("9. Select the DBL resource (“EASY - Easy English Bible 2018”) as the Source project.");
            Log("10. Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("11. Click the \"Connect\" button.");
            Log("12. Verify that the project is connected successfully");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("13.    Navigate to “Question & Answers” task under the community checking section");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("14.    Verify that the quill box appeared with the verse contents");
            m_User.WaitsForVisible(CheckingBookPage.ScriptureArea);
            string hidden = m_User.GetsAttributeOf(CheckingBookPage.ScriptureArea, "class");
            Assert.That(hidden.Contains("hidden"), Is.False, "Scripture text is not hidden");

            Log("15.    Navigate to the settings page");
            m_User.ClicksOn(PageCommon.Settings);

            Log("16.    Verify that the “Hide Scripture text” checkbox is displayed under the Community Checking section");
            m_User.WaitsForVisible(SettingsPage.CommunityHideScriptureCheckbox);
            bool checkboxState = m_User.AsksIsChecked(SettingsPage.CommunityHideScriptureCheckbox);
            Assert.That(checkboxState, Is.False, "Scripture should not be hidden");

            Log("17.    Check the “Hide Scripture text” checkbox");
            m_User.ClicksOn(SettingsPage.CommunityHideScriptureCheckbox);

            Log("18.    Verify that the green tick appeared");
            m_User.WaitsForVisible(SettingsPage.CommunityHideScriptureTickMark);

            Log("19.    Navigate to “Question & Answers” task under the community checking section");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("20.    Verify that the quill box has disappeared");
            hidden = m_User.GetsAttributeOf(CheckingBookPage.ScriptureArea, "class");
            Assert.That(hidden.Contains("hidden"), Is.True, "Scripture text is hidden");

            Log("Cleanup Steps:");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK296_VerifyHideScripture has completed!");
        }


        // BROKEN: We set text in "discussion"" and verify it in "Rendering"; it isn't there
        /// <dokimiondate>2/7/25</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK309_BiblicalTerms()
        {
            // Was TestLodge TCxxx
            Log("In DOK309_BiblicalTerms...");

            Log("Setup steps:");

            Log("1.Open the Paratext application.");
            Log("2.Click on the hamburger(menu) icon.");
            Log("3.Click on the “Switch to full menu” arrow.");
            Log("4.Click on ‘New Project.’");
            Log("5.Verify that the project properties dialog box appeared.");
            Log("6.Click on the “Edit” button in the Short Name.");
            Log("7.Verify that the “Edit full name” dialog box appeared.");
            Log("8.Enter the Project name as ‘French Target’ in the full name field.");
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
            Log("22.Open the \"Biblical Terms Renderings\" window by clicking the Tools menu.");
            Log("23. Click on any verse (Eg: Verse 5 ).");
            Log("24.A word list appeared in the \"Biblical Terms Renderings\" window.");
            Log("25.In Biblical terms, insert a note by double-clicking the \"Discussion rendering\" icon.");
            Log("26. Verify that the Biblical note dialog appeared");
            Log("27. Add a comment in the text field");
            Log("28. Click on the Ok button");
            Log("29. Insert a rendering word by double click on any row in the rendering column");
            Log("30. Verify that the “Edit Renderings” dialog appeared");
            Log("31. Add a text in the Renderings text box ");
            Log("32. Click on the Ok button");
            Log("33. Verify that the added text appeared in the rendering column");
            Log("34.Click on the hamburger icon in the Paratext application.");
            Log("35.Click on ‘Send / Receive Projects’.");
            Log("36.Verify that the dialog box has the message “Paratext sent the entire project”.");
            Log("37.Close the dialog box by clicking the “Close” button.");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps:");
            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/. ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("7.Click \"Connect\" on the project \"French target\".");
            ConnectProjectPage.NavigateToConnectToProject(m_User);

            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select the DBL resources or any project as the Source project.");
            Log("10.Verify that the \"Community Checking\" checkbox is checked.");
            Log("11.Click on the “Connect” button");
            Log("12.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("13.Navigate to the settings page");
            m_User.ClicksOn(PageCommon.Settings);

            Log("14.Check the “Enable Biblical Terms” option");
            m_User.ClicksOn(SettingsPage.EnableBiblicalTermsCheckbox);

            Log("15.Verify that the green tick appeared");
            m_User.WaitsForVisible(SettingsPage.BiblicalTermsTickMark);

            Log("16.Click on Edit and Review");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);

            Log("19.Click in the verse box that has \"biblical terms\" and notes. (e.g.verse number 5).");
            m_User.ClicksOn(TranslatePage.TargetVerseText(1, 23));

            Log("17.Click on Add tab icon “+” and open Biblical terms tab");
            m_User.ClicksOn(TranslatePage.TargetAddTab);
            m_User.ClicksOn(TranslatePage.BiblicalTermsChoice);

            Log("18.Verify that the Biblical terms tab is opened");
            m_User.WaitsForVisible(TranslatePage.BiblicalTermsTab);

            Log("20.Verify the text appeared under the \"Rendering\" column");
            Log("21.Verify the word appeared under the \"Rendering\" column, which was added to the PT application.");
            // The rows don't show up right away.  We know there are at least 4 rows.
            m_User.WaitsForVisible(TranslatePage.Renderings(4));

            // Determine which row has our notes.
            int rows = m_User.GetsCountOf(TranslatePage.Rows);
            bool found = false;
            int row;
            for (row = 1; row <= rows; row++)
            {
                string gloss = m_User.GetsTextOf(TranslatePage.Gloss(row));
                if (gloss.Contains("God"))
                {
                    found = true;
                    break;
                }
            }
            Assert.That(found, Is.True, "We can find the Gloss for our term.");
            string rendering = m_User.GetsTextOf(TranslatePage.Renderings(row));
            Assert.That(rendering.Contains("Lord God, Father"), "Our rendering is included");

            Log("    Verify there is a note");
            string buttonType = m_User.GetsTextOf(TranslatePage.NotesButtonText(row));
            Assert.That(buttonType.Contains("chat"), "Notes Button shows there is a discusson");

            Log("22. Click on the Biblical Notes icon");
            m_User.ClicksOn(TranslatePage.NotesButton(row));

            Log("23. Verify that the “Biblical Term” note dialog appeared");
            m_User.WaitsForVisible(TranslatePage.DialogTitle);

            Log("23. Verify that the comment added in the PT appeared in the note dialog ");
            m_User.WaitsForVisible(TranslatePage.NoteText);
            string note = m_User.GetsTextOf(TranslatePage.NoteText);
            Assert.That(note.Contains("This is a comment on the word \"God\""));

            Log("   Close the dialog");
            m_User.ClicksOn(TranslatePage.CloseButton);

            Log("Clean - up Steps:");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK309_BiblicalTerms has completed!");
        }


        /// <dokimiondate>12/2/24</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK335_UnsupportedUSFM()
        {
            // Was not in TestLodge
            Log("In DOK335_UnsupportedUSFM...");

            Log("//Setup Steps:");
            Log("1.Open the Paratext application.");
            Log("2.Click on the hamburger(menu) icon.");
            Log("3.Click on the “Switch to full menu” arrow.");
            Log("4.Click on ‘New Project.’");
            Log("5.Verify that the project properties dialog box appeared.");
            Log("6.Click on the “Edit” button in the Short Name.");
            Log("7.Verify that the “Edit full name” dialog box appeared.");
            Log("8.Enter the Project name as ‘Project Alpha’ in the full name field.");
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
            Log("22.Open the book “Genesis”");
            Log("23.Enter some text in the first verse.");
            Log("24.Right - click on the end of the first verse.");
            Log("25.Click insert footnote");
            Log("26.Verify that the footnote dialog box opens");
            Log("27.Add the text “\\wr text tag \\wr *” in between the “\ft  \f *”");
            Log("28.Click on the hamburger icon in the Paratext application.");
            Log("29.Click on ‘Send / Receive Projects’.");
            Log("30.Verify that the dialog box has the message “Paratext sent the entire project”.");
            Log("31.Close the dialog box by clicking the “Close” button.");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps:");
            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/. ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("7.Click \"Connect\" on the project “Project Alpha”.");
            ConnectProjectPage.NavigateToConnectToProject(m_User);

            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select the DBL resources or any project as the Source project.");
            Log("10.Verify that the \"Community Checking\" checkbox is checked.");
            Log("11.Click on the “Connect” button.");
            Log("12.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("13.Click on the “Edit and Review” from the navigation drawer.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);

            Log("14.Select the book “Genesis” from the project drop - down list");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Mark"));

            m_User.ClicksOn(TranslatePage.ChapterSelector);
            m_User.ClicksOn(TranslatePage.SelectChapter(2));

            Log("15.Verify that the warning message indicates that “This chapter cannot be edited because the formatting is invalid.Please fix the formatting in Paratext. “");
            m_User.WaitsForVisible(TranslatePage.AppNotice);
            string appNotice = m_User.GetsTextOf(TranslatePage.AppNotice);
            Assert.That(appNotice.Contains("This chapter cannot be edited"), "Notice should contain proper text");

            Log("Clean - up Steps:");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK335_UnsupportedUSFM has completed!");
        }



        /// <dokimiondate>1/1/01</dokimiondate>
        [Test]
        [Category("Drafting")]
        public void UseCase_001()
        {
            Log("In UseCase_001...");

            const string targetName = "Ayta Abellen for SF Testing";
            const string sourceAName = "Tagalog";

            Log("Setup Steps:");
            Log("We will use a pre-configured Paratext project that is already on the Paratext server:");

            Log("Action Steps:");
            Log("1.Launch the Chrome browser.");
            Log("2.Navigate to the https://qa.scriptureforge.org/");
            Log("3.Click the Login button on the “landing” page.");
            Log("4.Click the “Log In With Paratext” button.");
            Log("5.Enter the project admin credentials.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("Delete our projects so we start clean");
            m_Task.DeleteCurrentProject(targetName);
            m_Task.DeleteCurrentProject(sourceAName);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login");
            m_User.WaitsFor(() => m_User.CurrentUrl.EndsWith(ProjectsPage.UrlSuffix));

            Log("7.Click on the connect button on the “Ayta Abellen” project");
            //Wait for "Connect" button to show
            m_User.WaitsForVisible(ProjectsPage.ConnectOtherProjectButtonByName(targetName));
            //Click the "Connect" button
            m_User.ClicksOn(ProjectsPage.ConnectOtherProjectButtonByName(targetName));

            Log("8.Verify the navigation takes to the to the “Connect - Project” page");
            m_User.WaitsForUrl(ConnectProjectPage.UrlSuffix);

            Log("9.Verify the Project Settings section is displayed");
            m_User.WaitsFor(() => m_User.GetsTextOf(ConnectProjectPage.ProjectSettingsHeader) == "Project Settings");

            Log("10.Verify the Source text field is displayed");
            m_User.WaitsForVisible(ConnectProjectPage.SourceTextInput);

            Log("11.Select the “Tagalog” DBL project in the dropdown list box");
            m_User.SetsTextOfTo(ConnectProjectPage.SourceTextInput, sourceAName);
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.ClicksOn(ConnectProjectPage.SourceTextSelector(1));
            Thread.Sleep(TimeSpan.FromSeconds(1));

            Log("12.Check the Community Checking check box");
            string checkboxClass = m_User.GetsAttributeOf(ConnectProjectPage.CommunityCheckingCheckbox, "class");
            if (false == checkboxClass.Contains("checkbox-checked"))
            {
                m_User.ClicksOn(ConnectProjectPage.CommunityCheckingCheckbox);
            }

            Log("13.Click on the Connect button");
            m_User.ClicksOn(ConnectProjectPage.ConnectProjectButton);

            Log("14.Verify that the page redirected to the “Ayta Abellen” project page");
            LocatorTextContentOptions textOptions = new() { Timeout = 10 * 60 * 1000 }; // 10 minutes in milliseconds
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectName, null, textOptions).Contains(targetName));
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("15.Navigate to the settings page");
            m_User.ClicksOn(PageCommon.Settings);

            Log("16.Verify the translation suggestions checkbox is displayed as unchecked");
            m_User.WaitsForVisible(SettingsPage.TranslationSuggestionsCheckbox);
            checkboxClass = m_User.GetsAttributeOf(SettingsPage.TranslationSuggestionsCheckbox, "class");
            Assert.That(checkboxClass.Contains("checkbox-checked"), Is.False);

            Log("17.Check the Translate Suggestion field checkbox");
            m_User.ClicksOn(SettingsPage.TranslationSuggestionsCheckbox);

            string? servalConfig = "";
            try
            {
                servalConfig = Settings["ServalOptions"];
            }
            catch
            {
                // Ignore error if options aren't specified
            }
            
            if (false == string.IsNullOrEmpty(servalConfig))
            {
                m_User.SetsTextOfTo(SettingsPage.ServalConfiguration, servalConfig);
            }

            Log("18.Navigate to the Generate draft page");
            m_User.ClicksOn(PageCommon.TranslateGenerateDraft);

            Log("19.Verify that the \"Sign up for drafting\" button appeared");
            m_User.WaitsForVisible(DraftGenerationPage.SignUpForDraftingButton);
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("20.Click on the “Serval Administration” dropdown.");
            m_User.ClicksOn(DraftGenerationPage.ServalAdministrationToggle);
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("21.Verify that the “Pre - Translation Drafting Enabled” checkbox is not checked.");
            checkboxClass = m_User.GetsAttributeOf(DraftGenerationPage.PreTranslationDraftingEnabledCheckbox, "class");
            Assert.That(checkboxClass.Contains("checkbox-checked"), Is.False);

            Log("22.Click the “Pre - Translation Drafting Enabled” checkbox so it is now checked.");
            m_User.ClicksOn(DraftGenerationPage.PreTranslationDraftingEnabledCheckbox);
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("23.Verify that the Generate draft button appeared after the approval");
            LocatorWaitForOptions options = new LocatorWaitForOptions { Timeout = 10 * 60 * 1000 };     // 10 minutes in milliseconds.
            m_User.WaitsForVisible(DraftGenerationPage.GenerateDraftButton, null, options);
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("24.Click on the Generate draft button");
            m_User.ClicksOn(DraftGenerationPage.GenerateDraftButton);
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("27.Click the 'Next' button");
            m_User.ClicksOn(DraftGenerationPage.NextButton);

            Log("28.Verify that all books in the “Ayta Abellen” project appeared");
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

            Log("29.Verify that “Back” and “Next” buttons are appeared");
            m_User.WaitsForVisible(DraftGenerationPage.BackButton);
            m_User.WaitsForVisible(DraftGenerationPage.NextButton);

            Log("30.Select the GEN book from drafting section to translate");
            m_User.ClicksOn(DraftGenerationPage.BookButton("Genesis"));

            Log("31.Click on the “Next” button");
            m_User.ClicksOn(DraftGenerationPage.NextButton);

            Log("32.Verify that the page redirected to the training page");
            m_User.WaitsFor(() => m_User.GetsTextOf(DraftGenerationPage.PageTitle).Contains("Select books to train on"));

            Log("33.Verify that only NT books appeared not GEN book");
            foreach (string book in newTestament)
            {
                m_User.WaitsForVisible(DraftGenerationPage.BookButton(book));
            }
            // Genesis now shows up, but is "0% Translated" so don't check:
            //Assert.That(m_User.AsksIsVisible(DraftGenerationPage.BookButton("Genesis")), Is.False, "Genesis should not be visible");

            Log("34.Select NT books for training");
            m_User.ClicksOn(DraftGenerationPage.NewTestamentTrainingCheckBox);

            Log("35.Click on the “Next” button");
            m_User.ClicksOn(DraftGenerationPage.NextButton);

            Log("36.Verify that the page redirected to the summary page");
            m_User.WaitsFor(() => m_User.GetsTextOf(DraftGenerationPage.PageTitle).Contains("Summary"));

            Log("37.Click on the “Generate draft” button");
            m_User.ClicksOn(DraftGenerationPage.GenerateDraftButton);

            Log("38.Verify that the spin wheel loading with a Cancel button");
            m_User.WaitsForVisible(DraftGenerationPage.SpinningWheels);
            m_User.WaitsForVisible(DraftGenerationPage.CancelButton);

            Log("39.Wait until the draft completed");
            options.Timeout = 24 * 60 * 60 * 1000; // 24 hours in milliseconds
            m_User.WaitsForVisible(DraftGenerationPage.DraftReady, null, options);
            m_User.WaitsFor(() => m_User.GetsTextOf(DraftGenerationPage.DraftReady).Contains("draft is ready"));

            Log("40.Verify that the draft is generated Successfully for GEN book");
            m_User.WaitsForVisible(DraftGenerationPage.ShowFirstBook);
            m_User.WaitsFor(() => m_User.GetsTextOf(DraftGenerationPage.ShowFirstBook).Contains("Genesis"));
            m_User.ClicksOn(DraftGenerationPage.ShowFirstBook);
            m_User.WaitsForUrl("/translate/GEN/1?draft-active=true");

            Log("Cleanup Steps:");
            // Done in Teardown

            Log("UseCase_001 has completed!");
        }


        /// <dokimiondate>1/1/01</dokimiondate>
        [Test]
        [Category("Drafting")]
        public void UseCase_002()
        {
            Log("In UseCase_002...");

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

            const string targetName = "Use Case 2 Target C";
            const string sourceAName = "Use Case 2 Source A";
            const string sourceBName = "Use Case 2 Source B";

            Log("Setup Steps:");
            Log("We will use a pre-configured Paratext project that is already on the Paratext server:");
            Log("Delete our projects so we start clean");
            m_Task.DeleteCurrentProject(targetName);
            m_Task.DeleteCurrentProject(sourceAName);
            //m_Task.DeleteCurrentProject(sourceBName);

            Log("Action Steps:");
            Log("1.Launch the Chrome browser.");
            Log("2.Navigate to the https://qa.scriptureforge.org/");
            Log("3.Click the Login button on the “landing” page.");
            Log("4.Click the “Log In With Paratext” button.");
            Log("5.Enter the project admin credentials.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login");
            m_User.WaitsFor(() => m_User.CurrentUrl.EndsWith(ProjectsPage.UrlSuffix));

            Log("7.Click on the connect button on the “Use Case 2 Target C” project");
            //Wait for "Connect" button to show
            LocatorWaitForOptions waitOptions = new() { Timeout = 5 * 60 * 1000 };  // 5 minutes in milliseconds
            m_User.WaitsForVisible(ProjectsPage.ConnectOtherProjectButtonByName(targetName), null, waitOptions);
            //Click the "Connect" button
            m_User.ClicksOn(ProjectsPage.ConnectOtherProjectButtonByName(targetName));

            Log("8.Verify the navigation takes to the to the “Connect - Project” page");
            m_User.WaitsForUrl(ConnectProjectPage.UrlSuffix);

            Log("9.Verify the Project Settings section is displayed");
            m_User.WaitsFor(() => m_User.GetsTextOf(ConnectProjectPage.ProjectSettingsHeader) == "Project Settings");

            Log("10.Verify the Source text field is displayed");
            m_User.WaitsForVisible(ConnectProjectPage.SourceTextInput);

            Log("11.Select the “Use Case 2 Source A” DBL project in the dropdown list box");
            m_User.SetsTextOfTo(ConnectProjectPage.SourceTextInput, sourceAName);
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.ClicksOn(ConnectProjectPage.SourceTextSelector(1));
            Thread.Sleep(TimeSpan.FromSeconds(1));

            Log("12.Check the Community Checking check box");
            string checkboxClass = m_User.GetsAttributeOf(ConnectProjectPage.CommunityCheckingCheckbox, "class");
            if (false == checkboxClass.Contains("checkbox-checked"))
            {
                m_User.ClicksOn(ConnectProjectPage.CommunityCheckingCheckbox);
            }

            Log("13.Click on the Connect button");
            m_User.ClicksOn(ConnectProjectPage.ConnectProjectButton);

            Log("14.Verify that the page redirected to the “Use Case 2 Target C” project page");
            LocatorTextContentOptions textOptions = new() { Timeout = 10 * 60 * 1000 }; // 10 minutes in milliseconds
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectName, null, textOptions).Contains(targetName));
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("15.Navigate to the settings page");
            m_User.ClicksOn(PageCommon.Settings);

            //Log("16.Verify the translation suggestions checkbox is displayed as unchecked");
            //m_User.WaitsForVisible(SettingsPage.TranslationSuggestionsCheckbox);
            //checkboxClass = m_User.GetsAttributeOf(SettingsPage.TranslationSuggestionsCheckbox, "class");
            //Assert.That(checkboxClass.Contains("checkbox-checked"), Is.False);

            //Log("17.Check the Translate Suggestion field checkbox");
            //m_User.ClicksOn(SettingsPage.TranslationSuggestionsCheckbox);

            //Log("18.Scroll down and verify that “Translation draft generation” section appeared");
            //m_User.WaitsForVisible(SettingsPage.AdditionalSourceTrainingCheckbox);

            //Log("19.Enable the “Use a different source for training”");
            //m_User.ClicksOn(SettingsPage.AdditionalSourceTrainingCheckbox);
            //m_User.WaitsForVisible(SettingsPage.AdditionalTrainingSourceEnabledTick);

            //Log("20.Verify that a dropdown box appeared with the list of projects");
            //m_User.WaitsForVisible(SettingsPage.AdditionalTrainingSourceText);

            //Log("21.Select the “Use Case 2 Source B” project as a alternate drafting source text");
            //m_User.ClicksOn(SettingsPage.AdditionalTrainingSourceText);
            //Thread.Sleep(TimeSpan.FromSeconds(1));
            //m_User.ClicksOn(SettingsPage.SelectProject("UC2SB"));

            //Log("22.Verify a green tick appeared after selecting the project");
            //m_User.WaitsForVisible(SettingsPage.AdditionalTrainingSourceTick);

            string? servalConfig = "";
            try
            {
                servalConfig = Settings["ServalOptions"];
            }
            catch
            {
                // Ignore error if options aren't specified
            }

            if (false == string.IsNullOrEmpty(servalConfig))
            {
                m_User.SetsTextOfTo(SettingsPage.ServalConfiguration, servalConfig);
            }

            Log("23.Navigate to the “Sync with Paratext” page");
            m_User.ClicksOn(PageCommon.Synchronize);
            m_User.WaitsForUrl(SynchronizePage.UrlSuffix);

            // Sometimes the sync button appears and sometimes it doesn't
            Log("   See if the Sync button appeared.");
            Thread.Sleep(TimeSpan.FromSeconds(5));
            if (m_User.AsksIsVisible(SynchronizePage.SynchronizeButton))
            {
                Log("   The Sync button appeared, so we will click it.");
                m_User.ClicksOn(SynchronizePage.SynchronizeButton);
            }

            Log("24.Verify a snackbar appeared with a message “Successfully synchronized Use Case 2 Target C with Paratext.” upon successful synchronization");
            LocatorWaitForOptions options = new LocatorWaitForOptions { Timeout = 10 * 60 * 1000 };     // 10 minutes in milliseconds.
            m_User.WaitsForVisible(SynchronizePage.SynchronizeSuccessMessage, null, options);

            Log("   Wait for message to go away");
            m_User.WaitsFor(() => false == m_User.AsksIsVisible(SynchronizePage.SynchronizeSuccessMessage));

            Log("25.Navigate to the Generate draft page");
            m_User.ClicksOn(PageCommon.TranslateGenerateDraft);

            Log("26.Verify that the \"Sign up for drafting\" button appeared");
            m_User.WaitsForVisible(DraftGenerationPage.SignUpForDraftingButton);

            Log("27.Click on the “Serval Administration” dropdown.");
            m_User.ClicksOn(DraftGenerationPage.ServalAdministrationToggle);

            Log("28.Verify that the “Pre - Translation Drafting Enabled” checkbox is not checked.");
            checkboxClass = m_User.GetsAttributeOf(DraftGenerationPage.PreTranslationDraftingEnabledCheckbox, "class");
            Assert.That(checkboxClass.Contains("checkbox-checked"), Is.False);

            Log("29.Click the “Pre - Translation Drafting Enabled” checkbox so it is now checked.");
            m_User.ClicksOn(DraftGenerationPage.PreTranslationDraftingEnabledCheckbox);

            Log("30.Verify that the Generate draft button appeared");
            options.Timeout = 5 * 60 * 1000;
            m_User.WaitsForVisible(DraftGenerationPage.GenerateDraftButton, null, options);
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("30.Verify that the Configure Sources button appeared");
            m_User.WaitsForVisible(DraftGenerationPage.ConfigureSourcesButton);

            Log("31.Click on the Configure Sources button");
            m_User.ClicksOn(DraftGenerationPage.ConfigureSourcesButton);

            Log("30.Verify that the Ref Projects dropdown appeared");
            m_User.WaitsForVisible(DraftGenerationPage.RefProjectsDropdown);

            Log("31.Click on the Ref Projects dropdown button");
            m_User.ClicksOn(DraftGenerationPage.RefProjectsDropdown);

            Log("30.Verify that the Add Ref Projects button appeared");
            m_User.WaitsForVisible(DraftGenerationPage.AddRefButton);

            Log("31.Click on the Add Ref Projects button");
            m_User.ClicksOn(DraftGenerationPage.AddRefButton);

            Log("31.Click on the Add Ref Projects input");
            m_User.ClicksOn(DraftGenerationPage.AddRefInput);

            Log("21.Select the “Use Case 2 Source B” project as an additional training source text");
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.ClicksOn(DraftGenerationPage.SelectProject("UC2SB"));

            Log("31.Click on the 'Language codes are correct' checkbox");
            m_User.ClicksOn(DraftGenerationPage.LanguageCodesAreCorrectCheckbox);

            Log("31.Click on the 'Save & sync' button");
            m_User.ClicksOn(DraftGenerationPage.SaveAndSyncButton);

            Log("30.Wait for the 'Close' button to appear");
            m_User.WaitsForVisible(DraftGenerationPage.CloseButton, null, options);

            Log("31.Click on the 'Close' button");
            m_User.ClicksOn(DraftGenerationPage.CloseButton);

            Log("30.Wait for the 'Generate Draft' button to reappear");
            m_User.WaitsForVisible(DraftGenerationPage.GenerateDraftButton);

            Log("31.Click on the Generate draft button");
            m_User.ClicksOn(DraftGenerationPage.GenerateDraftButton);

            Log("39.Verify that the page redirected to the Review Draft page");
            m_User.WaitsFor(() => m_User.GetsTextOf(DraftGenerationPage.PageTitle).Contains("Review draft setup"));

            Log("34.Click the 'Next' button");
            m_User.ClicksOn(DraftGenerationPage.NextButton);

            Log("35.Verify that all books in the “Use Case 2 Target C” project appeared");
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

            Log("36.Verify that “Back” and “Next” buttons are appeared");
            m_User.WaitsForVisible(DraftGenerationPage.BackButton);
            m_User.WaitsForVisible(DraftGenerationPage.NextButton);

            Log("37.Select the GEN book from drafting section to translate");
            m_User.ClicksOn(DraftGenerationPage.BookButton("Genesis"));

            Log("38.Click on the “Next” button");
            m_User.ClicksOn(DraftGenerationPage.NextButton);

            Log("39.Verify that the page redirected to the training page");
            m_User.WaitsFor(() => m_User.GetsTextOf(DraftGenerationPage.PageTitle).Contains("Select books to train on"));

            Log("40.Verify that only NT books appeared not GEN book");
            foreach (string book in newTestament)
            {
                m_User.WaitsForVisible(DraftGenerationPage.BookButton(book));
            }
            Assert.That(m_User.AsksIsVisible(DraftGenerationPage.BookButton("Genesis")), Is.False, "Genesis should not be visible");

            Log("41.Select NT books for training");
            m_User.ClicksOn(DraftGenerationPage.NewTestamentTrainingCheckBox);

            Log("42.Click on the “Next” button");
            m_User.ClicksOn(DraftGenerationPage.NextButton);

            Log("43.Verify that the page redirected to the summary page");
            m_User.WaitsFor(() => m_User.GetsTextOf(DraftGenerationPage.PageTitle).Contains("Summary"));

            Log("44.Click on the “Generate draft” button");
            m_User.ClicksOn(DraftGenerationPage.GenerateDraftButton);

            Log("45.Verify that the spin wheel loading with a Cancel button");
            m_User.WaitsForVisible(DraftGenerationPage.SpinningWheels);
            m_User.WaitsForVisible(DraftGenerationPage.CancelButton);

            Log("46.Wait until the draft completed");
            options.Timeout = 24 * 60 * 60 * 1000; // 24 hours in milliseconds
            m_User.WaitsForVisible(DraftGenerationPage.DraftReady, null, options);
            m_User.WaitsFor(() => m_User.GetsTextOf(DraftGenerationPage.DraftReady).Contains("draft is ready"));

            Log("47.Verify that the draft is generated Successfully for Genesis book");
            m_User.WaitsForVisible(DraftGenerationPage.ShowFirstBook);
            m_User.WaitsFor(() => m_User.GetsTextOf(DraftGenerationPage.ShowFirstBook).Contains("Genesis"));
            m_User.ClicksOn(DraftGenerationPage.ShowFirstBook);
            m_User.WaitsForUrl("/translate/GEN/1?draft-active=true");

            Log("Cleanup Steps:");
            // Don't delete the projects so we can do post analysis.

            Log("UseCase_002 has completed!");
        }


        /// <dokimiondate>1/1/01</dokimiondate>
        [Test]
        [Category("Drafting")]
        public void UseCase_003()
        {
            Log("In UseCase_003...");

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

            const string targetName = "Use Case 3 Target C";
            const string sourceAName = "Use Case 3 Source A";
            const string sourceBName = "Use Case 3 Source B";

            Log("Setup Steps:");
            Log("We will use a pre-configured Paratext project that is already on the Paratext server:");
            Log("Delete our projects so we start clean");
            m_Task.DeleteCurrentProject(targetName);
            m_Task.DeleteCurrentProject(sourceAName);
            m_Task.DeleteCurrentProject(sourceBName);

            Log("Action Steps:");
            Log("1.Launch the Chrome browser.");
            Log("2.Navigate to the https://qa.scriptureforge.org/");
            Log("3.Click the Login button on the “landing” page.");
            Log("4.Click the “Log In With Paratext” button.");
            Log("5.Enter the project admin credentials.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login");
            m_User.WaitsFor(() => m_User.CurrentUrl.EndsWith(ProjectsPage.UrlSuffix));

            Log("7.Click on the connect button on the “Use Case 3 Target C” project");
            //Wait for "Connect" button to show
            LocatorWaitForOptions waitOptions = new() { Timeout = 5 * 60 * 1000 };  // 5 minutes in milliseconds
            m_User.WaitsForVisible(ProjectsPage.ConnectOtherProjectButtonByName(targetName), null, waitOptions);
            //Click the "Connect" button
            m_User.ClicksOn(ProjectsPage.ConnectOtherProjectButtonByName(targetName));

            Log("8.Verify the navigation takes to the to the “Connect - Project” page");
            m_User.WaitsForUrl(ConnectProjectPage.UrlSuffix);

            Log("9.Verify the Project Settings section is displayed");
            m_User.WaitsFor(() => m_User.GetsTextOf(ConnectProjectPage.ProjectSettingsHeader) == "Project Settings");

            Log("10.Verify the Source text field is displayed");
            m_User.WaitsForVisible(ConnectProjectPage.SourceTextInput);

            Log("11.Select the “Use Case 3 Source A” DBL project in the dropdown list box");
            m_User.SetsTextOfTo(ConnectProjectPage.SourceTextInput, sourceAName);
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.ClicksOn(ConnectProjectPage.SourceTextSelector(1));
            Thread.Sleep(TimeSpan.FromSeconds(1));

            Log("12.Check the Community Checking check box");
            string checkboxClass = m_User.GetsAttributeOf(ConnectProjectPage.CommunityCheckingCheckbox, "class");
            if (false == checkboxClass.Contains("checkbox-checked"))
            {
                m_User.ClicksOn(ConnectProjectPage.CommunityCheckingCheckbox);
            }

            Log("13.Click on the Connect button");
            m_User.ClicksOn(ConnectProjectPage.ConnectProjectButton);

            Log("14.Verify that the page redirected to the “Use Case 3 Target C” project page");
            LocatorTextContentOptions textOptions = new() { Timeout = 10 * 60 * 1000 }; // 10 minutes in milliseconds
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectName, null, textOptions).Contains(targetName));
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("15.Navigate to the settings page");
            m_User.ClicksOn(PageCommon.Settings);

            //Log("16.Verify the translation suggestions checkbox is displayed as unchecked");
            //m_User.WaitsForVisible(SettingsPage.TranslationSuggestionsCheckbox);
            //checkboxClass = m_User.GetsAttributeOf(SettingsPage.TranslationSuggestionsCheckbox, "class");
            //Assert.That(checkboxClass.Contains("checkbox-checked"), Is.False);

            //Log("17.Check the Translate Suggestion field checkbox");
            //m_User.ClicksOn(SettingsPage.TranslationSuggestionsCheckbox);

            //Log("18.Scroll down and verify that “Translation draft generation” section appeared");
            //m_User.WaitsForVisible(SettingsPage.AdditionalSourceTrainingCheckbox);

            //Log("19.Enable the “Use an additional source for training”");
            //m_User.ClicksOn(SettingsPage.AdditionalSourceTrainingCheckbox);
            //m_User.WaitsForVisible(SettingsPage.AdditionalTrainingSourceEnabledTick);

            //Log("20.Verify that a dropdown box appeared with the list of projects");
            //m_User.WaitsForVisible(SettingsPage.AdditionalTrainingSourceText);

            //Log("21.Select the “Use Case 3 Source B” project as an additional training source text");
            //m_User.ClicksOn(SettingsPage.AdditionalTrainingSourceText);
            //Thread.Sleep(TimeSpan.FromSeconds(1));
            //m_User.ClicksOn(SettingsPage.SelectProject(sourceBName));

            //Log("22.Verify a green tick appeared after selecting the project");
            //m_User.WaitsForVisible(SettingsPage.AdditionalTrainingSourceTick);

            string? servalConfig = "";
            try
            {
                servalConfig = Settings["ServalOptions"];
            }
            catch
            {
                // Ignore error if options aren't specified
            }

            if (false == string.IsNullOrEmpty(servalConfig))
            {
                m_User.SetsTextOfTo(SettingsPage.ServalConfiguration, servalConfig);
            }

            Log("23.Navigate to the “Sync with Paratext” page");
            m_User.ClicksOn(PageCommon.Synchronize);
            m_User.WaitsForUrl(SynchronizePage.UrlSuffix);

            // Sometimes the sync button appears and sometimes it doesn't
            Log("   See if the Sync button appeared.");
            Thread.Sleep(TimeSpan.FromSeconds(5));
            if (m_User.AsksIsVisible(SynchronizePage.SynchronizeButton))
            {
                Log("   The Sync button appeared, so we will click it.");
                m_User.ClicksOn(SynchronizePage.SynchronizeButton);
            }

            Log("24.Verify a snackbar appeared with a message “Successfully synchronized FrenchTarget with Paratext.” upon successful synchronization");
            LocatorWaitForOptions options = new LocatorWaitForOptions { Timeout = 10 * 60 * 1000 };     // 10 minutes in milliseconds.
            m_User.WaitsForVisible(SynchronizePage.SynchronizeSuccessMessage, null, options);

            Log("   Wait for message to go away");
            m_User.WaitsFor(() => false == m_User.AsksIsVisible(SynchronizePage.SynchronizeSuccessMessage));

            Log("25.Navigate to the Generate draft page");
            m_User.ClicksOn(PageCommon.TranslateGenerateDraft);

            Log("26.Verify that the \"Sign up for drafting\" button appeared");
            m_User.WaitsForVisible(DraftGenerationPage.SignUpForDraftingButton);

            Log("27.Click on the “Serval Administration” dropdown.");
            m_User.ClicksOn(DraftGenerationPage.ServalAdministrationToggle);

            Log("28.Verify that the “Pre - Translation Drafting Enabled” checkbox is not checked.");
            checkboxClass = m_User.GetsAttributeOf(DraftGenerationPage.PreTranslationDraftingEnabledCheckbox, "class");
            Assert.That(checkboxClass.Contains("checkbox-checked"), Is.False);

            Log("29.Click the “Pre - Translation Drafting Enabled” checkbox so it is now checked.");
            m_User.ClicksOn(DraftGenerationPage.PreTranslationDraftingEnabledCheckbox);

            Log("30.Verify that the Generate draft button appeared");
            options.Timeout = 5 * 60 * 1000;
            m_User.WaitsForVisible(DraftGenerationPage.GenerateDraftButton, null, options);
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("30.Verify that the Configure Sources button appeared");
            m_User.WaitsForVisible(DraftGenerationPage.ConfigureSourcesButton);

            Log("31.Click on the Configure Sources button");
            m_User.ClicksOn(DraftGenerationPage.ConfigureSourcesButton);

            Log("30.Verify that the Ref Projects dropdown appeared");
            m_User.WaitsForVisible(DraftGenerationPage.RefProjectsDropdown);

            Log("31.Click on the Ref Projects dropdown button");
            m_User.ClicksOn(DraftGenerationPage.RefProjectsDropdown);

            Log("30.Verify that the Add Ref Projects button appeared");
            m_User.WaitsForVisible(DraftGenerationPage.AddRefButton);

            Log("31.Click on the Add Ref Projects button");
            m_User.ClicksOn(DraftGenerationPage.AddRefButton);

            Log("31.Click on the Add Ref Projects input");
            m_User.ClicksOn(DraftGenerationPage.AddRefInput);

            Log("21.Select the “Use Case 3 Source B” project as an additional training source text");
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.ClicksOn(DraftGenerationPage.SelectProject(sourceBName));

            Log("31.Click on the 'Language codes are correct' checkbox");
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.ClicksOn(DraftGenerationPage.LanguageCodesAreCorrectCheckbox);

            Log("31.Click on the 'Save & sync' button");
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.ClicksOn(DraftGenerationPage.SaveAndSyncButton);

            Log("30.Wait for the 'Close' button to appear");
            m_User.WaitsForVisible(DraftGenerationPage.CloseButton, null, options);
            Thread.Sleep(TimeSpan.FromSeconds(10));

            Log("31.Click on the 'Close' button");
            Log("30.Wait for the 'Generate Draft' button to reappear");
            // For some reason, we may need to click many times:
            DateTime timeout = DateTime.Now + TimeSpan.FromMinutes(5);
            while (DateTime.Now < timeout)
            {
                Thread.Sleep(TimeSpan.FromSeconds(1));
                m_User.ClicksOn(DraftGenerationPage.CloseButton);
                Thread.Sleep(TimeSpan.FromSeconds(1));
                if (m_User.AsksIsVisible(DraftGenerationPage.GenerateDraftButton))
                {
                    break;
                }
            }

            Assert.That(DateTime.Now, Is.LessThan(timeout), "We did not timeout waiting for dialog to close");

            Log("34.Click the 'Generate Draft' button");
            m_User.ClicksOn(DraftGenerationPage.GenerateDraftButton);

            Log("39.Verify that the page redirected to the Review Draft page");
            m_User.WaitsFor(() => m_User.GetsTextOf(DraftGenerationPage.PageTitle).Contains("Review draft setup"));

            Log("34.Click the 'Next' button");
            m_User.ClicksOn(DraftGenerationPage.NextButton);

            Log("35.Verify that all books in the “Use Case 3 Target C” project appeared");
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

            m_User.WaitsForVisible(DraftGenerationPage.BookButton("Psalms"));
            foreach (string book in newTestament)
            {
                m_User.WaitsForVisible(DraftGenerationPage.BookButton(book));
            }

            Log("36.Verify that “Back” and “Next” buttons are appeared");
            m_User.WaitsForVisible(DraftGenerationPage.BackButton);
            m_User.WaitsForVisible(DraftGenerationPage.NextButton);

            Log("37.Select the PSA book from drafting section to translate");
            m_User.ClicksOn(DraftGenerationPage.BookButton("Psalms"));

            Log("38.Click on the “Next” button");
            m_User.ClicksOn(DraftGenerationPage.NextButton);

            Log("39.Verify that the page redirected to the training page");
            m_User.WaitsFor(() => m_User.GetsTextOf(DraftGenerationPage.PageTitle).Contains("Select books to train on"));

            Log("40.Verify that NT books and GEN appeared, but not PSA");
            foreach (string book in newTestament)
            {
                m_User.WaitsForVisible(DraftGenerationPage.BookButton(book));
            }
            Assert.That(m_User.AsksIsVisible(DraftGenerationPage.BookButton("Genesis")), Is.True, "Genesis should be visible");
            Assert.That(m_User.AsksIsVisible(DraftGenerationPage.BookButton("Psalms")), Is.False, "Psalms should not be visible");

            Log("41.Select NT books and Genesis for training");
            m_User.ClicksOn(DraftGenerationPage.NewTestamentTrainingCheckBox);
            m_User.ClicksOn(DraftGenerationPage.BookButton("Genesis"));

            Log("42.Click on the “Next” button");
            m_User.ClicksOn(DraftGenerationPage.NextButton);

            Log("43.Verify that the page redirected to the summary page");
            m_User.WaitsFor(() => m_User.GetsTextOf(DraftGenerationPage.PageTitle).Contains("Summary"));

            Log("44.Click on the “Generate draft” button");
            m_User.ClicksOn(DraftGenerationPage.GenerateDraftButton);

            Log("45.Verify that the spin wheel loading with a Cancel button");
            m_User.WaitsForVisible(DraftGenerationPage.SpinningWheels);
            m_User.WaitsForVisible(DraftGenerationPage.CancelButton);

            Log("46.Wait until the draft completed");
            options.Timeout = 24 * 60 * 60 * 1000; // 24 hours in milliseconds
            m_User.WaitsForVisible(DraftGenerationPage.DraftReady, null, options);
            m_User.WaitsFor(() => m_User.GetsTextOf(DraftGenerationPage.DraftReady).Contains("draft is ready"));

            Log("47.Verify that the draft is generated Successfully for PSA book");
            m_User.WaitsForVisible(DraftGenerationPage.ShowFirstBook);
            m_User.WaitsFor(() => m_User.GetsTextOf(DraftGenerationPage.ShowFirstBook).Contains("Psalms"));
            m_User.ClicksOn(DraftGenerationPage.ShowFirstBook);
            m_User.WaitsForUrl("/translate/PSA/1?draft-active=true");

            Log("Cleanup Steps:");
            // Don't delete the projects so we can do post analysis.

            Log("UseCase_003 has completed!");
        }


        // These are placeholders for tests I cannot or will not do for various reasons.
        // They have dates so I can determine if the test case in Dokimion has changed so I can check 
        // if the change allows me to automate the test.

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK001_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK002_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK004_DummyTestcase() { }

        /// <dokimiondate>12/1/24</dokimiondate>
        public void DOK005_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK006_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK007_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK008_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK009_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK010_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK011_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK012_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK013_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK014_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK015_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK016_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK017_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK018_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK019_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK020_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK021_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK022_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK023_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK024_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK025_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK026_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK027_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK028_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK032_DummyTestcase() { }

        /// <dokimiondate>4/25/25</dokimiondate>
        public void DOK033_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK034_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK035_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK037_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK039_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK040_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK041_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK042_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK043_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK046_DummyTestcase() { }

        /// <dokimiondate>12/1/24</dokimiondate>
        public void DOK047_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK048_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK050_DummyTestcase() { }

        /// <dokimiondate>12/1/24</dokimiondate>
        public void DOK051_DummyTestcase() { }

        /// <dokimiondate>12/1/24</dokimiondate>
        public void DOK053_DummyTestcase() { }

        /// <dokimiondate>12/1/24</dokimiondate>
        public void DOK056_DummyTestcase() { }

        /// <dokimiondate>12/1/24</dokimiondate>
        public void DOK058_DummyTestcase() { }






        /// <dokimiondate>1/1/01</dokimiondate>
        //[Test]
        [Category("Old")]
        public void DOKxxx_FailingTest()
        {
            // Was TestLodge TCxxx
            // Was not in TestLodge
            Log("In DOKxxx_FailingTest...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Assert.Fail("This test is designed to fail to make sure failures are properly reported");
            Assert.Fail("This test is incomplete");

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOKxxx_FailingTest has completed!");
        }


    }
}
