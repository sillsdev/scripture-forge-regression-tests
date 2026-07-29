// #define PLAYWRIGHT_TRACING

using Microsoft.Playwright;
using Newtonsoft.Json;
using NUnit.Framework;
using NUnit.Framework.Internal;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using TextCopy;         // For ClipboardService

namespace SFTests
{
    public class SFTests
    {
        public static string UrlBase = "";
        public static string ProjectName = "";
        public static string ProjectGuid = "";
        public static Dictionary<string, string> Settings = new();

        // Our main browser"
        private BrowserTypeLaunchOptions BrowserOptions;
        private BrowserNewContextOptions ContextOptions;
        private IBrowser m_Browser;
        private IBrowserContext m_Context;

        // Our main "user":
        private IPage m_Page;
        private User m_User;
        private Task m_Task;

        // Second browser and user:
        private IBrowser? m_Browser2 = null;
        private IBrowserContext? m_Context2 = null;
        private IPage? m_Page2 = null;
        private User? m_User2 = null;
        private Task? m_Task2 = null;

        private const int DesktopWidth = 1500;
        private const int DesktopHeight = 700;
        private const int MobileWidth = 400;
        private const int MobileHeight = 600;


#if PLAYWRIGHT_TRACING
        private bool m_TracingActive;
#endif

        private bool m_SavedVersion;
        private string m_RootFolder;

        public string[] m_OldTestament =
        {
            "Genesis",
            "Exodus",
            "Leviticus",
            "Numbers",
            "Deuteronomy",
            "Joshua",
            "Judges",
            "Ruth",
            "1 Samuel",
            "2 Samuel",
            "1 Kings",
            "2 Kings",
            "1 Chronicles",
            "2 Chronicles",
            "Ezra",
            "Nehemiah",
            "Esther",
            "Job",
            "Psalms",
            "Proverbs",
            "Ecclesiastes",
            "Song of Songs",
            "Isaiah",
            "Jeremiah",
            "Lamentations",
            "Ezekiel",
            "Daniel",
            "Hosea",
            "Joel",
            "Amos",
            "Obadiah",
            "Jonah",
            "Micah",
            "Nahum",
            "Habakkuk",
            "Zephaniah",
            "Haggai",
            "Zechariah",
            "Malachi"
        };

        public string[] m_NewTestament =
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


        public SFTests()
        {
            // Get the name of the setup file based on which server we are testing
            // I couldn't get this to work in Linux
            //string? server = Environment.GetEnvironmentVariable("SERVER");
            string server = "Qa";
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
            string setupPath = Path.Combine(m_RootFolder, $"{server}TestSetup.json");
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

            Log("Start up Playwright");
            IPlaywright playwright = Playwright.CreateAsync().Result;

            Log("Launch browser");
            BrowserOptions = new BrowserTypeLaunchOptions
            {
                Headless = false,
                Channel = "chrome",
                Args = [
                    "--disable-features=DevToolsDebuggingRestrictions",
                    "--disable-gpu",
                    "--no-sandbox",
                    "--disable-dev-shm-usage",
                    "--disable-extensions"
                    ]
            };

            m_Browser = playwright.Chromium.LaunchAsync(BrowserOptions).Result;

            ContextOptions = new BrowserNewContextOptions();
            ContextOptions.Permissions = new[] { "clipboard-write", "clipboard-read" };
            ContextOptions.ViewportSize = new ViewportSize();
            ContextOptions.ViewportSize.Width = DesktopWidth;
            ContextOptions.ViewportSize.Height = DesktopHeight;
            m_Context = m_Browser.NewContextAsync(ContextOptions).Result;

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
            m_Task = new Task(m_User, m_Page);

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

            // We do all the work in SetupForEachTest()

            Log("Exiting OneTimeSetUp()");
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
#endif
            // If second browser wasn't closed, close it now
            if (m_Page2 != null)
            {
                m_Page2.CloseAsync().Wait();
                m_Page2 = null;
            }
            if (m_Context2 != null)
            {
                m_Context2.CloseAsync().Wait();
                m_Context2 = null;
            }
            if (m_Browser2 != null)
            {
                m_Browser2.CloseAsync().Wait();
                m_Browser2 = null;
            }
            m_User2 = null;
            m_Task2 = null;

            // Close the browser pages we've been using
            m_Page.CloseAsync().Wait();
            m_Context.CloseAsync().Wait();
            m_Browser.CloseAsync().Wait();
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
            m_Browser.CloseAsync().Wait();

            Log("Start up Playwright");
            IPlaywright playwright = Playwright.CreateAsync().Result;

            Log("Launch browser");
            m_Browser = playwright.Chromium.LaunchAsync(BrowserOptions).Result;
            m_Context = m_Browser.NewContextAsync(ContextOptions).Result;

            // Set up our user
            Log("Open Page");
            m_Page = m_Context.NewPageAsync().Result;
            m_User = new User(m_Page);
            m_Task = new Task(m_User, m_Page);
            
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

            // Log in so we can do the rest of the setup
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            // Set UI language to English, if it isn't already
            SetUiLanguageToEnglish();

            // Check if Scripture Forge wants us to update ourselves:
            if (m_User.AsksIsVisible(PageCommon.UpdateMessage))
            {
                Log("There is an update message; we will try to do the update.");
                m_User.ClicksOn(PageCommon.UpdateButton);
                m_User.WaitsFor(() => false == (m_User.AsksIsVisible(PageCommon.UpdateMessage)));
                Thread.Sleep(TimeSpan.FromSeconds(5));
            }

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
                string versionPath = Path.Combine(m_RootFolder, "Version.txt");
                Log($"VersionPath: {versionPath}");
                File.WriteAllText(versionPath, version);
                m_User.ClicksOn(PageCommon.MenuBackdrop);   // Close the menu by clicking outside it
                m_SavedVersion = true;
            }

            // Delete the current project if it isn't already deleted
            TryToDeleteCurrentProject();

            // Clear any console errors before we run the test case
            m_Page.ClearConsoleMessagesAsync().Wait();

            Log($"Exiting SetupForEachTest() for {TestContext.CurrentContext.Test.Name}");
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
        }

        [TearDown]
        public void TeardownAfterEachTest()
        {
            Log("In TeardownAfterEachTest()");
            Log("URL at end of test case: " + m_User.CurrentUrl);
            if (m_User2 != null)
            {
                Log("URL in second browser: " + m_User2.CurrentUrl);
            }

            // Make sure we are online in case a test failed while offline
            m_Context.SetOfflineAsync(false).Wait();

            // Restore viewport to desktop size in case it was changed.
            m_Page.SetViewportSizeAsync(DesktopWidth, DesktopHeight).Wait();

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

            CheckForConsoleError();

            if (TestContext.CurrentContext.Result.Outcome.Status == NUnit.Framework.Interfaces.TestStatus.Failed)
            {
                Log($"{TestContext.CurrentContext.Test.Name} failed so we will save a screenshot.");
                string filename = Path.GetRandomFileName();
                string folder = Path.Combine(@"..", "..", "..", "Screenshots");
                string path = Path.GetFileNameWithoutExtension(filename) + "_" + TestContext.CurrentContext.Test.Name + "_a.png";
                path = Path.Combine(folder, path);
                Log("Saving screenshot at " + path);
                var _ = m_Page.ScreenshotAsync(new()
                {
                    Path = path,
                    FullPage = true
                }).Result;
                if (m_Page2 != null)
                {
                    path = Path.GetFileNameWithoutExtension(filename) + "_" + TestContext.CurrentContext.Test.Name + "_b.png";
                    path = Path.Combine(folder, path);
                    Log("Saving second browser screenshot at " + path);
                    _ = m_Page2.ScreenshotAsync(new()
                    {
                        Path = path,
                        FullPage = true
                    }).Result;
                }
            }

            // If second browser wasn't closed, close it now
            if (m_Page2 != null)
            {
                m_Page2.CloseAsync().Wait();
                m_Page2 = null;
            }
            if (m_Context2 != null)
            {
                m_Context2.CloseAsync().Wait();
                m_Context2 = null;
            }
            if (m_Browser2 != null)
            {
                m_Browser2.CloseAsync().Wait();
                m_Browser2 = null;
            }
            m_User2 = null;
            m_Task2 = null;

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

            // Don't delete the current so project remains for others to look at it after test has completed.

            Log("Exiting TeardownAfterEachTest()");
        }

        private void CheckForConsoleError()
        {
            // Check for console error messages:
            var messages = m_Page.ConsoleMessagesAsync().Result;
            foreach (var message in messages)
            {
                if (message.Type == "error")
                {
                    if (false == message.Location.Contains("dev-sillsdev.auth0.com"))
                    {
                        //Assert.Fail($"Console error: {message.Text} for {message.Location}");
                    }
                }
            }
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
                    m_Task.LogsIn(Settings["AdminEmail"], adminName, Settings["AdminPassword"]);
                }

                // Delete the current project
                m_Task.DeleteCurrentProject();

            }
            else
            {
                Log("Nobody is logged in, so log in Admin to delete current project.");
                m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);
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
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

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


        /// <dokimiondate>3/11/26</dokimiondate>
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
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the 'My projects' page upon successful login.");
            Log("11.Click 'Connect' on the project 'Sample French'.");
            Log("12.Verify that the page is redirected to the 'Connect Paratext Project' page.");
            Log("13.Select the DBL resources or any project from the Source text(optional) dropdown list.");
            Log("1.Verify that the 'Enable Community Checking' checkbox is checked.");
            Log("15.Click the “Connect” button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("17.Click on the “Edit & review” section from the navigation menu");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("18.Select the book “Genesis” and Chapter 1 from the dropdown.");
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
            m_User.WaitsForVisible(SynchronizePage.SynchronizeSuccessMessage, waitSeconds:600);

            Log("   Wait for message to go away");
            m_User.WaitsFor(() => false == m_User.AsksIsVisible(SynchronizePage.SynchronizeSuccessMessage));

            Log("Clean-up Steps:");
            Log("Delete our text and re-sync");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);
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
            m_User.WaitsForVisible(SynchronizePage.SynchronizeSuccessMessage, waitSeconds:600);

            Log("   Wait for message to go away");
            m_User.WaitsFor(() => false == m_User.AsksIsVisible(SynchronizePage.SynchronizeSuccessMessage));

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK003_CancelSync has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK006_SyncWithConnectionFailure()
        {
            // Was TestLodge TC069
            Log("In DOK006_SyncWithConnectionFailure...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps");
            Log("1.    Open a web browser");
            Log("2.    Open the URL https://qa.scriptureforge.org/ ");
            Log("3.    Click on the \"Log in\" button.");
            Log("4.    Click \"Log in with Paratext\" on the login page.");
            Log("5.    Verify that the page redirected to the “Authorise Application” page");
            Log("6.    Enter valid Paratext email id and hit \"Enter\"");
            Log("7.    Verify that the page redirected to the “Google sign in” page");
            Log("8.    Click the Next button on the “Google sign in” page");
            Log("9.    Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click \"Connect\" on the project \"Project SIL\".");
            Log("12.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resources or any project as the Source project.");
            Log("14.Verify that the \"Community Checking\" checkbox is checked.");
            Log("15.Click on the “Connect” button");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("17.Click on the \"Edit & Review\" section from the navigation menu.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("18.Select the book “Genesis” and Chapter 1 from the dropdown.");
            m_User.ClicksOn(CheckingBookPage.BookDropdown);
            m_User.ClicksOn(CheckingBookPage.SelectBook("Matthew"));

            m_User.ClicksOn(CheckingBookPage.ChapterSelect);
            m_User.ClicksOn(CheckingBookPage.SelectChapter(1));

            Log("19.Enter a text on verse1 to verse 5");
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

            Log("21.Verify that the text content entered in the previous step is retained");
            string text = m_User.GetsTextOf(TranslatePage.TargetVerseText(1, 1));
            Assert.That(text, Is.EqualTo("This is my text."));
            text = m_User.GetsTextOf(TranslatePage.TargetVerseText(1, 2));
            Assert.That(text, Is.EqualTo("This is more text for verse two."));
            text = m_User.GetsTextOf(TranslatePage.TargetVerseText(1, 3));
            Assert.That(text, Is.EqualTo("This is my final text for verse three."));

            Log("22.Navigate to the \"Sync with Paratext\" page.");
            m_User.ClicksOn(PageCommon.Synchronize);
            m_User.WaitsForUrl(SynchronizePage.UrlSuffix);

            Log("23.Click the \"Sync with Paratext\" button.");
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.QuickClicks(SynchronizePage.SynchronizeButton);

            Log("24.Verify that the progress bar is loading");
            // We need to wait for the actual project synching, not just the initial steps
            m_User.WaitsFor(() =>
            {
                string headerText = m_User.GetsTextOf(SynchronizePage.ProgressDialogHeader);
                return headerText.Contains("Scripture Forge Test Project1");
            }, 300, "Wait for project name to show in progress");

            Log("25.Turn off the Internet connection when the progress bar is loading");
            m_Context.SetOfflineAsync(true).Wait();

            Log("26.Verify that the message \"Please connect to the internet to synchronize this project\" appeared.");
            m_User.WaitsForVisible(SynchronizePage.OfflineWarning);
            text = m_User.GetsTextOf(SynchronizePage.OfflineWarning);
            Assert.That(text, Contains.Substring("Please connect to the internet to synchronize this project"), "Warning message has correct text.");

            Log("27.Reconnect the internet connection.");
            m_Context.SetOfflineAsync(false).Wait();

            Log("28.Verify that the synchronization has completed successfully without any errors.");
            m_User.WaitsForVisible(SynchronizePage.SynchronizeSuccessMessage, waitSeconds: 600);

            Log("   Wait for message to go away");
            m_User.WaitsFor(() => false == m_User.AsksIsVisible(SynchronizePage.SynchronizeSuccessMessage));

            Log("   Clear text and resync for future test cases");
            Log("   Click on the \"Edit & Review\" section from the navigation menu.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            m_User.ClicksOn(TranslatePage.TargetVerseText(1, 1));
            Thread.Sleep(TimeSpan.FromSeconds(1));

            m_User.ClearTextOf(TranslatePage.TargetVerseText(1, 1));
            Thread.Sleep(TimeSpan.FromSeconds(2));

            m_User.ClearTextOf(TranslatePage.TargetVerseText(1, 2));
            Thread.Sleep(TimeSpan.FromSeconds(2));

            m_User.ClearTextOf(TranslatePage.TargetVerseText(1, 3));
            Thread.Sleep(TimeSpan.FromSeconds(2));

            // Click somewhere else to indicate we are done with verse 3:
            m_User.ClicksOn(TranslatePage.TargetVerseText(1, 4));

            Log("   Navigate to the \"Sync with Paratext\" page.");
            m_User.ClicksOn(PageCommon.Synchronize);
            m_User.WaitsForUrl(SynchronizePage.UrlSuffix);

            Log("   Click the \"Sync with Paratext\" button.");
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.QuickClicks(SynchronizePage.SynchronizeButton);

            Log("   Verify that the progress bar is loading");
            // We need to wait for the actual project synching, not just the initial steps
            m_User.WaitsFor(() =>
            {
                string headerText = m_User.GetsTextOf(SynchronizePage.ProgressDialogHeader);
                return headerText.Contains("Scripture Forge Test Project1");
            }, 300, "Wait for project name to show in progress");

            Log("   Verify that the synchronization has completed successfully without any errors.");
            m_User.WaitsForVisible(SynchronizePage.SynchronizeSuccessMessage, waitSeconds: 600);

            Log("   Wait for message to go away");
            m_User.WaitsFor(() => false == m_User.AsksIsVisible(SynchronizePage.SynchronizeSuccessMessage));


            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK006_SyncWithConnectionFailure has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK012_RedirectAfterOffline()
        {
            // Was TestLodge TC104
            Log("In DOK012_RedirectAfterOffline...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click the \"Connect\" button for the \"Scriptureforge QA\" project.");
            Log("12.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("14.Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("15.Click on the \"Connect\" button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("17.Navigate to the settings page.");
            m_User.ClicksOn(PageCommon.Settings);
            m_User.WaitsForUrl(SettingsPage.UrlSuffix);

            // If there is a progress bar, wait for it to go away before we go offline
            m_Task.WaitForProgressToFinish();

            Log("18.Turn off the internet connection.");
            m_Context.SetOfflineAsync(true).Wait();

            Log("19.Verify the offline message \"Project settings cannot be changed while offline.\" appears");
            m_User.WaitsForVisible(SynchronizePage.OfflineWarning);
            string text = m_User.GetsTextOf(SynchronizePage.OfflineWarning);
            Assert.That(text, Contains.Substring("Project settings cannot be changed while offline"), "Warning message has correct text.");

            Log("20.Turn on the internet connection.");
            m_Context.SetOfflineAsync(false).Wait();

            Log("   Wait for the message to go away.");
            m_User.WaitsFor(() => m_User.AsksIsVisible(SynchronizePage.OfflineWarning) == false);

            Log("21.Verify that the user stays on the Settings page.");
            Thread.Sleep(TimeSpan.FromSeconds(5));
            Assert.That(m_User.CurrentUrl, Contains.Substring(SettingsPage.UrlSuffix), "We stay on the settings page.");

            Log("22.Reload the page.");
            m_User.RefreshesPage();

            Log("23.Verify that the user stays on the Settings page");
            Thread.Sleep(TimeSpan.FromSeconds(5));
            Assert.That(m_User.CurrentUrl, Contains.Substring(SettingsPage.UrlSuffix), "We stay on the settings page.");


            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK012_RedirectAfterOffline has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK013_OfflineEdits()
        {
            // Was TestLodge TC134
            Log("In DOK013_OfflineEdits...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click the \"Connect\" button for the \"Scriptureforge QA\" project.");
            Log("12.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("14.Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("15.Click on the \"Connect\" button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            // If there is a progress bar, wait for it to go away before we go offline
            m_Task.WaitForProgressToFinish();

            Log("17.Turn off the network connection.");
            m_Context.SetOfflineAsync(true).Wait();

            Log("18.Verify that the offline symbol appears on the avatar icon in the header");
            m_User.WaitsForVisible(PageCommon.OfflineIcon);

            Log("19.Click on the “Edit & review” section from the navigation menu.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("20.Select the book “Genesis” and chapter 1.");
            m_User.ClicksOn(CheckingBookPage.BookDropdown);
            m_User.ClicksOn(CheckingBookPage.SelectBook("Matthew"));

            m_User.ClicksOn(CheckingBookPage.ChapterSelect);
            m_User.ClicksOn(CheckingBookPage.SelectChapter(1));

            Log("21.Enter some text in verse 1, verse 2 and verse 3.");
            // At least some of these Sleeps are necessary for the text to be
            // correct when we read it back after the refresh.  I didn't take the 
            // time to figure out which ones and for how long.  But these were 
            // enough for the test to pass fairly consistently.

            string newText1 = "This is my text for verse 1.";
            string newText2 = "This is more text for verse two.";
            string newText3 = "This is my final text for verse three.";

            // There might be existing text left over from a previous test, so clear it:
            m_User.ClearTextOf(TranslatePage.TargetVerseText(1, 1));
            Thread.Sleep(TimeSpan.FromSeconds(2));

            m_User.PressKeysOn(TranslatePage.TargetVerseText(1, 1), newText1);
            Thread.Sleep(TimeSpan.FromSeconds(2));

            m_User.ClearTextOf(TranslatePage.TargetVerseText(1, 2));
            Thread.Sleep(TimeSpan.FromSeconds(2));

            m_User.PressKeysOn(TranslatePage.TargetVerseText(1, 2), newText2);
            Thread.Sleep(TimeSpan.FromSeconds(2));

            m_User.ClearTextOf(TranslatePage.TargetVerseText(1, 3));
            Thread.Sleep(TimeSpan.FromSeconds(2));

            m_User.PressKeysOn(TranslatePage.TargetVerseText(1, 3), newText3);
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("22.Turn on the network connection.");
            m_Context.SetOfflineAsync(false).Wait();

            Log("23.Reload the page.");
            m_User.RefreshesPage();

            Log("24.Verify that the text contents are retained and not duplicated.");
            string currentText1 = m_User.GetsTextOf(TranslatePage.TargetVerseText(1, 1)).Trim();
            Assert.That(currentText1, Is.EqualTo(newText1), $"");

            string currentText2 = m_User.GetsTextOf(TranslatePage.TargetVerseText(1, 2)).Trim();
            Assert.That(currentText2, Is.EqualTo(newText2), $"");

            string currentText3 = m_User.GetsTextOf(TranslatePage.TargetVerseText(1, 3)).Trim();
            Assert.That(currentText3, Is.EqualTo(newText3), $"");


            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK013_OfflineEdits has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK029_BookOrder()
        {
            // Was TestLodge TC151
            Log("In DOK029_BookOrder...");

            Log("Setup steps:");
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
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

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
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("18.Verify the book drop-down menu in the header should have the added books");
            m_User.ClicksOn(TranslatePage.BookSelector);
            string bookName = m_User.GetsTextOf(TranslatePage.BookInDropDown(1));
            Assert.That(bookName, Is.EqualTo("Matthew"), "First book should be Matthew");
            bookName = m_User.GetsTextOf(TranslatePage.BookInDropDown(2));
            Assert.That(bookName, Is.EqualTo("Mark"), "Second book should be Mark");
            // Close the dropdown:
            m_User.ClicksOn(TranslatePage.SelectBook("Matthew"));

            Log("19.Navigate to the “Questions & answers” page");
            m_User.ClicksOn(PageCommon.CommunityQandA);
            m_User.WaitsForUrl(CheckingBookPage.UrlSuffix);

            Log("20.Click on the dropdown above the quill box");
            m_User.ClicksOn(CheckingBookPage.BookDropdown);

            Log("21.Verify the dropdown list book order should match the book order in the “ Edit & review” section");
            bookName = m_User.GetsTextOf(CheckingBookPage.BookInDropDown(1));
            Assert.That(bookName, Is.EqualTo("Matthew"), "First book should be Matthew");
            bookName = m_User.GetsTextOf(CheckingBookPage.BookInDropDown(2));
            Assert.That(bookName, Is.EqualTo("Mark"), "Second book should be Mark");
            // Close the dropdown:
            m_User.ClicksOn(CheckingBookPage.BookInDropDown(1));

            Log("Clean-up Steps:");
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

            Log("Setup steps:");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps:");
            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/. ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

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
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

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
            m_User.WaitsForUrl(SynchronizePage.UrlSuffix);

            Log("25.Sync the project by clicking on the “Sync With Paratext” button");
            Thread.Sleep(TimeSpan.FromSeconds(1));
            DateTime start = DateTime.Now;
            m_User.ClicksOn(SynchronizePage.SynchronizeButton);
            LocatorWaitForOptions options = new();
            m_User.WaitsForVisible(SynchronizePage.SynchronizeSuccessMessage, waitSeconds:600);
            TimeSpan duration = DateTime.Now - start;
            Log($"Synchronization took {duration.TotalSeconds} seconds");

            Log("   Wait for message to go away");
            m_User.WaitsFor(() => false == m_User.AsksIsVisible(SynchronizePage.SynchronizeSuccessMessage));

            Log("26.Navigate to the “Edit & review” page after successful synchronization");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("27.Verify that the note position should appeared in the same position before deleting its content");


            Log("Clean-up Steps:");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK030_DetectDuplicateNotes has completed!");
        }

        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK031_QuestionIcons()
        {
            // Was TestLodge TC153
            Log("In DOK031_QuestionIcons...");

            Log("Setup steps:");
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
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the 'My projects' page upon successful login.");
            Log("11.Click 'Connect' on the project 'Sample French'.");
            Log("12.Verify that the page is redirected to the 'Connect Paratext Project' page.");
            Log("13.Select the DBL resources or any project from the Source text(optional) dropdown list.");
            Log("14.Verify that the 'Enable Community Checking' checkbox is checked.");
            Log("15.Click the “Connect” button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("17.Navigate to the “Manage Questions” page from the navigation drawer.");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);
            m_User.WaitsForUrl(ManageQuestionsPage.UrlSuffix);

            Log("18.Click on the 'Add Questions' button.");
            Log("19.Click on the Scripture Reference and Enter the reference as ‘GEN 1:1’");
            Log("20.Enter the text content in the ‘Questions’ input field");
            Log("21.Click on the Save button.");
            string q1 = "Question on Matthew 3:1?";
            ManageQuestionsPage.AddQuestion(m_User, "MAT", 3, 1, q1);

            Log("22.Verify that the question is created successfully.");
            string count = m_User.GetsTextOf(ManageQuestionsPage.BookQuestionsCount("Matthew"));
            Assert.That(count, Contains.Substring("1 question"));
            ManageQuestionsPage.ExpandSelectionTwisty(m_User, ManageQuestionsPage.BookIcon("Matthew"));
            count = m_User.GetsTextOf(ManageQuestionsPage.ChapterQuestionsCount("Matthew", 3));
            Assert.That(count, Contains.Substring("1 question"));
            ManageQuestionsPage.ExpandSelectionTwisty(m_User, ManageQuestionsPage.ChapterIcon("Matthew", 3));
            string text = m_User.GetsTextOf(ManageQuestionsPage.QuestionText("Matthew", 3, 1));
            Assert.That(text, Contains.Substring(q1));

            Log("23.Add two more questions in the reference verse (GEN 2:1) by following the above 5 steps");
            Log("   Click on the Add Question button.");
            Log("   Verify that the New Question dialog box appeared");
            Log("   Select the book and chapter(Eg: Gen 2:1) from the scripture reference dropdown.");
            Log("   Type \"Question 2\" in the Question field.");
            Log("   Click on the Save button.");
            string q2 = "Question on Matthew 4:2?";
            ManageQuestionsPage.AddQuestion(m_User, "MAT", 4, 2, q2);

            Log("   Verify that the newly added question appeared in the Manage Questions section.");
            count = m_User.GetsTextOf(ManageQuestionsPage.BookQuestionsCount("Matthew"));
            Assert.That(count, Contains.Substring("2 question"));
            ManageQuestionsPage.ExpandSelectionTwisty(m_User, ManageQuestionsPage.BookIcon("Matthew"));
            count = m_User.GetsTextOf(ManageQuestionsPage.ChapterQuestionsCount("Matthew", 4));
            Assert.That(count, Contains.Substring("1 question"));
            ManageQuestionsPage.ExpandSelectionTwisty(m_User, ManageQuestionsPage.ChapterIcon("Matthew", 4));
            text = m_User.GetsTextOf(ManageQuestionsPage.QuestionText("Matthew", 4, 1));
            Assert.That(text, Contains.Substring(q2));


            Log("   Click on the Add Question button.");
            Log("   Verify that the New Question dialog box appeared");
            Log("   Select the book and chapter(Eg: Gen 4:1)from the scripture reference dropdown.");
            Log("   Type \"Question 3\" in the Question field.");
            Log("   Click on the Save button.");
            string q3 = "Second question on Matthew 4:2?";
            ManageQuestionsPage.AddQuestion(m_User, "MAT", 4, 2, q3);

            Log("   Verify that the newly added question appeared in the Manage Questions section.");
            count = m_User.GetsTextOf(ManageQuestionsPage.BookQuestionsCount("Matthew"));
            Assert.That(count, Contains.Substring("3 questions"));
            ManageQuestionsPage.ExpandSelectionTwisty(m_User, ManageQuestionsPage.BookIcon("Matthew"));
            count = m_User.GetsTextOf(ManageQuestionsPage.ChapterQuestionsCount("Matthew", 4));
            Assert.That(count, Contains.Substring("2 questions"));
            ManageQuestionsPage.ExpandSelectionTwisty(m_User, ManageQuestionsPage.ChapterIcon("Matthew", 4));
            text = m_User.GetsTextOf(ManageQuestionsPage.QuestionText("Matthew", 4, 2));
            Assert.That(text, Contains.Substring(q3));

            Log("24.Click on the “Questions & Answers” in the navigation drawer.");
            m_User.ClicksOn(PageCommon.CommunityQandA);
            m_User.WaitsForUrl(CheckingBookPage.UrlSuffix);

            Log("25.Select the book “Genesis” by clicking the books dropdown list box");
            m_User.ClicksOn(CheckingBookPage.BookDropdown);
            m_User.ClicksOn(CheckingBookPage.SelectBook("Matthew"));

            Log("   Select Chapter 3");
            m_User.ClicksOn(CheckingBookPage.ChapterSelect);
            m_User.ClicksOn(CheckingBookPage.SelectChapter(3));

            Log("26. Verify that the question is listed under the \"Questions\" pane");
            string questionFromSf = m_User.GetsTextOf(CheckingBookPage.QuestionText(1));
            Assert.That(questionFromSf, Is.EqualTo(q1));

            Log("27.Verify that the question icon is appeared at the first verse (GEN 1:1) on the quill box");
            string attribute = m_User.GetsAttributeOf(CheckingBookPage.Verse(3, 1), "class");
            Assert.That(attribute, Contains.Substring("question-segment"));

            Log("28.Verify that the verse text content is highlighted");
            Assert.That(attribute, Contains.Substring("highlight-segment"));

            Log("29.Navigate to next chapter of Genesis, chapter 2");
            Log("   Select Chapter 4");
            m_User.ClicksOn(CheckingBookPage.ChapterSelect);
            m_User.ClicksOn(CheckingBookPage.SelectChapter(4));

            Log("30.Verify that question icon (?2) appeared on the first verse");
            attribute = m_User.GetsAttributeOf(CheckingBookPage.Verse(4, 2), "data-question-count");
            Assert.That(attribute, Contains.Substring("2"));
            attribute = m_User.GetsAttributeOf(CheckingBookPage.Verse(4,2), "class");
            Assert.That(attribute, Contains.Substring("question-segment"));

            Log("31.Verify that the verse text content is highlighted");
            attribute = m_User.GetsAttributeOf(CheckingBookPage.Verse(4, 2), "class");
            Assert.That(attribute, Contains.Substring("highlight-segment"));

            Log("Clean-up Steps:");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK031_QuestionIcons has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK038_InformWhenLackingPermission()
        {
            // Was TestLodge TC161
            Log("In DOK038_InformWhenLackingPermission...");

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
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the 'My projects' page upon successful login.");
            Log("11.Click 'Connect' on the project 'Sample French'.");
            Log("12.Verify that the page is redirected to the 'Connect Paratext Project' page.");
            Log("13.Select the DBL resources or any project from the Source text(optional) dropdown list.");
            Log("14.Verify that the 'Enable Community Checking' checkbox is checked.");
            Log("15.Click the “Connect” button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("17.Navigate to the “Edit & Review” section from the navigation menu.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("18.Select the book “Genesis” from the dropdown.");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Acts"));

            Log("19.Select the different chapter by clicking next chapter button");
            Log("20.Verify that all the chapters do not have permission to edit the text.");
            Log("21.Verify that the warning message should appeared with the message “ You don't have permission to edit this chapter, even though you have the Administrator role. Permissions can only be changed in Paratext ”.");

            string desired = "You don't have permission to edit this chapter, even though you have the Administrator role. Permissions can only be changed in Paratext";
            for (int nextChapter = 2; nextChapter <= 28; nextChapter++)
            {
                m_User.ClicksOn(TranslatePage.NextChapter);
                // Give the warning a chance to go away for the new chapter:
                Thread.Sleep(TimeSpan.FromSeconds(1));
                m_User.WaitsForVisible(TranslatePage.WarningNotice);
                string actual = m_User.GetsTextOf(TranslatePage.WarningNotice);
                Assert.That(actual, Contains.Substring(desired), "Warning matches expected.");
            }

            Log("22.Click on the book “Ruth” and chapter 1 from the dropdown");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Matthew"));

            m_User.ClicksOn(TranslatePage.ChapterSelector);
            m_User.ClicksOn(TranslatePage.SelectChapter(1));

            Log("23.Verify that the user is able to edit the text in the book “Ruth”");
            // Give the warning a chance to go away for the new chapter:
            Thread.Sleep(TimeSpan.FromSeconds(1));
            bool visible = m_User.AsksIsVisible(TranslatePage.WarningNotice);
            Assert.That(visible, Is.False, "Warning message should not be visible.");

            Log("Clean-up Steps:");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();


            Log("DOK038_InformWhenLackingPermission has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK045_QuestionHighlightsVerse()
        {
            // Was TestLodge TC168
            Log("In DOK045_QuestionHighlightsVerse...");

            Log("Setup steps:");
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
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the 'My projects' page upon successful login.");
            Log("11.Click 'Connect' on the project 'Sample French'.");
            Log("12.Verify that the page is redirected to the 'Connect Paratext Project' page.");
            Log("13.Select the DBL resources or any project from the Source text(optional) dropdown list.");
            Log("14.Verify that the 'Enable Community Checking' checkbox is checked.");
            Log("15.Click the “Connect” button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("17.Navigate to the “Manage Questions” page under Community Checking");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);
            m_User.WaitsForUrl(ManageQuestionsPage.UrlSuffix);

            Log("18.Click the \"Add question\" button");
            m_User.WaitsForVisible(ManageQuestionsPage.AddQuestionButton);
            m_User.ClicksOn(ManageQuestionsPage.AddQuestionButton);

            Log("19.Verify the \"New question\" dialog should appear");
            m_User.WaitsForVisible(AddQuestionDialog.StartReferenceInput);

            Log("20.Enter the Scripture reference as “GEN 1:50” in the Scripture reference field");
            m_User.ClicksOn(AddQuestionDialog.StartReferenceControl);
            m_User.SetsTextOfTo(AddQuestionDialog.StartReferenceInput, $"ACT 2:40");

            Log("21.Verify that the 50th verse is focused and highlighted in yellow colour");
            m_User.WaitsFor(() => m_User.GetsAttributeOf(AddQuestionDialog.Verse(2, 40), "class").Contains("highlight-segment"));

            Log("22.Update the Scripture reference as “GEN 1:10” in the Scripture reference field");
            m_User.ClicksOn(AddQuestionDialog.StartReferenceControl);
            m_User.SetsTextOfTo(AddQuestionDialog.StartReferenceInput, $"ACT 2:10");

            Log("23.Verify that the 10th verse is focused and highlighted in yellow colour");
            m_User.WaitsFor(() => m_User.GetsAttributeOf(AddQuestionDialog.Verse(2, 10), "class").Contains("highlight-segment"));

            Log("     Close the Add Question dialog.");
            m_User.ClicksOn(AddQuestionDialog.CancelButton);

            Log("     Wait for the Add Question dialog to close.");
            m_User.WaitsFor(() => m_User.AsksIsVisible(AddQuestionDialog.StartReferenceInput) == false);

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK045_QuestionHighlightsVerse has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK048_ShareLinkWhenOffline()
        {
            // Was TestLodge TC171
            Log("In DOK048_ShareLinkWhenOffline...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click the \"Connect\" button for the \"Scriptureforge QA\" project.");
            Log("12.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("14.Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("15.Click on the \"Connect\" button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("17.Navigate to the “Questions & answers” page");
            m_User.ClicksOn(PageCommon.CommunityQandA);
            m_User.WaitsForUrl(CheckingBookPage.UrlSuffix);

            Log("18.Click on the Share button");
            Log("19.Verify that the Share dialog box appeared");
            Log("20.Select the invite language as English - US in the language option");
            Log("21.Click on the “Copy Link” button");
            Log("22.Verify that the snackbar appeared with the message “Link copied to clipboard”");
            Log("23.Close the Share dialog by clicking on the “X” button");
            string link = m_Task.GetLink();

            // If there is a progress bar, wait for it to go away before we go offline
            m_Task.WaitForProgressToFinish();

            Log("24.Turn off the internet connection");
            m_Context.SetOfflineAsync(true).Wait();

            Log("25.Open the Share dialog by clicking on the Share button");
            m_User.ClicksOn(UsersPage.ShareLinkButton);

            Log("26.Verify that the Share dialog box appeared");
            m_User.WaitsForVisible(ShareDialog.DialogTitle);

            Log("27.Verify that the “Copy Link” button disabled");
            m_User.WaitsFor(() => m_User.AsksIsEnabled(ShareDialog.CopyLinkButton) == false);

            Log("28.Verify that the warning message “Inviting users by link sharing is unavailable while offline” appeared");
            m_User.WaitsForVisible(ShareDialog.AppNotice);
            string notice = m_User.GetsTextOf(ShareDialog.AppNotice);
            Assert.That(notice, Contains.Substring("Inviting users by link sharing is unavailable while offline"), "Proper notice appears.");

            Log("   Reconnect the internet connection.");
            m_Context.SetOfflineAsync(false).Wait();

            Log("   Wait for close button to become enabled");
            m_User.WaitsFor(() => m_User.AsksIsEnabled(ShareDialog.CloseButton));

            Log("   Close the share dialog");
            m_User.ClicksOn(ShareDialog.CloseButton);


            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK048_ShareLinkWhenOffline has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK049_HelpLinksOnFooter()
        {
            // Was TestLodge TC172
            Log("In DOK049_HelpLinksOnFooter...");

            Log("Log out so we see application home page.");
            m_Task.LogsOut();

            Log("Action Steps:");

            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/.");
            m_User.GoesToUrl(SFTests.UrlBase);

            Log("2.Verify that the user navigated to Scripture forge application");
            m_User.WaitsForUrl(SFTests.UrlBase, true);

            Log("3.Scroll down to the footer");
            Log("4.Verify that the ‘Terms’, ‘Privacy’, ‘Learn more’, ‘Community support’, ‘Help’ links available on the footer");
            m_User.WaitsForVisible(LoginPages.TermsButton);
            m_User.WaitsForVisible(LoginPages.PrivacyButton);
            m_User.WaitsForVisible(LoginPages.LearnMoreButton);
            m_User.WaitsForVisible(LoginPages.CommunitySupportButton);
            m_User.WaitsForVisible(LoginPages.HelpButton);

            Log("5.Click on the ‘Help’ link");
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.ClicksOn(LoginPages.HelpButton);

            Log("6.Verify that the user redirected to https://help.scriptureforge.org/ ");
            // The help link opens a new tab, so get a list of pages to see if the correct one opened.
            bool found = FindPage("https://help.scriptureforge.org");
            Assert.That(found, "The correct page was opened.");

            Log("7.Click on the ‘Privacy’ link");
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.ClicksOn(LoginPages.PrivacyButton);

            Log("8.Verify that the user redirected to https://qa.scriptureforge.org/Privacy ");
            m_User.WaitsForUrl("https://qa.scriptureforge.org/Privacy", true);

            Log("     Go back to home page.");
            m_Page.GoBackAsync().Wait();

            Log("9.Click on the ‘Terms’ link");
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.ClicksOn(LoginPages.TermsButton);

            Log("10.Verify that the user redirected to https://qa.scriptureforge.org/Terms ");
            m_User.WaitsForUrl("https://qa.scriptureforge.org/Terms", true);

            Log("     Go back to home page.");
            m_Page.GoBackAsync().Wait();

            Log("11.Click on the ‘Learn more’ link");
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.ClicksOn(LoginPages.LearnMoreButton);

            Log("12.Verify that the user redirected to https://qa.scriptureforge.org/learn-more ");
            m_User.WaitsForUrl("https://help.scriptureforge.org/", true);

            Log("     Go back to home page.");
            m_Page.GoBackAsync().Wait();

            Log("13.Click on the ‘Community support’ link");
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.ClicksOn(LoginPages.CommunitySupportButton);

            Log("14.Verify that the user redirected to https://community.scripture.software.sil.org/c/scripture-forge/ ");
            // The community support link opens a new tab, so get a list of pages to see if the correct one opened.
            found = FindPage("https://community.scripture.software.sil.org/c/scripture-forge");
            Assert.That(found, "The correct page was opened.");

            Log("15.Click on the ‘SIL International’");
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.ClicksOn(LoginPages.Copyright);

            Log("16.Verify that the user is redirected to https://global.sil.org/ ");
            // The copyright link opens a new tab, so get a list of pages to see if the correct one opened.
            found = FindPage("https://global.sil.org/");
            Assert.That(found, "The correct page was opened.");

            Log("17.Verify all the links in the footer in Arabic UI");
            //  TODO?

            Log("     Log back in");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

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


        /// <dokimiondate>3/11/26</dokimiondate>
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
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the 'My projects' page upon successful login.");
            Log("11.Click 'Connect' on the project 'Sample French'.");
            Log("12.Verify that the page is redirected to the 'Connect Paratext Project' page.");
            Log("13.Select the DBL resources or any project from the Source text(optional) dropdown list.");
            Log("14.Verify that the 'Enable Community Checking' checkbox is checked.");
            Log("15.Click the “Connect” button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("17.Navigate to the Questions & Answers page.");
            m_User.ClicksOn(PageCommon.CommunityQandA);
            m_User.WaitsForUrl(CheckingBookPage.UrlSuffix);

            Log("18.Click the language icon in the header");
            m_User.ClicksOn(PageCommon.LanguageMenu);

            Log("   Verify the \"Language\" list should appear.");
            m_User.WaitsForVisible(PageCommon.Portuguese);

            Log("19.Select the Portuguese language ");
            m_User.ClicksOn(PageCommon.Portuguese);

            Log("20.Verify the UI component changes to Portuguese.");
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.TranslateSection).Contains("Traduzir"));

            Log("21.Navigate to the Sync with Paratext page.");
            m_User.ClicksOn(PageCommon.Synchronize);
            m_User.WaitsForUrl(SynchronizePage.UrlSuffix);

            Log("22.Verify the Syn with Paratext button is visible");
            m_User.WaitsForVisible(SynchronizePage.SynchronizeButton);

            Log("23.Click the Sync with Paratext button.");
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.QuickClicks(SynchronizePage.SynchronizeButton);

            Log("24.Verify that the Progress bar starts loading.");
            // We need to wait for the actual project synching, not just the initial steps
            m_User.WaitsFor(() =>
            {
                string headerText = m_User.GetsTextOf(SynchronizePage.ProgressDialogHeader);
                return headerText.Contains("Scripture Forge Test Project1");
            }, 300, "Wait for project name to show in progress");

            Log("25.Click the Cancel button when the sync is in progress.");
            m_User.ClicksOn(SynchronizePage.CancelButton);

            Log("26.Verify that the sync failed message appeared in Portuguese “Algo deu errado na última vez que o Scripture Forge tentou sincronizar o projeto com o Paratext. Se não funcionar mesmo depois de tentar novamente, por favor, envie um relatório de problemas escrevendo para help@scriptureforge.org.”");
            m_User.WaitsFor(() => m_User.GetsTextOf(SynchronizePage.SynchronizeFailureMessage).Contains("Algo deu errado na última vez que o Scripture Forge tentou sincronizar o projeto com o Paratext. Se não funcionar mesmo depois de tentar novamente, por favor, envie um relatório de problemas escrevendo para help@scriptureforge.org."));

            Log("27.Verify the above step in all other supported locales.");
            // TODO???

            Log("Cleanup steps");
            Log("    Restore the UI language to English");
            SetUiLanguageToEnglish();

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK052_SyncPortuguese has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK060_AddingCheckerUser()
        {
            // Was TestLodge TC191
            Log("In DOK060_AddingCheckerUser...");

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
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the 'My projects' page upon successful login.");
            Log("11.Click 'Connect' on the project 'Sample French'.");
            Log("12.Verify that the page is redirected to the 'Connect Paratext Project' page.");
            Log("13.Select the DBL resources or any project from the Source text(optional) dropdown list.");
            Log("14.Verify that the 'Enable Community Checking' checkbox is checked.");
            Log("15.Click the “Connect” button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("17.Click on the Users page in the Navigation drawer");
            m_User.ClicksOn(PageCommon.Users);
            m_User.WaitsForUrl(UsersPage.UrlSuffix);

            Log("18.Click on the Share button");
            Log("19.Verify that the Share dialog opens.");
            Log("  Select the role as ‘Community checker’");
            Log("20.Select English (US) by clicking Change from \"Invitation will be shared in\".");
            Log("21.Click on the ‘copy link’ button");
            Log("   Verify that the invite link is copied to the clipboard");
            Log("22.Verify that the snackbar message appears: \"Link copied to clipboard\".");
            Log("23.Close the share dialog by clicking the \"X\" button.");
            string link = m_Task.GetLink();

            Log("24.Open a web browser");
            IPlaywright playwright = Playwright.CreateAsync().Result;
            m_Browser2 = playwright.Chromium.LaunchAsync(BrowserOptions).Result;
            m_Context2 = m_Browser2.NewContextAsync(ContextOptions).Result;

            m_Page2 = m_Context2.NewPageAsync().Result;
            m_User2 = new User(m_Page2);
            m_Task2 = new Task(m_User2, m_Page2);

            Log("25.Open the invite URL shared by the Admin");
            Log("26.Verify that the user lands on the Join project page");
            Log("27.Enter the user name in the Name input field");
            Log("28.Click on the Join button on the project “Scriptureforge QA”");
            m_Task2.LogsInWithLink(Settings["CheckerName"], link);

            Log("29.Verify that the user joins the project successfully");
            // Checking user should see these:
            m_User2.WaitsForVisible(PageCommon.CommunityCheckingSection);
            m_User2.WaitsForVisible(PageCommon.CommunityCheckingMyProgress);
            m_User2.WaitsForVisible(PageCommon.CommunityQandA);
            // Checking user should not see these:
            Assert.That(m_User2.AsksIsVisible(PageCommon.TranslateOverview), Is.False, "Translate, Overview should not appear");
            Assert.That(m_User2.AsksIsVisible(PageCommon.TranslateEditAndReview), Is.False, "Translate, Edit and Review should not appear");
            Assert.That(m_User2.AsksIsVisible(PageCommon.TranslateGenerateDraft), Is.False, "Translate, Generate Draft should not appear");

            Log("30.Verify that no error message thrown for the checker user");
            // TODO: Do this for second browser.

            Log("Shut down second browser.");
            m_Page2.CloseAsync().Wait();
            m_Context2.CloseAsync().Wait();
            m_Browser2.CloseAsync().Wait();


            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK060_AddingCheckerUser has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK065_VerseHighlighting()
        {
            // Was TestLodge TC205
            Log("In DOK065_VerseHighlighting...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps:");
            Log("38.    Open a web browser");
            Log("39.    Open the URL https://qa.scriptureforge.org/");
            Log("40.    Click on the \"Log in\" button.");
            Log("41.    Click \"Log in with Paratext\" on the login page.");
            Log("42.    Verify that the page redirected to the “Authorise Application” page");
            Log("43.    Enter valid Paratext email id and hit \"Enter\"");
            Log("44.    Verify that the page redirected to the “Google sign in” page");
            Log("45.    Click the Next button on the “Google sign in” page");
            Log("46.    Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("47.    Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("48.    Click on the \"Connect\" button for the \"Scriptureforge QA\" project.");
            Log("49.    Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("50.    Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("51.    Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("52.    Click on the \"Connect\" button.");
            Log("53.    Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("54.    Click on the \"Edit & Review\" section from the navigation menu.");
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("55.    Select the book “Genesis” and Chapter 1 from the dropdown.");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Matthew"));

            Log("56.     Click on the verse 1");
            m_User.ClicksOn(TranslatePage.TargetVerseText(1, 1));

            Log("57.    Verify that the ‘Add comment’ (fab) icon appeared");
            m_User.WaitsForVisible(TranslatePage.AddCommentButton);

            Log("58.    Click on the Add comment icon");
            m_User.ClicksOn(TranslatePage.AddCommentButton);

            Log("59.    Verify that the dialog box appeared with the “Your Comment” text box");
            m_User.WaitsForVisible(TranslatePage.AddCommentLabel);

            Log("60.    Enter the text in the “Your Comment” text box");
            m_User.SetsTextOfTo(TranslatePage.AddCommentTextArea, "This is my comment on verse 1");

            Log("61.    Click on the Save button");
            m_User.ClicksOn(TranslatePage.CommentSaveButton);

            Log("62.    Verify that the SF note (star) icon appeared in verse 1");
            m_User.WaitsForVisible(TranslatePage.TargetVerseNote(1, 1));

            Log("63.    Navigate to the ‘chapter 2’ by clicking on the chapter next icon");
            m_User.ClicksOn(TranslatePage.NextChapter);
            m_User.WaitsFor(() => m_User.GetsTextOf(TranslatePage.TargetChapterNumber) == "2");

            Log("64.    Navigate back to the ‘chapter 1’ where the SF note added");
            m_User.ClicksOn(TranslatePage.PreviousChapter);
            m_User.WaitsFor(() => m_User.GetsTextOf(TranslatePage.TargetChapterNumber) == "1");

            Log("65.    Open the note dialog by clicking the SF note icon");
            m_User.WaitsForVisible(TranslatePage.TargetVerseNote(1, 1));
            m_User.ClicksOn(TranslatePage.TargetVerseNote(1, 1));
            m_User.WaitsForVisible(TranslatePage.AddCommentLabel);

            Log("66.    Close the note dialog by clicking the “Close” button");
            m_User.ClicksOn(TranslatePage.CommentCloseButton);

            Log("67.    Click on the verse 3");
            m_User.ClicksOn(TranslatePage.TargetVerseText(1, 3));

            Log("68.    Verify that only verse 3 is highlighted and verse 1 that has a note icon is not highlighted ");
            string attribute;
            attribute= m_User.GetsAttributeOf(TranslatePage.TargetVerseText(1,3), "class");
            Assert.That(attribute.Contains("highlight"), Is.True, "Verse 3 should be highlighted");
            attribute = m_User.GetsAttributeOf(TranslatePage.TargetVerseText(1, 1), "class");
            Assert.That(attribute.Contains("highlight"), Is.False, "Verse 1 should NOT be highlighted");

            Log("69.    Create three notes at different verses in the same chapter");
            Log("       Add a comment on verse 7");
            m_User.ClicksOn(TranslatePage.TargetVerseText(1, 7));
            m_User.WaitsForVisible(TranslatePage.AddCommentButton);
            m_User.ClicksOn(TranslatePage.AddCommentButton);
            m_User.WaitsForVisible(TranslatePage.AddCommentLabel);
            m_User.SetsTextOfTo(TranslatePage.AddCommentTextArea, "This is my comment on verse 7");
            m_User.ClicksOn(TranslatePage.CommentSaveButton);
            m_User.WaitsForVisible(TranslatePage.TargetVerseNote(1, 7));

            Log("       Add a comment on verse 11");
            m_User.ClicksOn(TranslatePage.TargetVerseText(1, 11));
            m_User.WaitsForVisible(TranslatePage.AddCommentButton);
            m_User.ClicksOn(TranslatePage.AddCommentButton);
            m_User.WaitsForVisible(TranslatePage.AddCommentLabel);
            m_User.SetsTextOfTo(TranslatePage.AddCommentTextArea, "This is my comment on verse 11");
            m_User.ClicksOn(TranslatePage.CommentSaveButton);
            m_User.WaitsForVisible(TranslatePage.TargetVerseNote(1, 11));

            Log("       Add a comment on verse 15");
            m_User.ClicksOn(TranslatePage.TargetVerseText(1, 15));
            m_User.WaitsForVisible(TranslatePage.AddCommentButton);
            m_User.ClicksOn(TranslatePage.AddCommentButton);
            m_User.WaitsForVisible(TranslatePage.AddCommentLabel);
            m_User.SetsTextOfTo(TranslatePage.AddCommentTextArea, "This is my comment on verse 15");
            m_User.ClicksOn(TranslatePage.CommentSaveButton);
            m_User.WaitsForVisible(TranslatePage.TargetVerseNote(1, 15));

            Log("70.    Click any one of the three notes");
            m_User.ClicksOn(TranslatePage.TargetVerseNote(1, 11));
            m_User.WaitsForVisible(TranslatePage.AddCommentLabel);
            Log("       Close the note dialog by clicking the “Close” button");
            m_User.ClicksOn(TranslatePage.CommentCloseButton);

            Log("71.    Verify that only the selected note's verse number is highlighted");
            attribute = m_User.GetsAttributeOf(TranslatePage.TargetVerseText(1, 11), "class");
            Assert.That(attribute.Contains("highlight"), Is.True, "Verse 11 should be highlighted");
            attribute = m_User.GetsAttributeOf(TranslatePage.TargetVerseText(1, 1), "class");
            Assert.That(attribute.Contains("highlight"), Is.False, "Verse 1 should NOT be highlighted");
            attribute = m_User.GetsAttributeOf(TranslatePage.TargetVerseText(1, 2), "class");
            Assert.That(attribute.Contains("highlight"), Is.False, "Verse 2 should NOT be highlighted");
            attribute = m_User.GetsAttributeOf(TranslatePage.TargetVerseText(1, 7), "class");
            Assert.That(attribute.Contains("highlight"), Is.False, "Verse 7 should NOT be highlighted");
            attribute = m_User.GetsAttributeOf(TranslatePage.TargetVerseText(1, 15), "class");
            Assert.That(attribute.Contains("highlight"), Is.False, "Verse 15 should NOT be highlighted");

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK065_VerseHighlighting has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK066_NoteThreadVisibility()
        {
            // Was TestLodge TC206
            Log("In DOK066_NoteThreadVisibility...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps:");
            Log("Admin ");
            Log("1.    Open a web browser");
            Log("2.    Open the URL https://qa.scriptureforge.org/");
            Log("3.    Click on the \"Log in\" button.");
            Log("4.    Click \"Log in with Paratext\" on the login page.");
            Log("5.    Verify that the page redirected to the “Authorise Application” page");
            Log("6.    Enter valid Paratext email id and hit \"Enter\"");
            Log("7.    Verify that the page redirected to the “Google sign in” page");
            Log("8.    Click the Next button on the “Google sign in” page");
            Log("9.    Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.    Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.    Click on the \"Connect\" button for the \"Scriptureforge QA\" project.");
            Log("12.    Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("13.    Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("14.    Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("15.    Click on the \"Connect\" button.");
            Log("16.    Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("17.    Click on the \"Edit & Review\" section from the navigation menu.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("18.    Select the book “Genesis” and Chapter 1 from the dropdown.");
            m_User.ClicksOn(CheckingBookPage.BookDropdown);
            m_User.ClicksOn(CheckingBookPage.SelectBook("Mark"));

            Log("19.    Verify that the PT note icon appeared on the first verse");
            m_User.WaitsForVisible(TranslatePage.TargetVerseNote(1, 1));

            Log("20.    Verify that the note icon type which is selected in the PT");
            ;       // TODO

            Log("21.    Click on the verse 3");
            m_User.ClicksOn(TranslatePage.TargetVerseText(1, 3));

            Log("22.    Verify that the ‘Add comment’ fab icon appeared");
            m_User.WaitsForVisible(TranslatePage.AddCommentButton);

            Log("23.    Click on the Add comment icon");
            m_User.ClicksOn(TranslatePage.AddCommentButton);

            Log("24.    Verify that the note dialog appeared with “Your Comment” text box");
            m_User.WaitsForVisible(TranslatePage.AddCommentLabel);

            Log("25.    Add a text comment in the “Your Comment” text box");
            m_User.SetsTextOfTo(TranslatePage.AddCommentTextArea, "This is my comment on verse 3");

            Log("26.    Click on the Save button");
            m_User.ClicksOn(TranslatePage.CommentSaveButton);

            Log("27.    Verify that the SF note icon appeared at the beginning of the verse 3");
            m_User.WaitsForVisible(TranslatePage.TargetVerseNote(1, 3));

            Log("28.    Click on the Share icon");
            Log("29.    Verify that the Share dialog box appeared");
            Log("30.    Click the \"Change\" button and then select  “Commenter\" in the Public");
            Log("31.    Click the \"Change\" button and then select English US  in the language ");
            Log("32.    Click on the “Copy Link” button");
            Log("33.    Verify that the link is copied to the clipboard");
            Log("34.    Close the share dialog by clicking the \"X\" button");
            string link = m_Task.GetLink(TranslatePage.ShareButton, ShareDialog.CommenterChoice);
            Assert.That(link, Is.Not.Null, "We received a valid link");

            Log("Commenter");
            Log("35.    Open a web browser");
            IPlaywright playwright = Playwright.CreateAsync().Result;
            m_Browser2 = playwright.Chromium.LaunchAsync(BrowserOptions).Result;
            m_Context2 = m_Browser2.NewContextAsync(ContextOptions).Result;

            m_Page2 = m_Context2.NewPageAsync().Result;
            m_User2 = new User(m_Page2);
            m_Task2 = new Task(m_User2, m_Page2);

            Log("36.    Open the invite URL shared by the Admin");
            Log("37.    Verify that the user lands on the Join project page");
            Log("38.    Enter the user name in the Name input field");
            Log("39.    Click on the Join button on the project “Scriptureforge QA”");
            Log("40.    Verify that the user joined the project successfully");
            m_Task2.LogsInWithLink(Settings["CheckerName"], link, "/translate");

            Log("41.    Verify that the ‘Community checking’ feature is not available for the Commenter user");
            bool isVisible;
            isVisible = m_User2.AsksIsVisible(PageCommon.CommunityCheckingSection);
            Assert.That(isVisible, Is.False, "Community checking section should not be visible.");
            isVisible = m_User2.AsksIsVisible(PageCommon.CommunityCheckingManageQuestions);
            Assert.That(isVisible, Is.False, "Community checking manage questions should not be visible.");
            isVisible = m_User2.AsksIsVisible(PageCommon.CommunityQandA);
            Assert.That(isVisible, Is.False, "Community checking Q&A should not be visible.");

            Log("42.    Click on the ‘Edit and Review’ from the navigation drawer");
            m_User2.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User2.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("43.    Select the book “Genesis” and Chapter 1 from the dropdown");
            m_User2.ClicksOn(CheckingBookPage.BookDropdown);
            m_User2.ClicksOn(CheckingBookPage.SelectBook("Mark"));

            Log("44.    Verify that the PT notes are not visible to the Commenter user");
            m_User2.WaitsForVisible(TranslatePage.TargetVerseText(1, 1));
            isVisible = m_User2.AsksIsVisible(TranslatePage.TargetVerseNote(1, 1));
            Assert.That(isVisible, Is.False, "Note should not be visible.");

            Log("45.    Verify that the SF note added by the admin is visible to the Commenter user");
            isVisible = m_User2.AsksIsVisible(TranslatePage.TargetVerseNote(1, 3));
            Assert.That(isVisible, Is.True, "Note should be visible.");

            Log("46.    Click on the verse 5");
            m_User2.ClicksOn(TranslatePage.TargetVerseText(1, 5));

            Log("47.    Verify that the Add comment icon appeared");
            m_User2.WaitsForVisible(TranslatePage.AddCommentButton);

            Log("48.    Click on the Add comment icon");
            m_User2.ClicksOn(TranslatePage.AddCommentButton);

            Log("49.    Enter the text in the ‘Your comment’ text box");
            m_User2.WaitsForVisible(TranslatePage.AddCommentLabel);
            m_User2.SetsTextOfTo(TranslatePage.AddCommentTextArea, "This is my comment on verse 5");

            Log("50.    Click on the Save button");
            m_User2.ClicksOn(TranslatePage.CommentSaveButton);

            Log("51.    Verify that SF note is created by Commenter user");
            m_User2.WaitsForVisible(TranslatePage.TargetVerseNote(1, 5));

            Log("Shut down second browser.");
            m_Page2.CloseAsync().Wait();
            m_Context2.CloseAsync().Wait();
            m_Browser2.CloseAsync().Wait();


            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK066_NoteThreadVisibility has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK075_AllowAdminsToAnswerQuestions()
        {
            // Was TestLodge TC215
            Log("In DOK075_AllowAdminsToAnswerQuestions...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps:");
            Log("Admin");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click the \"Connect\" button for the \"Scriptureforge QA\" project.");
            Log("12.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("14.Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("15.Click on the \"Connect\" button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("17.Click on the \"Questions and Answers\" from the navigation menu.");
            m_User.ClicksOn(PageCommon.CommunityQandA);
            m_User.WaitsForUrl(CheckingBookPage.UrlSuffix);

            Log("18.Select the book “Genesis” and Chapter 1 from the dropdown.");
            m_User.ClicksOn(CheckingBookPage.BookDropdown);
            m_User.ClicksOn(CheckingBookPage.SelectBook("Matthew"));
            m_User.ClicksOn(CheckingBookPage.ChapterSelect);
            m_User.ClicksOn(CheckingBookPage.SelectChapter(1));

            Log("19.Click on the “Add Questions button”");
            Thread.Sleep(TimeSpan.FromMilliseconds(3000));
            m_User.ClicksOn(CheckingBookPage.AddQuestionButton);

            Log("20.Verify that the “New Question” dialog appeared");
            Log("21.Enter the reference GEN 1:1 in the Scripture reference field");
            Log("22.Enter the text question in the ‘Question’ text box");
            Log("23.Click on the Save button");
            string desiredQuestionText = "This is my question.";
            AddQuestionDialog.AddQuestion(m_User, "MAT 1:1", desiredQuestionText);

            Log("24.Verify that the Questions is created successfully for the reference ‘GEN 1:1’");
            string questionFromSf = m_User.GetsTextOf(CheckingBookPage.QuestionText(1));
            Assert.That(questionFromSf, Is.EqualTo(desiredQuestionText), "Question matches what was set.");

            Log("25.Click on the “Share” button");
            Log("26.Verify that the Share dialog appeared");
            Log("27.Select the invite language as English (UK)");
            Log("28.Click on the Copy button");
            Log("29.Verify that the Snack bar appeared with the message “Link copied to clipboard”");
            Log("30.Close the Share dialog");
            string link = m_Task.GetLink();

            Log("Community checker");
            Log("31.Open a web browser");
            IPlaywright playwright = Playwright.CreateAsync().Result;
            m_Browser2 = playwright.Chromium.LaunchAsync(BrowserOptions).Result;
            m_Context2 = m_Browser2.NewContextAsync(ContextOptions).Result;

            m_Page2 = m_Context2.NewPageAsync().Result;
            m_User2 = new User(m_Page2);
            m_Task2 = new Task(m_User2, m_Page2);

            Log("32.Open the invite URL copied by the Admin");
            Log("33.Verify that the user lands on the Join project page");
            Log("34.Enter the user name as ‘Community checker’ in the Name input field");
            Log("35.Click on the Join button");
            m_Task2.LogsInWithLink(Settings["CheckerName"], link);

            Log("36.Verify that the user joined the project successfully");
            m_User2.WaitsForVisible(PageCommon.ProjectName);
            m_User2.WaitsFor(() => m_User2.GetsTextOf(PageCommon.ProjectName) == Settings["ProjectName"]);

            Log("37.Click on the “Questions and Answers” from the navigation drawer");
            m_User2.ClicksOn(PageCommon.CommunityQandA);
            m_User2.WaitsForUrl(CheckingBookPage.UrlSuffix);

            Log("38.Select the book “Genesis” and Chapter 1 from the dropdown");
            m_User2.ClicksOn(CheckingBookPage.BookDropdown);
            m_User2.ClicksOn(CheckingBookPage.SelectBook("Matthew"));
            m_User2.ClicksOn(CheckingBookPage.ChapterSelect);
            m_User2.ClicksOn(CheckingBookPage.SelectChapter(1));

            Log("39.Verify that the question created by the admin appeared in the Questions pane");
            m_User2.WaitsForVisible(CheckingBookPage.SelectQuestion(1));

            Log("40.Click on the ‘Add answer’ button");
            m_User2.ClicksOn(CheckingBookPage.SelectQuestion(1));
            m_User2.ClicksOn(CheckingBookPage.AddAnswerButton);

            Log("41.Verify that the ‘Your answer’ text box appeared");
            Log("42.Enter the text answer in the ‘Your answer’ text box");
            string checkerAnswerText = "This is the checker's answer";
            m_User2.SetsTextOfTo(CheckingBookPage.AnswerTextArea, checkerAnswerText);

            Log("43.Click on the Save button");
            m_User2.ClicksOn(CheckingBookPage.SaveAnswerButton);

            Log("44.Verify that the answer is saved successfully");
            string answerFromSf = m_User2.GetsTextOf(CheckingBookPage.AnswerText(1));
            Assert.That(answerFromSf, Is.EqualTo(checkerAnswerText), "Answer matches what was set.");

            Log("Shut down second browser.");
            m_Page2.CloseAsync().Wait();
            m_Context2.CloseAsync().Wait();
            m_Browser2.CloseAsync().Wait();

            Log("Admin");

            Log("45.Verify that the answer added by the ‘Community checker’ user appeared");
            Log("   Click on the “Questions and Answers” from the navigation drawer");
            m_User.ClicksOn(PageCommon.CommunityQandA);
            m_User.WaitsForUrl(CheckingBookPage.UrlSuffix);

            Log("   Select the book “Genesis” and Chapter 1 from the dropdown");
            m_User.ClicksOn(CheckingBookPage.BookDropdown);
            m_User.ClicksOn(CheckingBookPage.SelectBook("Matthew"));
            m_User.ClicksOn(CheckingBookPage.ChapterSelect);
            m_User.ClicksOn(CheckingBookPage.SelectChapter(1));

            Log("   If the 'show unread answers' button shows, click it.");
            if (m_User.AsksIsVisible(CheckingBookPage.ShowUnreadAnswersButton))
            {
                Log("   Click the 'show unread answers' button.");
                m_User.ClicksOn(CheckingBookPage.ShowUnreadAnswersButton);
            }

            Log("   Verify that the answer text matches");
            answerFromSf = m_User.GetsTextOf(CheckingBookPage.AnswerText(1));
            Assert.That(answerFromSf, Is.EqualTo(checkerAnswerText), "Answer matches what was set.");

            Log("46.Verify that the ‘Add answer’ button appeared");
            m_User.ClicksOn(CheckingBookPage.SelectQuestion(1));
            m_User.WaitsForVisible(CheckingBookPage.AddAnswerButton);

            Log("47.Click on the ‘Add answer’ button");
            m_User.ClicksOn(CheckingBookPage.AddAnswerButton);

            Log("48.Verify that the ‘Your answer’ text box appears");
            Log("49.Enter the text answer in the ‘Your answer’ text box");
            string adminAnswerText = "This is the admin's answer";
            m_User.SetsTextOfTo(CheckingBookPage.AnswerTextArea, adminAnswerText);

            Log("50.Click on the Save button");
            m_User.ClicksOn(CheckingBookPage.SaveAnswerButton);

            Log("51.Verify that the answer is saved successfully");
            answerFromSf = m_User.GetsTextOf(CheckingBookPage.AnswerText(1));
            Assert.That(answerFromSf, Is.EqualTo(adminAnswerText), "Answer matches what was set.");

            Log("52.Click on the Manage questions from the navigation drawer");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);
            m_User.WaitsForUrl(ManageQuestionsPage.UrlSuffix);

            Log("53.Verify that the Answers count is updated to “2” in the Project stats section");
            m_User.WaitsForVisible(ManageQuestionsPage.AnswerCount);
            string answerCount = m_User.GetsTextOf(ManageQuestionsPage.AnswerCount);
            Assert.That(answerCount, Is.EqualTo("2"), $"Count of answers should be 2, not \"{answerCount}\".");

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK075_AllowAdminsToAnswerQuestions has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK077_TwoBrowsers()
        {
            // Was TestLodge TC246
            Log("In DOK077_TwoBrowsers...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");
            Log("Browser 1");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click the \"Connect\" button for the \"Scripture Forge A\" project.");
            Log("12.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("14.Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("15.Click on the \"Connect\" button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("17.Click on the \"Edit & Review\" from the navigation menu.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("Browser 2");
            Log("18.Open a web browser");
            IPlaywright playwright = Playwright.CreateAsync().Result;
            m_Browser2 = playwright.Chromium.LaunchAsync(BrowserOptions).Result;
            m_Context2 = m_Browser2.NewContextAsync(ContextOptions).Result;

            m_Page2 = m_Context2.NewPageAsync().Result;
            m_User2 = new User(m_Page2);
            m_Task2 = new Task(m_User2, m_Page2);

            Log("19.Open the URL https://qa.scriptureforge.org/");
            Log("20.Click on the \"Log in\" button.");
            Log("21.Click \"Log in with Paratext\" on the login page.");
            Log("22.Verify that the page redirected to the “Authorise Application” page");
            Log("23.Enter the same Paratext email id used in Browser 1 and hit \"Enter\"");
            Log("24.Verify that the page redirected to the “Google sign in” page");
            Log("25.Click the Next button on the “Google sign in” page");
            Log("26.Enter valid password and Click the Next button");
            m_Task2.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("27.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("28.Click the \"Connect\" button for the \"Scriptureforge QA B\" project.");
            Log("29.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("30.Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("31.Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("32.Click on the \"Connect\" button.");
            Log("33.Verify that the project is connected successfully.");
            m_Task2.ConnectToProject(Settings["DraftingProjectName"], null);

            Log("34.Click on the \"Edit & Review\" from the navigation menu.");
            m_User2.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User2.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("35.Click on the Profile icon in the header");
            Log("36.Click on the Logout");
            m_Task2.LogsOut();

            Log("37.Verify that the user is logged out and redirected to https://qa.scriptureforge.org/");
            m_User2.WaitsForUrl(UrlBase, true);

            Log("38.Click on the \"Log in\" button.");
            Log("39.Click \"Log in with Paratext\" on the login page.");
            Log("40.Verify that the page redirected to the “Authorise Application” page");
            Log("41.Enter the same Paratext email id and hit \"Enter\"");
            Log("42.Verify that the page redirected to the “Google sign in” page");
            Log("43.Click the Next button on the “Google sign in” page");
            Log("44.Enter valid password and Click the Next button");
            Log("45.Verify that the user lands on the \"My Projects\" page upon successful login.");
            m_Task2.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("46.Verify that the project “Scriptureforge QA B\" is focused and highlighted");
            m_User2.WaitsFor(() => m_User2.GetsTextOf(ProjectsPage.ActiveProjectName).Contains(Settings["DraftingProjectName"]));

            Log("Browser 1:");
            Log("47.Reload the page");
            m_User.RefreshesPage();

            Log("48.Verify that the user stays on the “Scripture Forge A”");
            Thread.Sleep(TimeSpan.FromSeconds(5));
            Assert.That(m_User.GetsTextOf(PageCommon.ProjectName), Contains.Substring(ProjectName), "Correct project after refresh");

            Log("Browser 2:");
            Log("49.Click on the Profile icon in the header");
            Log("50.Click on the Logout");
            m_Task2.LogsOut();

            Log("51.Verify that the user is logged out and redirected to https://qa.scriptureforge.org/");
            m_User2.WaitsForUrl(UrlBase, true);

            Log("52.Click on the \"Log in\" button.");
            Log("53.Click \"Log in with Paratext\" on the login page.");
            Log("54.Verify that the page redirected to the “Authorise Application” page");
            Log("55.Enter the same valid Paratext email id and hit \"Enter\"");
            Log("56.Verify that the page redirected to the “Google sign in” page");
            Log("57.Click the Next button on the “Google sign in” page");
            Log("58.Enter valid password and Click the Next button");
            Log("59.Verify that the user lands on the \"My Projects\" page upon successful login.");
            m_Task2.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("60.Verify that the project “Scriptureforge QA A\" is now focused and highlighted");
            m_User2.WaitsFor(() => m_User2.GetsTextOf(ProjectsPage.ActiveProjectName).Contains(ProjectName));

            Log("Shut down second browser.");
            m_Page2.CloseAsync().Wait();
            m_Page2 = null;
            m_Context2.CloseAsync().Wait();
            m_Context2 = null;
            m_Browser2.CloseAsync().Wait();
            m_Browser2 = null;

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK077_TwoBrowsers has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK086_NavigatingDuringSync()
        {
            // Was TestLodge TC275
            Log("In DOK086_NavigatingDuringSync...");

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
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the 'My projects' page upon successful login.");
            Log("11.Click 'Connect' on the project 'Sample French'.");
            Log("12.Verify that the page is redirected to the 'Connect Paratext Project' page.");
            Log("13.Select the DBL resources or any project from the Source text(optional) dropdown list.");
            Log("1.Verify that the 'Enable Community Checking' checkbox is checked.");
            Log("15.Click the “Connect” button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("17.    Click on the \"Sync with Paratext\" from the navigation menu.");
            m_User.ClicksOn(PageCommon.Synchronize);

            Log("18.    Verify that the user is navigated to ‘Sync with Paratext’ page");
            m_User.WaitsForUrl(SynchronizePage.UrlSuffix);

            Log("19.    Click on the \"Sync with Paratext\" button");
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.QuickClicks(SynchronizePage.SynchronizeButton);

            Log("20.    Verify that the synchronization starts");
            // We only wait for the very start of synchronization
            m_User.WaitsFor(() => m_User.GetsTextOf(SynchronizePage.ProgressDialogStatus).Contains("Initializing"),
                    300, "Wait for sync to start.");

            Log("21.    Click on the Generate draft from the navigation drawer once the synchronization is started");
            m_User.ClicksOn(PageCommon.TranslateGenerateDraft);
            m_User.WaitsForUrl(DraftGenerationPage.UrlSuffix);

            Log("22.    Verify that the no error appeared");
            // Give error a chance to appear:
            Thread.Sleep(TimeSpan.FromSeconds(2));
            Assert.That(m_User.AsksIsVisible(PageCommon.ProjectErrorDialogTitle), Is.False, "Error should not show.  See Jira SF-3501.");

            Log("23.    Click on the ‘Edit and Review’ from the navigation drawer");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("24.    Verify that the no error appeared");
            // Give error a chance to appear:
            Thread.Sleep(TimeSpan.FromSeconds(2));
            Assert.That(m_User.AsksIsVisible(PageCommon.ProjectErrorDialogTitle), Is.False, "Error should not show.");

            Log("25.    Click on the other pages from the navigation drawer");
            Log("26.    Verify that the no error appeared");
            m_User.ClicksOn(PageCommon.TranslateOverview);
            // Give error a chance to appear:
            Thread.Sleep(TimeSpan.FromSeconds(2));
            Assert.That(m_User.AsksIsVisible(PageCommon.ProjectErrorDialogTitle), Is.False, "Error should not show.");

            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);
            // Give error a chance to appear:
            Thread.Sleep(TimeSpan.FromSeconds(2));
            Assert.That(m_User.AsksIsVisible(PageCommon.ProjectErrorDialogTitle), Is.False, "Error should not show.");

            m_User.ClicksOn(PageCommon.CommunityQandA);
            // Give error a chance to appear:
            Thread.Sleep(TimeSpan.FromSeconds(2));
            Assert.That(m_User.AsksIsVisible(PageCommon.ProjectErrorDialogTitle), Is.False, "Error should not show.");

            m_User.ClicksOn(PageCommon.TranslateGenerateDraft);
            // Give error a chance to appear:
            Thread.Sleep(TimeSpan.FromSeconds(2));
            Assert.That(m_User.AsksIsVisible(PageCommon.ProjectErrorDialogTitle), Is.False, "Error should not show.");

            Log("27.    Click on the \"Sync with Paratext\" from the navigation menu.");
            LocatorClickOptions options = new() { Timeout = 600 * 1000 };
            m_User.ClicksOn(PageCommon.Synchronize, null, options);

            Log("28.    Verify that the Synchronization is successfully completed without any error");
            m_User.WaitsForVisible(SynchronizePage.SynchronizeButton, waitSeconds: 600);

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK086_NavigatingDuringSync has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK088_DeleteNoteOffline()
        {
            // Was TestLodge TC277
            Log("In DOK088_DeleteNoteOffline...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click the \"Connect\" button for the \"Scriptureforge QA\" project.");
            Log("12.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("14.Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("15.Click on the \"Connect\" button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("17.Click on the \"Edit & Review\" from the navigation menu.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("18.Select the book “Genesis” and Chapter “1” from the dropdown.");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Matthew"));

            m_User.ClicksOn(TranslatePage.ChapterSelector);
            m_User.ClicksOn(TranslatePage.SelectChapter(1));

            // Give JavaScript for the page time to load...
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("19.Click on the 1st verse.");
            m_User.ClicksOn(TranslatePage.TargetVerseText(1, 1));

            Log("20.Verify that the ‘Add comment’ (fab)button is appeared");
            m_User.WaitsForVisible(TranslatePage.AddCommentButton);

            Log("21.Click on the ‘Add comment’ button");
            m_User.WaitsForVisible(TranslatePage.AddCommentButton);
            m_User.ClicksOn(TranslatePage.AddCommentButton);

            Log("22.Verify that the SF note dialog appeared");
            m_User.WaitsForVisible(TranslatePage.AddCommentLabel);

            Log("23.Enter the text in the ‘Your comment’ text box");
            m_User.SetsTextOfTo(TranslatePage.AddCommentTextArea, "I have a query.");

            Log("24.Click on the Save button");
            m_User.ClicksOn(TranslatePage.CommentSaveButton);

            Log("25.Verify that the SF note(star icon) appeared on the 1st verse");
            m_User.WaitsForVisible(TranslatePage.TargetVerseNote(1, 1));

            // We need to show the note while online for it to show when offline
            Log("   Click on the SF note(star icon)");
            m_User.ClicksOn(TranslatePage.TargetVerseNote(1, 1));

            Log("   Verify that the SF note dialog is opened");
            m_User.WaitsForVisible(TranslatePage.NotesDialog);

            Log("   Verify that the SF note text shows");
            Assert.That(m_User.GetsTextOf(TranslatePage.NoteTextText), Contains.Substring("I have a query."), "Note text appears");

            Log("   Close the note");
            m_User.ClicksOn(TranslatePage.NoteCloseButton);

            // If there is a progress bar, wait for it to go away before we go offline
            m_Task.WaitForProgressToFinish();

            Log("26.Turn off the Internet connection");
            m_Context.SetOfflineAsync(true).Wait();

            Log("27.Verify that the offline symbol appears on the ‘Avatar’ icon in the header");
            m_User.WaitsForVisible(PageCommon.OfflineIcon);

            Log("28.Click on the SF note(star icon)");
            m_User.ClicksOn(TranslatePage.TargetVerseNote(1, 1));

            Log("29.Verify that the SF note dialog is opened");
            m_User.WaitsForVisible(TranslatePage.NotesDialog);

            Log("30.Click on the delete note icon");
            m_User.ClicksOn(TranslatePage.NoteDeleteButton);

            Log("31.Verify that the ‘Permanently delete this comment ?’ confirmation dialog appears");
            m_User.WaitsForVisible(TranslatePage.NoteConfirmTitle);
            Assert.That(m_User.GetsTextOf(TranslatePage.NoteConfirmTitle), Contains.Substring("Permanently delete this comment?"), "Confirm dialog appears");

            Log("32.Click on the ‘Delete’ button");
            m_User.ClicksOn(TranslatePage.NoteConfirmDeleteButton);

            Log("33.Verify that the SF note(star icon) is disappeared");
            m_User.WaitsFor(() => m_User.AsksIsVisible(TranslatePage.TargetVerseNote(1, 1)) == false);

            Log("34.Turn on the internet connection");
            m_Context.SetOfflineAsync(false).Wait();

            Log("35.Verify that the offline symbol disappeared on the ‘Avatar’ icon in the header");
            m_User.WaitsFor(() => m_User.AsksIsVisible(PageCommon.OfflineIcon) == false);

            Log("36.Reload the webpage");
            m_User.RefreshesPage();

            Log("37.Verify that the SF note icon does not appear.");
            // Give it a chance to go away:
            Thread.Sleep(TimeSpan.FromSeconds(5));
            Assert.That(m_User.AsksIsVisible(TranslatePage.TargetVerseNote(1, 1)), Is.False, "Note icon should not reappear");

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK088_DeleteNoteOffline has completed!");
        }

        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK097_UnformattedChapter()
        {
            // Was TestLodge TC286
            Log("In DOK097_UnformattedChapter...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");
            // Setup step 29 is unique to this test case:
            // Change the chapter into unformatted one by adding “(1)nviar” in the verse 1
            // I added that text, but it didn't make any difference.

            Log("Open a web browser");
            Log("Open the URL https://qa.scriptureforge.org/ ");
            Log("Click on the \"Log in\" button.");
            Log("Click \"Log in with Paratext\" on the login page.");
            Log("Verify that the page redirected to the “Authorise Application” page");
            Log("Enter valid Paratext email id and hit \"Enter\"");
            Log("Verify that the page redirected to the “Google sign in” page");
            Log("Click the Next button on the “Google sign in” page");
            Log("Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("Click the \"Connect\" button for the \"Scriptureforge QA\" project.");
            Log("Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("Click on the \"Connect\" button.");
            Log("Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("Navigate to the \"Edit & Review\" page");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("Select the book of Genesis and chapter 1 from the dropdown.");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Matthew"));
            m_User.ClicksOn(TranslatePage.ChapterSelector);
            m_User.ClicksOn(TranslatePage.SelectChapter(7));

            Log("Verify that the warning message ‘This chapter cannot be edited because the formatting is invalid.Please fix the formatting in Paratext.’ appeared above the quill box");
            m_User.WaitsForVisible(TranslatePage.AppNotice);
            string notice = m_User.GetsTextOf(TranslatePage.AppNotice);
            Assert.That(notice, Contains.Substring("This chapter cannot be edited because the formatting is invalid"), "Notice should indicate formatting issue");

            Log("Click on the verse box that has an unformatted line");
            m_User.ClicksOn(TranslatePage.TargetVerseText(7, "1(1)"), first: true);

            Log("Verify that the “Add Comment” button appeared");
            m_User.WaitsForVisible(TranslatePage.AddCommentButton);

            Log("Click on the ‘Add comment’ button");
            m_User.ClicksOn(TranslatePage.AddCommentButton);

            Log("Verify that the SF note dialog appeared");
            m_User.WaitsForVisible(TranslatePage.AddCommentLabel);

            Log("Enter the text content in the ‘Your comment’ text box");
            string myComment = "This verse has issues!";
            m_User.SetsTextOfTo(TranslatePage.AddCommentTextArea, myComment);

            Log("Click on the Save button.");
            m_User.ClicksOn(TranslatePage.CommentSaveButton);

            Log("Verify that the SF note is added to the verse.");
            m_User.WaitsForVisible(TranslatePage.TargetVerseNote(7, "1(1)"));

            Log("Verify that the text content is displayed when hovering over the ‘SF note’ icon");
            string title = m_User.GetsAttributeOf(TranslatePage.TargetVerseNote(7, "1(1)"), "title");
            Assert.That(title, Is.EqualTo(myComment), "Comment should show when hover over note.");

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK097_UnformattedChapter has completed!");
        }


        /// <dokimiondate>8/15/25</dokimiondate>
        [Test]
        [Category("Can't Do")]
        public void DOK106_PersistTabs()
        {
            // Was TestLodge TC295
            Log("In DOK106_PersistTabs...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click the \"Connect\" button for the \"Scriptureforge QA\" project.");
            Log("12.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("14.Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("15.Click on the \"Connect\" button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("17.Click on the Settings page");
            m_User.ClicksOn(PageCommon.Settings);
            m_User.WaitsForUrl(SettingsPage.UrlSuffix);

            Log("18.Check the “Enable Biblical Terms” option under the Translate section");
            m_User.ClicksOn(SettingsPage.EnableBiblicalTermsCheckbox);

            Log("19.Click on the \"Edit & Review\" from the navigation menu.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("20.Click on the plus button in the source project tab");
            m_User.ClicksOn(TranslatePage.SourceAddTab);

            Log("21.Verify that the History, Biblical Terms and Resource button appeared");
            m_User.WaitsForVisible(TranslatePage.HistoryChoice);
            m_User.WaitsForVisible(TranslatePage.BiblicalTermsChoice);
            m_User.WaitsForVisible(TranslatePage.ResourceChoice);

            Log("22.Click on the History button");
            m_User.ClicksOn(TranslatePage.HistoryChoice);

            Log("23.Verify that the History tab appeared beside the source project tab");
            m_User.WaitsForVisible(TranslatePage.SourcePane + TranslatePage.HistoryTab);

            Log("24.Reload the page");
            m_User.RefreshesPage();

            Log("25.Verify that the history tab remains unclosed");
            // Give it a chance to go away
            Thread.Sleep(TimeSpan.FromSeconds(5));
            m_User.WaitsForVisible(TranslatePage.SourcePane + TranslatePage.HistoryTab);

            Log("26.Navigate to different book / chapter by clicking on the dropdown");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Mark"));

            Log("27.Verify that the opened history tab remains unclosed");
            // Give it a chance to go away
            Thread.Sleep(TimeSpan.FromSeconds(5));
            m_User.WaitsForVisible(TranslatePage.SourcePane + TranslatePage.HistoryTab);

            Log("28.Open an history tab in the target project tab by clicking plus button");
            m_User.ClicksOn(TranslatePage.TargetAddTab);
            m_User.WaitsForVisible(TranslatePage.HistoryChoice);
            m_User.ClicksOn(TranslatePage.HistoryChoice);
            m_User.WaitsForVisible(TranslatePage.TargetPane + TranslatePage.HistoryTab);

            Log("29.Drag the opened history tab from target project to source project");
            // TODO: This doesn't work!!!
            m_User.DragFromTo(TranslatePage.TargetPane + TranslatePage.HistoryTab, TranslatePage.SourceAddTab);

            Log("30.Verify that the history tab in the target project removed and attached to the source project");
            Log("31.Verify that no blank page appeared after moved the history tab from target to source project");
            // TODO


            Assert.Fail("This test is incomplete");

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK106_PersistTabs has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK107_NoteWithSymbols()
        {
            // Was TestLodge TC296
            Log("In DOK107_NoteWithSymbols...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click the \"Connect\" button for the \"Scriptureforge QA\" project.");
            Log("12.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("14.Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("15.Click on the \"Connect\" button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("17.Click on the \"Edit & Review\" from the navigation menu.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("18.Click on the Share button above source pane");
            Log("19.Verify that the ‘Share Scriptureforge QA’ dialog appears");
            Log("20.Click on the change button on the “Anyone with the link can” ");
            Log("21.Select the ‘Commenter’ role");
            Log("22.Click on the change button on the “Invitation will be shared in ____”");
            Log("23.Select the language “English(US)”");
            Log("24.Click on the “Copy Link” button");
            Log("25.Verify that the snack bar message “Link copied to clipboard” appears");
            string link = m_Task.GetLink(TranslatePage.ShareButton, ShareDialog.CommenterChoice);

            Log("Commenter");
            Log("26.Open a web browser");
            IPlaywright playwright = Playwright.CreateAsync().Result;
            m_Browser2 = playwright.Chromium.LaunchAsync(BrowserOptions).Result;
            m_Context2 = m_Browser2.NewContextAsync(ContextOptions).Result;

            m_Page2 = m_Context2.NewPageAsync().Result;
            m_User2 = new User(m_Page2);
            m_Task2 = new Task(m_User2, m_Page2);

            Log("27.Open the invite URL copied by the Admin");
            Log("28.Verify that the user lands on the Join project page");
            Log("29.Enter the user name in the Name input field");
            Log("30.Click on the Join button");
            m_Task2.LogsInWithLink(Settings["CheckerName"], link, TranslatePage.UrlSuffix);

            Log("31.Verify that the user joined the project successfully");
            m_User2.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectName).Contains(Settings["ProjectName"]));

            Log("32.Click on the ‘Edit and Review’ from the navigation menu");
            m_User2.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User2.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("33.Select the book “Genesis” and chapter “1” from the dropdown menu");
            m_User2.ClicksOn(TranslatePage.BookSelector);
            m_User2.ClicksOn(TranslatePage.SelectBook("Matthew"));

            m_User2.ClicksOn(TranslatePage.ChapterSelector);
            m_User2.ClicksOn(TranslatePage.SelectChapter(3));

            // Give JavaScript for the page time to load...
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("34.Click on the verse 1");
            m_User2.ClicksOn(TranslatePage.TargetVerseText(3, 1));

            Log("35.Verify that the Add comment(fab) button appears");
            m_User2.WaitsForVisible(TranslatePage.AddCommentButton);

            Log("36.Click on the Add comment(fab) button");
            m_User2.WaitsForVisible(TranslatePage.AddCommentButton);
            m_User2.ClicksOn(TranslatePage.AddCommentButton);

            Log("37.Enter the text comment as “I have a query in < SF project >” in the ‘Your comment’ text box");
            m_User2.WaitsForVisible(TranslatePage.AddCommentLabel);
            m_User2.SetsTextOfTo(TranslatePage.AddCommentTextArea, "I have a query in < SF project >");

            Log("38.Click on the ‘Save’ button");
            m_User2.ClicksOn(TranslatePage.CommentSaveButton);

            Log("39.Verify that the SF note(star) icon appeared without any error");
            m_User2.WaitsForVisible(TranslatePage.TargetVerseNote(3, 1));

            m_Page2.CloseAsync().Wait();
            m_Page2 = null;
            m_Context2.CloseAsync().Wait();
            m_Context2 = null;
            m_Browser2.CloseAsync().Wait();
            m_Browser2 = null;

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK107_NoteWithSymbols has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK109_LegacyStudyBibleSupport()
        {
            // Was TestLodge TC298
            Log("In DOK109_LegacyStudyBibleSupport...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");
			
            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click the \"Connect\" button for the \"Scriptureforge QA\" project.");
            Log("12.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resource ‘GMEngSB’ as the source in the ‘Source text’ field");
            Log("14.Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("15.Click on the \"Connect\" button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, "GMEngSB");

            Log("17.Click on the \"Edit & Review\" from the navigation menu.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("18.Click on the SF logo icon in the header");
            m_User.ClicksOn(PageCommon.SFLogo);

            Log("19.Verify that the user is redirected to the ‘My Projects’ page");
            m_User.WaitsForUrl(ProjectsPage.UrlSuffix, false, 120);

            Log("20.Verify that the DBL source ‘GMEngSB’ appeared in the ‘Digital Bible Library resources’ list");
            m_User.WaitsForVisible(ProjectsPage.ProjectShortName("GMEngSB"));

            Log("21.Click on the DBL source ‘GMEngSB’");
            m_User.ClicksOn(ProjectsPage.ProjectShortName("GMEngSB"));

            Log("22.Verify that the user is able to open the DBL source ‘GMEngSB’");
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectShortName).Contains("GMEngSB"));

            Log("23.Click on the ‘Overview’ from the navigation menu");
            m_User.ClicksOn(PageCommon.TranslateOverview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("24.Verify that all the books in the ‘GMEngSB’ DBL source are listed");
            m_OldTestament[16] = "Esther (Hebrew)";
            m_OldTestament[26] = "Daniel (Hebrew)";
            for (int i = 1; i <= 66; i++)
            {
                string bookName = m_User.GetsTextOf(TranslatePage.BookName(i));
                bool inOT = m_OldTestament.Contains(bookName);
                bool inNT = m_NewTestament.Contains(bookName);
                Assert.That(inOT || inNT, Is.True, $"{bookName} is in one of the testaments.");
            }
            m_OldTestament[16] = "Esther";
            m_OldTestament[26] = "Daniel";

            Log("   Re-open the standard project.");
            Log("   Click on the SF logo icon in the header");
            m_User.ClicksOn(PageCommon.SFLogo);

            Log("   Verify that the user is redirected to the ‘My Projects’ page");
            m_User.WaitsForUrl(ProjectsPage.UrlSuffix, false, 120);

            Log("   Click on the standard project");
            m_User.ClicksOn(ProjectsPage.ProjectShortName(Settings["ProjectShortName"]));

            Log("   Verify that the user is able to open the standard project");
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectShortName).Contains(Settings["ProjectShortName"]));

            Log("   Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK109_LegacyStudyBibleSupport has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK115_BadLinkMessage()
        {
            // Was TestLodge TC304
            Log("In DOK115_BadLinkMessage...");

            Log("   Log out so we can do step 4.");
            m_Task.LogsOut();

            Log("1. Open the URL https://qa.scriptureforge.org/join/0000/");
            m_User.GoesToUrl("https://qa.scriptureforge.org/join/0000/");

            Log("2. Verify that the warning dialog appears with message “The project link is invalid. Please contact the person who sent you the link and ask for a new one.”");
            m_User.WaitsForVisible(PageCommon.ErrorMessage);
            Assert.That(m_User.GetsTextOf(PageCommon.ErrorMessage), Contains.Substring("The project link is invalid. Please contact the person who sent you the link and ask for a new one."));

            Log("3. Click on the Close button");
            m_User.ClicksOn(PageCommon.CloseButton);

            Log("4. Verify that the user is redirected to the Scriptureforge home page");
            m_User.WaitsForUrl(SFTests.UrlBase, true);

            Log("DOK115_BadLinkMessage has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK116_UsedLinkMessage()
        {
            // Was TestLodge TC305
            Log("In DOK116_UsedLinkMessage...");

            Log("Setup steps:");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Admin(Browser 1)");
            Log("Open a web browser");
            Log("Open the URL https://qa.scriptureforge.org/");
            Log("Click on the \"Log in\" button.");
            Log("Click \"Log in with Paratext\" on the login page.");
            Log("Verify that the page redirected to the “Authorise Application” page");
            Log("Enter valid Paratext email id and hit \"Enter\"");
            Log("Verify that the page redirected to the “Google sign in” page");
            Log("Click the Next button on the “Google sign in” page");
            Log("Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("Click the \"Connect\" button for the \"Scriptureforge QA\" project.");
            Log("Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("Click on the \"Connect\" button.");
            Log("Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("Click on the \"Edit & Review\" from the navigation menu.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("Select the book “Genesis” and Chapter 1 from the dropdown.");
            m_User.ClicksOn(CheckingBookPage.BookDropdown);
            m_User.ClicksOn(CheckingBookPage.SelectBook("Matthew"));
            m_User.ClicksOn(CheckingBookPage.ChapterSelect);
            m_User.ClicksOn(CheckingBookPage.SelectChapter(1));

            Log("Click on the ‘Share’ button above editor pane");
            m_User.ClicksOn(CheckingBookPage.ShareButton);

            Log("Verify that the Share project dialog box appeared");
            m_User.WaitsForVisible(ShareDialog.DialogTitle);

            Log("Select the ‘Link can be used by’ as “One recipient”");
            m_User.ClicksOn(ShareDialog.ChangeNumLinkUsersButton);
            m_User.WaitsForVisible(ShareDialog.OnlyRecipientChoice);
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            m_User.ClicksOn(ShareDialog.OnlyRecipientChoice);

            Log("Select the invitation language as “English - UK”");
            m_User.WaitsForVisible(ShareDialog.ChangeLanguageButton);
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            m_User.ClicksOn(ShareDialog.ChangeLanguageButton);

            m_User.WaitsForVisible(ShareDialog.EnglishUSChoice);
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            m_User.ClicksOn(ShareDialog.EnglishUSChoice);

            Log("Click on the Copy button");
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            m_User.ClicksOn(ShareDialog.CopyLinkButton);

            Log("Verify that the ‘Link Copied to the clipboard’ message appeared in the snackbar");
            m_User.WaitsForVisible(PageCommon.SnackBar);
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            string text = m_User.GetsTextOf(PageCommon.SnackBar);
            Assert.That(text.Contains("Link copied to clipboard"));

            SFTests.Log("   Get link from clipboard");
            string? link = m_Page.EvaluateAsync<string>("navigator.clipboard.readText()").Result;
            if (link == null)
            {
                Assert.Fail("We should have a non-null link.");
            }
            Assert.That(link, Is.Not.Empty, "We have a valid link.");

            SFTests.Log("     Link retrieved from clipboard: " + link);

            SFTests.Log("   Click the Share dialog close button");
            m_User.ClicksOn(ShareDialog.CloseButton);

            SFTests.Log("   Wait for dialog to close");
            m_User.WaitsFor(() => false == m_User.AsksIsVisible(ShareDialog.DialogTitle));

            Log("Viewer 1(Browser 2)");
            Log("Open a web browser");
            IPlaywright playwright = Playwright.CreateAsync().Result;
            m_Browser2 = playwright.Chromium.LaunchAsync(BrowserOptions).Result;
            m_Context2 = m_Browser2.NewContextAsync(ContextOptions).Result;

            m_Page2 = m_Context2.NewPageAsync().Result;
            m_User2 = new User(m_Page2);
            m_Task2 = new Task(m_User2, m_Page2);

            Log("Open the invite URL copied by the Admin");
            Log("Verify that the user lands on the Join project page");
            Log("Enter the user name in the Name input field");
            Log("Click on the Join button");
            Log("Verify that the user joined the project successfully");
#pragma warning disable CS8604  // We check for null above
            m_Task2.LogsInWithLink(Settings["CheckerName"], link, TranslatePage.UrlSuffix);
#pragma warning restore CS8604

            Log("Shut down second browser.");
            m_Page2.CloseAsync().Wait();
            m_Page2 = null;
            m_Context2.CloseAsync().Wait();
            m_Context2 = null;
            m_Browser2.CloseAsync().Wait();
            m_Browser2 = null;

            Log("Viewer 2(Browser 3)");
            Log("Open a web browser");
            m_Browser2 = playwright.Chromium.LaunchAsync(BrowserOptions).Result;
            m_Context2 = m_Browser2.NewContextAsync(ContextOptions).Result;

            m_Page2 = m_Context2.NewPageAsync().Result;
            m_User2 = new User(m_Page2);
            m_Task2 = new Task(m_User2, m_Page2);

            Log("Open the invite URL copied by the Admin");
            m_User2.GoesToUrl(link);

            Log("Verify that the warning dialog appears with message “The project link has already been used by another user.Please contact the person who sent you the link and ask for a new one.”");
            m_User2.WaitsForVisible(PageCommon.ErrorMessage);
            Assert.That(m_User2.GetsTextOf(PageCommon.ErrorMessage), Contains.Substring("The project link has already been used by another user. Please contact the person who sent you the link and ask for a new one."));

            Log("Click on the Close button");
            m_User2.ClicksOn(PageCommon.CloseButton);

            Log("Verify that the user is redirected to the Scriptureforge home page");
            m_User2.WaitsForUrl(SFTests.UrlBase, true);

            Log("Shut down third browser.");
            m_Page2.CloseAsync().Wait();
            m_Page2 = null;
            m_Context2.CloseAsync().Wait();
            m_Context2 = null;
            m_Browser2.CloseAsync().Wait();
            m_Browser2 = null;


            Log("Cleanup steps:");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();


            Log("DOK116_UsedLinkMessage has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK117_RevertHistory()
        {
            // Was TestLodge TC306
            Log("In DOK117_RevertHistory...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("If the chapter we want has some text, clear it out.");

            Log("Log in");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("Connect to our project.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("Click on the \"Edit & Review\" from the navigation menu.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("Select the book “Genesis” and Chapter 1 from the dropdown.");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Matthew"));

            m_User.ClicksOn(TranslatePage.ChapterSelector);
            m_User.ClicksOn(TranslatePage.SelectChapter(1));

            string newText1 = "This is my text for verse 1.";
            string newText2 = "This is more text for verse two.";
            string newText3 = "This is my final text for verse three.";

            bool changed = false;
            for (int i = 1; i <= 3; i++)
            {
                string originalText = m_User.GetsTextOf(TranslatePage.TargetVerseText(1, i));
                if (originalText.Contains("This is "))
                {
                    Log($"Clear out text for verse {i}.");
                    m_User.ClearTextOf(TranslatePage.TargetVerseText(1, i));
                    Thread.Sleep(TimeSpan.FromSeconds(2));
                    changed = true;
                }
            }

            if (changed)
            {
                Log("Navigate to the \"Sync with Paratext\" page.");
                m_User.ClicksOn(PageCommon.Synchronize);
                m_User.WaitsForUrl(SynchronizePage.UrlSuffix);

                Log("Click the \"Sync with Paratext\" button.");
                Thread.Sleep(TimeSpan.FromSeconds(1));
                m_User.QuickClicks(SynchronizePage.SynchronizeButton);

                Log("Verify that the synchronization has completed successfully without any errors.");
                m_User.WaitsForVisible(SynchronizePage.SynchronizeSuccessMessage, waitSeconds: 600);

                Log("Wait for message to go away");
                m_User.WaitsFor(() => false == m_User.AsksIsVisible(SynchronizePage.SynchronizeSuccessMessage));

                Log("Delete the project.");
                TryToDeleteCurrentProject();
            }


            Log("Action Steps:");
            Log("Open a web browser");
            Log("Open the URL https://qa.scriptureforge.org/");
            Log("Click on the \"Log in\" button.");
            Log("Click \"Log in with Paratext\" on the login page.");
            Log("Verify that the page redirected to the “Authorise Application” page");
            Log("Enter valid Paratext email id and hit \"Enter\"");
            Log("Verify that the page redirected to the “Google sign in” page");
            Log("Click the Next button on the “Google sign in” page");
            Log("Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("Click the \"Connect\" button for the \"Scriptureforge QA\" project.");
            Log("Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("Click on the \"Connect\" button.");
            Log("Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("Click on the \"Edit & Review\" from the navigation menu.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("Select the book “Genesis” and Chapter 1 from the dropdown.");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Matthew"));

            m_User.ClicksOn(TranslatePage.ChapterSelector);
            m_User.ClicksOn(TranslatePage.SelectChapter(1));

            Log("Verify that all the verses are empty");
            // "Empty" verses have some strange content.
            // I get whatever &nbsp; translates to in Unicode?
            // So, just make sure they don't have what we will insert.
            string originalText1 = m_User.GetsTextOf(TranslatePage.TargetVerseText(1, 1)).Trim();
            Assert.That(originalText1.Contains(newText1), Is.False, $"{originalText1} should not contain {newText1}");

            string originalText2 = m_User.GetsTextOf(TranslatePage.TargetVerseText(1, 2)).Trim();
            Assert.That(originalText2.Contains(newText2), Is.False, $"{originalText2} should not contain {newText2}");

            string originalText3 = m_User.GetsTextOf(TranslatePage.TargetVerseText(1, 3)).Trim();
            Assert.That(originalText3.Contains(newText3), Is.False, $"{originalText3} should not contain {newText3}");

            Log("Enter the text content in verse 1, verse 2, and verse 3.");
            m_User.PressKeysOn(TranslatePage.TargetVerseText(1, 1), newText1);
            Thread.Sleep(TimeSpan.FromSeconds(2));

            m_User.PressKeysOn(TranslatePage.TargetVerseText(1, 2), newText2);
            Thread.Sleep(TimeSpan.FromSeconds(2));

            m_User.PressKeysOn(TranslatePage.TargetVerseText(1, 3), newText3);
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("Click on the Add tab(‘+’) button on the source pane");
            m_User.ClicksOn(TranslatePage.SourceAddTab);

            Log("Verify that the History option is listed in the tab list");
            m_User.WaitsForVisible(TranslatePage.HistoryChoice);

            Log("Click on the ‘History’");
            m_User.ClicksOn(TranslatePage.HistoryChoice);

            Log("Verify that the History tab is opened in the source pane");
            m_User.WaitsForVisible(TranslatePage.HistoryTab);

            Log("Verify that the ‘Version history’ dropdown is displayed");
            m_User.WaitsForVisible(TranslatePage.HistoryChooser);

            Log("Click on the ‘Version history’ dropdown");
            m_User.ClicksOn(TranslatePage.HistoryChooser);

            Log("Verify that all the previous history versions are listed");
            Assert.That(m_User.GetsCountOf(TranslatePage.HistoryEntryForCounting), Is.GreaterThan(4),
                "There should be many history entries");

            Log("Click on the previous history version");
            m_User.ClicksOn(TranslatePage.HistoryEntry(2));

            Log("Verify that the ‘Restore this version’ button is displayed and enabled");
            Thread.Sleep(TimeSpan.FromSeconds(2));
            // It's always visible and enabled?

            Log("Click on the ‘Restore this version’");
            m_User.ClicksOn(TranslatePage.HistoryRestoreButton);

            Log("Verify that the confirmation dialog appears with the message ‘Are you sure you want to restore this chapter to the selected revision ?’");
            m_User.WaitsForVisible(TranslatePage.HistoryConfirmRestoreDialogTitle);
            string title = m_User.GetsTextOf(TranslatePage.HistoryConfirmRestoreDialogTitle);
            Assert.That(title, Contains.Substring("Are you sure you want to restore this chapter to the selected revision?"), "Title should be correct");

            Log("Click on the ‘Restore’ button to confirm restoration");
            m_User.ClicksOn(TranslatePage.HistoryConfirmRestoreButton);

            Log("Verify that the snackbar appeared with the message ‘Successfully restored previous version’");
            m_User.WaitsForVisible(TranslatePage.HistoryMessage);
            m_User.WaitsFor(() => m_User.AsksIsVisible(TranslatePage.HistoryMessage) == false);

            Log("Verify that the text content added in verse 1, verse 2, and verse 3 is removed");
            string currentText1 = m_User.GetsTextOf(TranslatePage.TargetVerseText(1, 1)).Trim();
            Assert.That(currentText1, Is.EqualTo(originalText1), $"Original text should be restored");

            string currentText2 = m_User.GetsTextOf(TranslatePage.TargetVerseText(1, 2)).Trim();
            Assert.That(currentText2, Is.EqualTo(originalText2), $"Original text should be restored");

            string currentText3 = m_User.GetsTextOf(TranslatePage.TargetVerseText(1, 3)).Trim();
            Assert.That(currentText3, Is.EqualTo(originalText3), $"Original text should be restored");

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK117_RevertHistory has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK119_OpenResourceAsTab()
        {
            // Was TestLodge TC308
            Log("In DOK119_OpenResourceAsTab...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click the \"Connect\" button for the \"Scriptureforge QA\" project.");
            Log("12.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("14.Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("15.Click on the \"Connect\" button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("Click on the \"Edit & Review\" from the navigation menu.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            // If there is a progress bar, wait for it to go away before we go offline
            m_Task.WaitForProgressToFinish();

            Log("Turn off the internet connection");
            m_Context.SetOfflineAsync(true).Wait();

            Log("Verify that the offline symbol appeared on the user avatar icon in the header");
            m_User.WaitsForVisible(PageCommon.OfflineIcon);

            Log("Click on “Add tab” (+) in the source pane");
            m_User.ClicksOn(TranslatePage.SourceAddTab);

            Log("Verify that the  “Resources…” button is not available offline");
            m_User.WaitsForVisible(TranslatePage.HistoryChoice);
            Assert.That(m_User.AsksIsVisible(TranslatePage.ResourceChoice), Is.False, "Resource option does not appear");

            Log("Turn \"On\" the internet connection");
            m_Context.SetOfflineAsync(false).Wait();

            Log("Verify that the offline symbol disappeared on the user avatar icon in the header");
            m_User.WaitsFor(() => m_User.AsksIsVisible(PageCommon.OfflineIcon) == false);

            Log("Verify that the “Resources…” button is available");
            m_User.WaitsForVisible(TranslatePage.ResourceChoice);

            Log("Click on “Resources…” ");
            m_User.ClicksOn(TranslatePage.ResourceChoice);

            Log("Verify that the “Open Resource Tab” dialog box appeared");
            m_User.WaitsForVisible(TranslatePage.OpenResourceTabTitle);

            Log("Click on “Project or resource” input field");
            m_User.ClicksOn(TranslatePage.OpenResourceTabDropdown);

            Log("Verify that list of Projects and DBL resources are appeared");
            m_User.WaitsForVisible(TranslatePage.OpenResourceTabSelector(1));

            Log("Type the text ‘EASY’ in the ‘Project or resource’ input field");
            m_User.SetsTextOfTo(TranslatePage.OpenResourceTabInput, "EASY");

            Log("Click on the DBL resource ‘EASY’");
            string resourceName = m_User.GetsTextOf(TranslatePage.OpenResourceTabSelector(1));
            Assert.That(resourceName, Contains.Substring("EasyEnglish Bible"), "Right resource shows at top of list.");
            m_User.ClicksOn(TranslatePage.OpenResourceTabSelector(1));

            Log("Verify that the resource is selected in the input field");
            resourceName = m_User.GetsInputValueOf(TranslatePage.OpenResourceTabInput);
            Assert.That(resourceName, Contains.Substring("EasyEnglish Bible"), "Right resource is selected.");

            Log("Click on the Select button");
            m_User.ClicksOn(TranslatePage.OpenResourceTabSelectButton);

            Log("Verify that the resource starts loading");
            // TODO...

            Log("Verify that Resource tab is displayed after Successful loading");
            Log("Verify that the resource tab added is named as ‘EASY’");
            m_User.WaitsForVisible(TranslatePage.ResourceTab("EASY"));

            Log("Click on “Add tab” (+) button in the target pane");
            m_User.ClicksOn(TranslatePage.TargetAddTab);

            Log("Verify that the “Resources…” button is available");
            m_User.WaitsForVisible(TranslatePage.ResourceChoice);

            Log("Click on “Resources…” ");
            m_User.ClicksOn(TranslatePage.ResourceChoice);

            Log("Verify that the “Open Resource Tab” dialog box appeared");
            m_User.WaitsForVisible(TranslatePage.OpenResourceTabTitle);

            Log("Click on “Project or resource” input field");
            m_User.ClicksOn(TranslatePage.OpenResourceTabDropdown);
            m_User.WaitsForVisible(TranslatePage.OpenResourceTabSelector(1));

            Log("Type the text ‘EASY’ in the ‘Project or resource’ input field");
            m_User.SetsTextOfTo(TranslatePage.OpenResourceTabInput, "EASY");

            Log("Verify that already opened Resource project is not listed in the list");
            resourceName = m_User.GetsTextOf(TranslatePage.OpenResourceTabSelector(1));
            Assert.That(resourceName.Contains("EasyEnglish Bible"), Is.False, "Already open resource does not show at top of list.");

            Log("Click the Cancel button on the “Open Resource Tab” dialog");
            // Click on whatever is first so that the cancel button shows
            m_User.ClicksOn(TranslatePage.OpenResourceTabSelector(1));
            m_User.ClicksOn(TranslatePage.OpenResourceTabCancelButton);

            Log("Click on the ‘x’ on the resource tab ‘EASY’");
            m_User.ClicksOn(TranslatePage.SourceCloseTab(2));

            Log("Verify that the resource tab is closed");
            m_User.WaitsFor(() => m_User.AsksIsVisible(TranslatePage.ResourceTab("EASY")) == false);

            Log("Click on the “Add tab” (+) button in the target pane");
            m_User.ClicksOn(TranslatePage.TargetAddTab);

            Log("Click on the “Resources…” ");
            m_User.ClicksOn(TranslatePage.ResourceChoice);

            Log("Click on “Project or resource” input field");
            m_User.ClicksOn(TranslatePage.OpenResourceTabDropdown);
            m_User.WaitsForVisible(TranslatePage.OpenResourceTabSelector(1));

            Log("Select a project ‘EASY’ that is already loaded before");
            m_User.SetsTextOfTo(TranslatePage.OpenResourceTabInput, "EASY");
            resourceName = m_User.GetsTextOf(TranslatePage.OpenResourceTabSelector(1));
            Assert.That(resourceName, Contains.Substring("EasyEnglish Bible"), "Right resource shows at top of list.");
            m_User.ClicksOn(TranslatePage.OpenResourceTabSelector(1));
            m_User.ClicksOn(TranslatePage.OpenResourceTabSelectButton);

            Log("Verify that Resource tab should open immediately without taking much time");
            m_User.WaitsForVisible(TranslatePage.ResourceTab("EASY"));

            Log("Verify that the user is able to open a resource tab in Mobile UI");
            Log("    Close resource tab so we can open it in Mobile UI");
            m_User.ClicksOn(TranslatePage.TargetCloseTab(2));

            Log("    Set the ViewPort to emulate a mobile device.");
            m_Page.SetViewportSizeAsync(MobileWidth, MobileHeight).Wait();

            Log("    Click on the “Add tab” (+) button in the target pane");
            m_User.ClicksOn(TranslatePage.TargetAddTab);

            Log("    Click on the “Resources…” ");
            m_User.ClicksOn(TranslatePage.ResourceChoice);

            Log("    Click on “Project or resource” input field");
            m_User.ClicksOn(TranslatePage.OpenResourceTabDropdown);
            m_User.WaitsForVisible(TranslatePage.OpenResourceTabSelector(1));

            Log("    Select a project ‘EASY’ that is already loaded before");
            m_User.SetsTextOfTo(TranslatePage.OpenResourceTabInput, "EASY");
            resourceName = m_User.GetsTextOf(TranslatePage.OpenResourceTabSelector(1));
            Assert.That(resourceName, Contains.Substring("EasyEnglish Bible"), "Right resource shows at top of list.");
            m_User.ClicksOn(TranslatePage.OpenResourceTabSelector(1));
            m_User.ClicksOn(TranslatePage.OpenResourceTabSelectButton);

            Log("    Verify that Resource tab should open immediately without taking much time");
            m_User.WaitsForVisible(TranslatePage.ResourceTab("EASY"));

            Log("    Restore the ViewPort to desktop dimensions.");
            m_Page.SetViewportSizeAsync(DesktopWidth, DesktopHeight).Wait();

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK119_OpenResourceAsTab has completed!");
        }

        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK121_DontImportOffline()
        {
            // Was TestLodge TC310
            Log("In DOK121_DontImportOffline...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click the \"Connect\" button for the \"Scriptureforge QA\" project.");
            Log("12.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("14.Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("15.Click on the \"Connect\" button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            // If there is a progress bar, wait for it to go away before we go offline
            m_Task.WaitForProgressToFinish();

            Log("Turn off the internet connection");
            m_Context.SetOfflineAsync(true).Wait();

            Log("Navigate to the \"Manage questions\" page.");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);
            m_User.WaitsForUrl(ManageQuestionsPage.UrlSuffix);

            Log("Click on the \"Import\" button.");
            m_User.ClicksOn(ManageQuestionsPage.ImportButton);

            Log("Verify that the “Import Questions” dialog is opened");
            m_User.WaitsForVisible(ImportDialog.Title);

            Log("Verify that the ‘Import from Transcelerator’ button is disabled offline");
            m_User.WaitsFor(() => m_User.AsksIsEnabled(ImportDialog.ImportFromTransceleratorButton) == false);

            Log("Verify that the message \"Importing from Transcelerator is not available offline” appeared in red colour without overlapping");
            m_User.WaitsForVisible(ImportDialog.TransceleratorError);
            string message = m_User.GetsTextOf(ImportDialog.TransceleratorError);
            Assert.That(message, Contains.Substring("Importing from Transcelerator is not available offline"), "Message should have correct text.");

            Log("   Turn on the internet connection");
            m_Context.SetOfflineAsync(false).Wait();

            Log("   Close the import dialog");
            m_User.ClicksOn(ImportDialog.CloseButton);

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK121_DontImportOffline has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK125_ErrorShown()
        {
            // Was TestLodge TC314
            Log("In DOK125_ErrorShown...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");
			
            Log("Action Steps:");
            Log("Open a web browser");
            Log("Open the URL https://qa.scriptureforge.org/");
            Log("Click on the \"Log in\" button.");
            Log("Click \"Log in with Paratext\" on the login page.");
            Log("Verify that the page redirected to the “Authorise Application” page");
            Log("Enter valid Paratext email id and hit \"Enter\"");
            Log("Verify that the page redirected to the “Google sign in” page");
            Log("Click the Next button on the “Google sign in” page");
            Log("Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("Click the \"Connect\" button on the \"Scriptureforge QA\" project.");
            Log("Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("Click on the \"Connect\" button.");
            Log("Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("Navigate to the “Manage questions” page");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);
            m_User.WaitsForUrl(ManageQuestionsPage.UrlSuffix);

            Log("Click on the Add Question button");
            // We need to wait some time or else the dialog doesn't know what books are in the project.
            Thread.Sleep(TimeSpan.FromMilliseconds(3000));
            m_User.ClicksOn(ManageQuestionsPage.AddQuestionButton);

            Log("Verify that the “New Question” dialog appeared");
            m_User.WaitsForVisible(AddQuestionDialog.StartReferenceInput);

            // Verify errors don't appear before we click save:
            Assert.That(m_User.AsksIsVisible(AddQuestionDialog.StartReferenceError), Is.False, "Error should not appear before we click 'Save'.");
            Assert.That(m_User.AsksIsVisible(AddQuestionDialog.QuestionTextError), Is.False, "Error should not appear before we click 'Save'.");

            Log("Click on the Save button");
            m_User.ClicksOn(AddQuestionDialog.SaveButton);

            Log("Verify that a warning message appeared on the required fields \"Question\" input field and the \"Scripture reference\" dropdown field");
            m_User.WaitsForVisible(AddQuestionDialog.StartReferenceError);
            m_User.WaitsForVisible(AddQuestionDialog.QuestionTextError);

            // Close the dialog:
            m_User.ClicksOn(AddQuestionDialog.CancelButton);

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK125_ErrorShown has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK128_NoHistoryForResources()
        {
            // Was TestLodge TC317
            Log("In DOK128_NoHistoryForResources...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click the \"Connect\" button for the \"Scriptureforge QA\" project.");
            Log("12.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("14.Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("15.Click on the \"Connect\" button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("Click on the SF logo on the header");
            m_User.ClicksOn(PageCommon.SFLogo);

            Log("Verify that the page redirected to the “My projects” page");
            m_User.WaitsForUrl(ProjectsPage.UrlSuffix, false, 120);

            Log("Verify that the DBL resource “FRC97” is listed below Digital Bible Library resources");
            Log("Click on the resource “FRC97”");
            bool ok = ProjectsPage.OpenProject(m_User, Settings["SourceProjectName"]);
            Assert.That(ok, Is.True, $"We can open resource {Settings["SourceProjectName"]}");

            Log("Verify that the user is redirected to the Edit &Review");
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("Click on the Add tab(“+”) icon");
            m_User.ClicksOn(TranslatePage.TargetAddTab);

            Log("Verify that the History tab option is not present");
            Thread.Sleep(TimeSpan.FromSeconds(2));
            Assert.That(m_User.AsksIsVisible(TranslatePage.HistoryChoice), Is.False, "History tab option is not present");

            Log("  Close the add tab");
            m_User.ClicksOn(TranslatePage.AddTabBackdrop);

            // If there is a progress bar, wait for it to go away before we go offline
            m_Task.WaitForProgressToFinish();

            Log("Turn off the internet connection");
            m_Context.SetOfflineAsync(true).Wait();

            Log("Verify that the offline symbol appears on the avatar");
            m_User.WaitsForVisible(PageCommon.OfflineIcon);

            Log("Click on the Add tab(“+”) icon");
            m_User.ClicksOn(TranslatePage.TargetAddTab);

            Log("Verify that the “No tabs available” message appeared");
            m_User.WaitsForVisible(TranslatePage.NoChoice);
            Assert.That(m_User.GetsTextOf(TranslatePage.NoChoice), Contains.Substring("No tabs available"), "Correct text should appear");

            Log("  Close the add tab");
            m_User.ClicksOn(TranslatePage.AddTabBackdrop);

            Log("   Turn on the internet connection");
            m_Context.SetOfflineAsync(false).Wait();

            // Don't try to delete the resource!
            

            Log("DOK128_NoHistoryForResources has completed!");
        }



        /// <dokimiondate>3/25/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK130_TooltipsOnTabs()
        {
            // Was TestLodge TC319
            Log("In DOK130_TooltipsOnTabs...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click the \"Connect\" button for the \"Scriptureforge QA\" project.");
            Log("12.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("14.Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("15.Click on the \"Connect\" button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);


            Log("17.Click on the \"Edit & Review\" from the navigation menu.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("18.Click on the Add tab(+) button in the target quill box");
            m_User.ClicksOn(TranslatePage.TargetAddTab);

            Log("19.Verify that “History” and “Resource” appeared in the list");
            m_User.WaitsForVisible(TranslatePage.HistoryChoice);
            m_User.WaitsForVisible(TranslatePage.ResourceChoice);

            Log("20.Click on the “History” button");
            m_User.ClicksOn(TranslatePage.HistoryChoice);

            Log("21.Verify that the History tab added next to the target project tab");
            m_User.WaitsForVisible(TranslatePage.HistoryTab);

            Log("22.Click on the Add tab(+) button in the target quill box");
            m_User.ClicksOn(TranslatePage.TargetAddTab);

            Log("23.Verify that “History” and “Resource” option appeared");
            m_User.WaitsForVisible(TranslatePage.HistoryChoice);
            m_User.WaitsForVisible(TranslatePage.ResourceChoice);

            Log("24.Click on the “Resource” button");
            m_User.ClicksOn(TranslatePage.ResourceChoice);

            Log("25.Verify that the “Open Resource Tab” dialog box appeared");
            m_User.WaitsForVisible(TranslatePage.OpenResourceTabTitle);

            Log("26.Select the resource “DHH94” from the “Project or resource” dropdown");
            m_User.ClicksOn(TranslatePage.OpenResourceTabDropdown);
            m_User.WaitsForVisible(TranslatePage.OpenResourceTabSelector(1));
            Log("   Set text with resource name");
            m_User.SetsTextOfTo(TranslatePage.OpenResourceTabInput, "EASY");
            string resourceName = m_User.GetsTextOf(TranslatePage.OpenResourceTabSelector(1));
            Assert.That(resourceName, Contains.Substring("EasyEnglish Bible"), "Right resource shows at top of list.");
            Log("   Click on first resource with name");
            m_User.ClicksOn(TranslatePage.OpenResourceTabSelector(1));

            Log("27.Click on the Select button");
            m_User.ClicksOn(TranslatePage.OpenResourceTabSelectButton);

            Log("28.Verify that the resource “DHH94” added next to the History tab in the target quill box");
            m_User.WaitsForVisible(TranslatePage.ResourceTab("EASY"));

            Log("29.Hover the mouse on the source project,target project, history and resource tabs");
            Log("30.Verify that the tooltip appeared with the full name for the source project, target project, history and resource tabs");
            string sourceId = m_User.GetsAttributeOf(TranslatePage.TabTooltipIdHolder("source", 1), TranslatePage.ToolTipIdAttribute);
            string sourceTooltip = m_User.GetsTextOf(TranslatePage.ToolTipLookup(sourceId));
            Assert.That(sourceTooltip, Is.EqualTo(Settings["SourceProjectLongName"]), "Tooltip is as expected.");
            string targetId = m_User.GetsAttributeOf(TranslatePage.TabTooltipIdHolder("target", 1), TranslatePage.ToolTipIdAttribute);
            string targetTooltip = m_User.GetsTextOf(TranslatePage.ToolTipLookup(targetId));
            Assert.That(targetTooltip, Is.EqualTo(Settings["ProjectName"]), "Tooltip is as expected.");
            string historyId = m_User.GetsAttributeOf(TranslatePage.TabTooltipIdHolder("target", 2), TranslatePage.ToolTipIdAttribute);
            string historyTooltip = m_User.GetsTextOf(TranslatePage.ToolTipLookup(historyId));
            Assert.That(historyTooltip, Contains.Substring(Settings["ProjectName"] + " - "), "Tooltip is as expected.");
            string resourceId = m_User.GetsAttributeOf(TranslatePage.TabTooltipIdHolder("target", 3), TranslatePage.ToolTipIdAttribute);
            string resourceTooltip = m_User.GetsTextOf(TranslatePage.ToolTipLookup(resourceId));
            Assert.That(resourceTooltip, Is.EqualTo("EasyEnglish Bible 2018"), "Tooltip is as expected.");

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK130_TooltipsOnTabs has completed!");
        }

        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK138_QuestionIconHandling()
        {
            // Was TestLodge TC327
            Log("In DOK138_QuestionIconHandling...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps:");
            Log("Open a web browser");
            Log("Open the URL https://qa.scriptureforge.org/");
            Log("Click on the \"Log in\" button.");
            Log("Click \"Log in with Paratext\" on the login page.");
            Log("Verify that the page redirected to the “Authorise Application” page");
            Log("Enter valid Paratext email id and hit \"Enter\"");
            Log("Verify that the page redirected to the “Google sign in” page");
            Log("Click the Next button on the “Google sign in” page");
            Log("Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("Click the \"Connect\" button on the \"Scriptureforge QA\" project.");
            Log("Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("Click on the \"Connect\" button.");
            Log("Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("Navigate to the Questions &Answers page.");
            m_User.ClicksOn(PageCommon.CommunityQandA);
            m_User.WaitsForUrl(CheckingBookPage.UrlSuffix);

            Log("Click on the ‘Add Question’ button located at the bottom.");
            m_User.ClicksOn(CheckingBookPage.AddQuestionButton);

            Log("Verify that the ‘New Question’ dialog opened.");
            Log("Select the scripture reference as GEN 1:1");
            Log("Enter the text question in the ‘Question’ input field");
            Log("Click on the Save button.");
            string desiredQuestionText = "This is my question.";
            AddQuestionDialog.AddQuestion(m_User, "MAT 1:1", desiredQuestionText);

            Log("Verify that the added question appears on the Questions pane");
            string questionFromSf = m_User.GetsTextOf(CheckingBookPage.QuestionText(1));
            Assert.That(questionFromSf, Is.EqualTo(desiredQuestionText), "Question matches what was set.");

            Log("Verify that the question(?) icon appears next to Genesis 1:1 in the quill box.");
            string attribute = m_User.GetsAttributeOf(CheckingBookPage.Verse(1, 1), "class");
            Assert.That(attribute, Contains.Substring("question-segment"), "The question icon should appear.");

            Log("Click on the Archive icon on the question.");
            m_User.ClicksOn(CheckingBookPage.ArchiveQuestionButton);

            Log("Verify that the question icon disappears from the quill box.");
            attribute = m_User.GetsAttributeOf(CheckingBookPage.Verse(1, 1), "class");
            Assert.That(attribute.Contains("question-segment"), Is.False, "The question icon should not appear.");

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK138_QuestionIconHandling has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK142_DeletingProject()
        {
            // Was TestLodge TC331
            Log("In DOK142_DeletingProject...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click the \"Connect\" button on the \"Scriptureforge QA\" project.");
            Log("12.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("14.Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("15.Click on the \"Connect\" button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("17.Click on the “Edit & review” page from the navigation menu");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("18.Select the Genesis book and chapter 1 from the book dropdown");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Matthew"));

            m_User.ClicksOn(TranslatePage.ChapterSelector);
            m_User.ClicksOn(TranslatePage.SelectChapter(2));

            // Give JavaScript for the page time to load...
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("19.Enter text for the verses from 1 to 5");
            string[] verses = TranslatePage.EnterVerseText(2, m_User);

            Log("20.Click on the “Questions & answers” page from the navigation menu");
            m_User.ClicksOn(PageCommon.CommunityQandA);
            m_User.WaitsForUrl(CheckingBookPage.UrlSuffix);

            Log("21.Click on the “Add Question” button");
            m_User.ClicksOn(CheckingBookPage.AddQuestionButton);

            Log("22.Verify that the “New Question” dialog appeared");
            Log("23.Enter the reference GEN 1:1 in the Scripture reference field");
            Log("24.Enter the text question in the ‘Question’ text box");
            Log("25.Click on the Save button");
            string desiredQuestionText = "This is my question.";
            AddQuestionDialog.AddQuestion(m_User, "MAT 2:1", desiredQuestionText);

            Log("26.Verify that the Questions is created successfully for the reference ‘GEN 1:1’");
            string questionFromSf = m_User.GetsTextOf(CheckingBookPage.QuestionText(1));
            Assert.That(questionFromSf, Is.EqualTo(desiredQuestionText), "Question matches what was set.");

            Log("27.Select the question from the ‘Questions’ pane");
            m_User.ClicksOn(CheckingBookPage.SelectQuestion(1));

            Log("28.Click on the ‘Add answer’ button");
            m_User.ClicksOn(CheckingBookPage.AddAnswerButton);

            Log("29.Verify that the “Your answer” text box appeared.");
            m_User.WaitsForVisible(CheckingBookPage.AnswerTextArea);

            Log("30.Enter a text answer in the “Your answer” text box");
            string desiredAnswerText = "This is my final answer";
            m_User.SetsTextOfTo(CheckingBookPage.AnswerTextArea, desiredAnswerText);

            Log("31.Click the save button");
            m_User.ClicksOn(CheckingBookPage.SaveAnswerButton);

            Log("32.Click on the Settings from the navigation drawer");
            m_User.ClicksOn(PageCommon.Settings);
            m_User.WaitsForUrl(SettingsPage.UrlSuffix);

            Log("33.Verify that the user is redirected to the Settings page");
            m_User.WaitsForUrl(SettingsPage.UrlSuffix);

            Log("34.Scroll down to the ‘Danger zone’ section");
            m_User.ScrollTo(SettingsPage.DeleteProjectButton);

            Log("35.Click on the ‘Delete this project’ button");
            m_User.ClicksOn(SettingsPage.DeleteProjectButton);

            Log("36.Verify that the ‘Are you sure you want to delete this project ?’ dialog box appeared");
            m_User.WaitsForVisible(SettingsPage.DeleteProjectNameInput);

            Log("37.Verify that the button ‘I understand the consequences, delete this project’ is disabled");
            bool enabled = m_User.AsksIsEnabled(SettingsPage.ReallyDeleteButton);
            Assert.That(enabled, Is.False, "Delete button should be disabled until we enter project name.");

            Log("38.Enter the project name ‘Scriptureforge QA’ in the ‘Project Name’ input field");
            m_User.SetsTextOfTo(SettingsPage.DeleteProjectNameInput, SFTests.ProjectName);

            Log("39.Verify that the button ‘I understand the consequences, delete this project’ is enabled");
            enabled = m_User.AsksIsEnabled(SettingsPage.ReallyDeleteButton);
            Assert.That(enabled, Is.True, "Delete button should be enabled after we enter project name.");

            Log("40.Click on the button ‘I understand the consequences, delete this project’");
            m_User.ClicksOn(SettingsPage.ReallyDeleteButton);

            Log("41.Verify that the project is deleted and the user is redirected to the ‘My Projects’ page");
            m_User.WaitsForUrl(ProjectsPage.UrlSuffix);

            Log("42.Click the \"Connect\" button on the \"Scriptureforge QA\" project.");
            Log("43.Verify that no error message appeared");
            Log("44.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("45.Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("46.Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("47.Click on the \"Connect\" button.");
            Log("48.Verify that no error message appeared");
            m_Task.SetUpTestCase(false, Settings["SourceProjectName"]);

            Log("49.Navigate to the “Edit & review” page");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("50.Select the Genesis book and chapter 1 from dropdown");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Matthew"));

            m_User.ClicksOn(TranslatePage.ChapterSelector);
            m_User.ClicksOn(TranslatePage.SelectChapter(2));

            // Give JavaScript for the page time to load...
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("51.Verify that the added texts has been removed from the verses");
            string blankVerseText = "﻿        ﻿";
            for (int verse=1;  verse<=verses.Length; verse++)
            {
                string verseText = m_User.GetsTextOf(TranslatePage.TargetVerseText(2,verse));
                Assert.That(verseText, Is.EqualTo(blankVerseText));
            }

            Log("52.Navigate to the “Questions & answers” page");
            m_User.ClicksOn(PageCommon.CommunityQandA);
            m_User.WaitsForUrl(CheckingBookPage.UrlSuffix);

            Log("53.Verify that the added Question and answer has been removed");
            bool isVisible = m_User.AsksIsVisible(CheckingBookPage.QuestionText(1));
            Assert.That(isVisible, Is.False, "The old question should not appear");

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK142_DeletingProject has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK145_SfLogoNavigation()
        {
            // Was TestLodge TC334
            Log("In DOK145_SfLogoNavigation...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click the \"Connect\" button for the \"Scriptureforge QA\" project.");
            Log("12.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("14.Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("15.Click on the \"Connect\" button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("17.Click on the ‘Edit and Review’ from the navigation drawer");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("18.Click on the ‘SF logo’ in the header");
            m_User.ClicksOn(PageCommon.SFLogo);

            Log("19.Verify that the user is redirected to the ‘My Projects’ page");
            m_User.WaitsForUrl(ProjectsPage.UrlSuffix, false, 120);

            Log("20.Click on the ‘SF logo’ in the header");
            m_User.ClicksOn(PageCommon.SFLogo);

            Log("21.Verify that the user is redirected to the ‘Edit and Review’ page");
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("22.Click on the ‘Settings’ from the navigation drawer");
            m_User.ClicksOn(PageCommon.Settings);

            Log("23.Verify that the user is redirected to the Settings page");
            m_User.WaitsForUrl(SettingsPage.UrlSuffix);

            Log("24.Click on the ‘SF logo’ in the header");
            m_User.ClicksOn(PageCommon.SFLogo);

            Log("25.Verify that the user is redirected to the ‘My Projects’ page");
            m_User.WaitsForUrl(ProjectsPage.UrlSuffix, false, 120);

            Log("26.Click on the ‘SF logo’ in the header");
            m_User.ClicksOn(PageCommon.SFLogo);

            Log("27.Verify that the user is redirected to the ‘Edit and Review’ page");
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("28.Switch to the Mobile UI in the browser console");
            Log("       Set the ViewPort to emulate a mobile device.");
            m_Page.SetViewportSizeAsync(MobileWidth, MobileHeight).Wait();

            Log("29.Tap on the ‘SF logo’ in the header");
            m_User.ClicksOn(PageCommon.SFLogo);

            Log("30.Verify that the user is redirected to the ‘My Projects’ page");
            m_User.WaitsForUrl(ProjectsPage.UrlSuffix, false, 120);

            Log("31.Tap on the ‘SF logo’ in the header");
            m_User.ClicksOn(PageCommon.SFLogo);

            Log("32.Verify that the user is redirected to the ‘Edit and Review’ page");
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("       Restore the ViewPort to desktop dimensions.");
            m_Page.SetViewportSizeAsync(DesktopWidth, DesktopHeight).Wait();


            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK145_SfLogoNavigation has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK161_EditCommentUnderAnswer()
        {
            // Was TestLodge TC17
            Log("In DOK161_EditCommentUnderAnswer...");

            Log("Setup steps:");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps:");

            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/  ");
            Log("3.Click the \"Log in\" button.");
            Log("4.Click on the \"Login with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter the Paratext admin credentials and click \"Login\".");
            Log("7.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click \"Connect\" on the project \"Project SIL\".");
            Log("12.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resources or any project as the Source project.");
            Log("14.Verify that the \"Community Checking\" checkbox is checked.");
            Log("15.Click on the “Connect” button");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("17.Click on “Questions & Answers” from Navigation drawer");
            m_User.ClicksOn(PageCommon.CommunityQandA);
            m_User.WaitsForUrl(CheckingBookPage.UrlSuffix);

            Log("18.Click on the “Add Question” button");
            Thread.Sleep(TimeSpan.FromMilliseconds(3000));
            m_User.ClicksOn(CheckingBookPage.AddQuestionButton);

            Log("19.Verify that the “New Question” dialog appeared");
            Log("20.Select the Book, Chapter and verse from the drop-down");
            Log("21.Add a text question and Click Save button");
            Log("22.Click the Save button.");
            string desiredQuestionText = "This is my question.";
            AddQuestionDialog.AddQuestion(m_User, "MAT 1:1", desiredQuestionText);

            Log("23.Verify that the Question is created successfully for the reference ‘GEN 1:1’.");
            string questionFromSf = m_User.GetsTextOf(CheckingBookPage.QuestionText(1));
            Assert.That(questionFromSf, Is.EqualTo(desiredQuestionText), "Question matches what was set.");

            Log("24.Select the Question from the question list");
            m_User.ClicksOn(CheckingBookPage.SelectQuestion(1));

            Log("25.Click on the Add answer button");
            m_User.ClicksOn(CheckingBookPage.AddAnswerButton);

            Log("26. Verify that the ‘Your answer’ text box appeared.");
            m_User.WaitsForVisible(CheckingBookPage.AnswerTextArea);

            Log("27.Add a text answer");
            string desiredAnswerText = "This is my final answer";
            m_User.SetsTextOfTo(CheckingBookPage.AnswerTextArea, desiredAnswerText);

            Log("28.Click the Save button.");
            m_User.ClicksOn(CheckingBookPage.SaveAnswerButton);

            Log("29.Verify that the answer has been saved");
            string answerFromSf = m_User.GetsTextOf(CheckingBookPage.AnswerText(1));
            Assert.That(answerFromSf, Is.EqualTo(desiredAnswerText), "Answer matches what was set.");

            Log("30.Verify that the “Add comment” option appears below the answer");
            m_User.WaitsForVisible(CheckingBookPage.AddCommentButton(1));

            Log("31.Click on the “Add Comment” button");
            m_User.ClicksOn(CheckingBookPage.AddCommentButton(1));

            Log("32.Verify that the Add comment dialog box appears");
            m_User.WaitsForVisible(CheckingBookPage.CommentInput);

            Log("33.Add a text comment");
            string myText = "My wonderful comment.";
            m_User.SetsTextOfTo(CheckingBookPage.CommentInput, myText);

            Log("34.Click the Save button.");
            m_User.ClicksOn(CheckingBookPage.SaveCommentButton);

            Log("35.Verify that the comment has been saved successfully");
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.CommentText(1)) == myText);
 
            Log("36.Verify that the Edit and Delete button appears below the comment");
            m_User.WaitsForVisible(CheckingBookPage.EditCommentButton);
            m_User.WaitsForVisible(CheckingBookPage.DeleteCommentButton);

            Log("37.Click on the Edit comment button");
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            m_User.ClicksOn(CheckingBookPage.EditCommentButton);

            Log("38.Verify that the ‘Your comment’ text box appeared.");
            m_User.WaitsForVisible(CheckingBookPage.EditCommentInput);

            Log("39.Modify the text comment in the ‘Your comment’ text box.");
            string newCommentText = "My improved comment.";
            m_User.SetsTextOfTo(CheckingBookPage.EditCommentInput, newCommentText);

            Log("40.Click save button");
            m_User.ClicksOn(CheckingBookPage.SaveCommentButton);

            Log("41.Verify that the comment has been edited and saved successfully");
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.CommentText(1)) == newCommentText);

            Log("42.Click on the Delete button");
            m_User.ClicksOn(CheckingBookPage.DeleteCommentButton);

            Log("43.Verify that the confirmation dialog appears with the message “Are you sure you want to delete this comment?” with “Delete” and “Cancel” buttons");
            m_User.WaitsForVisible(CheckingBookPage.DeleteCommentConfirmTitle);
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.DeleteCommentConfirmTitle).Contains("delete this comment"));
            m_User.WaitsForVisible(CheckingBookPage.DeleteConfirmButton);
            m_User.WaitsForVisible(CheckingBookPage.DeleteCancelButton);

            Log("44.Click on the ‘Delete’ button");
            m_User.ClicksOn(CheckingBookPage.DeleteConfirmButton);

            Log("45.Verify that the comment has been deleted successfully");
            m_User.WaitsFor(() => m_User.AsksIsVisible(CheckingBookPage.CommentText(1)) == false);


            Log("Cleanup steps:");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK161_EditCommentUnderAnswer has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK172_AddAndEditQuestionOnOverviewPage()
        {
            // Was TestLodge TC28
            Log("In DOK172_AddAndEditQuestionOnOverviewPage...");

            Log("Setup steps:");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps");
            Log("1.    Open a web browser");
            Log("2.    Open the URL https://qa.scriptureforge.org/ ");
            Log("3.    Click on the \"Log in\" button.");
            Log("4.    Click \"Log in with Paratext\" on the login page.");
            Log("5.    Verify that the page redirected to the “Authorise Application” page");
            Log("6.    Enter valid Paratext email id and hit \"Enter\"");
            Log("7.    Verify that the page redirected to the “Google sign in” page");
            Log("8.    Click the Next button on the “Google sign in” page");
            Log("9.    Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click \"Connect\" on the project \"Project SIL\".");
            Log("12.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resources or any project as the Source project.");
            Log("14.Verify that the \"Community Checking\" checkbox is checked.");
            Log("15.Click on the “Connect” button");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("17.Navigate to the “ Manage questions ” page under Community Checking");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);
            m_User.WaitsForUrl(ManageQuestionsPage.UrlSuffix);

            Log("18.Click on the “Add question” button");
            m_User.ClicksOn(ManageQuestionsPage.AddQuestionButton);

            Log("19.Verify that the ‘New Question’ dialog is displayed");
            Log("20.Enter 'GEN 1:5' in the 'Scripture reference' dropdown");
            Log("21.Enter a text question in the 'Question' text box");
            Log("22.Click on the Save button");
            string desiredQuestionText = "This is my question.";
            AddQuestionDialog.AddQuestion(m_User, "MAT 1:1", desiredQuestionText);

            Log("23.Verify that the Genesis book card is displayed in the  “ Manage questions ” page");
            m_User.WaitsForVisible(ManageQuestionsPage.BookIcon("Matthew"));

            Log("24.Click on the book name card");
            m_User.ClicksOn(ManageQuestionsPage.BookIcon("Matthew"));

            Log("25.Verify that the book name with chapter number(Genesis 1) card is displayed");
            m_User.WaitsForVisible(ManageQuestionsPage.ChapterIcon("Matthew", 1));

            Log("26.Click on the book name with chapter card");
            m_User.ClicksOn(ManageQuestionsPage.ChapterIcon("Matthew", 1));

            Log("27.Verify that the created question appeared with ‘Edit’ icon");
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.QuestionCount) == "1");
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.QuestionText("Matthew", 1, 1)).Contains(desiredQuestionText));

            Log("28.Verify that the ‘Edit Question’ dialog appeared");
            m_User.ClicksOn(ManageQuestionsPage.EditQuestionButton("Matthew", 1, 1));
            // Add and Edit dialogs seem to be the same
            m_User.WaitsFor(() => m_User.AsksIsEnabled(AddQuestionDialog.QuestionText) == true);

            Log("29.Modify the text question in the ‘Question’ textbox");
            string newText = "The new version of the question?";
            m_User.SetsTextOfTo(AddQuestionDialog.QuestionText, newText);

            Log("30.Click Save button");
            m_User.ClicksOn(AddQuestionDialog.SaveButton);

            Log("31.Verify that the updated question is saved and displayed correctly in the ‘Manage Questions’ page.");
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.QuestionText("Matthew", 1, 1)).Contains(newText));


            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK172_AddAndEditQuestionOnOverviewPage has completed!");
        }

        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK174_ArchivedQuestionsOnManageQuestionsPage()
        {
            // Was TestLodge TC30
            Log("In DOK174_ArchivedQuestionsOnManageQuestionsPage...");

            Log("Setup steps:");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps:");
            Log("1.    Open a web browser");
            Log("2.    Open the URL https://qa.scriptureforge.org/ ");
            Log("3.    Click on the \"Log in\" button.");
            Log("4.    Click \"Log in with Paratext\" on the login page.");
            Log("5.    Verify that the page redirected to the “Authorise Application” page");
            Log("6.    Enter valid Paratext email id and hit \"Enter\"");
            Log("7.    Verify that the page redirected to the “Google sign in” page");
            Log("8.    Click the Next button on the “Google sign in” page");
            Log("9.    Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click \"Connect\" on the project \"Project SIL\".");
            Log("12.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resources or any project as the Source project.");
            Log("14.Verify that the \"Community Checking\" checkbox is checked.");
            Log("15.Click on the “Connect” button");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("17.Navigate to the Manage Questions from the navigation drawer");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);
            m_User.WaitsForUrl(ManageQuestionsPage.UrlSuffix);

            Log("18.Click on the “Add Question” button");
            Thread.Sleep(TimeSpan.FromMilliseconds(3000));
            m_User.ClicksOn(ManageQuestionsPage.AddQuestionButton);

            Log("19.Verify that the “New Question” dialog appeared");
            m_User.WaitsForVisible(AddQuestionDialog.QuestionText);

            Log("20.Enter the scripture reference as ‘GEN 1:1’");
            m_User.SetsTextOfTo(AddQuestionDialog.StartReferenceInput, "MAT 1:1");

            Log("21.Enter the question in the “Question” text box");
            string desiredQuestionText = "This is my question.";
            m_User.ClicksOn(AddQuestionDialog.QuestionText);
            m_User.SetsTextOfTo(AddQuestionDialog.QuestionText, desiredQuestionText);

            Log("22.Click on the “Save” button");
            m_User.ClicksOn(AddQuestionDialog.SaveButton);
            m_User.WaitsFor(() => m_User.AsksIsVisible(AddQuestionDialog.QuestionText) == false);

            Log("23.    Verify that the newly created question appears on the ‘Manage Questions’ page.");
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.QuestionCount) == "1");
            // We need to expand the twisties to see the question:
            m_User.ClicksOn(ManageQuestionsPage.BookIcon("Matthew"));
            m_User.ClicksOn(ManageQuestionsPage.ChapterIcon("Matthew", 1));
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.QuestionText("Matthew", 1, 1)).Contains(desiredQuestionText));

            Log("24.Click on the “Archive” button on the book row");
            m_User.ClicksOn(ManageQuestionsPage.ArchiveBookButton("Matthew"));

            Log("25.Verify that confirmation dialog box appeared with “Archive” and “Cancel” buttons");
            m_User.WaitsForVisible(ManageQuestionsPage.ConfirmArchiveButton);

            Log("26.Click on the Cancel button");
            m_User.ClicksOn(ManageQuestionsPage.CancelButton);

            Log("27.    Verify that the question still appears on the ‘Manage Questions’ page.");
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.QuestionText("Matthew", 1, 1)).Contains(desiredQuestionText));

            Log("28.    Click on the card expand button of the book ‘Genesis’");
            // (Done above)

            Log("29.Verify that the ‘Archive’ button appeared for the question");
            m_User.WaitsForVisible(ManageQuestionsPage.ArchiveQuestionButton("Matthew", 1, 1));

            Log("30.Click on the “Archive” button on the question row");
            m_User.ClicksOn(ManageQuestionsPage.ArchiveQuestionButton("Matthew", 1, 1));

            Log("31.Verify that the Question has been moved to the Archived section at the bottom");
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.QuestionCount) == "0");
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.ArchivedBookQuestionCount).Contains("1 question"));

            Log("32.    Verify that the Question count appeared as ‘0’  in the “Project stats”");
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.QuestionCount) == "0");

            Log("33.    Click on the expand card button of the card ‘Genesis’ in the ‘Archive section’");
            ManageQuestionsPage.ExpandSelectionTwisty(m_User, ManageQuestionsPage.ArchivedBookIcon);
            ManageQuestionsPage.ExpandSelectionTwisty(m_User, ManageQuestionsPage.ArchivedChapterIcon(1));

            Log("34.    Verify that the archived question appeared under the ‘Archive section’");
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.ArchivedQuestionText(1, 1)).Contains(desiredQuestionText));


            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK174_ArchivedQuestionsOnManageQuestionsPage has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK178_AddAndEditQuestionOnBookPage()
        {
            // Was TestLodge TC34
            Log("In DOK178_AddAndEditQuestionOnBookPage...");

            Log("Setup steps:");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps");
            Log("1.    Open a web browser");
            Log("2.    Open the URL https://qa.scriptureforge.org/ ");
            Log("3.    Click on the \"Log in\" button.");
            Log("4.    Click \"Log in with Paratext\" on the login page.");
            Log("5.    Verify that the page redirected to the “Authorise Application” page");
            Log("6.    Enter valid Paratext email id and hit \"Enter\"");
            Log("7.    Verify that the page redirected to the “Google sign in” page");
            Log("8.    Click the Next button on the “Google sign in” page");
            Log("9.    Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click \"Connect\" on the project \"Project SIL\".");
            Log("12.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resources or any project as the Source project.");
            Log("14.Verify that the \"Community Checking\" checkbox is checked.");
            Log("15.Click on the “Connect” button");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("17. Navigate to the “Manage Questions” page under Community Checking.");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);
            m_User.WaitsForUrl(ManageQuestionsPage.UrlSuffix);

            Log("18. Click on the Add Question Button");
            // We need to wait some time or else the dialog doesn't know what books are in the project.
            Thread.Sleep(TimeSpan.FromMilliseconds(3000));
            m_User.ClicksOn(ManageQuestionsPage.AddQuestionButton);

            Log("19. Verify the New Question dialog box appeared");
            m_User.WaitsForVisible(AddQuestionDialog.StartReferenceInput);

            Log("20.    Enter the scripture reference as ‘GEN 1:1’");
            m_User.ClicksOn(AddQuestionDialog.StartReferenceControl);
            m_User.SetsTextOfTo(AddQuestionDialog.StartReferenceInput, "MAT 1:1");

            Log("21.    Enter the question in the “Question” text box.");
            string desiredQuestionText = "This is my question.";
            m_User.ClicksOn(AddQuestionDialog.QuestionText);
            m_User.SetsTextOfTo(AddQuestionDialog.QuestionText, desiredQuestionText);

            Log("22. Click on the Save button");
            m_User.ClicksOn(AddQuestionDialog.SaveButton);

            Log("23.    Verify that the newly created question appears on the ‘Manage Questions’ page.");
            ManageQuestionsPage.ExpandSelectionTwisty(m_User, ManageQuestionsPage.BookIcon("Matthew"));
            ManageQuestionsPage.ExpandSelectionTwisty(m_User, ManageQuestionsPage.ChapterIcon("Matthew", 1));

            string questionFromSf = m_User.GetsTextOf(ManageQuestionsPage.QuestionText("Matthew", 1, 1));
            Assert.That(questionFromSf, Is.EqualTo(desiredQuestionText), "Question matches what was set.");

            Log("24. Navigate to the “Questions & Answers” page.");
            m_User.ClicksOn(PageCommon.CommunityQandA);
            m_User.WaitsForUrl(CheckingBookPage.UrlSuffix);

            Log("25.    Verify the Question added in the ‘Manage Questions’ page appears under the Question pane");
            questionFromSf = m_User.GetsTextOf(CheckingBookPage.QuestionText(1)).Trim();
            Assert.That(questionFromSf, Is.EqualTo(desiredQuestionText), "Question matches what was set.");

            Log("26.    Click on the question");
            m_User.ClicksOn(CheckingBookPage.QuestionText(1));

            Log("27.    Verify that the question appears under the quill box");
            questionFromSf = m_User.GetsTextOf(CheckingBookPage.BottomQuestionText).Trim();
            Assert.That(questionFromSf, Is.EqualTo(desiredQuestionText), "Question matches what was set.");

            Log("28.    Click on the Edit button under question");
            m_User.ClicksOn(CheckingBookPage.EditQuestionButton);

            Log("29.    Verify that the \"Edit Question\" dialog appears.");
            m_User.WaitsForVisible(AddQuestionDialog.QuestionText);

            Log("30.    Modify the text content and click save.");
            string addedText = " More questioning.";
            m_User.AddsTextTo(AddQuestionDialog.QuestionText, addedText);
            desiredQuestionText += addedText;

            m_User.ClicksOn(AddQuestionDialog.SaveButton);

            Log("      Make sure the new question shows on the Checking page");
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.QuestionText(1)).Trim() == desiredQuestionText);
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.BottomQuestionText).Trim() == desiredQuestionText);

            Log("31.    Verify that the updated question is saved and displayed correctly in the ‘Manage Questions’ page.");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);
            m_User.WaitsForUrl(ManageQuestionsPage.UrlSuffix);

            ManageQuestionsPage.ExpandSelectionTwisty(m_User, ManageQuestionsPage.BookIcon("Matthew"));
            ManageQuestionsPage.ExpandSelectionTwisty(m_User, ManageQuestionsPage.ChapterIcon("Matthew", 1));
            questionFromSf = m_User.GetsTextOf(ManageQuestionsPage.QuestionText("Matthew", 1, 1)).Trim();
            Assert.That(questionFromSf, Is.EqualTo(desiredQuestionText), "Question matches what was set.");


            Log("     Cleanup: Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK178_AddAndEditQuestionOnBookPage has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK179_ArchivedQuestionsOnBookPage()
        {
            // Was TestLodge TC35
            Log("In DOK179_ArchivedQuestionsOnBookPage...");

            Log("Setup steps:");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps");
            Log("1.    Open a web browser");
            Log("2.    Open the URL https://qa.scriptureforge.org/ ");
            Log("3.    Click on the \"Log in\" button.");
            Log("4.    Click \"Log in with Paratext\" on the login page.");
            Log("5.    Verify that the page redirected to the “Authorise Application” page");
            Log("6.    Enter valid Paratext email id and hit \"Enter\"");
            Log("7.    Verify that the page redirected to the “Google sign in” page");
            Log("8.    Click the Next button on the “Google sign in” page");
            Log("9.    Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click \"Connect\" on the project \"Project SIL\".");
            Log("12.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resources or any project as the Source project.");
            Log("14.Verify that the \"Community Checking\" checkbox is checked.");
            Log("15.Click on the “Connect” button");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true);

            Log("Action Steps:");
            Log("17. Navigate to the “Manage Questions” page under Community Checking.");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);
            m_User.WaitsForUrl(ManageQuestionsPage.UrlSuffix);

            Log("18. Click on the Add Question Button");
            // We need to wait some time or else the dialog doesn't know what books are in the project.
            Thread.Sleep(TimeSpan.FromMilliseconds(3000));
            m_User.ClicksOn(ManageQuestionsPage.AddQuestionButton);

            Log("19. Verify the New Question dialog box appeared");
            m_User.WaitsForVisible(AddQuestionDialog.StartReferenceInput);

            Log("20.    Enter the scripture reference as ‘GEN 1:1’");
            m_User.ClicksOn(AddQuestionDialog.StartReferenceControl);
            m_User.SetsTextOfTo(AddQuestionDialog.StartReferenceInput, "MAT 1:1");

            Log("21.    Enter the question in the “Question” text box.");
            string desiredQuestionText = "This is my question.";
            m_User.ClicksOn(AddQuestionDialog.QuestionText);
            m_User.SetsTextOfTo(AddQuestionDialog.QuestionText, desiredQuestionText);

            Log("22. Click on the Save button");
            m_User.ClicksOn(AddQuestionDialog.SaveButton);

            Log("23.    Verify that the newly created question appears on the ‘Manage Questions’ page.");
            ManageQuestionsPage.ExpandSelectionTwisty(m_User, ManageQuestionsPage.BookIcon("Matthew"));
            ManageQuestionsPage.ExpandSelectionTwisty(m_User, ManageQuestionsPage.ChapterIcon("Matthew", 1));

            string questionFromSf = m_User.GetsTextOf(ManageQuestionsPage.QuestionText("Matthew", 1, 1));
            Assert.That(questionFromSf, Is.EqualTo(desiredQuestionText), "Question matches what was set.");

            Log("24.    Navigate to the “Questions & Answers” page.");
            m_User.ClicksOn(PageCommon.CommunityQandA);
            m_User.WaitsForUrl(CheckingBookPage.UrlSuffix);

            Log("25.    Verify the Question added in the ‘Manage Questions’ page appears under the Question pane");
            questionFromSf = m_User.GetsTextOf(CheckingBookPage.QuestionText(1).Trim());
            Assert.That(questionFromSf, Is.EqualTo(desiredQuestionText), "Question matches what was set.");

            Log("26.    Click on the question");
            m_User.ClicksOn(CheckingBookPage.QuestionText(1));

            Log("27.    Verify that the question appears under the quill box");
            questionFromSf = m_User.GetsTextOf(CheckingBookPage.BottomQuestionText).Trim();
            Assert.That(questionFromSf, Is.EqualTo(desiredQuestionText), "Question matches what was set.");

            Log("28.    Click on the Archive button under question");
            m_User.ClicksOn(CheckingBookPage.ArchiveQuestionButton);

            Log("29.    Verify that the question removed from the book page");
            string numQs = m_User.GetsTextOf(CheckingBookPage.NumberQuestions).Trim();
            Assert.That(numQs, Is.EqualTo("(0)"), "Should be no questions");

            Log("30.    Navigate to the “Manage Questions” page under Community Checking.");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);
            m_User.WaitsForUrl(ManageQuestionsPage.UrlSuffix);

            Log("31.    Verify that the question appeared under the \"Archived Questions\" section");
            // We need to expand the twisties to see the question:
            ManageQuestionsPage.ExpandSelectionTwisty(m_User, ManageQuestionsPage.ArchivedBookIcon);
            ManageQuestionsPage.ExpandSelectionTwisty(m_User, ManageQuestionsPage.ArchivedChapterIcon(1));

            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.ArchivedQuestionText(1, 1)).Trim() == desiredQuestionText);

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK179_ArchivedQuestionsOnBookPage has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK180_DeleteAnswer()
        {
            // Was TestLodge TC36
            Log("In DOK180_DeleteAnswer...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click the \"Connect\" button on the \"Scriptureforge QA\" project.");
            Log("12.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("14.Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("15.Click on the \"Connect\" button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true);

            Log("17.Navigate to the “Manage Questions” page under Community Checking.");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);
            m_User.WaitsForUrl(ManageQuestionsPage.UrlSuffix);

            Log("18.Click on the Add Question Button");
            // We need to wait some time or else the dialog doesn't know what books are in the project.
            Thread.Sleep(TimeSpan.FromMilliseconds(3000));
            m_User.ClicksOn(ManageQuestionsPage.AddQuestionButton);

            Log("19.Verify the New Question dialog box appeared");
            Log("20.Select the book, chapter, and verse from the Scripture reference drop-down(e.g., ‘GEN 1:1’).");
            Log("21.Enter the  “Question One? “ in the “Question ” text box field.");
            Log("22.Click on the “Save” button.");
            string questionOneText = "This is my first question.";
            AddQuestionDialog.AddQuestion(m_User, "MAT 5:1", questionOneText);

            Log("23.Verify that the newly created question appears on the ‘Manage Questions’ page.");
            string locator = ManageQuestionsPage.BookQuestionsCount("Matthew");
            m_User.WaitsFor(() => m_User.GetsTextOf(locator).Contains("1 question"));
            ManageQuestionsPage.ExpandSelectionTwisty(m_User, ManageQuestionsPage.BookIcon("Matthew"));
            ManageQuestionsPage.ExpandSelectionTwisty(m_User, ManageQuestionsPage.ChapterIcon("Matthew", 5));
            m_User.WaitsFor(() => m_User.GetsCountOf(ManageQuestionsPage.QuestionsAreaQuestions("Matthew", 5)) == 1);

            Log("24.Click on the Add Question Button again.");
            // We need to wait some time or else the dialog doesn't know what books are in the project.
            Thread.Sleep(TimeSpan.FromMilliseconds(3000));
            m_User.ClicksOn(ManageQuestionsPage.AddQuestionButton);

            Log("25.Verify the New Question dialog box appeared");
            Log("26.Select the book, chapter, and verse from the Scripture reference drop-down(e.g., ‘GEN 1:2’).");
            Log("27.Enter the  “Question Two? “ in the “Question ” text box field.");
            Log("28.Click on the “Save” button.");
            string questionTwoText = "This is my second question.";
            AddQuestionDialog.AddQuestion(m_User, "MAT 5:2", questionTwoText);

            Log("29.Verify that the newly created question appears on the ‘Manage Questions’ page.");
            locator = ManageQuestionsPage.BookQuestionsCount("Matthew");
            m_User.WaitsFor(() => m_User.GetsTextOf(locator).Contains("2 questions"));
            ManageQuestionsPage.ExpandSelectionTwisty(m_User, ManageQuestionsPage.BookIcon("Matthew"));
            ManageQuestionsPage.ExpandSelectionTwisty(m_User, ManageQuestionsPage.ChapterIcon("Matthew", 5));
            m_User.WaitsFor(() => m_User.GetsCountOf(ManageQuestionsPage.QuestionsAreaQuestions("Matthew", 5)) == 2);

            Log("30.Navigate to the “Settings” page.");
            m_User.ClicksOn(PageCommon.Settings);
            m_User.WaitsForUrl(SettingsPage.UrlSuffix);

            Log("31.Enable the “ Allow community checkers to invite community checkers” check box Under Sharing Settings");
            m_User.ClicksOn(SettingsPage.AllowCheckersToInviteCheckers);

            Log("32.Navigate to the users page.");
            m_User.ClicksOn(PageCommon.Users);
            m_User.WaitsForUrl(UsersPage.UrlSuffix);

            Log("33.Click the \"Share\" button from Share a link");
            Log("34.Click the \"Change\" button and then select \"Community checker or viewer\" in the Public.");
            Log("35.Click the \"Change\" button and then select \"Anyone with the link\" in the Group.");
            Log("36.Click the \"Change\" button and then select any one language(eg.English(US))  in the Language");
            Log("37.Click the \"Change\" button and then select the expire day(eg. 7 days)  in the Link expires");
            Log("38.Copy the share URL by clicking the “Copy Link” button.");
            Log("39.Close the share dialog by clicking the \"X\" button.");
            Log("40.Share the \"Copy Link\" URL to the checker user");
            string link = m_Task.GetLink();

            Log("Community Checker:");
            Log("Open a second browser window.");
            IPlaywright playwright = Playwright.CreateAsync().Result;
            m_Browser2 = playwright.Chromium.LaunchAsync(BrowserOptions).Result;
            m_Context2 = m_Browser2.NewContextAsync(ContextOptions).Result;

            m_Page2 = m_Context2.NewPageAsync().Result;
            m_User2 = new User(m_Page2);
            m_Task2 = new Task(m_User2, m_Page2);

            Log("1.Paste the project URL received shared by the admin user and press Enter.");
            Log("2.Verify that the navigation leads to the “You've been invited to join” page.");
            Log("3.Enter the username \"James\" in the Name field.");
            Log("4.Click the \"Join\" button.");
            m_Task2.LogsInWithLink(Settings["CheckerName"], link);

            Log("5.Verify that the project \"ScriptureForge QA\" is joined successfully.");
            m_User2.WaitsForVisible(PageCommon.ProjectName);
            m_User2.WaitsFor(() => m_User2.GetsTextOf(PageCommon.ProjectName) == Settings["ProjectName"]);

            Log("6.Verify  that “My Progress” appears in the navigation drawer under Community Checking.");
            m_User2.WaitsForVisible(PageCommon.CommunityCheckingMyProgress);

            Log("7.Verify that “Questions & Answers” appears in the navigation drawer under Community Checking.");
            m_User2.WaitsForVisible(PageCommon.CommunityQandA);

            Log("8.Click on “Questions & Answers” in the navigation drawer.");
            m_User2.ClicksOn(PageCommon.CommunityQandA);
            m_User2.WaitsForUrl(CheckingBookPage.UrlSuffix);

            Log("9.Verify that the added books in PT are displayed in the dropdown list.");
            m_User2.ClicksOn(CheckingBookPage.BookDropdown);
            string bookName = m_User2.GetsTextOf(CheckingBookPage.BookInDropDown(1));
            Assert.That(bookName, Contains.Substring("Matthew"), "First item in dropdown should be 'Matthew'.");
            bookName = m_User2.GetsTextOf(CheckingBookPage.BookInDropDown(2));
            Assert.That(bookName, Contains.Substring("Mark"), "Second item in dropdown should be 'Mark'.");
            bookName = m_User2.GetsTextOf(CheckingBookPage.BookInDropDown(3));
            Assert.That(bookName, Contains.Substring("John"), "Third item in dropdown should be 'John'.");
            bookName = m_User2.GetsTextOf(CheckingBookPage.BookInDropDown(4));
            Assert.That(bookName, Contains.Substring("Acts"), "Fourth item in dropdown should be 'Acts'.");

            Log("10.Select the book \"Genesis\" and Chapter 1 from the dropdown list.");
            m_User2.ClicksOn(CheckingBookPage.BookInDropDown(1));
            m_User2.ClicksOn(CheckingBookPage.ChapterSelect);
            m_User2.ClicksOn(CheckingBookPage.SelectChapter(5));

            Log("11.Verify that the admin added two questions—\"Question One?\" and \"Question Two?\"—appeared in the questions pane.");
            string questionFromSF = m_User2.GetsTextOf(CheckingBookPage.QuestionText(1));
            Assert.That(questionFromSF, Contains.Substring(questionOneText), "Question 1 matches.");
            questionFromSF = m_User2.GetsTextOf(CheckingBookPage.QuestionText(2));
            Assert.That(questionFromSF, Contains.Substring(questionTwoText), "Question 2 matches.");

            Log("12.Select \"Question Two?\" in the questions pane.");
            m_User2.ClicksOn(CheckingBookPage.SelectQuestion(2));

            Log("13.Verify that the selected question is highlighted in purple.");
            questionFromSF = m_User2.GetsTextOf(CheckingBookPage.QuestionIsSelected(2));
            Assert.That(questionFromSF, Contains.Substring(questionTwoText), "Question 2 is selected.");

            Log("14.Click the “Add Answer” button located at the bottom of the right-side pane.");
            m_User2.ClicksOn(CheckingBookPage.AddAnswerButton);

            Log("15.Verify that the “Your Answer” text box appears.");
            Log("16.Enter the text \"Answer two\" in the “Your Answer” text box.");
            string checkerAnswerText = "This is the checker's answer";
            m_User2.SetsTextOfTo(CheckingBookPage.AnswerTextArea, checkerAnswerText);

            Log("17.Click the “Save” button.");
            m_User2.ClicksOn(CheckingBookPage.SaveAnswerButton);

            Log("18.Verify that the answer background is highlighted in green, then disappears.");
            // Can't: It goes away before I can get the XPath.

            Log("19.Verify that the text \"Answer two\" appears under the question \"Question Two?\".");
            string answerFromSf = m_User2.GetsTextOf(CheckingBookPage.AnswerText(1));
            Assert.That(answerFromSf, Is.EqualTo(checkerAnswerText), "Answer matches what was set.");

            Log("Admin :");
            Log("1.Navigate to the “Questions & Answers” page.");
            m_User.ClicksOn(PageCommon.CommunityQandA);
            m_User.WaitsForUrl(CheckingBookPage.UrlSuffix);

            Log("2.Select the book \"Genesis\" and Chapter 1 from the dropdown list.");
            m_User.ClicksOn(CheckingBookPage.BookDropdown);
            m_User.ClicksOn(CheckingBookPage.SelectBook("Matthew"));
            m_User.ClicksOn(CheckingBookPage.ChapterSelect);
            m_User.ClicksOn(CheckingBookPage.SelectChapter(5));

            Log("3.Select the question \"Question Two?\" from the Questions Pane.");
            m_User.ClicksOn(CheckingBookPage.SelectQuestion(2));

            Log("4.Verify that the Community Checker answer \"Answer two\" appeared under the question.");
            answerFromSf = m_User.GetsTextOf(CheckingBookPage.AnswerText(1));
            Assert.That(answerFromSf, Is.EqualTo(checkerAnswerText), "Answer matches what was set.");

            Log("5.Click the Delete icon in the Answer section.");
            m_User.ClicksOn(CheckingBookPage.DeleteAnswerButton);

            Log("6.Verify that a confirmation message appears with Cancel and Delete buttons.");
            m_User.WaitsForVisible(CheckingBookPage.DeleteConfirmTitle);
            m_User.WaitsForVisible(CheckingBookPage.DeleteConfirmButton);
            m_User.WaitsForVisible(CheckingBookPage.DeleteCancelButton);

            Log("7.Click the Delete button.");
            m_User.ClicksOn(CheckingBookPage.DeleteConfirmButton);

            Log("8.Verify that the answer is removed successfully.");
            m_User.WaitsFor(() => m_User.AsksIsVisible(CheckingBookPage.AnswerText(1)) == false);

            Log("Community Checker :");

            Log("1.Navigate to the “Questions & Answers” page.");
            m_User2.ClicksOn(PageCommon.CommunityQandA);
            m_User2.WaitsForUrl(CheckingBookPage.UrlSuffix);

            Log("2.Select the book \"Genesis\" and Chapter 1 from the dropdown list.");
            m_User2.ClicksOn(CheckingBookPage.BookDropdown);
            m_User2.ClicksOn(CheckingBookPage.SelectBook("Matthew"));
            m_User2.ClicksOn(CheckingBookPage.ChapterSelect);
            m_User2.ClicksOn(CheckingBookPage.SelectChapter(5));

            Log("3.Select the question \"Question Two?\" from the Questions Pane.");
            m_User2.ClicksOn(CheckingBookPage.SelectQuestion(2));

            Log("4.Verify that the answer \"Answer two\" has been removed from the question \"Question Two?\".");
            Thread.Sleep(TimeSpan.FromSeconds(5));
            Assert.That(m_User2.AsksIsVisible(CheckingBookPage.AnswerText(1)), Is.False, "Answer is not there.");

            Log("Shut down second browser.");
            m_Page2.CloseAsync().Wait();
            m_Page2 = null;
            m_Context2.CloseAsync().Wait();
            m_Context2 = null;
            m_Browser2.CloseAsync().Wait();
            m_Browser2 = null;

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK180_DeleteAnswer has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK185_CreateQforBook2FromBook1()
        {
            // Was TestLodge TC41
            Log("In DOK185_CreateQforBook2FromBook1...");

            Log("Setup steps:");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps");
            Log("1.    Open a web browser");
            Log("2.    Open the URL https://qa.scriptureforge.org/ ");
            Log("3.    Click on the \"Log in\" button.");
            Log("4.    Click \"Log in with Paratext\" on the login page.");
            Log("5.    Verify that the page redirected to the “Authorise Application” page");
            Log("6.    Enter valid Paratext email id and hit \"Enter\"");
            Log("7.    Verify that the page redirected to the “Google sign in” page");
            Log("8.    Click the Next button on the “Google sign in” page");
            Log("9.    Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click \"Connect\" on the project \"Project SIL\".");
            Log("12.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resources or any project as the Source project.");
            Log("14.Verify that the \"Community Checking\" checkbox is checked.");
            Log("15.Click on the “Connect” button");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("17.    Click on the \"Questions and answers\" from the navigation menu.");
            m_User.ClicksOn(PageCommon.CommunityQandA);
            m_User.WaitsForUrl(CheckingBookPage.UrlSuffix);

            Log("18.    Select the book “Genesis” and Chapter 1 from the dropdown.");
            m_User.ClicksOn(CheckingBookPage.BookDropdown);
            m_User.ClicksOn(CheckingBookPage.SelectBook("Matthew"));
            m_User.ClicksOn(CheckingBookPage.ChapterSelect);
            m_User.ClicksOn(CheckingBookPage.SelectChapter(1));

            Log("19.    Click on the ‘Add Questions’ button");
            Thread.Sleep(TimeSpan.FromMilliseconds(3000));
            m_User.ClicksOn(CheckingBookPage.AddQuestionButton);

            Log("20.    Verify that the ‘New Question’ dialog appeared");
            Log("21.    Enter the scripture reference as ‘RUT 1:1’");
            Log("22.    Enter the text content in the ‘Question’ text box");
            Log("23.    Click on the Save button");
            string desiredQuestionText = "This is my question.";
            AddQuestionDialog.AddQuestion(m_User, "ACT 3:1", desiredQuestionText);

            Log("24.    Verify that the question is created successfully");
            string questionFromSf = m_User.GetsTextOf(CheckingBookPage.QuestionText(1));
            Assert.That(questionFromSf, Is.EqualTo(desiredQuestionText), "Question matches what was set.");

            Log("25.    Verify that the user is redirected to the ‘Ruth 1’ in the ‘Questions and answers’ page");
            string book = m_User.GetsTextOf(CheckingBookPage.SelectedBookName).Trim();
            Assert.That(book, Is.EqualTo("Acts"), "Book shown is as expected.");
            string chapter = m_User.GetsTextOf(CheckingBookPage.SelectedChapter).Trim();
            Assert.That(chapter, Is.EqualTo("3"), "Chapter shown is as expected.");

            Log("26.    Verify that the question appeared on the ‘Questions’ pane");
            questionFromSf = m_User.GetsTextOf(CheckingBookPage.QuestionText(1));
            Assert.That(questionFromSf, Is.EqualTo(desiredQuestionText), "Question matches what was set.");


            Log("#Cleanup");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK185_CreateQforBook2FromBook1 has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK187_AnswerAndCommentCounts()
        {
            // Was TestLodge TC43
            Log("In DOK187_AnswerAndCommentCounts...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click the \"Connect\" button on the \"Scriptureforge QA\" project.");
            Log("12.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("14.Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("15.Click on the \"Connect\" button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("17.Click on the \"Questions and answers\" from the navigation menu.");
            m_User.ClicksOn(PageCommon.CommunityQandA);
            m_User.WaitsForUrl(CheckingBookPage.UrlSuffix);

            Log("18.Click on the ‘Add Questions’ button");
            m_User.ClicksOn(CheckingBookPage.AddQuestionButton);

            Log("19.Verify that the ‘New Question’ dialog appears");
            Log("20.Select the ‘Scripture reference’ as ‘GEN 1:1’");
            Log("21.Enter the text question in the ‘Question’ textbox");
            Log("22.Click on the Save button");
            string desiredQuestionText = "This is my question.";
            AddQuestionDialog.AddQuestion(m_User, "ACT 3:1", desiredQuestionText);

            Log("23.Verify that the question is saved and appeared on the ‘Questions’ pane");
            string questionFromSf = m_User.GetsTextOf(CheckingBookPage.QuestionText(1));
            Assert.That(questionFromSf, Is.EqualTo(desiredQuestionText), "Question matches what was set.");

            Log("24.Click on the ‘Share’ button above the quill");
            Log("25.Verify that the ‘Share Scriptureforge QA’ dialog appeared.");
            Log("26.Click on the change button on the ‘Invitation will be shared in __’ and select ‘English(US)’.");
            Log("27.Click on the ‘Copy Link’ button.");
            Log("28.Verify that the ‘Link copied to clipboard’ snackbar message appeared.");
            string link = m_Task.GetLink(CheckingBookPage.ShareButton);

            Log("Community checker");
            Log("29.Open a web browser");
            IPlaywright playwright = Playwright.CreateAsync().Result;
            m_Browser2 = playwright.Chromium.LaunchAsync(BrowserOptions).Result;
            m_Context2 = m_Browser2.NewContextAsync(ContextOptions).Result;

            m_Page2 = m_Context2.NewPageAsync().Result;
            m_User2 = new User(m_Page2);
            m_Task2 = new Task(m_User2, m_Page2);

            Log("30.Open the invite URL copied by the Admin");
            Log("31.Verify that the user lands on the Join project page");
            Log("32.Enter the user name in the Name input field");
            Log("33.Click on the Join button");
            m_Task2.LogsInWithLink(Settings["CheckerName"], link);

            Log("34.Verify that the user joined the project successfully");
            // Checking user should see these:
            m_User2.WaitsForVisible(PageCommon.CommunityCheckingSection);
            m_User2.WaitsForVisible(PageCommon.CommunityCheckingMyProgress);
            m_User2.WaitsForVisible(PageCommon.CommunityQandA);

            Log("35.Click on the \"Questions and answers\" from the navigation menu");
            m_User2.ClicksOn(PageCommon.CommunityQandA);
            m_User2.WaitsForUrl(CheckingBookPage.UrlSuffix);

            Log("36.Verify that the question created by the admin appeared on the ‘Questions’ pane");
            Log("   Select the book “Acts” and Chapter 3 from the dropdown");
            m_User2.ClicksOn(CheckingBookPage.BookDropdown);
            m_User2.ClicksOn(CheckingBookPage.SelectBook("Acts"));
            m_User2.ClicksOn(CheckingBookPage.ChapterSelect);
            m_User2.ClicksOn(CheckingBookPage.SelectChapter(3));
            m_User2.WaitsForVisible(CheckingBookPage.SelectQuestion(1));

            Log("37.Click on the ‘Add answer’ button");
            m_User2.ClicksOn(CheckingBookPage.SelectQuestion(1));
            m_User2.ClicksOn(CheckingBookPage.AddAnswerButton);

            Log("38.Add text in the ‘Your answer’ text box");
            string checkerAnswerText = "This is the checker's answer";
            m_User2.SetsTextOfTo(CheckingBookPage.AnswerTextArea, checkerAnswerText);

            Log("39.Click on the Save button");
            m_User2.ClicksOn(CheckingBookPage.SaveAnswerButton);

            Log("40.Verify that the answer is saved below the question");
            string answerFromSf = m_User2.GetsTextOf(CheckingBookPage.AnswerText(1));
            Assert.That(answerFromSf, Is.EqualTo(checkerAnswerText), "Answer matches what was set.");

            Log("Admin");
            Log("41.Click on the Manage questions from the navigation drawer");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);
            m_User.WaitsForUrl(ManageQuestionsPage.UrlSuffix);

            Log("42.Verify that the ‘Question’ count is appeared as 1");
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.QuestionCount).Trim() == "1");

            Log("43.Verify that the ‘Answer’ count is appeared as 1");
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.AnswerCount).Trim() == "1");

            Log("Community checker");
            Log("44.Click on the ‘Add comment’ button below the answer");
            m_User2.ClicksOn(CheckingBookPage.AddCommentButton(1));

            Log("45.Enter the text in the ‘Your comment’ text box");
            string myText = "My wonderful comment.";
            m_User2.SetsTextOfTo(CheckingBookPage.CommentInput, myText);

            Log("46.Click on the Save button");
            m_User2.ClicksOn(CheckingBookPage.SaveCommentButton);

            Log("47.Verify that the comment is saved");
            m_User2.WaitsFor(() => m_User2.GetsTextOf(CheckingBookPage.CommentText(1)) == myText);

            Log("Admin");
            Log("48.Click on the Manage questions from the navigation drawer");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);
            m_User.WaitsForUrl(ManageQuestionsPage.UrlSuffix);

            Log("49.Verify that the ‘Comments’ count is appeared as ‘1’");
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.CommentCount).Trim() == "1");

            Log("50.Click on the ‘Questions and Answers’ from the navigation menu");
            m_User.ClicksOn(PageCommon.CommunityQandA);
            m_User.WaitsForUrl(CheckingBookPage.UrlSuffix);

            Log("51.Verify that the answer added by the community checker user appeared");
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.NumAnswersText).Contains("1 Answer"));

            Log("52.Click on the ‘Like’ button of the checker user’s answer");
            m_User.ClicksOn(CheckingBookPage.AnswerLikeButton(1));

            Log("53.Click on the Manage questions from the navigation drawer");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);
            m_User.WaitsForUrl(ManageQuestionsPage.UrlSuffix);

            Log("54.Verify that the ‘Like’ count is appeared as ‘1’");
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.LikeCount).Trim() == "1");

            Log("55.Click on the ‘Questions and answers’ from the navigation drawer");
            m_User.ClicksOn(PageCommon.CommunityQandA);
            m_User.WaitsForUrl(CheckingBookPage.UrlSuffix);

            Log("56.Click on the ‘Archive’ button of the question");
            m_User.ClicksOn(CheckingBookPage.ArchiveQuestionButton);

            Log("57.Verify that the question is archived and cleared from the ‘Questions’ pane");
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.NumberQuestions).Contains("(0)"));

            Log("    Shut down second browser.");
            m_Page2.CloseAsync().Wait();
            m_Page2 = null;
            m_Context2.CloseAsync().Wait();
            m_Context2 = null;
            m_Browser2.CloseAsync().Wait();
            m_Browser2 = null;

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK187_AnswerAndCommentCounts has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK190_RepublishQuestions()
        {
            // Was TestLodge TC47
            Log("In DOK190_RepublishQuestions...");

            Log("Setup steps:");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps");
            Log("1.    Open a web browser");
            Log("2.    Open the URL https://qa.scriptureforge.org/ ");
            Log("3.    Click on the \"Log in\" button.");
            Log("4.    Click \"Log in with Paratext\" on the login page.");
            Log("5.    Verify that the page redirected to the “Authorise Application” page");
            Log("6.    Enter valid Paratext email id and hit \"Enter\"");
            Log("7.    Verify that the page redirected to the “Google sign in” page");
            Log("8.    Click the Next button on the “Google sign in” page");
            Log("9.    Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click \"Connect\" on the project \"Project SIL\".");
            Log("12.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resources or any project as the Source project.");
            Log("14.Verify that the \"Community Checking\" checkbox is checked.");
            Log("15.Click on the “Connect” button");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("17.  Navigate to the “Manage Questions” page.");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);
            m_User.WaitsForUrl(ManageQuestionsPage.UrlSuffix);

            Log("18.    Click on the “Add Question” button.");
            m_User.WaitsForVisible(ManageQuestionsPage.AddQuestionButton);
            m_User.ClicksOn(ManageQuestionsPage.AddQuestionButton);

            Log("19.    Verify that the “New Question” dialog appears.");
            m_User.WaitsForVisible(AddQuestionDialog.StartReferenceInput);

            Log("20.    Enter the scripture reference as ‘GEN 1:1’");
            m_User.ClicksOn(AddQuestionDialog.StartReferenceControl);
            m_User.SetsTextOfTo(AddQuestionDialog.StartReferenceInput, $"ACT 1:1");

            Log("21.    Enter the question in the “Question” text box.");
            string desiredQuestionText = "This is a very good question.";
            m_User.ClicksOn(AddQuestionDialog.QuestionText);
            m_User.SetsTextOfTo(AddQuestionDialog.QuestionText, desiredQuestionText);

            Log("22.    Click on the “Save” button.");
            m_User.ClicksOn(AddQuestionDialog.SaveButton);

            Log("23.    Verify that the newly created question appears on the ‘Manage Questions’ page.");
            string locator = ManageQuestionsPage.BookQuestionsCount("Acts");
            m_User.WaitsFor(() => m_User.GetsTextOf(locator).Contains("1 question"));
            ManageQuestionsPage.ExpandSelectionTwisty(m_User, ManageQuestionsPage.BookIcon("Acts"));
            ManageQuestionsPage.ExpandSelectionTwisty(m_User, ManageQuestionsPage.ChapterIcon("Acts", 1));
            m_User.WaitsFor(() => m_User.GetsCountOf(ManageQuestionsPage.QuestionsAreaQuestions("Acts", 1)) == 1);

            Log("24.    Click on the “Archive” button in the book card.");
            m_User.ClicksOn(ManageQuestionsPage.ArchiveBookButton("Acts"));

            Log("25.    Verify that a confirmation dialog appears with “Archive” and “Cancel” buttons.");
            m_User.WaitsForVisible(ManageQuestionsPage.ConfirmArchiveButton);
            m_User.WaitsForVisible(ManageQuestionsPage.CancelButton);

            Log("26.    Click on the “Cancel” button.");
            m_User.ClicksOn(ManageQuestionsPage.CancelButton);

            Log("27.    Verify that the question still appears on the ‘Manage Questions’ page.");
            locator = ManageQuestionsPage.BookQuestionsCount("Acts");
            m_User.WaitsFor(() => m_User.GetsTextOf(locator).Contains("1 question"));

            Log("28.    Click on the card expand button of the book ‘Genesis’");
            ManageQuestionsPage.ExpandSelectionTwisty(m_User, ManageQuestionsPage.BookIcon("Acts"));

            Log("29.    Verify that the ‘Archive’ button appeared for the question");
            m_User.WaitsForVisible(ManageQuestionsPage.ArchiveBookButton("Acts"));
            m_User.WaitsForVisible(ManageQuestionsPage.ArchiveQuestionButton("Acts", 1, 1));

            Log("30.    Click on the “Archive” button in the question row.");
            m_User.ClicksOn(ManageQuestionsPage.ArchiveQuestionButton("Acts", 1, 1));

            Log("31.    Verify that the question has been moved to the “Archived Questions” section at the bottom of the ‘Manage Questions’ page.");
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.ArchivedBookQuestionCount).Contains("1 question"));

            Log("32.    Verify that the Question count appeared as ‘0’  in the “Project stats”");
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.QuestionCount).Trim() == "0");

            Log("33.    Click on the expand card button of the card ‘Genesis’ in the ‘Archive section’");
            ManageQuestionsPage.ExpandSelectionTwisty(m_User, ManageQuestionsPage.ArchivedBookIcon);

            Log("       Click on the expand card button of the card 'Chapter 1'.");
            ManageQuestionsPage.ExpandSelectionTwisty(m_User, ManageQuestionsPage.ArchivedChapterIcon(1));

            Log("34.    Verify that the archived question appeared under the ‘Archive section’");
            m_User.WaitsFor(() => m_User.GetsCountOf(ManageQuestionsPage.ArchivedAreaQuestions) == 1);

            // I changed this per email from Santhosh.  Waiting for Dokimion to be updated.
            Log("35.    Verify that the ‘Unarchive’ button appeared for the CHAPTER");
            m_User.WaitsForVisible(ManageQuestionsPage.RepublishChapterButton(1));

            Log("36.    Click on the Unarchive button");
            m_User.ClicksOn(ManageQuestionsPage.RepublishChapterButton(1));

            Log("37.    Verify that a confirmation dialog appeared with “Republish” and “Cancel” buttons.");
            m_User.WaitsForVisible(ManageQuestionsPage.ConfirmRepublishButton);

            Log("38.    Click on the “Republish” button");
            m_User.ClicksOn(ManageQuestionsPage.ConfirmRepublishButton);

            Log("39.    Verify that the question is removed from the “Archived Questions” section and moved to the ‘Manage Questions’ section ");
            m_User.WaitsForVisible(ManageQuestionsPage.NoArchivedQuestionsNotice);

            Log("40.    Verify that the Question count appeared as ‘1’");
            locator = ManageQuestionsPage.BookQuestionsCount("Acts");
            m_User.WaitsFor(() => m_User.GetsTextOf(locator).Contains("1 question"));


            Log("#Cleanup");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK190_RepublishQuestions has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK194_EnterVerseInQuillBox()
        {
            // Was TestLodge TC51
            Log("In DOK194_EnterVerseInQuillBox...");

            Log("Setup steps:");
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
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the 'My projects' page upon successful login.");
            Log("11.Click 'Connect' on the project 'Sample French'.");
            Log("12.Verify that the page is redirected to the 'Connect Paratext Project' page.");
            Log("13.Select the DBL resources or any project from the Source text(optional) dropdown list.");
            Log("1.Verify that the 'Enable Community Checking' checkbox is checked.");
            Log("15.Click the “Connect” button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("17.Navigate to the “Edit & Review” page");
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("18.Select the book “Genesis” and Chapter 1 from the dropdown.");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Matthew"));

            Log("    Select the empty chapter by clicking the list box.");
            // Chapter 1 has some content; Chapter 2 is empty
            m_User.ClicksOn(TranslatePage.ChapterSelector);
            m_User.ClicksOn(TranslatePage.SelectChapter(2));

            // Give JavaScript for the page time to load...
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("19.Enter some text in the empty 1 to 15 verse boxes");
            string[] verses = TranslatePage.EnterVerseText(2, m_User);

            Log("20.Refresh the page by pressing the F5 key.");
            m_User.RefreshesPage();

            Log("21.Verify the entered text saved in the verse boxes.");
            TranslatePage.CheckVerses(m_User, 2, verses);

            Log("22.Navigate to the “Sync with Paratext” page");
            m_User.ClicksOn(PageCommon.Synchronize);
            m_User.WaitsForUrl(SynchronizePage.UrlSuffix);

            Log("23.Click the “Sync with Paratext” button");
            Thread.Sleep(TimeSpan.FromSeconds(1));
            DateTime start = DateTime.Now;
            m_User.ClicksOn(SynchronizePage.SynchronizeButton);

            Log("24.Verify the “Successfully synchronized” message appeared after the sync completes");
            m_User.WaitsForVisible(SynchronizePage.SynchronizeSuccessMessage, waitSeconds:600);
            TimeSpan duration = DateTime.Now - start;
            Log($"Synchronization took {duration.TotalSeconds} seconds");

            // Wait for message to go away
            m_User.WaitsFor(() => false == m_User.AsksIsVisible(SynchronizePage.SynchronizeSuccessMessage));

            Log("25. Navigate to the “Edit & Review” page ");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("26. Verify the entered text saved in the verse boxes after sync");
            TranslatePage.CheckVerses(m_User, 2, verses);

            Log("");
            Log("CLEANUP: Restore chapter to empty text for other test runs. ");
            Log("");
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
            m_User.WaitsForVisible(SynchronizePage.SynchronizeSuccessMessage, waitSeconds:600);
            duration = DateTime.Now - start;
            Log($"Synchronization took {duration.TotalSeconds} seconds");

            // Wait for message to go away
            m_User.WaitsFor(() => false == m_User.AsksIsVisible(SynchronizePage.SynchronizeSuccessMessage));

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK194_EnterVerseInQuillBox has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK197_SelectingChapters()
        {
            // Was TestLodge TC54
            Log("In DOK197_SelectingChapters...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");
            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/  ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the project \"Project SIL\".");
            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select the DBL resources or any project as the Source project.");
            Log("10.Verify that the \"Community Checking\" checkbox is checked.");
            Log("11.Click on the “Connect” button");
            Log("12.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);


            Log("13.Click on the Edit and Review from navigation drawer");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("14.Select the book Ruth from the drop-down");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Mark"));

            Log("15.Verify that the book “Ruth” has been opened");
            string bookId = m_User.GetsAttributeOf(TranslatePage.TargetBook, "data-code");
            Assert.That(bookId, Is.EqualTo("MRK"), "The book ID is correct.");

            Log("16.Verify that the “chapter 1” is opened by default");
            string chapter = m_User.GetsTextOf(TranslatePage.TargetChapterNumber);
            Assert.That(chapter, Is.EqualTo("1"), "The correct chapter is shown.");

            Log("17.Click on the book “1 John” from the drop-down");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("John"));

            Log("18.Verify that the book “1 John” is opened");
            bookId = m_User.GetsAttributeOf(TranslatePage.TargetBook, "data-code");
            Assert.That(bookId, Is.EqualTo("JHN"), "The book ID is correct.");

            Log("19.Click on the chapter drop-down");
            m_User.ClicksOn(CheckingBookPage.ChapterSelect);

            Log("20.Select the chapter number “2”");
            m_User.ClicksOn(CheckingBookPage.SelectChapter(2));

            Log("21.Verify that the chapter 2 of “1 John” has been opened.");
            chapter = m_User.GetsTextOf(TranslatePage.TargetChapterNumber);
            Assert.That(chapter, Is.EqualTo("2"), "The correct chapter is shown.");

            Log("22.Verify that steps 13 to 21 in mobile UI.");

            Log("       Set the ViewPort to emulate a mobile device.");
            m_Page.SetViewportSizeAsync(MobileWidth, MobileHeight).Wait();

            Log("13M.Click on the Edit and Review from navigation drawer");
            // The navigation drawer is not there; there is a hamburger menu to get to this.
            // We are already in the right place, so just continue.

            Log("14M.Select the book Ruth from the drop-down");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Mark"));

            Log("15M.Verify that the book “Ruth” has been opened");
            bookId = m_User.GetsAttributeOf(TranslatePage.TargetBook, "data-code");
            Assert.That(bookId, Is.EqualTo("MRK"), "The book ID is correct.");

            Log("16M.Verify that the “chapter 1” is opened by default");
            chapter = m_User.GetsTextOf(TranslatePage.MobileTargetChapterNumber);
            Assert.That(chapter, Is.EqualTo("1"), "The correct chapter is shown.");

            Log("17M.Click on the book “1 John” from the drop-down");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("John"));

            Log("18M.Verify that the book “1 John” is opened");
            bookId = m_User.GetsAttributeOf(TranslatePage.TargetBook, "data-code");
            Assert.That(bookId, Is.EqualTo("JHN"), "The book ID is correct.");

            Log("19M.Click on the chapter drop-down");
            m_User.ClicksOn(CheckingBookPage.ChapterSelect);

            Log("20M.Select the chapter number “2”");
            m_User.ClicksOn(CheckingBookPage.SelectChapter(2));

            Log("21M.Verify that the chapter 2 of “1 John” has been opened.");
            chapter = m_User.GetsTextOf(TranslatePage.MobileTargetChapterNumber);
            Assert.That(chapter, Is.EqualTo("2"), "The correct chapter is shown.");

            Log("       Restore the ViewPort to desktop dimensions.");
            m_Page.SetViewportSizeAsync(DesktopWidth, DesktopHeight).Wait();

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK197_SelectingChapters has completed!");
        }

        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK201_VerifyLocalization()
        {
            // Was TestLodge TC58
            Log("In DOK201_VerifyLocalization...");

            Log("Setup steps:");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");
            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/ ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the project \"Project SIL\".");
            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select the DBL resources or any project as the Source project.");
            Log("10.Verify that the \"Community Checking\" checkbox is checked.");
            Log("11.Click on the “Connect” button");
            Log("12.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("13.Click the “Language” icon on the header pane");
            m_User.ClicksOn(PageCommon.LanguageMenu);

            Log("   Verify the language list box should appear");
            m_User.WaitsForVisible(PageCommon.Spanish);

            Log("14. Select any UI from the list of available languages");
            m_User.ClicksOn(PageCommon.Spanish);

            Log("15.    Verify that the UI has been changed to the selected language.");
            m_User.WaitsForVisible(PageCommon.TranslateOverviewSpanish);
            m_User.WaitsForVisible(PageCommon.TranslateEditAndReviewSpanish);
            m_User.WaitsForVisible(PageCommon.TranslateGenerateDraftSpanish);
            m_User.WaitsForVisible(PageCommon.CommunityCheckingManageQuestionsSpanish);
            m_User.WaitsForVisible(PageCommon.CommunityQandASpanish);

            Log("16.Click on the Overview page");
            m_User.ClicksOn(PageCommon.TranslateOverviewSpanish);

            Log("17.Verify that all the components have been translated to the selected language.");
            // Don't do this; it times out waiting for training to complete:
            //m_User.WaitsFor(() => m_User.GetsTextOf(TranslatePage.RetrainButtonLabel).Contains("Volver a entrenar"));

            m_User.WaitsFor(() => m_User.GetsTextOf(TranslatePage.BookName(1)).Contains("Mateo"));
            m_User.WaitsFor(() => m_User.GetsTextOf(TranslatePage.BookName(2)).Contains("Marco"));

            Log("18.Navigate to the “Edit & Review” page under the translation task.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReviewSpanish);

            Log("19.    Verify that all the components have been translated to the selected language.");
            m_User.WaitsFor(() => m_User.GetsTextOf(TranslatePage.SelectedBookName).Contains("Mateo"));

            Log("20.    Click on the Manage Questions");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestionsSpanish);
            m_User.WaitsForUrl(ManageQuestionsPage.UrlSuffix);

            Log("21.    Verify that all the components have been translated to the selected language.");
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.ManageQuestionsAreaHeader).Contains("Administrar preguntas"));
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.ProjectStatsAreaHeader).Contains("Estadísticas del proyecto"));
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.ArchiveQuestionsAreaHeader).Contains("Preguntas archivadas"));

            Log("22.    Click on the Questions & Answers");
            m_User.ClicksOn(PageCommon.CommunityQandASpanish);
            m_User.WaitsForUrl(CheckingBookPage.UrlSuffix);

            Log("23.    Verify that all the components have been translated to the selected language.");
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.Header).Contains("Preguntas"));
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.AddQuestionButtonLabel).Contains("Agregar pregunta"));

            Log("24.    Click on the Generate draft");
            m_User.ClicksOn(PageCommon.TranslateGenerateDraftSpanish);

            Log("25.    Verify that all the components have been translated to the selected language.");
            m_User.WaitsFor(() => m_User.GetsTextOf(DraftGenerationPage.Title).Contains("Generar borradores de traducción"));

            Log("26.    Click on the Sync with Paratext");
            m_User.ClicksOn(PageCommon.Synchronize);

            Log("27.    Verify that all the components have been translated to the selected language.");
            m_User.WaitsFor(() => m_User.GetsTextOf(SynchronizePage.Header).Contains("Sincronizar"));
            m_User.WaitsFor(() => m_User.GetsTextOf(SynchronizePage.Header).Contains("con Paratext"));
            m_User.WaitsFor(() => m_User.GetsTextOf(SynchronizePage.SynchronizeButtonLabel).Contains("Sincronizar"), 600);

            Log("28.    Click on the Users");
            m_User.ClicksOn(PageCommon.UsersSpanish);

            Log("29.    Verify that all the components have been translated to the selected language.");
            m_User.WaitsFor(() => m_User.GetsTextOf(UsersPage.Header).Contains("Usuarios"));
            m_User.WaitsFor(() => m_User.GetsTextOf(UsersPage.SendButtonLabel).Contains("Enviar"));
            m_User.WaitsFor(() => m_User.GetsTextOf(UsersPage.ShareLinkButtonLabel).Contains("Compartir"));

            Log("30.    Click on the Settings");
            m_User.ClicksOn(PageCommon.SettingsSpanish);

            Log("31.    Verify that all the components have been translated to the selected language.");
            m_User.WaitsFor(() => m_User.GetsTextOf(SettingsPage.DeleteProjectButtonLabel).Contains("Borrar este proyecto"));

            Log("Cleanup steps");
            Log("    Restore the UI language to English");
            SetUiLanguageToEnglish();

            Log("    Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK201_VerifyLocalization has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK202_PageNotFound()
        {
            // Was TestLodge TC59
            Log("In DOK202_PageNotFound...");
            Log("Action Steps:");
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

            Log("7.Click the Login button.");
            Log("8.Click on the Login with Paratext button.");
            Log("9.    Verify that the page redirected to the “Authorise Application” page");
            Log("10.    Enter valid Paratext email id and hit \"Enter\"");
            Log("11.    Verify that the page redirected to the “Google sign in” page");
            Log("12.    Click the Next button on the “Google sign in” page");
            Log("13.    Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("14.Verify that the user lands on the \"My Projects\" page upon successful login.");
            m_User.WaitsForUrl(ProjectsPage.UrlSuffix, false, 120);

            Log("15.    Click the \"Connect\" button on the \"Scriptureforge QA\" project.");
            Log("16.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("17.    Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("18.Verify that the \"Community Checking\" checkbox is checked.");
            Log("19.Click on the “Connect” button");
            Log("20.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true);

            Log("Cleanup steps");
            Log("    Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK202_PageNotFound has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK206_SfmLabelsShow()
        {
            // Was TestLodge TC68
            Log("In DOK206_SfmLabelsShow...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            // See MAT chapter 8 for the SFM markers

            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click the \"Connect\" button for the \"Scriptureforge QA\" project.");
            Log("12.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("14.Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("15.Click on the \"Connect\" button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("17.Click on the \"Edit & Review\" from the navigation menu.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("18.Select the book “Genesis” and Chapter 1 from the dropdown.");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Matthew"));

            m_User.ClicksOn(TranslatePage.ChapterSelector);
            m_User.ClicksOn(TranslatePage.SelectChapter(8));

            Log("19.Verify the marker/ style that appeared in the chapter(which is set in the PT)");
            m_User.WaitsForVisible(TranslatePage.TargetSfmSegment("mte_1"));
            m_User.WaitsForVisible(TranslatePage.TargetSfmSegment("p_1"));
            m_User.WaitsForVisible(TranslatePage.TargetSfmSegment("p_2"));
            m_User.WaitsForVisible(TranslatePage.TargetSfmSegment("s_1"));

            Log("20.Click on the segment which has style");
            m_User.ClicksOn(TranslatePage.TargetSfmSegment("mte_1"));

            Log("21.Verify the segment name and description appeared in the segment label");
            string description = m_User.GetsAttributeOf(TranslatePage.TargetSfmSegment("mte_1"), "data-style-description");
            Assert.That(description, Contains.Substring("Major Title Ending"), "Description is correct.");

            m_User.ClicksOn(TranslatePage.TargetSfmSegment("s_1"));
            description = m_User.GetsAttributeOf(TranslatePage.TargetSfmSegment("s_1"), "data-style-description");
            Assert.That(description, Contains.Substring("Heading - Section Level 1"), "Description is correct.");

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK206_SfmLabelsShow has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK208_ShowNotes()
        {
            // Was TestLodge TC073
            Log("In DOK208_ShowNotes...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps:");
            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/. ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the project \"French target\".");
            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select the DBL resources or any project as the Source project.");
            Log("10.Verify that the \"Community Checking\" checkbox is checked.");
            Log("11.Click on the “Connect” button");
            Log("12.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("13.Navigate to the “Edit & review” page");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("14.Select the book and chapter from the dropdown in the header that has note icons");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Matthew"));

            m_User.ClicksOn(TranslatePage.ChapterSelector);
            m_User.ClicksOn(TranslatePage.SelectChapter(5));

            Log("15.Verify that the notes added in the PT should appear without any issues.");
            m_User.WaitsFor(() => m_User.GetsAttributeOf(TranslatePage.TargetVerseNote(5, 1, 1), "style").Contains("flag1.png"));
            m_User.WaitsFor(() => m_User.GetsAttributeOf(TranslatePage.TargetVerseNote(5, 2, 1), "style").Contains("tag1.png"));

            m_User.ClicksOn(TranslatePage.TargetVerseNote(5, 1, 1));
            m_User.WaitsForVisible(TranslatePage.NotesDialog);
            m_User.WaitsFor(() => m_User.GetsTextOf(TranslatePage.NoteTextText).Contains("Note 1 with flag."));
            m_User.ClicksOn(TranslatePage.CommentCloseButton);
            m_User.WaitsFor(() => m_User.AsksIsVisible(TranslatePage.NotesDialog) == false);

            m_User.ClicksOn(TranslatePage.TargetVerseNote(5, 2, 1));
            m_User.WaitsForVisible(TranslatePage.NotesDialog);
            m_User.WaitsFor(() => m_User.GetsTextOf(TranslatePage.NoteTextText).Contains("Note 2 with label icon."));
            m_User.ClicksOn(TranslatePage.CommentCloseButton);
            m_User.WaitsFor(() => m_User.AsksIsVisible(TranslatePage.NotesDialog) == false);

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK208_ShowNotes has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK210_ChangeSourceProject()
        {
            // Was TestLodge TC075
            Log("In DOK210_ChangeSourceProject...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click the \"Connect\" button on the \"Scriptureforge QA\" project.");
            Log("12.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("14.Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("15.Click on the \"Connect\" button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("17.Click on Edit &Review from the navigation menu.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("18.Verify that the selected DBL resource “FRC97” appears in the left pane(Source Project)");
            m_User.WaitsFor(() => m_User.GetsTextOf(TranslatePage.SourceProjectTab).Contains(Settings["SourceProjectName"]));

            Log("19.Click on Settings from the navigation menu");
            m_User.ClicksOn(PageCommon.Settings);
            m_User.WaitsForUrl(SettingsPage.UrlSuffix);
            // Wait for progress bar to go away
            // Give it a chance to appear
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.WaitsForVisible(PageCommon.InactiveProgressBar);

            Log("20.Verify that the DBL resource “FRC97 – Français courant 97 final version” appears in the Source Text(optional) dropdown below Translate.");
            m_User.WaitsFor(() => m_User.GetsInputValueOf(SettingsPage.SourceTextInput).Contains(Settings["SourceProjectName"]));

            Log("21.Remove “FRC97 – Français courant 97 final version” from the Source Text(optional) dropdown.");
            m_User.SetsTextOfTo(SettingsPage.SourceTextInput, "");

            Log("22.Verify that the resource is removed from the Source Text(optional) dropdown.");
            m_User.WaitsFor(() => m_User.GetsInputValueOf(SettingsPage.SourceTextInput) == "");

            Log("23.Select  “DHH94 - Spanish: Dios Habla Hoy DC Edición Estándar” DBL resource from the Source Text(optional) dropdown.");
            m_User.SetsTextOfTo(SettingsPage.SourceTextInput, Settings["DraftingProjectShortName"]);
            m_User.PressKey((char)ConsoleKey.Enter);
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.ClicksOn(ConnectProjectPage.SourceTextSelector(1));
            Thread.Sleep(TimeSpan.FromSeconds(1));

            Log("24.Click on Edit &Review from the navigation menu.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("25.Verify that the selected DBL resource “DHH94” appears in the left pane(Source Project)");
            try
            {
                m_User.WaitsFor(() => m_User.GetsTextOf(TranslatePage.SourceProjectTab).Contains(Settings["DraftingProjectShortName"]), failIfTimeout: false);
            }
            catch
            {
                Log("Resource did not appear. Refreshing page and waiting for it to appear.");
                m_User.RefreshesPage();
                m_User.WaitsFor(() => m_User.GetsTextOf(TranslatePage.SourceProjectTab).Contains(Settings["DraftingProjectShortName"]));
                Log("Resource appeared.");
            }

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK210_ChangeSourceProject has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK211_UnselectDblProject()
        {
            // Was TestLodge TC076
            Log("In DOK211_UnselectDblProject...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click the \"Connect\" button on the \"Scriptureforge QA\" project.");
            Log("12.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("14.Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("15.Click on the \"Connect\" button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("17.Navigate to Settings.");
            m_User.ClicksOn(PageCommon.Settings);
            m_User.WaitsForUrl(SettingsPage.UrlSuffix);

            Log("18.Verify that the DBL resource “FRC97 – Français courant 97 final version” appears in the Source Text(optional) dropdown below Translate.");
            m_User.WaitsFor(() => m_User.GetsInputValueOf(SettingsPage.SourceTextInput).Contains(Settings["SourceProjectName"]));

            Log("19.Click on Edit &Review from the navigation menu.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("20.Verify that the selected DBL resource “FRC97” appears in the left pane(Source Project).");
            m_User.WaitsFor(() => m_User.GetsTextOf(TranslatePage.SourceProjectTab).Contains(Settings["SourceProjectName"]));

            Log("21.Navigate to Settings.");
            m_User.ClicksOn(PageCommon.Settings);
            m_User.WaitsForUrl(SettingsPage.UrlSuffix);

            Log("22.Remove “FRC97 – Français courant 97 final version” from the Source Text(optional) dropdown.");
            m_User.SetsTextOfTo(SettingsPage.SourceTextInput, "");

            Log("23.Verify that the resource is removed from the Source Text(optional) dropdown.");
            m_User.WaitsFor(() => m_User.GetsInputValueOf(SettingsPage.SourceTextInput) == "");

            Log("24.Navigate to the Edit & Review page.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("25.Verify that the source project “FRC97” is not displayed.");
            bool visible = m_User.AsksIsVisible(TranslatePage.SourcePane);
            Assert.That(visible, Is.True, "Source pane should be visible.");
            string tabName = m_User.GetsTextOf(TranslatePage.SourceProjectTab);
            Assert.That(tabName, Does.Not.Contain("FRC97"), "Source project “FRC97” is not displayed");
            Assert.That(tabName, Contains.Substring("New Tab"), "Source pane is a new tab");


            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK211_UnselectDblProject has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK213_CheckSettingsAfterNavigation()
        {
            // Was TestLodge TC88
            Log("In DOK213_CheckSettingsAfterNavigation...");

            Log("Setup steps:");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click the 'Login' button.");
            Log("4.Click on the 'Login with Paratext' on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            Log("10.Verify that the user lands on the 'My projects' page upon successful login.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("11.Click 'Connect' on the project 'Sample French'.");
            Log("12.Verify that the page is redirected to the 'Connect Paratext Project' page.");
            Log("13.Select the DBL resources or any project from the Source text(optional) dropdown list.");
            Log("14.Click the “Connect” button.");
            Log("15.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("16.Navigate to the “Settings” page");
            Thread.Sleep(TimeSpan.FromSeconds(2));
            m_User.ClicksOn(PageCommon.Settings);
            m_User.WaitsForUrl(SettingsPage.UrlSuffix);

            Log("17.    Verify the \"Source text\" textbox appeared with the project selected on step 13 ");
            m_User.WaitsForVisible(SettingsPage.SourceTextInput);

            Log("18.Verify the “Enable Biblical Terms” check box appeared");
            m_User.WaitsForVisible(SettingsPage.EnableBiblicalTermsCheckbox);

            Log("19.Verify the “Community Checking” is checked by default");
            m_User.WaitsFor(() => m_User.AsksIsChecked(SettingsPage.CommunityCheckingCheckbox));

            Log("20.Verify the “Allow checkers to see each other's answers and comments” is checked by default under the “Community Checking” task.");
            m_User.WaitsFor(() => m_User.AsksIsChecked(SettingsPage.CommunitySeeOthersCheckbox));

            Log("21.Verify that the “Hide Scripture text” section is unchecked by default");
            m_User.WaitsFor(() => false == m_User.AsksIsChecked(SettingsPage.CommunityHideScriptureCheckbox));

            Log("22. Verify the \"Set which answers will be exported as comments when syncing with Paratext.\" pane appeared.");
            Log("23.Verify the \"Answers flagged for review\" radio button selected by default");
            m_User.WaitsFor(() => m_User.AsksIsChecked(SettingsPage.FlaggedForReviewRadioButton));

            Log("24.Scroll down to Sharing Setting section");
            bool checkedState;
            Log("25.Verify that the “Allow translators to invite any guest role” check box is displayed as unchecked");
            m_User.WaitsForVisible(SettingsPage.AllowTranslatorsToInviteAnyGuestRole);
            checkedState = m_User.AsksIsChecked(SettingsPage.AllowTranslatorsToInviteAnyGuestRole);
            Assert.That(checkedState, Is.False, "AllowTranslatorsToInviteAnyGuestRole should be unchecked.");

            Log("26.Verify that the Checkboxes appeared for the Scripture Forge guests user");
            m_User.WaitsForVisible(SettingsPage.AllowCheckersToInviteCheckers);
            m_User.WaitsForVisible(SettingsPage.AllowCommentersToInviteCommenters);
            m_User.WaitsForVisible(SettingsPage.AllowViewersToInviteViewers);

            Log("27.Verify that the “Allow community checkers to invite community checkers” check box is displayed as unchecked");
            checkedState = m_User.AsksIsChecked(SettingsPage.AllowCheckersToInviteCheckers);
            Assert.That(checkedState, Is.False, "AllowCheckersToInviteCheckers should be unchecked.");

            Log("28.Verify that the “Allow commenters to invite commenters” checkbox is displayed as unchecked");
            checkedState = m_User.AsksIsChecked(SettingsPage.AllowCommentersToInviteCommenters);
            Assert.That(checkedState, Is.False, "AllowCommentersToInviteCommenters should be unchecked.");

            Log("29.Verify that the “Allow viewers to invite viewers” checkbox is displayed as unchecked");
            checkedState = m_User.AsksIsChecked(SettingsPage.AllowViewersToInviteViewers);
            Assert.That(checkedState, Is.False, "AllowViewersToInviteViewers should be unchecked.");

            Log("30.Verify that the “Insights” section appeared with “Enable auto-corrections” and “Enable assessments” checkboxes");
            m_User.WaitsForVisible(SettingsPage.InsightSectionTitle);
            m_User.WaitsForVisible(SettingsPage.AutoCorrectionsCheckBox);
            m_User.WaitsForVisible(SettingsPage.AssessmentsCheckBox);

            Log("31.Verify the “Danger Zone” section appears with the “Delete this project” button.");
            m_User.WaitsForVisible(SettingsPage.DeleteProjectButton);

            Log("Cleanup Steps:");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK213_CheckSettingsAfterNavigation has completed!");
        }

        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK214_TaskStateWhenSettingsChange()
        {
            // Was TestLodge TC89
            Log("In DOK214_TaskStateWhenSettingsChange...");

            Log("Setup steps:");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click the 'Login' button.");
            Log("4.Click on the 'Login with Paratext' on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            Log("10.Verify that the user lands on the 'My projects' page upon successful login.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("11.Click 'Connect' on the project 'Sample French'.");
            Log("12.Verify that the page is redirected to the 'Connect Paratext Project' page.");
            Log("13.Select the DBL resources or any project from the Source text(optional) dropdown list.");
            Log("14.Click the “Connect” button.");
            Log("15.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("16.Click on Settings page");
            m_User.ClicksOn(PageCommon.Settings);
            m_User.WaitsForUrl(SettingsPage.UrlSuffix);

            Log("17.Uncheck the Enable Community checking option");
            // If we try to click too soon, it doesn't take.
            m_User.WaitsForVisible(SettingsPage.CommunityCheckingCheckbox);
            Thread.Sleep(TimeSpan.FromSeconds(2));
            // It should be checked by default.
            Assert.That(m_User.AsksIsChecked(SettingsPage.CommunityCheckingCheckbox), Is.True, "Enable Community Checking should be enabled by default.");

            m_User.SetCheckedState(SettingsPage.CommunityCheckingCheckbox, false);

            Log("18.Verify that the green tick appeared");
            m_User.WaitsForVisible(SettingsPage.CommunityCheckingTickMark);

            Log("19.Verify that the Community checking disappeared in the navigation drawer");
            m_User.WaitsFor(() => false == m_User.AsksIsVisible(PageCommon.CommunityCheckingSection));


            Log("Cleanup Steps:");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();


            Log("DOK214_TaskStateWhenSettingsChange has completed!");
        }

        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK215_SelectSourceProject()
        {
            // Was TestLodge TC90
            Log("In DOK215_SelectSourceProject...");

            Log("Setup steps:");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click the 'Login' button.");
            Log("4.Click on the 'Login with Paratext' on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            Log("10.Verify that the user lands on the 'My projects' page upon successful login.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("11.Click \"Connect\" on the project \"Project Alpha\".");
            Log("12.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Click on the “Connect” button");
            Log("14.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true);

            Log("15.Navigate to the “Settings” page");
            m_User.ClicksOn(PageCommon.Settings);
            m_User.WaitsForUrl(SettingsPage.UrlSuffix);

            Log("16.Click on the “Source Text” field");
            m_User.ClicksOn(SettingsPage.SourceTextInput);

            Log("17.Select the DBL resource (“EASY - Easy English Bible 2018”) as the Source project.");
            m_User.SetsTextOfTo(SettingsPage.SourceTextInput, Settings["SourceProjectName"]);
            m_User.PressKey((char)ConsoleKey.Enter);
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.ClicksOn(ConnectProjectPage.SourceTextSelector(1));
            Thread.Sleep(TimeSpan.FromSeconds(1));

            Log("18.Click on the Edit and Review from the navigation drawer");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("19.Verify that the source project appears on the left pane");
            try
            {
                m_User.WaitsFor(() => m_User.GetsTextOf(TranslatePage.SourceProjectTab).Contains(Settings["SourceProjectName"]), failIfTimeout: false);
            }
            catch
            {
                Log("Resource did not appear. Refreshing page and waiting for it to appear.");
                m_User.RefreshesPage();
                m_User.WaitsFor(() => m_User.GetsTextOf(TranslatePage.SourceProjectTab).Contains(Settings["SourceProjectName"]));
                Log("Resource appeared.");
            }


            Log("Cleanup Steps:");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK215_SelectSourceProject has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK216_SeeOthersAnswers()
        {
            // Was TestLodge TC93
            Log("In DOK216_SeeOthersAnswers...");

            Log("Setup steps:");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps");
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
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the 'My projects' page upon successful login.");
            Log("11.Click 'Connect' on the project 'Sample French'.");
            Log("12.Verify that the page is redirected to the 'Connect Paratext Project' page.");
            Log("13.Select the DBL resources or any project from the Source text(optional) dropdown list.");
            Log("14.Verify that the 'Enable Community Checking' checkbox is checked.");
            Log("15.Click the “Connect” button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("17.Click on “Questions & Answers” from Navigation drawer");
            m_User.ClicksOn(PageCommon.CommunityQandA);
            m_User.WaitsForUrl(CheckingBookPage.UrlSuffix);

            Log("18.Select the Book, Chapter and verse from the drop-down");

            Log("19.Click on \"Add question\" located at the bottom-right side pane.");
            Thread.Sleep(TimeSpan.FromMilliseconds(3000));
            m_User.ClicksOn(CheckingBookPage.AddQuestionButton);

            Log("20.Verify that the New Question dialog box opens.");
            Log("21.Type \"Question 1\" in the question text field.");
            Log("22.Click the “Save” button.");
            string desiredQuestionText = "This is my question.";
            AddQuestionDialog.AddQuestion(m_User, "MAT 1:1", desiredQuestionText);

            Log("23.Verify that the newly created question is listed in Questions & Answers.");
            m_User.WaitsForVisible(CheckingBookPage.SelectQuestion(1));

            Log("24.Click on the Users from Navigation bar");
            m_User.ClicksOn(PageCommon.Users);
            m_User.WaitsForUrl(UsersPage.UrlSuffix);

            Log("25.Click on the share button");
            Log("26.Verify that the Share dialog opens.");
            Log("27.Click Change and select “Community checker” under Anyone with the link can answer questions.");
            Log("28.Click Change and select “Anyone with the link” under Link can be used by.");
            Log("29.Click Change and select “7 days” under Link expires in.");
            Log("30.Click Change and select “English (US)” under Invitation will be shared in.");
            Log("31.Click on the Copy button");
            string link = m_Task.GetLink();

            Log("As a Community checker 1...");
            Log("1.Open the Browser (Firefox) and paste URL from clipboard");
            IPlaywright playwright = Playwright.CreateAsync().Result;
            m_Browser2 = playwright.Chromium.LaunchAsync(BrowserOptions).Result;
            m_Context2 = m_Browser2.NewContextAsync(ContextOptions).Result;

            m_Page2 = m_Context2.NewPageAsync().Result;
            m_User2 = new User(m_Page2);
            m_Task2 = new Task(m_User2, m_Page2);

            Log("2.Verify that the user redirected to the Join page");
            Log("3.Enter the name (Checker 1)");
            Log("4.Click on the Join button");
            Log("5.Verify that the Checker user joined the project successfully");
            m_Task2.LogsInWithLink(Settings["CheckerName"], link);

            Log("   Verify the project added to the checker user.");
            m_User2.WaitsForVisible(PageCommon.ProjectName);
            m_User2.WaitsFor(() => m_User2.GetsTextOf(PageCommon.ProjectName) == Settings["ProjectName"]);

            Log("6.Click on the “Questions & answers” section in the Navigation drawer.");
            m_User2.ClicksOn(PageCommon.CommunityQandA);
            m_User2.WaitsForUrl(CheckingBookPage.UrlSuffix);

            Log("7.Select the book and chapter(Genesis 1) from dropdown list.");

            Log("8.Verify that the admin added \"Question 1\" is displayed");
            m_User2.WaitsForVisible(CheckingBookPage.SelectQuestion(1));

            Log("9.Click on the Question and Click “Add answer” button");
            m_User2.ClicksOn(CheckingBookPage.SelectQuestion(1));
            m_User2.ClicksOn(CheckingBookPage.AddAnswerButton);

            Log("10.Enter the text answer and click on the save button");
            m_User2.SetsTextOfTo(CheckingBookPage.AnswerTextArea, "This is my final answer");
            m_User2.ClicksOn(CheckingBookPage.SaveAnswerButton);

            Log("11.Verify that the added answer appeared under the question");
            m_User2.WaitsForVisible(CheckingBookPage.NumAnswersText);

            Log("   Logout from the checker user");
            m_Task2.LogsOut();

            Log("As a Community checker 2");
            Log("1.Open the Browser (Brave) and paste URL from clipboard");
            Log("2.Verify that the user redirected to the Join page");
            Log("3.Enter the name (Checker 2)");
            Log("4.Click on the Join button");
            m_Task2.LogsInWithLink(Settings["NonuserName"], link);

            Log("5.Verify that the Checker user joined the project successfully");
            m_User2.WaitsForVisible(PageCommon.ProjectName);
            m_User2.WaitsFor(() => m_User2.GetsTextOf(PageCommon.ProjectName) == Settings["ProjectName"]);

            Log("6.Click on the Questions and answers");
            m_User2.ClicksOn(PageCommon.CommunityQandA);
            m_User2.WaitsForUrl(CheckingBookPage.UrlSuffix);

            Log("7.Select the book and chapter(Genesis 1) from dropdown list.");

            Log("8.Verify that the admin added \"Question 1\" is displayed");
            m_User2.WaitsForVisible(CheckingBookPage.SelectQuestion(1));

            Log("9.Click on the Question and Click “Add answer” button");
            m_User2.ClicksOn(CheckingBookPage.SelectQuestion(1));
            m_User2.ClicksOn(CheckingBookPage.AddAnswerButton);

            Log("10.Enter the text answer and click on the save button");
            m_User2.SetsTextOfTo(CheckingBookPage.AnswerTextArea, "This is my best answer");
            m_User2.ClicksOn(CheckingBookPage.SaveAnswerButton);

            Log("11.Verify that the added answer appeared under the question");
            m_User2.WaitsFor(() => m_User2.GetsTextOf(CheckingBookPage.AnswerAuthor(2)).Contains(Settings["CheckerName"]));

            Log("12.Verify the answer added by the community checker 1 user appears");
            m_User2.WaitsFor(() => m_User2.GetsTextOf(CheckingBookPage.AnswerAuthor(1)).Contains("Me"));

            Log("Logout from the checker m_User2");
            m_Task2.LogsOut();

            Log("Shut down second browser.");
            m_Page2.CloseAsync().Wait();
            m_Page2 = null;
            m_Context2.CloseAsync().Wait();
            m_Context2 = null;
            m_Browser2.CloseAsync().Wait();
            m_Browser2 = null;


            Log("Cleanup steps:");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK216_SeeOthersAnswers has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK218_AddTextOffline()
        {
            // Was TestLodge TC95
            Log("In DOK218_AddTextOffline...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");
            Log("1.Open the URL https://qa.scriptureforge.org/ in any browser.");
            Log("2.Click the \"Login button.");
            Log("3.Click \"Login with Paratext\" on the login page.");
            Log("4.Enter your Paratext credentials and click \"Login.\"");
            Log("5.Verify that the user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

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
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("15.Verify the dropdown menu in the header should have a book");
            string book = m_User.GetsTextOf(TranslatePage.BookSelector);
            Assert.That(book, Is.EqualTo("Matthew"), "The book dropdown contains our book");

            Log("16.Navigate to the book page which chapter has empty verse boxes");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Matthew"));

            m_User.ClicksOn(TranslatePage.ChapterSelector);
            m_User.ClicksOn(TranslatePage.SelectChapter(4));

            // If there is a progress bar, wait for it to go away before we go offline
            m_Task.WaitForProgressToFinish();

            Log("17.Turn off the internet connection in the system");
            m_Context.SetOfflineAsync(true).Wait();

            Log("18.Verify the offline icon appeared on the avatar icon");
            m_User.WaitsForVisible(PageCommon.OfflineIcon);

            Log("19.Enter some text in the empty verse boxes(v1 to v10)");
            string[] verses = TranslatePage.EnterVerseText(4, m_User);

            Log("20.Verify the text saved in the verse boxes when moving the mouse cursor in empty verse boxes");
            TranslatePage.CheckVerses(m_User, 4, verses);

            Log("21.Please wait for Two minutes");
            Thread.Sleep(TimeSpan.FromMinutes(2.0));

            Log("22.Turn on the internet connection in the system");
            m_Context.SetOfflineAsync(false).Wait();

            Log("23.Verify the offline icon is removed from the avatar icon.");
            m_User.WaitsFor(() => m_User.AsksIsVisible(PageCommon.OfflineIcon) == false);

            Log("24.Verify entered the text saved in the verse boxes after turning on the internet connection");
            // Give it a chance to go away
            Thread.Sleep(TimeSpan.FromSeconds(5));
            TranslatePage.CheckVerses(m_User, 4, verses);

            Log("25.Verify no error dialog appeared on the browser screen.");
            // Done in TearDown

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK218_AddTextOffline has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK226_CancelInvite()
        {
            // Was TestLodge TC106
            Log("In DOK226_CancelInvite...");

            Log("Setup steps:");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action steps");
            Log("1. Open the URL https://qa.scriptureforge.org/ in any browser.");
            Log("2. Click the Login button on the “landing” page.");
            Log("3. Click the “Log In With Paratext” button.");
            Log("4. Enter the project admin credentials.");
            Log("5. Verify that the user is logged in successfully.");
            Log("6. Verify that the user lands on the \"My Projects\" page upon successful login.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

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
            m_User.WaitsForUrl(UsersPage.UrlSuffix);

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
            m_User.WaitsForVisible(PageCommon.SnackBar);
            Assert.That(m_User.GetsTextOf(PageCommon.SnackBar), Contains.Substring("An invitation email has been sent"), "Invite sent message should be sent");

            Log("19.Verify the user’s status is displayed as “Awaiting response from “Email address” has added in the user’s list");
            m_User.WaitsFor(() => m_User.GetsTextOf(UsersPage.NewUserStatus).Contains("Awaiting response"));

            Log("20.Verify the user’s role is displayed as “Community checker”");
            m_User.WaitsFor(() => m_User.GetsTextOf(UsersPage.NewUserRole).Contains("Community Checker"));

            Log("21.Click on the three - dot menu option");
            m_User.ClicksOn(UsersPage.GuestOptions(1));

            Log("22.Verify the Cancel Invite button is displayed");
            m_User.WaitsForVisible(UsersPage.NewUserCancelInvite);

            Log("23.Click on the Cancel button for invited users");
            m_User.ClicksOn(UsersPage.NewUserCancelInvite);

            Log("24.Verify the Invitation has been removed for the checker user from the User’s page");
            m_User.WaitsFor(() => m_User.GetsCountOf(UsersPage.GuestUserRows) == 0);

            Log("Cleanup steps:");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK226_CancelInvite has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK230_ShareFeatureTranslator()
        {
            // Was TestLodge TC111
            Log("In DOK230_ShareFeatureTranslator...");

            Log("Setup steps:");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action steps");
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
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the 'My projects' page upon successful login.");
            Log("11.Click 'Connect' on the project 'Sample French'.");
            Log("12.Verify that the page is redirected to the 'Connect Paratext Project' page.");
            Log("13.Select the DBL resources or any project from the Source text(optional) dropdown list.");
            Log("14.Verify that the 'Enable Community Checking' checkbox is checked.");
            Log("15.Click the “Connect” button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true);

            Log("17.Navigate to the Setting page.");
            m_User.ClicksOn(PageCommon.Settings);
            m_User.WaitsForUrl(SettingsPage.UrlSuffix);

            Log("18.Check the “Allow viewers to invite viewers” checkbox under the ‘Scripture Forge guests’ section");
            m_User.ClicksOn(SettingsPage.AllowViewersToInviteViewers);

            Log("19.Verify the green tick mark is displayed.");
            m_User.WaitsForVisible(SettingsPage.AllowViewersTickMark);

            Log("20.Navigate to the Users page by clicking on the Users menu.");
            m_User.ClicksOn(PageCommon.Users);
            m_User.WaitsForUrl(UsersPage.UrlSuffix);

            Log("21.Open the Share dialog by clicking the \"Share\" button.");
            m_User.ClicksOn(UsersPage.ShareLinkButton);
            m_User.WaitsForVisible(ShareDialog.DialogTitle);
            // If I fly through these steps, sometimes the link can't be used by multiple people
            Thread.Sleep(TimeSpan.FromMilliseconds(500));

            Log("22.Click the \"Change\" button and then select \"Viewer\" in the Public.");
            m_User.ClicksOn(ShareDialog.ChangeRoleButton);
            m_User.WaitsForVisible(ShareDialog.ViewerChoice);
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            m_User.ClicksOn(ShareDialog.ViewerChoice);

            Log("23.Click the \"Change\" button and then select \"Anyone with the link\" in the Group.");
            m_User.ClicksOn(ShareDialog.ChangeNumLinkUsersButton);
            m_User.WaitsForVisible(ShareDialog.AnyoneChoice);
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            m_User.ClicksOn(ShareDialog.AnyoneChoice);

            Log("24.Verify the “App notice” message should not appear about the URL information");
            m_User.WaitsFor(() => m_User.AsksIsVisible(ShareDialog.AppNotice) == false);

            Log("25.Click the \"Change\" button and then select \"only the recipient\" in the Group.");
            m_User.ClicksOn(ShareDialog.ChangeNumLinkUsersButton);
            m_User.WaitsForVisible(ShareDialog.OnlyRecipientChoice);
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            m_User.ClicksOn(ShareDialog.OnlyRecipientChoice);

            Log("26.Verify the “App notice” message should appear about the URL information");
            m_User.WaitsForVisible(ShareDialog.AppNotice);

            Log("27.Click “Change” button in the invitation and select “English (US)”");
            m_User.WaitsForVisible(ShareDialog.ChangeLanguageButton);
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            m_User.ClicksOn(ShareDialog.ChangeLanguageButton);

            m_User.WaitsForVisible(ShareDialog.EnglishUSChoice);
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            m_User.ClicksOn(ShareDialog.EnglishUSChoice);

            Log("28.Copy the link by clicking on the ‘Copy Link’ button");
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            m_User.ClicksOn(ShareDialog.CopyLinkButton);

            Log("29.Verify that ‘Link copied to clipboard’ snackbar message appeared");
            m_User.WaitsForVisible(PageCommon.SnackBar);
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            string text = m_User.GetsTextOf(PageCommon.SnackBar);
            Assert.That(text.Contains("Link copied to clipboard"));

            Log("     Get link from clipboard");
            string? link = m_Page.EvaluateAsync<string>("navigator.clipboard.readText()").Result;
            Assert.That(string.IsNullOrEmpty(link), Is.False, "We should get a link from clipboard");

            Log("30.Close the share dialog by clicking the \"X\" button.");
            m_User.ClicksOn(ShareDialog.CloseButton);


            Log("As a viewer user.");
            Log("31.    Open a web browser");
            IPlaywright playwright = Playwright.CreateAsync().Result;
            m_Browser2 = playwright.Chromium.LaunchAsync(BrowserOptions).Result;
            m_Context2 = m_Browser2.NewContextAsync(ContextOptions).Result;

            m_Page2 = m_Context2.NewPageAsync().Result;
            m_User2 = new User(m_Page2);
            m_Task2 = new Task(m_User2, m_Page2);

            Log("32.    Paste the invitation URL copied by the Admin.");
            Log("33.    Verify that the user lands on the Join project page.");
            Log("34.    Enter the user name in the Name input field.");
            Log("35.    Click on the Join button.");
#pragma warning disable CS8604  // We check for null above
            m_Task2.LogsInWithLink(Settings["CheckerName"], link, urlSuffix: TranslatePage.UrlSuffix);
#pragma warning restore CS8604
            Log("36.    Verify that the user joined the project successfully.");
            m_User2.WaitsForVisible(PageCommon.TranslateEditAndReview);

            Log("37.    Click on the \"Edit & review\" from the navigation menu.");
            m_User2.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User2.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("38.    Verify that the share icon appears above the quill box ");
            m_User2.WaitsForVisible(TranslatePage.ShareButton);

            Log("       Log out from the Viewer user.");
            m_Task2.LogsOut();

            Log("Shut down second browser.");
            m_Page2.CloseAsync().Wait();
            m_Page2 = null;
            m_Context2.CloseAsync().Wait();
            m_Context2 = null;
            m_Browser2.CloseAsync().Wait();
            m_Browser2 = null;


            Log("Cleanup steps:");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK230_ShareFeatureTranslator has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK231_ShareFeatureCommunity()
        {
            // Was TestLodge TC112
            Log("In DOK231_ShareFeatureCommunity...");

            Log("Setup steps:");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action steps");
            Log("1. Open the URL https://qa.scriptureforge.org/ in any browser.");
            Log("2. Click the Login button on the “landing” page.");
            Log("3. Click the “Log In With Paratext” button.");
            Log("4. Enter the project admin credentials.");
            Log("5. Verify that the user is logged in successfully.");
            Log("6. Verify that the user lands on the \"My Projects\" page upon successful login.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("   Navigate to the “Connect-Project” page");
            ConnectProjectPage.NavigateToConnectToProject(m_User);

            Log("7. Click \"Connect\" on the \"Sample French\" project.");
            Log("8. Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("9. Select the DBL resources “DHH94” in the Source Text (optional)\" dropdown list.");
            Log("10. Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("11. Click the \"Connect\" button.");
            Log("12. Verify that the project is connected successfully");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("13.Navigate to the “Settings” page.");
            m_User.ClicksOn(PageCommon.Settings);
            m_User.WaitsForUrl(SettingsPage.UrlSuffix);

            Log("14.Enable the “Allow Community Checkers to invite community checkers” check box under the \"Sharing Settings --> Scripture forge guests\" pane.");
            m_User.ClicksOn(SettingsPage.AllowCheckersToInviteCheckers);

            Log("15.Verify the green tick mark is displayed.");
            m_User.WaitsForVisible(SettingsPage.AllowCheckersTickMark);

            Log("16.Navigate to the Users page by clicking on the Users menu.");
            m_User.ClicksOn(PageCommon.Users);
            m_User.WaitsForUrl(UsersPage.UrlSuffix);

            Log("17.Open the Share dialog by clicking the \"Share\" button.");
            m_User.ClicksOn(UsersPage.ShareLinkButton);
            m_User.WaitsForVisible(ShareDialog.DialogTitle);
            // If I fly through these steps, sometimes the link can't be used by multiple people
            Thread.Sleep(TimeSpan.FromMilliseconds(500));

            Log("18.Click the \"Change\" button and then select \"Community checker\" in the Public.");
            m_User.ClicksOn(ShareDialog.ChangeRoleButton);
            m_User.WaitsForVisible(ShareDialog.CheckerChoice);
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            m_User.ClicksOn(ShareDialog.CheckerChoice);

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

            Log("23.Click the \"Change\" button and then select the expire day “7 days” in the Link expires");
            m_User.WaitsForVisible(ShareDialog.ChangeExpiriationButton);
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            m_User.ClicksOn(ShareDialog.ChangeExpiriationButton);

            m_User.WaitsForVisible(ShareDialog.Expiration7daysChoice);
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            m_User.ClicksOn(ShareDialog.Expiration7daysChoice);

            Log("24.Click the \"Change\" button and then select “English(US)” in the Language");
            m_User.WaitsForVisible(ShareDialog.ChangeLanguageButton);
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            m_User.ClicksOn(ShareDialog.ChangeLanguageButton);

            m_User.WaitsForVisible(ShareDialog.EnglishUSChoice);
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            m_User.ClicksOn(ShareDialog.EnglishUSChoice);

            Log("25.Copy the share URL by clicking the “Copy Link” button.");
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            m_User.ClicksOn(ShareDialog.CopyLinkButton);

            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            string? link = m_Page.EvaluateAsync<string>("navigator.clipboard.readText()").Result;
            Assert.That(string.IsNullOrEmpty(link), Is.False, "Link from clipboard should not be null");

            Log("26.Close the share dialog by clicking the \"X\" button.");
            m_User.ClicksOn(ShareDialog.CloseButton);

            Log("As a Community checker User.");
            Log("1.Open a web browser");
            IPlaywright playwright = Playwright.CreateAsync().Result;
            m_Browser2 = playwright.Chromium.LaunchAsync(BrowserOptions).Result;
            m_Context2 = m_Browser2.NewContextAsync(ContextOptions).Result;

            m_Page2 = m_Context2.NewPageAsync().Result;
            m_User2 = new User(m_Page2);
            m_Task2 = new Task(m_User2, m_Page2);

            Log("2.Paste the invitation URL copied by the Admin.");
            Log("3.Verify that the user lands on the Join project page.");
            Log("4.Enter the user name in the Name input field.");
            Log("5.Click on the Join button.");
#pragma warning disable CS8604  // We check for null above
            m_Task2.LogsInWithLink(Settings["CheckerName"], link);
#pragma warning restore CS8604

            Log("6.Verify that the user joined the project successfully.");
            m_User2.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectName).Contains(Settings["ProjectName"]));

            Log("7.Click on the \"Questions and answers\" from the navigation menu.");
            m_User2.ClicksOn(PageCommon.CommunityQandA);
            m_User2.WaitsForUrl(CheckingBookPage.UrlSuffix);

            Log("8.Verify that the share icon appears above the quill box at the right corner.");
            m_User2.WaitsForVisible(CheckingBookPage.ShareButton);

            Log("Shut down second browser.");
            m_Page2.CloseAsync().Wait();
            m_Page2 = null;
            m_Context2.CloseAsync().Wait();
            m_Context2 = null;
            m_Browser2.CloseAsync().Wait();
            m_Browser2 = null;


            Log("Cleanup steps");
            Log("Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK231_ShareFeatureCommunity has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK232_SortQuestions()
        {
            // Was TestLodge TC114
            Log("In DOK232_SortQuestions...");

            Log("Setup steps:");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action steps");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click the 'Login' button.");
            Log("4.Click on the 'Login with Paratext' on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            Log("10.Verify that the user lands on the 'My projects' page upon successful login.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("   Navigate to the “Connect-Project” page");
            ConnectProjectPage.NavigateToConnectToProject(m_User);

            Log("11. Click \"Connect\" on the \"Project SIL\" project.");
            Log("12. Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("13. Click the \"Connect\" button.");
            Log("14. Verify that the project is connected successfully");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("15. Click on the Questions & Answers");
            m_User.ClicksOn(PageCommon.CommunityQandA);
            m_User.WaitsForUrl(CheckingBookPage.UrlSuffix);

            Log("16.    Click on “Add Questions” button");
            m_User.ClicksOn(CheckingBookPage.AddQuestionButton);

            Log("17.    Verify that the “New Question” dialog appeared");
            Log("18.    Enter the reference ‘GEN 1:1’ in the Scripture reference field");
            Log("19.    Enter the text question in the ‘Question’ text box");
            Log("20.    Click on the Save button");
            // I will use Matthew instead of Genesis
            string questionOneText = "The first question?";
            AddQuestionDialog.AddQuestion(m_User, "MAT 1:4", questionOneText);

            Log("21.    Verify that the Questions is created successfully for the reference ‘GEN 1:1’");
            string questionFromSf = m_User.GetsTextOf(CheckingBookPage.QuestionText(1));
            Assert.That(questionFromSf, Is.EqualTo(questionOneText), "Question matches what was set.");

            Log("22.    Add 2 more questions on the same book, same chapter and same verse");
            string questionTwoText = "The second question?";
            m_User.ClicksOn(CheckingBookPage.AddQuestionButton);
            AddQuestionDialog.AddQuestion(m_User, "MAT 1:4", questionTwoText);

            string questionThreeText = "The third question?";
            m_User.ClicksOn(CheckingBookPage.AddQuestionButton);
            AddQuestionDialog.AddQuestion(m_User, "MAT 1:4", questionThreeText);

            Log("23.Verify that the 3 sets of questions are sorted in canonical order (based on the order of \r\ncreation)");
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.QuestionText(1)).Contains(questionOneText));
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.QuestionText(2)).Contains(questionTwoText));
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.QuestionText(3)).Contains(questionThreeText));

            Log("24.Click on the Add Question icon");
            m_User.ClicksOn(CheckingBookPage.AddQuestionButton);

            Log("25.    Verify that the “New Question” dialog appeared");
            Log("26.    Enter the reference ‘GEN 1:5’ in the Scripture reference field");
            Log("27.    Enter the text question in the ‘Question 4’ text box");
            Log("28.    Click on the Save button");
            string questionFourText = "The fourth question?";
            AddQuestionDialog.AddQuestion(m_User, "MAT 1:5", questionFourText);

            Log("29.Verify that the added question appears below the previous questions in the canonical order (i.e. at the bottom of list)");
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.QuestionText(4)).Contains(questionFourText));

            Log("30.Click on the Add Question icon");
            m_User.ClicksOn(CheckingBookPage.AddQuestionButton);

            Log("31.Add a text question (“Question 5”) on the 4th verse (i.e. RUT 1:4)");
            string questionFiveText = "The fifth question?";
            AddQuestionDialog.AddQuestion(m_User, "MAT 1:4", questionFiveText);

            Log("32.Verify that the newly created question is added before the previously created question (i.e. last but one) and appeared below the three questions on the same verse");
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.QuestionText(1)).Contains(questionOneText));
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.QuestionText(2)).Contains(questionTwoText));
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.QuestionText(3)).Contains(questionThreeText));
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.QuestionText(4)).Contains(questionFiveText));
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.QuestionText(5)).Contains(questionFourText));

            Log("Cleanup Steps:");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK232_SortQuestions has completed!");
        }

        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK233_CheckManageQuestionsCounts()
        {
            // Was TestLodge TC115
            Log("In DOK233_CheckManageQuestionsCounts...");

            Log("Setup steps:");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click the \"Connect\" button on the \"Scriptureforge QA\" project.");
            Log("12.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("14.Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("15.Click on the \"Connect\" button.");
            Log("16.Verify that the project is connected successfully");
            m_Task.SetUpTestCase(true);

            Log("17.Click on the Questions & answers from Navigation bar");
            m_User.ClicksOn(PageCommon.CommunityQandA);
            m_User.WaitsForUrl(CheckingBookPage.UrlSuffix);

            Log("18.Click on the “Add Question” button");
            Log("19.Verify that the “New Question” dialog appeared");
            Log("20.Enter the reference ‘GEN 1:1’ in the Scripture reference field");
            Log("21.Enter the text question in the ‘Question’ text box");
            Log("22.Click on the Save button");
            m_User.ClicksOn(CheckingBookPage.AddQuestionButton);
            string questionOneText = "The first question?";
            AddQuestionDialog.AddQuestion(m_User, "MAT 2:10", questionOneText);

            Log("23.Verify that the created question appeared under the question pane");
            string questionFromSF = m_User.GetsTextOf(CheckingBookPage.QuestionText(1));
            Assert.That(questionFromSF, Contains.Substring(questionOneText), "The text should appear");

            Log("24.Open the Share dialog by clicking the \"Share\" button in the top right corner");
            Log("25.Click “Change” button in the invitation and select “English(US)”");
            Log("26.Copy the link by clicking on the ‘Copy Link’ button");
            Log("27.Verify that ‘Link copied to clipboard’ snackbar message appeared");
            Log("28.Close the share dialog by clicking the \"X\" button.");
            string link = m_Task.GetLink(shareLinkButton: CheckingBookPage.ShareButton);

            Log("As a Community checker 1");
            IPlaywright playwright = Playwright.CreateAsync().Result;
            m_Browser2 = playwright.Chromium.LaunchAsync(BrowserOptions).Result;
            m_Context2 = m_Browser2.NewContextAsync(ContextOptions).Result;

            m_Page2 = m_Context2.NewPageAsync().Result;
            m_User2 = new User(m_Page2);
            m_Task2 = new Task(m_User2, m_Page2);

            Log("29.Open the Browser(Firefox) and paste the copied URL");
            Log("30.Verify that the user redirected to the Join page");
            Log("31.Enter the name(Checker 1) and Click on the Join button");
            m_Task2.LogsInWithLink(Settings["CheckerEmail"], link);

            Log("32.Verify that the Checker user joined the project successfully");
            m_User2.WaitsForVisible(PageCommon.CommunityQandA);

            Log("33.Click on the ‘Questions & answers’");
            m_User2.ClicksOn(PageCommon.CommunityQandA);
            m_User2.WaitsForUrl(CheckingBookPage.UrlSuffix);

            Log("34.Verify that the admin created question appeared in the question pane");
            m_User.WaitsFor(() => m_User.GetsTextOf(CheckingBookPage.QuestionText(1)) == questionOneText);

            Log("35.Click on the Question and Click “Add answer” button");
            m_User2.ClicksOn(CheckingBookPage.SelectQuestion(1));
            m_User2.ClicksOn(CheckingBookPage.AddAnswerButton);

            Log("36.Enter the text answer and click on the save button");
            string answer1 = "My wonderful answer.";
            m_User2.SetsTextOfTo(CheckingBookPage.AnswerTextArea, answer1);
            m_User2.ClicksOn(CheckingBookPage.SaveAnswerButton);

            Log("37.Verify that the added answer appeared under the question");
            m_User2.WaitsFor(() => m_User2.GetsTextOf(CheckingBookPage.AnswerText(1)) == answer1);

            Log("    Log out checker 1");
            m_Task2.LogsOut();

            Log("As a Community checker 2");
            Log("38.Open the Browser(Brave) and paste the copied URL");
            Log("39.Verify that the user redirected to the Join page");
            Log("40.Enter the name(Checker 2) and Click on the Join button");
            m_Task2.LogsInWithLink("Checker Two", link);

            Log("41.Verify that the Checker user joined the project successfully");
            m_User2.WaitsForVisible(PageCommon.CommunityQandA);

            Log("42.Click on the ‘Questions & answers’");
            m_User2.ClicksOn(PageCommon.CommunityQandA);
            m_User2.WaitsForUrl(CheckingBookPage.UrlSuffix);

            Log("43.Verify that the admin created question appeared in the question pane");
            m_User2.WaitsFor(() => m_User2.GetsTextOf(CheckingBookPage.QuestionText(1)) == questionOneText);

            Log("44.Click on the Question and Click “Add answer” button");
            m_User2.ClicksOn(CheckingBookPage.SelectQuestion(1));
            m_User2.ClicksOn(CheckingBookPage.AddAnswerButton);

            Log("45.Enter the text answer and click on the save button");
            string answer2 = "An even better answer.";
            m_User2.SetsTextOfTo(CheckingBookPage.AnswerTextArea, answer2);
            m_User2.ClicksOn(CheckingBookPage.SaveAnswerButton);

            Log("46.Verify that the added answer appeared under the question");
            m_User2.WaitsFor(() => m_User2.GetsTextOf(CheckingBookPage.AnswerText(1)) == answer2);

            Log("47.Verify the answer added by the community checker 1 appeared");
            m_User2.WaitsFor(() => m_User2.GetsTextOf(CheckingBookPage.AnswerText(2)) == answer1);

            Log("48.Click on the Like button for the answer added by the community checker 1");
            m_User2.ClicksOn(CheckingBookPage.AnswerLikeButton(2));

            Log("49.Click on the Add comment button below the answer of community checker 1");
            m_User2.ClicksOn(CheckingBookPage.AddCommentButton(2));

            Log("50.Add a text comment and click save button");
            string myComment = "My wonderful comment.";
            m_User2.SetsTextOfTo(CheckingBookPage.CommentInput, myComment);
            m_User2.ClicksOn(CheckingBookPage.SaveCommentButton);

            Log("51.Verify that the comment has been created");
            m_User2.WaitsFor(() => m_User2.GetsTextOf(CheckingBookPage.CommentText(1)) == myComment);

            Log("    Log out checker 2");
            m_Task2.LogsOut();

            Log("Shut down second browser.");
            m_Page2.CloseAsync().Wait();
            m_Page2 = null;
            m_Context2.CloseAsync().Wait();
            m_Context2 = null;
            m_Browser2.CloseAsync().Wait();
            m_Browser2 = null;

            Log("Admin");
            Log("52.Click on the Manage questions from the navigation drawer");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);
            m_User.WaitsForUrl(ManageQuestionsPage.UrlSuffix);

            Log("53.Verify that the count has been updated for Questions(1), Answers(2), Comments(1) and Likes(1)");
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.QuestionCount) == "1");
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.AnswerCount) == "2");
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.CommentCount) == "1");
            m_User.WaitsFor(() => m_User.GetsTextOf(ManageQuestionsPage.LikeCount) == "1");

            Log("Cleanup steps:");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK233_CheckManageQuestionsCounts has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK234_VerifyNoteIcon()
        {
            // Was TestLodge TC116
            Log("In DOK234_VerifyNoteIcon...");

            Log("Setup steps:");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action steps");
            Log("1. Open the URL https://qa.scriptureforge.org/ in any browser.");
            Log("2. Click the Login button on the “landing” page.");
            Log("3. Click the “Log In With Paratext” button.");
            Log("4. Enter the project admin credentials.");
            Log("5. Verify that the user is logged in successfully.");
            Log("6. Verify that the user lands on the \"My Projects\" page upon successful login.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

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
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("14.    Select the book “Ruth” from the drop-down menu");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Mark"));

            Log("15.    Verify that the note created in the Paratext appears");
            m_User.WaitsForVisible(TranslatePage.TargetVerseNote(1, 1));

            Log("16.    Verify the same note symbol that selected in PT appeared");
            m_User.WaitsFor(() => m_User.GetsAttributeOf(TranslatePage.TargetVerseNote(1, 1, 1), "style").Contains("flag1.png"));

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


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK236_VerifyNoteComment()
        {
            // Was TestLodge TC118
            Log("In DOK236_VerifyNoteComment...");

            Log("Setup steps:");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action steps");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click the \"Connect\" button on the \"Scriptureforge QA\" project.");
            Log("12.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("14.Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("15.Click on the \"Connect\" button.");
            Log("16.Verify that the project is connected successfully");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("17.    Click on “Edit and Review” in the navigation bar");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("18.    Select the book “Genesis” and Chapter 1 from the dropdown.");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Mark"));

            Log("19.    Verify that the note created in the Paratext appeared");
            m_User.WaitsForVisible(TranslatePage.TargetVerseNote(1, 1));

            Log("20.    Verify the same note symbol that selected in PT appeared");
            m_User.WaitsFor(() => m_User.GetsAttributeOf(TranslatePage.TargetVerseNote(1, 1),"style").Contains("01flag1.png"));

            Log("21.    Click on the note icon");
            m_User.ClicksOn(TranslatePage.TargetVerseNote(1, 1));

            Log("       Verify the note dialog appeared");
            m_User.WaitsForVisible(TranslatePage.NotesDialog);

            Log("22.    Verify that the comment added in PT appeared in the dialog boxp");
            m_User.WaitsForVisible(TranslatePage.NoteCommentText);
            string text = m_User.GetsTextOf(TranslatePage.NoteCommentText);
            Assert.That(text, Contains.Substring("A comment on the note."), "Note should have correct comment.");
            text = m_User.GetsTextOf(TranslatePage.NoteCommentUserName);
            Assert.That(text, Contains.Substring("Michael Pelley"), "Note should have correct username.");
            text = m_User.GetsTextOf(TranslatePage.NoteCommentDate);
            Assert.That(text, Contains.Substring("Jan 6, 2025"), "Note should have correct date.");

            Log("       Close the note dialog by clicking the \"Close\" button");
            m_User.ClicksOn(PageCommon.CloseButton);

            Log("       Wait for note dialog to close");
            m_User.WaitsFor(() => m_User.AsksIsVisible(TranslatePage.NoteCommentText) == false);

            Log("Cleanup Steps:");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK236_VerifyNoteComment has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK246_VerifyShowNoteChanges()
        {
            // Was TestLodge TC128
            Log("In DOK246_VerifyShowNoteChanges...");

            Log("Setup steps:");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action steps");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click the \"Connect\" button on the \"Scriptureforge QA\" project.");
            Log("12.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("14.Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("15.Click on the \"Connect\" button.");
            Log("16.Verify that the project is connected successfully");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("17.    Click on “Edit and Review” in the navigation bar");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("18.    Select the book “Genesis” and Chapter 1 from the dropdown.");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Mark"));

            Log("19.    Verify that the note created in the Paratext appeared");
            m_User.WaitsForVisible(TranslatePage.TargetVerseNote(1, 1));

            Log("20.    Verify the same note symbol that selected in PT appeared");
            m_User.WaitsFor(() => m_User.GetsAttributeOf(TranslatePage.TargetVerseNote(1, 1, 1), "style").Contains("flag1.png"));

            Log("       Verify that the PT note icon appears in the unread state");
            m_User.WaitsFor(() =>
            {
                string noteClass = m_User.GetsAttributeOf(TranslatePage.TargetVerseNote(1, 1), "class");
                return noteClass.Contains("note-thread-highlight");
            });

            Log("21.    Click on the note icon");
            m_User.ClicksOn(TranslatePage.TargetVerseNote(1, 1));

            Log("       Verify the note dialog appeared.");
            m_User.WaitsForVisible(TranslatePage.NotesDialog);

            Log("22.    Verify that the text added in PT appeared in the dialog box");
            m_User.WaitsFor(() => m_User.GetsTextOf(TranslatePage.NoteTextText).Contains("This is a note on Mark 1:1"));

            Log("23.    Verify that the verse sentence added in the PT appeared partially in the note dialog");
            m_User.WaitsFor(() => m_User.GetsTextOf(TranslatePage.NotesVerseParts).Contains("The beginning of the gospel"));

            Log("24.    Click on the three-dot button below \"Unassigned\"(top of right corner)");
            m_User.ClicksOn(TranslatePage.NotesMenu);

            Log("25.    Verify the \"Show changes\" appeared.");
            m_User.WaitsForVisible(TranslatePage.NotesShowChangesMenuItem);

            Log("26.    Click the \"Show changes\".");
            m_User.ClicksOn(TranslatePage.NotesShowChangesMenuItem);

            Log("27.    Verify the original sentence that appeared below to underline.");
            int parts = m_User.GetsCountOf(TranslatePage.NotesVerseParts);
            Assert.That(parts, Is.EqualTo(2), "There should be two parts, current and original.");

            Log("28.    Click on the three-dot button below \"Unassigned\"(top of right corner)");
            m_User.ClicksOn(TranslatePage.NotesMenu);

            Log("29.    Verify the \"Hide changes\" appeared.");
            m_User.WaitsForVisible(TranslatePage.NotesHideChangesMenuItem);

            Log("30.    Click the \"Hide changes\".");
            m_User.ClicksOn(TranslatePage.NotesHideChangesMenuItem);

            Log("31.    Verify the original sentence disappeared below to underline.");
            parts = m_User.GetsCountOf(TranslatePage.NotesVerseParts);
            Assert.That(parts, Is.EqualTo(1), "There should be one part, current.");

            Log("       Close the note dialog by clicking the \"Close\" button.");
            m_User.ClicksOn(PageCommon.CloseButton);

            Log("       Verify the note icon appeared in a read state.");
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


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK248_NoteOnEmptyVerse()
        {
            // Was TestLodge TC131
            Log("In DOK248_NoteOnEmptyVerse...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click the \"Connect\" button for the \"Scriptureforge QA\" project.");
            Log("12.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("14.Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("15.Click on the \"Connect\" button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            // The project has a note on empty verse Matthew 8:11 with text "This is a note on verse 11.".

            Log("17.Click on the \"Edit & Review\" from the navigation menu.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("18.Select the book “Genesis” and Chapter 1 from the dropdown.");
            m_User.ClicksOn(CheckingBookPage.BookDropdown);
            m_User.ClicksOn(CheckingBookPage.SelectBook("Matthew"));

            m_User.ClicksOn(CheckingBookPage.ChapterSelect);
            m_User.ClicksOn(CheckingBookPage.SelectChapter(8));

            Log("19.Verify the note icon appeared on the empty verse box.");
            m_User.WaitsForVisible(TranslatePage.TargetVerseNote(8, 11));

            Log("20.Verify the same note symbol that selected in PT appeared");
            string noteStyle = m_User.GetsAttributeOf(TranslatePage.TargetVerseNote(8, 11), "style");
            Assert.That(noteStyle, Contains.Substring("flag"), "Note has right icon");

            Log("21.Click on the note icon");
            m_User.ClicksOn(TranslatePage.TargetVerseNote(8, 11));

            Log("22.Verify that the text added in PT appeared in the dialog box");
            string noteText = m_User.GetsTextOf(TranslatePage.NoteTextText);
            Assert.That(noteText, Contains.Substring("This is a note on verse 11."), "Note has correct text");

            Log("   Close the note dialog");
            m_User.ClicksOn(TranslatePage.NoteCloseButton);

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK248_NoteOnEmptyVerse has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK253_RoleDescription()
        {
            // Was TestLodge TC182
            Log("In DOK253_RoleDescription...");

            Log("Setup steps:");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action steps");
            Log("1. Open the URL https://qa.scriptureforge.org/ in any browser.");
            Log("2. Click the Login button on the “landing” page.");
            Log("3. Click the “Log In With Paratext” button.");
            Log("4. Enter the project admin credentials.");
            Log("5. Verify that the user is logged in successfully.");
            Log("6. Verify that the user lands on the \"My Projects\" page upon successful login.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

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
            m_User.WaitsForUrl(UsersPage.UrlSuffix);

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

        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK257_ConfirmBeforeDeleteAnswer()
        {
            // Was TestLodge TC192
            Log("In DOK257_ConfirmBeforeDeleteAnswer...");

            Log("Setup steps:");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action steps");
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
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("   Navigate to the “Connect-Project” page");
            ConnectProjectPage.NavigateToConnectToProject(m_User);

            Log("10.Verify that the user lands on the 'My projects' page upon successful login.");
            Log("11.Click 'Connect' on the project 'Sample French'.");
            Log("12.Verify that the page is redirected to the 'Connect Paratext Project' page.");
            Log("13.Select the DBL resources or any project from the Source text(optional) dropdown list.");
            Log("1.Verify that the 'Enable Community Checking' checkbox is checked.");
            Log("15.Click the “Connect” button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("17.Click on the “Manage questions” section under the community checking task");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);
            m_User.WaitsForUrl(ManageQuestionsPage.UrlSuffix);


            Log("18.Click the Add Question button.");
            Log("19.Verify that the New Question dialog appears.");
            Log("20.Select the book, chapter, and verse(e.g., GEN 1:1) from the Scripture Reference dropdown.");
            Log("21.Enter \"Question 1\" in the Question field.");
            Log("22.Click the Save button.");
            string questionOneText = "The first question?";
            m_Task.AddQuestion("MAT 2:10", "MAT 2:10", questionOneText);

            Log("23.Verify that the added question book name(Genesis ) appeared in the Manage Questions section.");
            string count = m_User.GetsTextOf(ManageQuestionsPage.BookQuestionsCount("Matthew"));
            Assert.That(count, Contains.Substring("1 question"));
            ManageQuestionsPage.ExpandSelectionTwisty(m_User, ManageQuestionsPage.BookIcon("Matthew"));
            count = m_User.GetsTextOf(ManageQuestionsPage.ChapterQuestionsCount("Matthew", 2));
            Assert.That(count, Contains.Substring("1 question"));
            ManageQuestionsPage.ExpandSelectionTwisty(m_User, ManageQuestionsPage.ChapterIcon("Matthew", 2));
            string text = m_User.GetsTextOf(ManageQuestionsPage.QuestionText("Matthew", 2, 1));
            Assert.That(text, Contains.Substring(questionOneText));

            Log("24.Navigate to the Users page.");
            m_User.ClicksOn(PageCommon.Users);
            m_User.WaitsForUrl(UsersPage.UrlSuffix);

            Log("25.Click the Share button.");
            Log("26.Verify that the Share dialog opens.");
            Log("27.Click the “Change” button and select “Community checker “under Public.");
            Log("28.Click the “Change” button and select “Anyone with the link” under Group.");
            Log("29.Click the “Change” button and select “7 days” under Link Expires.");
            Log("30.Click the “Change” button and select “English(US)” under Language.");
            Log("31.Click the \"Copy link” button.");
            Log("32.Share the copied URL invitation link with other checker users via Skype / Slack.");
            string link = m_Task.GetLink();

            Log("As Community checker user:");
            Log("1.    Launch the Firefox browser.");
            IPlaywright playwright = Playwright.CreateAsync().Result;
            m_Browser2 = playwright.Chromium.LaunchAsync(BrowserOptions).Result;
            m_Context2 = m_Browser2.NewContextAsync(ContextOptions).Result;

            m_Page2 = m_Context2.NewPageAsync().Result;
            m_User2 = new User(m_Page2);
            m_Task2 = new Task(m_User2, m_Page2);

            Log("2.    Paste the project invitation URL shared by the SF Admin.");
            Log("3.    Verify that the page is directed to “You've been invited to join”.");
            Log("4.    Enter \"CCuser1\" in the Name field.");
            Log("5.    Click the Join button.");
            m_Task2.LogsInWithLink(Settings["CheckerEmail"], link);

            Log("6.    Verify that the user joins the project successfully ");
            m_User2.WaitsFor(() => m_User2.GetsTextOf(PageCommon.ProjectName) == Settings["ProjectName"]);

            Log("7.    Verify that the menus My Progress and Questions & Answers are displayed under Community Checking");
            m_User2.WaitsForVisible(PageCommon.CommunityCheckingMyProgress);
            m_User2.WaitsForVisible(PageCommon.CommunityQandA);

            Log("8.    Navigate to the Questions & Answers page.");
            m_User2.ClicksOn(PageCommon.CommunityQandA);
            m_User2.WaitsForUrl(CheckingBookPage.UrlSuffix);

            Log("9.    Select the book and chapter (Genesis 1).");
            
            Log("10.    Verify that the question added by the SF Admin appeared in the Questions pane.");
            string questionFromSf = m_User2.GetsTextOf(CheckingBookPage.QuestionText(1));
            Assert.That(questionFromSf, Is.EqualTo(questionOneText));

            Log("11.    Select the question from the questions pane.");
            m_User2.ClicksOn(CheckingBookPage.SelectQuestion(1));

            Log("12.    Click the “Add answer” button.");
            m_User2.ClicksOn(CheckingBookPage.AddAnswerButton);

            Log("13.    Verify the focus moves to the “Answer” tab.");
            m_User2.WaitsForVisible(CheckingBookPage.AnswerTextArea);

            Log("14.    Verify the “Your answer” text box appeared");
            m_User2.WaitsForVisible(CheckingBookPage.AnswerTextArea);

            Log("15.    Enter some text in the “Your answer” text box.");
            string myText = "My wonderful comment.";
            m_User2.SetsTextOfTo(CheckingBookPage.AnswerTextArea, myText);

            Log("16.    Verify that no error appears after entering the text.");
            // Can't do: How do I generate an error so I know what an error looks like

            Log("17.    Click the “Save ” button.");
            m_User2.ClicksOn(CheckingBookPage.SaveAnswerButton);

            Log("18.    Verify that the answer background is highlighted in green and then disappears.");
            // Can't do: It disappears too quickly for me to get its XPath.

            Log("19.    Verify the Delete button is displayed for Answer after adding the answer");
            m_User2.WaitsForVisible(CheckingBookPage.DeleteAnswerButton);

            Log("20.    Click on the Delete button");
            m_User2.ClicksOn(CheckingBookPage.DeleteAnswerButton);

            Log("21.    Verify the warning message dialog appeared as Are you sure you want to delete this answer?");
            m_User2.WaitsForVisible(CheckingBookPage.DeleteConfirmTitle);
            string confirmText = m_User2.GetsTextOf(CheckingBookPage.DeleteConfirmTitle);
            Assert.That(confirmText, Contains.Substring("Are you sure you want to delete this answer?"), "Confirm text appears.");

            Log("22.    Click on the \"Delete\" button.");
            m_User2.ClicksOn(CheckingBookPage.DeleteConfirmButton);

            Log("23.    Verify the Answer is deleted successfully under the question.");
            m_User2.WaitsFor(() => m_User2.AsksIsVisible(CheckingBookPage.NumAnswersText) == false);

            Log("       Log out from the Checker user.");
            m_Task2.LogsOut();

            Log("Shut down second browser.");
            m_Page2.CloseAsync().Wait();
            m_Page2 = null;
            m_Context2.CloseAsync().Wait();
            m_Context2 = null;
            m_Browser2.CloseAsync().Wait();
            m_Browser2 = null;

            Log("Clean-up Steps:");
            Log("       Delete the project.");
            TryToDeleteCurrentProject();


            Log("DOK257_ConfirmBeforeDeleteAnswer has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK288_VerifyBookPermissions()
        {
            // Was TestLodge TC239
            Log("In DOK288_VerifyBookPermissions...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");
            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/. ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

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
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);
            
            Log("14.Select the book “Ruth” from the drop-down list");
            // Our book without permissions is Acts
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Acts"));
            m_User.ClicksOn(CheckingBookPage.ChapterSelect);
            m_User.ClicksOn(CheckingBookPage.SelectChapter(1));

            Log("15.Verify that “You don't have permission to edit this chapter, even though you have the Administrator role. Permissions can only be changed in Paratext.” message appears");
            // Done below for each chapter

            Log("16.Verify that the user cannot add / edit the text in the verses of any chapter in the book “Ruth”");
            for (int chapter = 1; chapter <= 28;  chapter++)
            {
                m_User.ClicksOn(TranslatePage.ChapterSelector);
                m_User.ClicksOn(TranslatePage.SelectChapter(chapter));
                m_User.WaitsFor(() => m_User.GetsTextOf(TranslatePage.ChapterNumberText) == $"{chapter}");
                // Verify message
                string desired = "You don't have permission to edit this chapter, even though you have the Administrator role. Permissions can only be changed in Paratext";
                m_User.WaitsForVisible(TranslatePage.TargetPane + TranslatePage.WarningNotice);
                string actual = m_User.GetsTextOf(TranslatePage.TargetPane + TranslatePage.WarningNotice);
                Assert.That(actual, Contains.Substring(desired), "Warning matches expected.");
                // Verify can't edit
                string originalText = m_User.GetsTextOf(TranslatePage.TargetVerseText(chapter, 1));
                m_User.PressKeysOn(TranslatePage.TargetVerseText(chapter, 1), "This is my new text.");
                string newText = m_User.GetsTextOf(TranslatePage.TargetVerseText(chapter, 1));
                Assert.That(newText, Is.EqualTo(originalText), "Text is not changed.");
            }

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK288_VerifyBookPermissions has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK289_VerifyChapterPermissions()
        {
            // Was TestLodge TC240
            Log("In DOK289_VerifyChapterPermissions...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");
            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/. ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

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
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("14.    Select the Book “Genesis” and chapter 1 from the drop-down list");
            // Our book with specific chapter permissions is John
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("John"));
            m_User.ClicksOn(CheckingBookPage.ChapterSelect);
            m_User.ClicksOn(CheckingBookPage.SelectChapter(1));

            Log("15.    Verify that “You don't have permission to edit this chapter, even though you have the Administrator role. Permissions can only be changed in Paratext.” message appears");
            string desired = "You don't have permission to edit this chapter, even though you have the Administrator role. Permissions can only be changed in Paratext";
            m_User.WaitsForVisible(TranslatePage.TargetPane + TranslatePage.WarningNotice);
            string actual = m_User.GetsTextOf(TranslatePage.TargetPane + TranslatePage.WarningNotice);
            Assert.That(actual, Contains.Substring(desired), "Warning matches expected.");

            // Verify you can't edit:
            string newText = "This is my new text.";
            string originalText = m_User.GetsTextOf(TranslatePage.TargetVerseText(1, 1));
            m_User.PressKeysOn(TranslatePage.TargetVerseText(1, 1), newText);
            string currentText = m_User.GetsTextOf(TranslatePage.TargetVerseText(1, 1));
            Assert.That(currentText, Is.EqualTo(originalText), "Text is not changed.");

            Log("16.    Select on the Book “Genesis” and chapter 2");
            m_User.ClicksOn(TranslatePage.ChapterSelector);
            m_User.ClicksOn(TranslatePage.SelectChapter(2));
            m_User.WaitsFor(() => m_User.GetsTextOf(TranslatePage.ChapterNumberText) == "2");
            m_User.WaitsFor(() => m_User.AsksIsVisible(TranslatePage.TargetPane + TranslatePage.WarningNotice) == false);

            Log("17.    Verify that the user can add/edit the text in the verse");
            m_User.ClearTextOf(TranslatePage.TargetVerseText(2, 1));
            m_User.PressKeysOn(TranslatePage.TargetVerseText(2, 1), newText);
            currentText = m_User.GetsTextOf(TranslatePage.TargetVerseText(2, 1));
            Assert.That(currentText, Is.EqualTo(newText), "Text is changed.");

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK289_VerifyChapterPermissions has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK296_VerifyHideScripture()
        {
            // Was TestLodge TC248
            Log("In DOK296_VerifyHideScripture...");

            Log("Setup steps:");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action steps");
            Log("1. Open the URL https://qa.scriptureforge.org/ in any browser.");
            Log("2. Click the Login button on the “landing” page.");
            Log("3. Click the “Log In With Paratext” button.");
            Log("4. Enter the project admin credentials.");
            Log("5. Verify that the user is logged in successfully.");
            Log("6. Verify that the user lands on the \"My Projects\" page upon successful login.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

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
            m_User.WaitsForUrl(CheckingBookPage.UrlSuffix);

            Log("14.    Verify that the quill box appeared with the verse contents");
            m_User.WaitsForVisible(CheckingBookPage.ScriptureArea);
            Thread.Sleep(TimeSpan.FromSeconds(1));
            string hidden = m_User.GetsAttributeOf(CheckingBookPage.ScriptureArea, "class");
            Assert.That(hidden.Contains("hidden"), Is.False, "Scripture text is not hidden");

            Log("15.    Navigate to the settings page");
            m_User.ClicksOn(PageCommon.Settings);
            m_User.WaitsForUrl(SettingsPage.UrlSuffix);

            Log("16.    Verify that the “Hide Scripture text” checkbox is displayed under the Community Checking section");
            m_User.WaitsForVisible(SettingsPage.CommunityHideScriptureCheckbox);
            Thread.Sleep(TimeSpan.FromSeconds(1));
            bool checkboxState = m_User.AsksIsChecked(SettingsPage.CommunityHideScriptureCheckbox);
            Assert.That(checkboxState, Is.False, "Scripture should not be hidden");

            Log("17.    Check the “Hide Scripture text” checkbox");
            m_User.ClicksOn(SettingsPage.CommunityHideScriptureCheckbox);

            Log("18.    Verify that the green tick appeared");
            m_User.WaitsForVisible(SettingsPage.CommunityHideScriptureTickMark);

            Log("19.    Navigate to “Question & Answers” task under the community checking section");
            m_User.ClicksOn(PageCommon.CommunityQandA);
            m_User.WaitsForUrl(CheckingBookPage.UrlSuffix);

            Log("20.    Verify that the quill box has disappeared");
            Thread.Sleep(TimeSpan.FromSeconds(1));
            hidden = m_User.GetsAttributeOf(CheckingBookPage.ScriptureArea, "class");
            Assert.That(hidden.Contains("hidden"), Is.True, "Scripture text is hidden");

            Log("Cleanup Steps:");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK296_VerifyHideScripture has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK304_CantUploadAudioOffline()
        {
            // Was TestLodge TC256
            Log("In DOK304_CantUploadAudioOffline...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");
            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/. ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the project \"Project Alpha\".");
            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select the DBL resources or any project as the Source project.");
            Log("10.Verify that the \"Community Checking\" checkbox is checked.");
            Log("11.Click on the “Connect” button");
            Log("12.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true);

            Log("13.    Click on the Questions & Answers from Navigation bar");
            m_User.ClicksOn(PageCommon.CommunityQandA);
            m_User.WaitsForUrl(CheckingBookPage.UrlSuffix);

            // If there is a progress bar, wait for it to go away before we go offline
            m_Task.WaitForProgressToFinish();

            Log("14.    Turn off the internet connection");
            m_Context.SetOfflineAsync(true).Wait();
            m_User.WaitsForVisible(PageCommon.OfflineIcon);

            Log("15.    Click on the  “Manage Audio” icon");
            m_User.ClicksOn(CheckingBookPage.ManageAudioButton);

            Log("16.    Verify that the chapter audio cannot be added/edited in offline mode");
            m_User.WaitsForVisible(CheckingBookPage.AudioDialog);
            bool enabled = m_User.AsksIsEnabled(CheckingBookPage.AudioDialogSaveButton);
            Assert.That(enabled, Is.False, "Save button should not be enabled.");

            Log("17.    Verify that the “Audio files cannot be uploaded without connecting to the internet.” message appears in offline mode");
            m_User.WaitsForVisible(CheckingBookPage.AudioDialogWarning);
            string message = m_User.GetsTextOf(CheckingBookPage.AudioDialogWarning);
            Assert.That(message, Contains.Substring("Audio files cannot be uploaded without connecting to the internet"), "Message appears.");

            Log("       Click on the  Cancel button to close the Audio dialog");
            m_User.ClicksOn(CheckingBookPage.AudioDialogCancelButton);

            Log("18.    Verify the Chapter audio dialog box in mobile UI");
            Log("       Set the ViewPort to emulate a mobile device.");
            m_Page.SetViewportSizeAsync(MobileWidth, MobileHeight).Wait();

            // Open the audio dialog and make sure the elements are as expected...
            Log("       Click on the  “Manage Audio” icon");
            m_User.ClicksOn(CheckingBookPage.ManageAudioButton);

            Log("       Verify that the chapter audio cannot be added/edited in offline mode");
            m_User.WaitsForVisible(CheckingBookPage.AudioDialog);
            enabled = m_User.AsksIsEnabled(CheckingBookPage.AudioDialogSaveButton);
            Assert.That(enabled, Is.False, "Save button should not be enabled.");

            Log("       Verify that the “Audio files cannot be uploaded without connecting to the internet.” message appears in offline mode");
            m_User.WaitsForVisible(CheckingBookPage.AudioDialogWarning);
            message = m_User.GetsTextOf(CheckingBookPage.AudioDialogWarning);
            Assert.That(message, Contains.Substring("Audio files cannot be uploaded without connecting to the internet"), "Message appears.");

            Log("       Click on the  Cancel button to close the Audio dialog");
            m_User.ClicksOn(CheckingBookPage.AudioDialogCancelButton);

            Log("       Restore the ViewPort to desktop dimensions.");
            m_Page.SetViewportSizeAsync(DesktopWidth, DesktopHeight).Wait();

            Log("19.    Verify the Chapter audio dialog box in Arabic RTL UI");
            // Won't Do

            Log("       Turn the internet connection back on");
            m_Context.SetOfflineAsync(false).Wait();
            m_User.WaitsFor(() => m_User.AsksIsVisible(PageCommon.OfflineIcon) == false);


            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK304_CantUploadAudioOffline has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK309_BiblicalTerms()
        {
            // Was TestLodge TC261
            Log("In DOK309_BiblicalTerms...");

            Log("Setup steps:");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps:");
            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/. ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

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
            m_User.WaitsForUrl(SettingsPage.UrlSuffix);

            Log("14.Check the “Enable Biblical Terms” option");
            m_User.ClicksOn(SettingsPage.EnableBiblicalTermsCheckbox);

            Log("15.Verify that the green tick appeared");
            m_User.WaitsForVisible(SettingsPage.BiblicalTermsTickMark);

            Log("16.Click on Edit and Review");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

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
            m_User.WaitsForVisible(TranslatePage.AddCommentDialogTitle);

            Log("23. Verify that the comment added in the PT appeared in the note dialog ");
            m_User.WaitsForVisible(TranslatePage.NoteText(1));
            string note = m_User.GetsTextOf(TranslatePage.NoteText(1));
            Assert.That(note.Contains("This is a comment on the word \"God\""));

            Log("   Close the dialog");
            m_User.ClicksOn(TranslatePage.CommentCloseButton);

            Log("Clean-up Steps:");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK309_BiblicalTerms has completed!");
        }


        /// <dokimiondate>3/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK335_UnsupportedUSFM()
        {
            // Was not in TestLodge
            Log("In DOK335_UnsupportedUSFM...");

            Log("Setup Steps:");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps:");
            Log("1.    Open a web browser");
            Log("2.    Open the URL https://qa.scriptureforge.org/");
            Log("3.    Click on the \"Log in\" button.");
            Log("4.    Click \"Log in with Paratext\" on the login page.");
            Log("5.    Verify that the page redirected to the “Authorise Application” page");
            Log("6.    Enter valid Paratext email id and hit \"Enter\"");
            Log("7.    Verify that the page redirected to the “Google sign in” page");
            Log("8.    Click the Next button on the “Google sign in” page");
            Log("9.    Enter valid password and Click the Next button");
            Log("10.    Verify that the user lands on the \"My Projects\" page upon successful login.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("11.Click \"Connect\" on the project “Scriptureforge QA” project.");
            ConnectProjectPage.NavigateToConnectToProject(m_User);

            Log("12.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("14.Verify that the \"Community Checking\" checkbox is checked.");
            Log("15.Click on the “Connect” button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("17.Click on the “Edit and Review” from the navigation drawer.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("18.Select the book “Genesis” from the project drop - down list");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Mark"));

            m_User.ClicksOn(TranslatePage.ChapterSelector);
            m_User.ClicksOn(TranslatePage.SelectChapter(2));

            Log("19.Verify that the warning message indicates that \"This chapter cannot be edited because it contains unsupported USFM. To edit, remove these tags in Paratext: \\wr\"");
            m_User.WaitsForVisible(TranslatePage.AppNotice);
            string appNotice = m_User.GetsTextOf(TranslatePage.AppNotice);
            Assert.That(appNotice.Contains("This chapter cannot be edited because it contains unsupported USFM. To edit, remove these tags in Paratext: \\wr"), "Notice should contain proper text");

            Log("Clean-up Steps:");
            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK335_UnsupportedUSFM has completed!");
        }


        /// <dokimiondate>3/25/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK341_ChangeProjectOffline()
        {
            // Was not in TestLodge
            Log("In DOK341_ChangeProjectOffline...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click the \"Connect\" button for the \"Scriptureforge QA\" project.");
            Log("12.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("14.Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("15.Click on the \"Connect\" button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("17.Click on the \"Edit & Review\" from the navigation menu.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("18.Select the book “Genesis” and Chapter 1 from the dropdown.");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Matthew"));

            m_User.ClicksOn(TranslatePage.ChapterSelector);
            m_User.ClicksOn(TranslatePage.SelectChapter(1));

            Log("19.Click the SF icon from the top left corner.");
            m_User.ClicksOn(PageCommon.SFLogo);

            Log("20.Verify that the page redirects to My projects page.");
            m_User.WaitsForUrl(ProjectsPage.UrlSuffix, false, 120);

            // If there is a progress bar, wait for it to go away before we go offline
            m_Task.WaitForProgressToFinish();

            Log("21.Disable the Internet in the machine.");
            m_Context.SetOfflineAsync(true).Wait();

            Log("22.Verify that the user went to offline mode.");
            m_User.WaitsForVisible(PageCommon.OfflineIcon);

            Log("23.Select the another project(e.g.Back translation)");
            m_Task.ConnectToProject("AAfST", null);

            Log("24.Navigate to the Questions & Answers page.");
            m_User.ClicksOn(PageCommon.CommunityQandA);

            Log("25.Verify that the navigate moved on the “checking” page.");
            m_User.WaitsForUrl(CheckingBookPage.UrlSuffix);

            Log("26.Click the 'Add Question' button");
            m_User.ClicksOn(CheckingBookPage.AddQuestionButton);

            Log("27.Verify that the New Question dialog box opens without any error in offline mode.");
            m_User.WaitsForVisible(AddQuestionDialog.QuestionText);

            Log("28.Enable the Internet connection");
            m_Context.SetOfflineAsync(false).Wait();
            m_User.WaitsFor(() => m_User.AsksIsVisible(PageCommon.OfflineIcon) == false);

            Log("29.Verify that the no error dialog box appears");
            // Done it TearDown

            Log("   Close the Add Question dialog");
            m_User.ClicksOn(AddQuestionDialog.CancelButton);

            Log("   Reopen our original project so it can be deleted.");
            Log("   Click the SF icon from the top left corner.");
            m_User.ClicksOn(PageCommon.SFLogo);

            Log("   Verify that the page redirects to My projects page.");
            m_User.WaitsForUrl(ProjectsPage.UrlSuffix, false, 120);

            Log("   Open the project");
            m_Task.ConnectToProject(ProjectName, null);


            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK341_ChangeProjectOffline has completed!");
        }


        /// <dokimiondate>3/25/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK344_BiblicalTerms()
        {
            // Was not in TestLodge
            Log("In DOK344_BiblicalTerms...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");

            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/  ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the project \"Project SIL\".");
            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select the DBL resources or any project as the Source project.");
            Log("10.Verify that the \"Community Checking\" checkbox is checked.");
            Log("11.Click on the “Connect” button");
            Log("12.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("13.Click on Settings");
            m_User.ClicksOn(PageCommon.Settings);
            m_User.WaitsForUrl(SettingsPage.UrlSuffix);

            Log("14.Check the “Enable Biblical Terms” option");
            m_User.SetCheckedState(SettingsPage.EnableBiblicalTermsCheckbox, true);

            Log("15.Click on Edit and Review");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("   Select a book, chapter, verse.");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Matthew"));

            m_User.ClicksOn(TranslatePage.ChapterSelector);
            m_User.ClicksOn(TranslatePage.SelectChapter(1));

            m_User.ClicksOn(TranslatePage.TargetVerseText(1, 1));

            for (int i = 0; i < 2; i++)
            {
                if (i == 1)
                {
                    Log("   Set the ViewPort to emulate a mobile device.");
                    m_Page.SetViewportSizeAsync(MobileWidth, MobileHeight).Wait();
                }

                Log("16.Click Add tab(+) icon");
                m_User.ClicksOn(TranslatePage.TargetAddTab);

                Log("17.Verify that the Biblical terms option is present");
                m_User.WaitsForVisible(TranslatePage.BiblicalTermsChoice);

                Log("18.Click on Biblical terms");
                m_User.ClicksOn(TranslatePage.BiblicalTermsChoice);

                Log("19.Verify that the Biblical terms tab is opened");
                m_User.WaitsForVisible(TranslatePage.BiblicalTermsTab);

                Log("20.Verify that the Filters dropdown(Show, Category) were shown");
                m_User.WaitsForVisible(TranslatePage.BTShowDropdown);
                m_User.WaitsForVisible(TranslatePage.BTCategoryDropdown);

                Log("   Set filters to default");
                m_User.ClicksOn(TranslatePage.BTShowDropdown);
                m_User.ClicksOn(TranslatePage.BTShowVerse);
                m_User.ClicksOn(TranslatePage.BTCategoryDropdown);
                m_User.ClicksOn(TranslatePage.BTCategoryAll);

                string before = m_User.GetsTextOf(TranslatePage.Term(1));
                Assert.That(before, Is.EqualTo("Ἀβραάμ"), "Term should be Greek letters");

                Log("21.Click on Settings icon in Biblical terms tab");
                m_User.ClicksOn(TranslatePage.BTSettingsButton);

                Log("22.Check the Transliterate option");
                m_User.ClicksOn(TranslatePage.BTSettingTransliterate);

                Log("23.Verify that the Biblical terms were translated");
                string after = m_User.GetsTextOf(TranslatePage.Term(1));
                Assert.That(after, Is.EqualTo("Abraam"), "Term should be English letters");

                Log("24.Click on the Filters drop down and apply different filter combinations");
                Log("25.Verify that the results were filtered based on respective filter combinations");
                m_User.ClicksOn(TranslatePage.BTCategoryDropdown);
                m_User.ClicksOn(TranslatePage.BTCategoryAll);
                m_User.ClicksOn(TranslatePage.BTShowDropdown);
                m_User.ClicksOn(TranslatePage.BTShowVerse);
                int verseCount = m_User.GetsCountOf(TranslatePage.Rows);
                Assert.That(verseCount, Is.EqualTo(5), "There should be 5 rows of terms for this verse.");
                m_User.ClicksOn(TranslatePage.BTShowDropdown);
                m_User.ClicksOn(TranslatePage.BTShowChapter);
                int chapterCount = m_User.GetsCountOf(TranslatePage.Rows);
                Assert.That(chapterCount, Is.GreaterThan(verseCount), "There should be more terms for chapter than verse.");
                m_User.ClicksOn(TranslatePage.BTShowDropdown);
                m_User.ClicksOn(TranslatePage.BTShowBook);
                int bookCount = m_User.GetsCountOf(TranslatePage.Rows);
                Assert.That(bookCount, Is.GreaterThan(chapterCount), "There should be more terms for book than chapter.");
                m_User.ClicksOn(TranslatePage.BTShowDropdown);
                m_User.ClicksOn(TranslatePage.BTShowVerse);
                m_User.ClicksOn(TranslatePage.BTCategoryDropdown);
                m_User.ClicksOn(TranslatePage.BTCategoryName);
                int nameCount = m_User.GetsCountOf(TranslatePage.Rows);
                Assert.That(nameCount, Is.EqualTo(4), "There should be 4 rows of names for this verse.");

                m_User.ClicksOn(TranslatePage.BTCategoryDropdown);
                m_User.ClicksOn(TranslatePage.BTCategoryRealia);
                int realiaCount = m_User.GetsCountOf(TranslatePage.Rows);
                Assert.That(realiaCount, Is.EqualTo(1), "There should be 4 rows of realia for this verse.");

                Log("Restore Transliterate back to default for next time through.");
                m_User.ClicksOn(TranslatePage.BTSettingsButton);
                m_User.ClicksOn(TranslatePage.BTSettingTransliterate);

                Log("26.Click on “x” in the tab");
                int tabNumber = i == 0 ? 2 : 3;
                m_User.ClicksOn(TranslatePage.TargetCloseTab(tabNumber));

                Log("27.Verify that the Biblical terms tab is closed");
                m_User.WaitsForNotVisible(TranslatePage.BiblicalTermsTab);

                Log("28.Verify the Biblical terms tab on Mobile UI");

                if (i == 1)
                {
                    Log("   Set the ViewPort to back to desktop.");
                    m_Page.SetViewportSizeAsync(DesktopWidth, DesktopHeight).Wait();
                }
            }

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK344_BiblicalTerms has completed!");
        }


        /// <dokimiondate>3/25/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK346_BadInternet()
        {
            // Was not in TestLodge
            Log("In DOK346_BadInternet...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");
            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/  ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the project \"Project SIL\".");
            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select the DBL resources or any project as the Source project.");
            Log("10.Verify that the \"Community Checking\" checkbox is checked.");
            Log("11.Click on the “Connect” button");
            Log("12.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("13.Navigate to My projects page");
            m_User.ClicksOn(PageCommon.SFLogo);
            m_User.WaitsForUrl(ProjectsPage.UrlSuffix, false, 120);

            // If there is a progress bar, wait for it to go away before we go offline
            m_Task.WaitForProgressToFinish();

            Log("14.Turn off the internet connection");
            m_Context.SetOfflineAsync(true).Wait();
            Log("   Verify that the offline symbol appears on the ‘Avatar’ icon in the header");
            m_User.WaitsForVisible(PageCommon.OfflineIcon);

            Log("15.Click on the open project button");
            m_User.ClicksOn(ProjectsPage.ActiveProjectButton);

            Log("16.Verify that the user navigated to the respective project");
            Assert.That(ConnectProjectPage.VerifyProjectConnected(m_User, ProjectName), Is.True, "Project opened.");

            Log("17.Click on the overview page");
            m_User.ClicksOn(PageCommon.TranslateOverview);

            Log("18.Turn on the internet connection");
            m_Context.SetOfflineAsync(false).Wait();
            Log("   Verify that the offline symbol disappeared on the ‘Avatar’ icon in the header");
            m_User.WaitsFor(() => m_User.AsksIsVisible(PageCommon.OfflineIcon) == false);

            Log("19.Verify that no error thrown when the internet connection is restored");
            // Give error a chance to appear:
            Thread.Sleep(TimeSpan.FromSeconds(2));
            Assert.That(m_User.AsksIsVisible(PageCommon.ProjectErrorDialogTitle), Is.False, "Error should not show.");

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK346_BadInternet has completed!");
        }


        /// <dokimiondate>3/25/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK347_LeavingBiblicalTermsTab()
        {
            // Was not in TestLodge
            Log("In DOK347_LeavingBiblicalTermsTab...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click the \"Connect\" button for the \"Scriptureforge QA\" project.");
            Log("12.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("14.Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("15.Click on the \"Connect\" button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("17.Navigate to the Settings page");
            m_User.ClicksOn(PageCommon.Settings);
            m_User.WaitsForUrl(SettingsPage.UrlSuffix);

            Log("18.Select “Enable Biblical Terms” option in the Translate section");
            m_User.ClicksOn(SettingsPage.EnableBiblicalTermsCheckbox);

            Log("19.Navigate to the Edit & review page.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("20.Click plus ”+” tab, then select the options “Biblical Terms”.");
            m_User.ClicksOn(TranslatePage.TargetAddTab);
            m_User.ClicksOn(TranslatePage.BiblicalTermsChoice);

            Log("21.Verify that the “Biblical Terms” data is loaded.");
            m_User.WaitsForVisible(TranslatePage.BiblicalTermsTab);

            Log("22.Navigate to the Overview page.");
            m_User.QuickClicks(PageCommon.TranslateOverview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("23.Navigate to the Edit & review page.");
            m_User.QuickClicks(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("24.Quickly Navigate to the Overview page.");
            m_User.QuickClicks(PageCommon.TranslateOverview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("25.Verify that the no error dialog appears");
            // Give error a chance to appear:
            Thread.Sleep(TimeSpan.FromSeconds(2));
            Assert.That(m_User.AsksIsVisible(PageCommon.ProjectErrorDialogTitle), Is.False, "Error should not show.");


            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK347_LeavingBiblicalTermsTab has completed!");
        }


        /// <dokimiondate>3/27/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK350_SmallDisplay()
        {
            // Was not in TestLodge
            Log("In DOK350_SmallDisplay...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");

            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/  ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the project \"Project SIL\".");
            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select the DBL resources or any project as the Source project.");
            Log("10.Verify that the \"Community Checking\" checkbox is checked.");
            Log("11.Click on the “Connect” button");
            Log("12.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("13.Navigate to the Settings page.");
            m_User.ClicksOn(PageCommon.Settings);
            m_User.WaitsForUrl(SettingsPage.UrlSuffix);

            Log("14.Click the checkbox to enable Biblical Terms.");
            m_User.ClicksOn(SettingsPage.EnableBiblicalTermsCheckbox);

            Log("15.Navigate to the Edit & Review page.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("16.Click the “+” icon for the Biblical Terms.");
            m_User.ClicksOn(TranslatePage.SourceAddTab);
            m_User.ClicksOn(TranslatePage.BiblicalTermsChoice);

            Log("17.Verify that the three tabs(Source, Target, Biblical Terms) are open.");
            m_User.WaitsForVisible(TranslatePage.SourceProjectTab);
            m_User.WaitsForVisible(TranslatePage.TargetProjectTab);
            m_User.WaitsForVisible(TranslatePage.BiblicalTermsTab);

            Log("18.Right - click and choose the “Inspect” option.");
            Log("19.Click the icon to toggle the device toolbar(Ctrl + Shift + M).");            
            Log("20.Adjust the screen to a small viewport(575px or less).");
            m_Page.SetViewportSizeAsync(MobileWidth, 575).Wait();

            Log("21.Click the refresh icon or press F5 in your browser.");
            m_User.RefreshesPage();

            Log("22.Verify that no error dialog box appears.");
            // Give error a chance to appear:
            Thread.Sleep(TimeSpan.FromSeconds(2));
            Assert.That(m_User.AsksIsVisible(PageCommon.ProjectErrorDialogTitle), Is.False, "Error should not show.");

            Log("       Restore the ViewPort to desktop dimensions.");
            m_Page.SetViewportSizeAsync(DesktopWidth, DesktopHeight).Wait();

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK350_SmallDisplay has completed!");
        }


        /// <dokimiondate>3/27/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK351_BtWithNoBook()
        {
            // Was not in TestLodge
            Log("In DOK351_BtWithNoBook...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click the \"Connect\" button for the \"Scriptureforge QA\" project.");
            Log("12.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("14.Click on the \"Connect\" button.");
            Log("15.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);


            Log("16.Click on Settings");
            m_User.ClicksOn(PageCommon.Settings);
            m_User.WaitsForUrl(SettingsPage.UrlSuffix);

            Log("17.Check the “ Enable Biblical Terms ” option");
            m_User.ClicksOn(SettingsPage.EnableBiblicalTermsCheckbox);

            Log("18.Click on the \"Edit & Review\" from the navigation menu.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("19.Select the book “Genesis” and Chapter 1 from the dropdown.");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Matthew"));

            m_User.ClicksOn(TranslatePage.ChapterSelector);
            m_User.ClicksOn(TranslatePage.SelectChapter(1));

            Log("20.Click on Add tab icon “+” and open Biblical terms tab");
            m_User.ClicksOn(TranslatePage.SourceAddTab);
            m_User.ClicksOn(TranslatePage.BiblicalTermsChoice);

            Log("21.Verify that the Biblical terms tab is opened");
            m_User.WaitsForVisible(TranslatePage.BiblicalTermsTab);

            Log("22.Close the “Biblical terms tab” by clicking on the close button(x)");
            m_User.ClicksOn(TranslatePage.SourceCloseTab(2));

            Log("23.Select the book(Eg: Song of 3 Young Men ) which does not have source book");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Song of 3 Young Men"));

            m_User.ClicksOn(TranslatePage.ChapterSelector);
            m_User.ClicksOn(TranslatePage.SelectChapter(1));

            Log("24.Click on Add tab icon “+” and open Biblical terms tab");
            m_User.ClicksOn(TranslatePage.SourceAddTab);
            m_User.ClicksOn(TranslatePage.BiblicalTermsChoice);

            Log("25.Verify that Biblical terms tab is opened");
            m_User.WaitsForVisible(TranslatePage.BiblicalTermsTab);

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK351_BtWithNoBook has completed!");
        }


        /// <dokimiondate>3/27/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK353_HistoryTabWithOtherUiLanguage()
        {
            // Was not in TestLodge
            Log("In DOK353_HistoryTabWithOtherUiLanguage...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");

            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/  ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the project \"Project SIL\".");
            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select the DBL resources or any project as the Source project.");
            Log("10.Verify that the \"Community Checking\" checkbox is checked.");
            Log("11.Click on the “Connect” button");
            Log("12.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("13.Click on the “Edit and Review” from the navigation drawer.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("14.Click on the “+” Add tab button");
            m_User.ClicksOn(TranslatePage.TargetAddTab);

            Log("15.Click on the History tab");
            m_User.WaitsForVisible(TranslatePage.HistoryChoice);
            m_User.ClicksOn(TranslatePage.HistoryChoice);

            Log("16.Verify that the History tab is opened");
            m_User.WaitsForVisible(TranslatePage.HistoryTab);

            Log("17.Click on the UI change icon from the header");
            m_User.ClicksOn(PageCommon.LanguageMenu);

            Log("18.Select the UI to “French” ");
            m_User.WaitsForVisible(PageCommon.Spanish);
            m_User.ClicksOn(PageCommon.Spanish);

            Log("19.Verify that UI of the webpage changed to the French");
            m_User.WaitsForVisible(PageCommon.TranslateOverviewSpanish);
            m_User.WaitsForVisible(PageCommon.TranslateEditAndReviewSpanish);
            m_User.WaitsForVisible(PageCommon.TranslateGenerateDraftSpanish);
            m_User.WaitsForVisible(PageCommon.CommunityCheckingManageQuestionsSpanish);
            m_User.WaitsForVisible(PageCommon.CommunityQandASpanish);

            Log("20.Verify that the History tab UI changed to the French UI");
            string text = m_User.GetsTextOf(TranslatePage.HistoryShowDiffButtonLabel);
            Assert.That(text, Contains.Substring("Ocultar los cambios"), "Button should have Spanish label");
            text = m_User.GetsTextOf(TranslatePage.HistoryRestoreThisButtonLabel);
            Assert.That(text, Contains.Substring("Restaurar esta versión"), "Button should have Spanish label");

            Log("    Restore the UI language to English");
            SetUiLanguageToEnglish();

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK353_HistoryTabWithOtherUiLanguage has completed!");
        }


        /// <dokimiondate>3/27/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK354_DeleteDuringSync()
        {
            // Was not in TestLodge
            Log("In DOK354_DeleteDuringSync...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");

            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/  ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the project \"Project SIL\".");
            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Verify that the \"Community Checking\" checkbox is checked.");
            Log("10.Click on the “Connect” button");
            Log("11.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true);

            Log("12.Click on the “Sync with Paratext” from the navigation drawer.");
            m_User.ClicksOn(PageCommon.Synchronize);

            Log("13.Click on the “Sync with Paratext” button.");
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.QuickClicks(SynchronizePage.SynchronizeButton);

            Log("14.Verify that the Synchronization starts successfully");
            // We need to wait for the actual project synching, not just the initial steps
            m_User.WaitsFor(() =>
            {
                string headerText = m_User.GetsTextOf(SynchronizePage.ProgressDialogHeader);
                return headerText.Contains("Scripture Forge Test Project1");
            }, 300, "Wait for project name to show in progress");

            Log("15.Click on the Settings from the navigation drawer");
            m_User.ClicksOn(PageCommon.Settings);

            Log("16.Scroll down to the “Danger Zone” that appears bottom of the page.");
            m_User.ScrollTo(SettingsPage.DeleteProjectButton);

            Log("17.Verify that the “delete this project” button appears in invisible state.");
            Log("18.Verify that the unable to click the “delete this project” button while sync is progress.");
            Assert.That(m_User.AsksIsEnabled(SettingsPage.DeleteProjectButton), Is.False, "Delete button should be disabled.");

            Log("19.Verify that the “delete this project” button appears in a clickable state after sync icon stopped spinning.");
            m_User.WaitsForVisible(PageCommon.InactiveProgressBar,waitSeconds: 200);
            m_User.WaitsFor(() => m_User.AsksIsEnabled(SettingsPage.DeleteProjectButton));


            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK354_DeleteDuringSync has completed!");
        }


        /// <dokimiondate>3/27/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK356_ResourceTabOnMobileUI()
        {
            // Was not in TestLodge
            Log("In DOK356_ResourceTabOnMobileUI...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");

            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/  ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the project \"Project SIL\".");
            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select the DBL resources or any project as the Source project.");
            Log("10.Verify that the \"Community Checking\" checkbox is checked.");
            Log("11.Click on the “Connect” button");
            Log("12.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("13.Click on the Edit and Review from the navigation drawer");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("14.Click on the “+” Add tab button");
            m_User.ClicksOn(TranslatePage.TargetAddTab);

            Log("15.Click on the “Resources” tab");
            m_User.ClicksOn(TranslatePage.ResourceChoice);

            Log("16.Verify that the resources dialog box is opened");
            m_User.WaitsForVisible(TranslatePage.OpenResourceTabTitle);

            Log("17.Select the resources in the resource field");
            m_User.ClicksOn(TranslatePage.OpenResourceTabDropdown);
            m_User.WaitsForVisible(TranslatePage.OpenResourceTabSelector(1));
            m_User.SetsTextOfTo(TranslatePage.OpenResourceTabInput, "EASY");
            string resourceName = m_User.GetsTextOf(TranslatePage.OpenResourceTabSelector(1));
            Assert.That(resourceName, Contains.Substring("EasyEnglish Bible"), "Right resource shows at top of list.");
            m_User.ClicksOn(TranslatePage.OpenResourceTabSelector(1));
            resourceName = m_User.GetsInputValueOf(TranslatePage.OpenResourceTabInput);
            Assert.That(resourceName, Contains.Substring("EasyEnglish Bible"), "Right resource is selected.");

            Log("18.Click on the Select button");
            m_User.ClicksOn(TranslatePage.OpenResourceTabSelectButton);

            Log("19.Verify that the Resource tab is opened with the resource name as tab name");
            m_User.WaitsForVisible(TranslatePage.ResourceTab("EASY"));

            Log("20.Switch to the mobile UI");
            m_Page.SetViewportSizeAsync(MobileWidth, MobileHeight).Wait();
            m_User.WaitsForVisible(TranslatePage.ResourceTab("EASY"));

            Log("21.Verify that the tab on the pixels from 350px to 950px");
            for (int height = 350; height <= 950; height += 50)
            {
                Log("22.Verify that the UI does not break on any dimensions");
                m_Page.SetViewportSizeAsync(MobileWidth, height).Wait();
                m_User.WaitsForVisible(TranslatePage.ResourceTab("EASY"));
                // Give error a chance to appear:
                Thread.Sleep(TimeSpan.FromSeconds(2));
                Assert.That(m_User.AsksIsVisible(PageCommon.ProjectErrorDialogTitle), Is.False, "Error should not show.");
            }

            Log("       Restore the ViewPort to desktop dimensions.");
            m_Page.SetViewportSizeAsync(DesktopWidth, DesktopHeight).Wait();

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK356_ResourceTabOnMobileUI has completed!");
        }


        /// <dokimiondate>3/27/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK360_RestoreVersionWhileOffline()
        {
            // Was not in TestLodge
            Log("In DOK360_RestoreVersionWhileOffline...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");

            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/  ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the project \"Project SIL\".");
            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select the DBL resources or any project as the Source project.");
            Log("10.Verify that the \"Community Checking\" checkbox is checked.");
            Log("11.Click on the “Connect” button");
            Log("12.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("13.Click on the “Edit and Review” from the navigation drawer.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("14.Select the book Genesis from the drop-down list");
            m_User.ClicksOn(CheckingBookPage.BookDropdown);
            m_User.ClicksOn(CheckingBookPage.SelectBook("Mark"));

            m_User.ClicksOn(TranslatePage.ChapterSelector);
            m_User.ClicksOn(TranslatePage.SelectChapter(3));

            Log("15.Add some text to the verses");
            // At least some of these Sleeps are necessary for the text to be
            // correct when we read it back after the refresh.  I didn't take the 
            // time to figure out which ones and for how long.  But these were 
            // enough for the test to pass fairly consistently.
            m_User.ClicksOn(TranslatePage.TargetVerseText(3, 1));
            Thread.Sleep(TimeSpan.FromSeconds(1));

            // There might be existing text left over from a previous test, so clear it:
            m_User.ClearTextOf(TranslatePage.TargetVerseText(3, 1));
            Thread.Sleep(TimeSpan.FromSeconds(2));

            m_User.PressKeysOn(TranslatePage.TargetVerseText(3, 1), "This is my text.");
            Thread.Sleep(TimeSpan.FromSeconds(2));

            m_User.ClearTextOf(TranslatePage.TargetVerseText(3, 2));
            Thread.Sleep(TimeSpan.FromSeconds(2));

            m_User.PressKeysOn(TranslatePage.TargetVerseText(3, 2), "This is more text for verse two.");
            Thread.Sleep(TimeSpan.FromSeconds(2));

            m_User.ClearTextOf(TranslatePage.TargetVerseText(3, 3));
            Thread.Sleep(TimeSpan.FromSeconds(2));

            m_User.PressKeysOn(TranslatePage.TargetVerseText(3, 3), "This is my final text for verse three.");
            Thread.Sleep(TimeSpan.FromSeconds(2));

            // Click somewhere else to indicate we are done with verse 3:
            m_User.ClicksOn(TranslatePage.TargetVerseText(3, 4));

            Log("16.Click on the “+” Add tab button");
            m_User.ClicksOn(TranslatePage.SourceAddTab);

            Log("17.Click on the History tab");
            m_User.WaitsForVisible(TranslatePage.HistoryChoice);
            m_User.ClicksOn(TranslatePage.HistoryChoice);

            Log("18.Verify that the History tab is opened");
            m_User.WaitsForVisible(TranslatePage.HistoryTab);

            Log("19.Verify that the “Show / Hide changes” and “Restore to this version” button appears");
            m_User.WaitsForVisible(TranslatePage.HistoryShowDiffButtonLabel);
            m_User.WaitsForVisible(TranslatePage.HistoryRestoreThisButtonLabel);

            // If there is a progress bar, wait for it to go away before we go offline
            m_Task.WaitForProgressToFinish();

            Log("20.Turn off the internet connection");
            m_Context.SetOfflineAsync(true).Wait();

            Log("21.Verify that the offline symbol appears on the avatar");
            m_User.WaitsForVisible(PageCommon.OfflineIcon);

            Log("22.Click on the “Restore to this version”");
            m_User.ClicksOn(TranslatePage.HistoryRestoreThisButtonLabel);

            Log("23.Verify that the snack bar appeared with a message as “Please connect to the internet to restore this version.”");
            m_User.WaitsForVisible(PageCommon.SnackBar);
            string message = m_User.GetsTextOf(PageCommon.SnackBar);
            Assert.That(message, Contains.Substring("Please connect to the internet"), "Correct message should appear.");

            Log("   Reconnect the internet connection.");
            m_Context.SetOfflineAsync(false).Wait();


            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK360_RestoreVersionWhileOffline has completed!");
        }


        /// <dokimiondate>6/16/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK361_BooksLoad()
        {
            // Was not in TestLodge
            Log("In DOK361_BooksLoad...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("     Delete the drafting project we want to use so we start clean");
            m_Task.DeleteCurrentProject(Settings["DraftingProjectName"]);

            Log("     Setup Drafting Project...");
            m_Task.SetupDraftingProject(Settings["DraftingProjectName"], Settings["SourceProjectName"], "DHH94", "GlossSP", "DHH94");

            Log("25.Click on the ‘All the language codes are correct’ checkbox in the language notice section");
            m_User.ClicksOn(ConfigureSourcesPage.LangCodesCorrectCheckbox);

            Log("26.Click on the ‘Save & sync’ button");
            m_User.ClicksOn(ConfigureSourcesPage.SaveButton);

            Log("27.Verify that the page redirects to Saving Draft Sources and synchronization completed successfully");
            m_User.WaitsFor(() => m_User.GetsTextOf(ConfigureSourcesPage.SavingSourcesText).Contains("Saving draft sources"));

            // It may do a sync with Source B so give it some extra time:
            m_User.WaitsForVisible(ConfigureSourcesPage.CloseButton, waitSeconds: 10 * 60);

            Log("28.Click the ‘Close’ button");
            m_User.ClicksOn(ConfigureSourcesPage.CloseButton);

            Log("29.Verify that the page redirects to Generate Back Translation Drafts");
            m_User.WaitsForUrl(DraftGenerationPage.UrlSuffix);

            Log("30.Click on the ‘Generate draft’ button");
            m_User.ClicksOn(DraftGenerationPage.GenerateDraftButton);
            m_User.WaitsForVisible(DraftGenerationPage.ReviewSetupTitle);

            Log("31.Verify that the given references, Translation and “draft from” projects appear on the Overview page.");
            m_User.WaitsFor(() => m_User.GetsTextOf(DraftGenerationPage.ReviewTrainingSourceProjectName(1)).Contains("DHH94"));
            m_User.WaitsFor(() => m_User.GetsTextOf(DraftGenerationPage.ReviewTrainingSourceProjectName(2)).Contains("GlossSP"));
            m_User.WaitsFor(() => m_User.GetsTextOf(DraftGenerationPage.ReviewTrainingTargetProjectName).Contains(Settings["DraftingProjectShortName"]));
            m_User.WaitsFor(() => m_User.GetsTextOf(DraftGenerationPage.ReviewTranslationSourceProjectName).Contains("DHH94"));

            Log("32.Click on the ‘Next’ button");
            m_User.ClicksOn(DraftGenerationPage.ReviewNextButton);

            Log("33.Verify that a “Loading available books” indication is displayed while the books are loading, or verify that the list of books is displayed once loading is complete..");
            m_User.WaitsForVisible(DraftGenerationPage.SelectDraftBookButton("Matthew"));
            m_User.WaitsForVisible(DraftGenerationPage.SelectDraftBookButton("Acts"));

            Log("34.Verify that the user is redirected to Draft book selection page");
            m_User.WaitsForVisible(DraftGenerationPage.SelectDraftTitle);

            Log("35.Select the books ‘Genesis’ and ‘Ruth’ in the ‘Drafting’ page");
            SelectBook(DraftGenerationPage.SelectDraftBookButton("Matthew"));
            SelectBook(DraftGenerationPage.SelectDraftBookButton("Acts"));

            Log("36.Click on the ‘Next’ button");
            m_User.ClicksOn(DraftGenerationPage.SelectDraftNextButton);

            Log("37.Verify that a “Loading available books” indication is displayed while the books are loading, or verify that the list of books is displayed once loading is complete.");
            Log("38.Verify that the user is redirected to the training book selection page");
            m_User.WaitsForVisible(DraftGenerationPage.SelectTrainingTitle);

            Log("39.Select the book ‘John’ in the ‘Training’ page");
            SelectBook(DraftGenerationPage.SelectTrainingBookButton("John"));

            Log("40.Click on the ‘Next’ button");
            m_User.ClicksOn(DraftGenerationPage.SelectTrainingNextButton);

            Log("41.Verify that the books selected for Drafting and Training appeared on the Summary page");
            string trainingBooks = m_User.GetsTextOf(DraftGenerationPage.SummaryTrainingBooks);
            Assert.That(trainingBooks, Contains.Substring("John"));
            
            string draftingBooks = m_User.GetsTextOf(DraftGenerationPage.SummaryDraftingBooks);
            Assert.That(draftingBooks, Contains.Substring("Matthew"));
            Assert.That(draftingBooks, Contains.Substring("Acts"));

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK361_BooksLoad has completed!");
        }


        /// <dokimiondate>3/27/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK366_EditorHighlighting()
        {
            // Was not in TestLodge
            Log("In DOK366_EditorHighlighting...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click the \"Connect\" button for the \"Scriptureforge QA\" project.");
            Log("12.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("14.Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("15.Click on the \"Connect\" button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("17.Click on the \"Edit & Review\" from the navigation menu.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("18.Click the book “Genesis” and “chapter 1” from the drop-down menu");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("John"));

            m_User.ClicksOn(TranslatePage.ChapterSelector);
            m_User.ClicksOn(TranslatePage.SelectChapter(2));

            Log("19.Click on a verse with a section heading in the target project.");
            m_User.ClicksOn(TranslatePage.TargetVerseText(2, 2));

            Log("20.Verify that the respective verse is highlighted in the source project.");
            string attribute = m_User.GetsAttributeOf(TranslatePage.SourceVerseText(2, 2), "class");
            Assert.That(attribute, Contains.Substring("highlight-segment"));

            Log("21.Click on the verse 1 in the target Project");
            m_User.ClicksOn(TranslatePage.TargetVerseText(2, 1));

            Log("22.Verify that the respective verse is highlighted in the source project.");
            attribute = m_User.GetsAttributeOf(TranslatePage.SourceVerseText(2, 1), "class");
            Assert.That(attribute, Contains.Substring("highlight-segment"));

            Log("23.Click on any white box in the Target project.");
            m_User.ClicksOn(TranslatePage.TargetSegment("s1_1"));

            Log("24.Verify that the USFM description is appeared");
            string description = m_User.GetsAttributeOf(TranslatePage.TargetSegment("s1_1"), "data-style-description");
            Assert.That(description, Contains.Substring("s1 - Heading - Section Level 1"), "Description is correct.");

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK366_EditorHighlighting has completed!");
        }


        // BROKEN: I think deleting the AAfST project breaks other test cases:
        // 77, 210, 341, 372, 373
        /// <dokimiondate>6/5/26</dokimiondate>
        [Test]
        [Category("Broken")]
        public void DOK370_ProjectAsResource()
        {
            // Was not in TestLodge
            Log("In DOK370_ProjectAsResource...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");

            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/  ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the project \"Project SIL\".");
            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select the DBL resources or any project as the Source project.");
            Log("10.Verify that the \"Community Checking\" checkbox is checked.");
            Log("11.Click on the “Connect” button");
            Log("12.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("13.Navigate to Edit &review page");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("14.Click the " + " add tab button, then select Resource");
            m_User.ClicksOn(TranslatePage.TargetAddTab);
            m_User.ClicksOn(TranslatePage.ResourceChoice);

            Log("15.Verify that the “Open Resource Tab” dialog appeared");
            m_User.WaitsForVisible(TranslatePage.OpenResourceTabTitle);

            Log("16.Select the project ‘Project Alpha’ from the dropdown");
            m_User.ClicksOn(TranslatePage.OpenResourceTabDropdown);
            m_User.WaitsForVisible(TranslatePage.OpenResourceTabSelector(1));
            m_User.SetsTextOfTo(TranslatePage.OpenResourceTabInput, "AAfST");
            string resourceName = m_User.GetsTextOf(TranslatePage.OpenResourceTabSelector(1));
            Assert.That(resourceName, Contains.Substring("Ayta Abellen for SF Testing"), "Right resource shows at top of list.");
            m_User.ClicksOn(TranslatePage.OpenResourceTabSelector(1));
            resourceName = m_User.GetsInputValueOf(TranslatePage.OpenResourceTabInput);
            Assert.That(resourceName, Contains.Substring("Ayta Abellen for SF Testing"), "Right resource is selected.");

            Log("17.Click on the Select button");
            m_User.ClicksOn(TranslatePage.OpenResourceTabSelectButton);

            Log("    Wait for dialog to close (It closes after loading project).");
            m_User.WaitsForNotVisible(TranslatePage.OpenResourceTabTitle, waitSeconds: 200);

            Log("18.Verify that the selected project ‘Project Alpha’ added as a resource tab");
            m_User.WaitsForVisible(TranslatePage.ResourceTab("AAfST"));

            Log("19.Navigate to the “My Projects” page by clicking on the project logo");
            m_User.ClicksOn(PageCommon.SFLogo);
            m_User.WaitsForUrl(ProjectsPage.UrlSuffix, false, 120);

            Log("20.Click on the ‘Project Alpha’ project");
            m_User.WaitsForVisible(ProjectsPage.ProjectShortName("AAfST"));
            m_User.ClicksOn(ProjectsPage.ProjectShortName("AAfST"));

            Log("21.Verify that the page redirected to the ‘Project Alpha’ project page");
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectShortName).Contains("AAfST"));

            Log("22.Navigate to the Settings page");
            m_User.ClicksOn(PageCommon.Settings);
            m_User.WaitsForUrl(SettingsPage.UrlSuffix);

            Log("23.Scroll down to the “Danger Zone” section");
            m_User.ScrollTo(SettingsPage.DeleteProjectButton);

            Log("24.Delete the ‘Project Alpha’ project by clicking on the Delete this project");
            m_User.WaitsFor(() => m_User.AsksIsEnabled(SettingsPage.DeleteProjectButton));
            m_User.ClicksOn(SettingsPage.DeleteProjectButton);
            m_User.WaitsForVisible(SettingsPage.DeleteProjectNameInput);
            bool enabled = m_User.AsksIsEnabled(SettingsPage.ReallyDeleteButton);
            Assert.That(enabled, Is.False, "Delete button should be disabled until we enter project name.");
            m_User.SetsTextOfTo(SettingsPage.DeleteProjectNameInput, "Ayta Abellen for SF Testing") ;
            enabled = m_User.AsksIsEnabled(SettingsPage.ReallyDeleteButton);
            Assert.That(enabled, Is.True, "Delete button should be enabled after we enter project name.");
            m_User.ClicksOn(SettingsPage.ReallyDeleteButton);

            Log("25.Verify that the page redirected to the “My Projects” page after project deletion");
            m_User.WaitsForUrl(ProjectsPage.UrlSuffix, false, 200);

            Log("26.Click on the ‘Project Beta’ project");
            m_User.WaitsForVisible(ProjectsPage.ProjectShortName(Settings["ProjectShortName"]));
            LocatorClickOptions options = new();
            options.Timeout = 120 * 1000;
            m_User.ClicksOn(ProjectsPage.ProjectShortName(Settings["ProjectShortName"]), clickOptions: options);

            Log("27.Navigate to the “Edit & review” page");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("28.Verify that no error occurs");
            // Give error a chance to appear:
            Thread.Sleep(TimeSpan.FromSeconds(2));
            Assert.That(m_User.AsksIsVisible(PageCommon.ProjectErrorDialogTitle), Is.False, "Error should not show.");

            Log("29.Verify that the ‘Project Alpha’ resource tab removed from the header");
            m_User.WaitsForNotVisible(TranslatePage.ResourceTab("AAfST"));


            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK370_ProjectAsResource has completed!");
        }


        // BROKEN: Runs at my desk, but not in VM.
        /// <dokimiondate>4/2/26</dokimiondate>
        [Test]
        [Category("Broken")]
        public void DOK372_HighlightAfterRestoreHistory()
        {
            // Was not in TestLodge
            Log("In DOK372_HighlightAfterRestoreHistory...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");

            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/  ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the project \"Project SIL\".");
            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select the DBL resources or any project as the Source project.");
            Log("10.Verify that the \"Community Checking\" checkbox is checked.");
            Log("11.Click on the “Connect” button");
            Log("12.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("13.Navigate to the “Edit & review” page");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("14.Verify that the added text in the paratext appeared");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Matthew"));

            m_User.ClicksOn(TranslatePage.ChapterSelector);
            m_User.ClicksOn(TranslatePage.SelectChapter(6));

            string text = m_User.GetsTextOf(TranslatePage.TargetVerseText(6, 2));
            Assert.That(text, Contains.Substring("So when you give to the needy"), "Verse contains text.");

            Log("15.Click on the verse 2");
            m_User.ClicksOn(TranslatePage.TargetVerseText(6, 2));

            Log("16.Open the History tab by clicking on the plus icon");
            m_User.ClicksOn(TranslatePage.TargetAddTab);
            m_User.ClicksOn(TranslatePage.HistoryChoice);
            m_User.WaitsForVisible(TranslatePage.TargetPane + TranslatePage.HistoryTab);

            Log("17.Select the previous date from the dropdown");
            m_User.ClicksOn(TranslatePage.HistoryChooser);
            m_User.ClicksOn(TranslatePage.HistoryEntry(2));

            Log("18.Click on the “Restore this version” button");
            m_User.ClicksOn(TranslatePage.HistoryRestoreThisButtonLabel);

            Log("19.Click on the “Restore” button in the dialog box");
            m_User.WaitsForVisible(TranslatePage.HistoryConfirmRestoreDialogTitle);
            string title = m_User.GetsTextOf(TranslatePage.HistoryConfirmRestoreDialogTitle);
            Assert.That(title, Contains.Substring("Are you sure you want to restore this chapter to the selected revision?"), "Title should be correct");
            m_User.ClicksOn(TranslatePage.HistoryConfirmRestoreButton);

            m_User.WaitsForVisible(TranslatePage.RestoredMessage);
            m_User.WaitsForNotVisible(TranslatePage.RestoredMessage);

            Log("20.Verify that the target quill box updated with the previous version");
            LocatorClickOptions clickOptions = new();
            clickOptions.Timeout = 120 * 1000;
            m_User.ClicksOn(TranslatePage.TargetProjectTab,null, clickOptions);

            Log("21.Click on the verse 5");
            m_User.ClicksOn(TranslatePage.TargetVerseText(6, 5));

            Log("22.Verify that only verse 5 is highlighted");
            string attribute = m_User.GetsAttributeOf(TranslatePage.SourceVerseText(6, 5), "class");
            bool highlighted = attribute.Contains("highlight-segment");
            Assert.That(highlighted, Is.True, "Verse 5 is highlighted.");

            attribute = m_User.GetsAttributeOf(TranslatePage.SourceVerseText(6, 2), "class");
            highlighted = attribute.Contains("highlight-segment");
            Assert.That(highlighted, Is.False, "Verse 2 is not highlighted.");


            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK372_HighlightAfterRestoreHistory has completed!");
        }


        /// <dokimiondate>3/27/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK373_BiblicalTermsWhenDisconnected()
        {
            // Was not in TestLodge
            Log("In DOK373_BiblicalTermsWhenDisconnected...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");

            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/  ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the project \"Project SIL\".");
            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select the DBL resources or any project as the Source project.");
            Log("10.Verify that the \"Community Checking\" checkbox is checked.");
            Log("11.Click on the “Connect” button");
            Log("12.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("13.Click on the Settings from navigation drawer");
            m_User.ClicksOn(PageCommon.Settings);
            m_User.WaitsForUrl(SettingsPage.UrlSuffix);

            Log("14.Check the Enable Biblical terms checkbox");
            m_User.SetCheckedState(SettingsPage.EnableBiblicalTermsCheckbox, true);

            Log("15.Navigate to the “Edit & review” page");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("16.Disable the Internet connection");
            // Wait a few seconds for the app to figure out there are Biblical Terms
            Thread.Sleep(TimeSpan.FromSeconds(5));

            // If there is a progress bar, wait for it to go away before we go offline
            m_Task.WaitForProgressToFinish();

            m_Context.SetOfflineAsync(true).Wait();
            Log("   Verify that the offline symbol appears on the ‘Avatar’ icon in the header");
            m_User.WaitsForVisible(PageCommon.OfflineIcon);

            Log("17.Open the Biblical Terms by clicking on the plus icon");
            m_User.ClicksOn(TranslatePage.SourceAddTab);

            Log("17a.Click on the Biblical Terms option");
            m_User.ClicksOn(TranslatePage.BiblicalTermsChoice);

            Log("18.Verify that the “Currently unavailable offline.Please connect to the internet to access Biblical Terms.” (if contents are not loaded earlier)");
            m_User.WaitsForVisible(TranslatePage.BTOfflineMessage);
            string message = m_User.GetsTextOf(TranslatePage.BTOfflineMessage);
            Assert.That(message, Contains.Substring("Currently unavailable offline"), "Message has correct text.");

            Log("19.Verify that the Biblical terms are displayed(if loaded earlier)");
            // They are not loaded earlier

            Log("   Enable the internet");
            m_Context.SetOfflineAsync(false).Wait();
            Log("   Verify that the offline symbol disappeared on the ‘Avatar’ icon in the header");
            m_User.WaitsFor(() => m_User.AsksIsVisible(PageCommon.OfflineIcon) == false);

            Log("20.Verify that the Biblical terms data is loaded.");
            int rows = m_User.GetsCountOf(TranslatePage.Rows);
            Assert.That(rows, Is.GreaterThan(0), "There is some data in Biblical Terms");

            // If there is a progress bar, wait for it to go away before we go offline
            m_Task.WaitForProgressToFinish();

            Log("21.Disable the Internet connection.");
            m_Context.SetOfflineAsync(true).Wait();
            Log("   Verify that the offline symbol appears on the ‘Avatar’ icon in the header");
            m_User.WaitsForVisible(PageCommon.OfflineIcon);

            Log("22.Verify that the Biblical data is loaded in offline mode.");
            rows = m_User.GetsCountOf(TranslatePage.Rows);
            Assert.That(rows, Is.GreaterThan(0), "There is some data in Biblical Terms");

            Log("   Enable the internet");
            m_Context.SetOfflineAsync(false).Wait();
            Log("   Verify that the offline symbol disappeared on the ‘Avatar’ icon in the header");
            m_User.WaitsFor(() => m_User.AsksIsVisible(PageCommon.OfflineIcon) == false);


            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK373_BiblicalTermsWhenDisconnected has completed!");
        }


        /// Broken: I can't figure out how to delete all the comments
        /// from a biblical term.
        /// <dokimiondate>1/2/26</dokimiondate>
        [Test]
        [Category("Broken")]
        public void DOK378_CommentIcons()
        {
            // Was not in TestLodge
            Log("In DOK378_CommentIcons...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click the \"Connect\" button for the \"Scriptureforge QA\" project.");
            Log("12.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("14.Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("15.Click on the \"Connect\" button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);


            Log("17.Click on the Settings page.");
            m_User.ClicksOn(PageCommon.Settings);
            m_User.WaitsForUrl(SettingsPage.UrlSuffix);

            Log("18.Check the “Enable Biblical Terms” checkbox.");
            m_User.SetCheckedState(SettingsPage.EnableBiblicalTermsCheckbox, true);

            Log("19.Click on the “Edit and Review” from the Navigation bar.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("20.Click on the Add tab “+” button.");
            m_User.ClicksOn(TranslatePage.TargetAddTab);

            Log("21.Verify that the “Biblical Terms” tab is present.");
            m_User.WaitsForVisible(TranslatePage.BiblicalTermsChoice);

            Log("22.Click on the “Biblical Terms”.");
            m_User.ClicksOn(TranslatePage.BiblicalTermsChoice);

            Log("23.Verify that the “Biblical Terms” tab is opened.");
            m_User.WaitsForVisible(TranslatePage.BiblicalTermsTab);

            Log("24.Verify that the notes icon is available");
            m_User.WaitsForVisible(TranslatePage.NotesButtonText(1));

            Log("25.Click on the Notes icon");
            m_User.ClicksOn(TranslatePage.NotesButtonText(1));

            Log("26.Verify that the Biblical Terms comment dialog box is opened");
            m_User.WaitsForVisible(TranslatePage.AddCommentDialogTitle);

            Log("27.Enter a text comment and click save");
            string myComment = "This is my comment.";
            m_User.SetsTextOfTo(TranslatePage.AddCommentTextArea, myComment);
            m_User.ClicksOn(TranslatePage.CommentSaveButton);

            Log("28.Click on the Notes icon again");
            m_User.ClicksOn(TranslatePage.NotesButtonText(1));

            Log("29.Verify that the previously added comment is present");
            string sfComment = m_User.GetsTextOf(TranslatePage.NoteText(1));
            Assert.That(sfComment, Is.EqualTo(myComment), "Comment should match.");

            Log("30.Verify that the timestamp and to -do icon(small blue icon near time stamp) is present");
            m_User.WaitsForVisible(TranslatePage.CommentTimeStamp);
            m_User.WaitsForVisible(TranslatePage.CommentStateIcon);
            string icon = m_User.GetsAttributeOf(TranslatePage.CommentStateIcon, "src");
            Assert.That(icon, Contains.Substring("biblicalterm1.png"), "Note has correct icon.");

            Log("31.Verify that the edit icon and delete icon is present");
            m_User.WaitsForVisible(TranslatePage.CommentEditButton);
            m_User.WaitsForVisible(TranslatePage.CommentDeleteButton);

            Log("32.Click on the Edit icon");
            m_User.ClicksOn(TranslatePage.CommentEditButton);

            Log("33.Edit the text comment");
            myComment = "My changed comment";
            m_User.SetsTextOfTo(TranslatePage.AddCommentTextArea, myComment);

            Log("34.Click on the “Save and Resolve” button by clicking the arrow button near save button");
            m_User.ClicksOn(TranslatePage.CommentSaveOptionsButton);
            m_User.ClicksOn(TranslatePage.CommentSaveAndResolveButton);
            m_User.ClicksOn(TranslatePage.CommentSaveButton);

            Log("35.Click on the Notes icon");
            m_User.ClicksOn(TranslatePage.NotesButtonText(1));

            Log("36.Verify that the edited text comment is present");
            sfComment = m_User.GetsTextOf(TranslatePage.NoteText(1));
            Assert.That(sfComment, Is.EqualTo(myComment), "Comment should match.");

            Log("37.Verify that the resolve icon(small icon near time stamp) is present");
            icon = m_User.GetsAttributeOf(TranslatePage.CommentStateIcon, "src");
            Assert.That(icon, Contains.Substring("biblicalterm5.png"), "Note has correct icon.");

            Log("38.Click on the Edit icon");
            m_User.ClicksOn(TranslatePage.CommentEditButton);

            Log("39.Edit a text comment and click save button");
            myComment = "My final comment";
            m_User.SetsTextOfTo(TranslatePage.AddCommentTextArea, myComment);
            m_User.ClicksOn(TranslatePage.CommentSaveButton);

            Log("40.Click on the Notes icon");
            m_User.ClicksOn(TranslatePage.NotesButtonText(1));

            Log("41.Verify that the edited comment is present");
            sfComment = m_User.GetsTextOf(TranslatePage.NoteText(1));
            Assert.That(sfComment, Is.EqualTo(myComment), "Comment should match.");

            Log("42.Verify that the resolve icon is replaced with to -do icon");
            icon = m_User.GetsAttributeOf(TranslatePage.CommentStateIcon, "src");
            Assert.That(icon, Contains.Substring("biblicalterm1.png"), "Note has correct icon.");

            Log("   Close the dialog");
            m_User.ClicksOn(TranslatePage.CommentCloseButton);


            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK378_CommentIcons has completed!");
        }

        
        // BROKEN: At step 37 due to changes in SF.  Email sent 5/11/26
        /// <dokimiondate>5/15/26</dokimiondate>
        [Test]
        [Category("Broken")]
        public void DOK379_NoTrainingData()
        {
            // Was not in TestLodge
            Log("In DOK379_NoTrainingData...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("     Delete our project so any previous drafts are also deleted.");
            m_Task.DeleteCurrentProject(Settings["DraftingProjectName"]);

            Log("     Setup Drafting Project...");
            m_Task.SetupDraftingProject(Settings["DraftingProjectName"], Settings["SourceProjectName"], "DHH94", "GlossSP", "DHH94");

            Log("25.Click on the ‘All the language codes are correct’ checkbox in the language notice section");
            m_User.ClicksOn(ConfigureSourcesPage.LangCodesCorrectCheckbox);

            Log("26.Click on the ‘Save & sync’ button");
            m_User.ClicksOn(ConfigureSourcesPage.SaveButton);

            Log("27.Verify that the page redirects to Saving Draft Sources and synchronization completes successfully");
            m_User.WaitsFor(() => m_User.GetsTextOf(ConfigureSourcesPage.SavingSourcesText).Contains("Saving draft sources"));

            // It may do a sync with Source B so give it some extra time:
            m_User.WaitsForVisible(ConfigureSourcesPage.CloseButton, waitSeconds: 10 * 60);

            Log("28.Click the ‘Close’ button");
            m_User.ClicksOn(ConfigureSourcesPage.CloseButton);

            Log("29.Verify that the page redirects to Generate Back Translation Drafts");
            m_User.WaitsForUrl(DraftGenerationPage.UrlSuffix);

            Log("30.Click on the ‘Generate draft’ button");
            m_User.ClicksOn(DraftGenerationPage.GenerateDraftButton);

            Log("31.Verify that the page redirects to ‘Review draft setup’");
            m_User.WaitsForVisible(DraftGenerationPage.ReviewSetupTitle);

            Log("32.Verify that the correct ‘References’ and ‘Translation project’ appeared on the ‘Review draft setup’ page");
            m_User.WaitsFor(() => m_User.GetsTextOf(DraftGenerationPage.ReviewTrainingSourceProjectName(1)).Contains("DHH94"));
            m_User.WaitsFor(() => m_User.GetsTextOf(DraftGenerationPage.ReviewTrainingSourceProjectName(2)).Contains("GlossSP"));
            m_User.WaitsFor(() => m_User.GetsTextOf(DraftGenerationPage.ReviewTrainingTargetProjectName).Contains(Settings["DraftingProjectShortName"]));
            m_User.WaitsFor(() => m_User.GetsTextOf(DraftGenerationPage.ReviewTranslationSourceProjectName).Contains("DHH94"));

            Log("33.Click on the ‘Next’ button");
            m_User.ClicksOn(DraftGenerationPage.ReviewNextButton);

            Log("34.Select the books ‘Genesis’ and ‘Ruth’ in the ‘Drafting’ page");
            SelectBook(DraftGenerationPage.SelectDraftBookButton("Matthew"));
            SelectBook(DraftGenerationPage.SelectDraftBookButton("Acts"));

            Log("35.Click on the ‘Next’ button");
            m_User.ClicksOn(DraftGenerationPage.SelectDraftNextButton);

            Log("36.Do not select any books in the ‘Training’ page");

            Log("37.Click on the ‘Next’ button");
            m_User.ClicksOn(DraftGenerationPage.SelectTrainingNextButton);

            Log("38.Verify that the books selected for Drafting appeared on the Summary page");
            Assert.Fail("SF Does not go to the summary page if there are no training books selected");

            Log("39.Verify that the the text: \"No training books selected\" is displayed in the \"Training the language model\" section");

            //Assert.Fail("This test is incomplete");

            Log("     Delete the project.");
            m_Task.DeleteCurrentProject(Settings["DraftingProjectName"]);

            Log("DOK379_NoTrainingData has completed!");
        }


        /// <dokimiondate>5/15/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK380_UnselectedBooks()
        {
            // Was not in TestLodge
            Log("In DOK380_UnselectedBooks...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("     Delete the drafting project we want to use so we start clean");
            m_Task.DeleteCurrentProject(Settings["DraftingProjectName"]);

            Log("     Setup Drafting Project...");
            m_Task.SetupDraftingProject(Settings["DraftingProjectName"], Settings["SourceProjectName"], "DHH94", "GlossSP", "DHH94");

            Log("25.Click on the ‘All the language codes are correct’ checkbox in the language notice section");
            m_User.ClicksOn(ConfigureSourcesPage.LangCodesCorrectCheckbox);

            Log("26.Click on the ‘Save & sync’ button");
            m_User.ClicksOn(ConfigureSourcesPage.SaveButton);

            Log("27.Verify that the page redirects to Saving Draft Sources and synchronization completes successfully");
            m_User.WaitsFor(() => m_User.GetsTextOf(ConfigureSourcesPage.SavingSourcesText).Contains("Saving draft sources"));

            // It may do a sync with Source B so give it some extra time:
            m_User.WaitsForVisible(ConfigureSourcesPage.CloseButton, waitSeconds: 10 * 60);

            Log("28.Click the ‘Close’ button");
            m_User.ClicksOn(ConfigureSourcesPage.CloseButton);

            Log("29.Verify that the page redirects to Generate Back Translation Drafts");
            m_User.WaitsForUrl(DraftGenerationPage.UrlSuffix);

            Log("30.Click on the ‘Generate draft’ button");
            m_User.ClicksOn(DraftGenerationPage.GenerateDraftButton);

            Log("31.Verify that the page redirects to ‘Review draft setup’");
            m_User.WaitsForVisible(DraftGenerationPage.ReviewSetupTitle);

            Log("32.Verify that the correct ‘References’ and ‘Translation project’ appeared on the ‘Review draft setup’ page");
            m_User.WaitsFor(() => m_User.GetsTextOf(DraftGenerationPage.ReviewTrainingSourceProjectName(1)).Contains("DHH94"));
            m_User.WaitsFor(() => m_User.GetsTextOf(DraftGenerationPage.ReviewTrainingSourceProjectName(2)).Contains("GlossSP"));
            m_User.WaitsFor(() => m_User.GetsTextOf(DraftGenerationPage.ReviewTrainingTargetProjectName).Contains(Settings["DraftingProjectShortName"]));
            m_User.WaitsFor(() => m_User.GetsTextOf(DraftGenerationPage.ReviewTranslationSourceProjectName).Contains("DHH94"));

            Log("33.Click on the ‘Next’ button");
            m_User.ClicksOn(DraftGenerationPage.ReviewNextButton);

            Log("   Verify that the page redirects to ‘Select books to draft' setup");
            m_User.WaitsForVisible(DraftGenerationPage.SelectDraftTitle);

            Log("34.Select the books ‘Genesis’ and ‘Ruth’ in the ‘Drafting’ page");
            SelectBook(DraftGenerationPage.SelectDraftBookButton("Matthew"));
            SelectBook(DraftGenerationPage.SelectDraftBookButton("Acts"));

            Log("35.Click on the ‘Next’ button");
            m_User.ClicksOn(DraftGenerationPage.SelectDraftNextButton);

            Log("   Verify that the page redirects to ‘Select books to train on' setup");
            m_User.WaitsForVisible(DraftGenerationPage.SelectTrainingTitle);

            Log("36.Select the book ‘John’ , ‘Mathew’ and ‘Jude’ in the ‘Training’ page");
            SelectBook(DraftGenerationPage.SelectTrainingBookButton("John"));
            SelectBook(DraftGenerationPage.SelectTrainingBookButton("Mark"));
            SelectBook(DraftGenerationPage.SelectTrainingBookButton("Jude"));

            Log("37.Click on the ‘Next’ button");
            m_User.ClicksOn(DraftGenerationPage.SelectTrainingNextButton);

            Log("   Verify that the page redirects to ‘Summary'");
            m_User.WaitsForVisible(DraftGenerationPage.SummaryTitle);

            Log("388.Verify that the selected books(‘John’ , ‘Mathew’ and ‘Jude’) are displayed in the \"Training the Language Model\" section.");
            string trainingBooks = m_User.GetsTextOf(DraftGenerationPage.SummaryTrainingBooks);
            Assert.That(trainingBooks, Contains.Substring("John"));
            Assert.That(trainingBooks, Contains.Substring("Mark"));
            Assert.That(trainingBooks, Contains.Substring("Jude"));

            Log("39.Click the Back button.");
            m_User.ClicksOn(DraftGenerationPage.SummaryBackButton);

            Log("   Verify that the page redirects to ‘Select books to train on' setup");
            m_User.WaitsForVisible(DraftGenerationPage.SelectTrainingTitle);

            Log("40.Unselect any books(e.g., ‘John’ and  ‘Mathew’) from the \"Select Books to Train On\" section.");
            SelectBook(DraftGenerationPage.SelectTrainingBookButton("John"), false);
            SelectBook(DraftGenerationPage.SelectTrainingBookButton("Mark"), false);

            Log("41.Click the Next button.");
            m_User.ClicksOn(DraftGenerationPage.SelectTrainingNextButton);

            Log("   Verify that the page redirects to ‘Summary'");
            m_User.WaitsForVisible(DraftGenerationPage.SummaryTitle);

            Log("42.Verify that the unselected books(e.g., John’ and  ‘Mathew’ ) are not displayed in the \"Training the Language Model\" section.");
            trainingBooks = m_User.GetsTextOf(DraftGenerationPage.SummaryTrainingBooks);
            Assert.That(trainingBooks, Does.Not.Contain("John"));
            Assert.That(trainingBooks, Does.Not.Contain("Mark"));
            Assert.That(trainingBooks, Contains.Substring("Jude"));

            Log("     Delete the project.");
            m_Task.DeleteCurrentProject(Settings["DraftingProjectName"]);

            Log("DOK380_UnselectedBooks has completed!");
        }


        /// <dokimiondate>5/21/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK383_MatchingReferences()
        {
            // Was not in TestLodge
            Log("In DOKxxx_FailingTest...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("     Delete the drafting project we want to use so we start clean");
            m_Task.DeleteCurrentProject(Settings["DraftingProjectName"]);

            Log("     Setup Drafting Project...");
            m_Task.SetupDraftingProject(Settings["DraftingProjectName"], Settings["SourceProjectName"], "DHH94", "GlossSP", "DHH94");

            Log("25.Click on the ‘All the language codes are correct’ checkbox in the language notice section");
            m_User.ClicksOn(ConfigureSourcesPage.LangCodesCorrectCheckbox);

            Log("26.Click on the ‘Save & sync’ button");
            m_User.ClicksOn(ConfigureSourcesPage.SaveButton);

            Log("27.Verify that the page redirects to Saving Draft Sources and synchronization completes successfully");
            m_User.WaitsFor(() => m_User.GetsTextOf(ConfigureSourcesPage.SavingSourcesText).Contains("Saving draft sources"));

            // It may do a sync with Source B so give it some extra time:
            m_User.WaitsForVisible(ConfigureSourcesPage.CloseButton, waitSeconds: 10 * 60);

            Log("28.Click the ‘Close’ button");
            m_User.ClicksOn(ConfigureSourcesPage.CloseButton);

            Log("29.Verify that the page redirects to Generate Back Translation Drafts");
            m_User.WaitsForUrl(DraftGenerationPage.UrlSuffix);

            Log("30.Click on the ‘Generate draft’ button");
            m_User.ClicksOn(DraftGenerationPage.GenerateDraftButton);

            Log("31.Verify that the page redirects to ‘Review draft setup’");
            m_User.WaitsForVisible(DraftGenerationPage.ReviewSetupTitle);

            Log("32.Verify that the correct ‘References’ and ‘Translation project’ appeared on the ‘Review draft setup’ page");
            m_User.WaitsFor(() => m_User.GetsTextOf(DraftGenerationPage.ReviewTrainingSourceProjectName(1)).Contains("DHH94"));
            m_User.WaitsFor(() => m_User.GetsTextOf(DraftGenerationPage.ReviewTrainingSourceProjectName(2)).Contains("GlossSP"));
            m_User.WaitsFor(() => m_User.GetsTextOf(DraftGenerationPage.ReviewTrainingTargetProjectName).Contains(Settings["DraftingProjectShortName"]));
            m_User.WaitsFor(() => m_User.GetsTextOf(DraftGenerationPage.ReviewTranslationSourceProjectName).Contains("DHH94"));

            Log("33.Click on the ‘Next’ button");
            m_User.ClicksOn(DraftGenerationPage.ReviewNextButton);

            Log("   Verify that the page redirects to ‘Select books to draft' setup");
            m_User.WaitsForVisible(DraftGenerationPage.SelectDraftTitle);

            Log("34.Select the books ‘Genesis’ and ‘Ruth’ in the ‘Drafting’ page");
            SelectBook(DraftGenerationPage.SelectDraftBookButton("Matthew"));
            SelectBook(DraftGenerationPage.SelectDraftBookButton("Acts"));

            Log("35.Click on the ‘Next’ button");
            m_User.ClicksOn(DraftGenerationPage.SelectDraftNextButton);

            Log("   Verify that the page redirects to ‘Select books to train on' setup");
            m_User.WaitsForVisible(DraftGenerationPage.SelectTrainingTitle);

            Log("36.Select the book ‘John’ , ‘Mathew’ and ‘Jude’ in the ‘Training’ page");
            SelectBook(DraftGenerationPage.SelectTrainingBookButton("John"));
            SelectBook(DraftGenerationPage.SelectTrainingBookButton("Mark"));
            SelectBook(DraftGenerationPage.SelectTrainingBookButton("Jude"));

            Log("37.Verify that the selected books appear under the “Reference Books” section.");
            m_User.WaitsForVisible(DraftGenerationPage.ReferenceBookButtonByName("John"));
            m_User.WaitsForVisible(DraftGenerationPage.ReferenceBookButtonByName("Mark"));
            m_User.WaitsForVisible(DraftGenerationPage.ReferenceBookButtonByName("Jude"));

            Log("38.Unselect a book in the “Reference Books” section.");
            m_User.ClicksOn(DraftGenerationPage.ReferenceBookButtonByName("Jude"));

            Log("39.Verify that the warning message “Some of the training books you selected have no matching reference books selected.Please select matching reference books.” appears.");
            m_User.WaitsForVisible(DraftGenerationPage.ReferenceError);
            string errorText = m_User.GetsTextOf(DraftGenerationPage.ReferenceError);
            Assert.That(errorText, Contains.Substring("Some of the training books you selected have no matching reference books selected"), "Error has correct text");

            Log("40.Select the previously unselected book in the “Reference Books” section.");
            m_User.ClicksOn(DraftGenerationPage.ReferenceBookButtonByName("Jude"));

            Log("41.Verify that the warning message is removed.");
            m_User.WaitsForNotVisible(DraftGenerationPage.ReferenceError);

            Log("42.Verify that clicking the Next button moves to the “Summary” page.");
            m_User.ClicksOn(DraftGenerationPage.SelectTrainingNextButton);
            m_User.WaitsForVisible(DraftGenerationPage.SummaryTitle);

            Log("     Delete the project.");
            m_Task.DeleteCurrentProject(Settings["DraftingProjectName"]);

            Log("DOK383_MatchingReferences has completed!");
        }


        /// <dokimiondate>5/12/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK384_LanguageCode()
        {
            // Was not in TestLodge
            Log("In DOK384_LanguageCode...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click the \"Connect\" button for the \"Scriptureforge QA\" project.");
            Log("12.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("15.In the source text drop-down menu, select “KJVAM - English-US: King James Version - ABS \r\n400th Anniversary Study Edition”");
            Log("17.Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("18.Click on the \"Connect\" button.");
            Log("19.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, "KJVAM");

            Log("13.Right - click and select \"Inspect\" or press F12 on your keyboard.");
            Log("14.Click the \"Console\" tab in the Developer Tools.");
            Log("16.Verify that a System.NullReferenceException error does not appear in the console.");
            CheckForConsoleError();

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK384_LanguageCode has completed!");
        }


        /// <dokimiondate>5/22/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK387_VerifyMisconfigurations()
        {
            // Was not in TestLodge
            Log("In DOK387_VerifyMisconfigurations...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("Delete the drafting project we want to use so we start clean");
            m_Task.DeleteCurrentProject(Settings["DraftingProjectName"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click the \"Connect\" button for the \"Scriptureforge QA\" project.");
            Log("12.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("14.Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("15.Click on the \"Connect\" button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("17.Click on the ‘Generate draft’ from the navigation menu");
            Thread.Sleep(TimeSpan.FromSeconds(2));
            m_User.ClicksOn(PageCommon.TranslateGenerateDraft);
            m_User.WaitsForUrl(DraftGenerationPage.UrlSuffix);

            // Since we are not using a back-translation project, we need to enable drafting:
            Log("   Verify that the \"Sign up for drafting\" button appeared");
            m_User.WaitsForVisible(DraftGenerationPage.SignUpForDraftingButton);

            Log("   Click on the “Serval Administration” dropdown.");
            m_User.ClicksOn(DraftGenerationPage.ServalAdministrationToggle);

            Log("   Verify that the “Pre - Translation Drafting Enabled” checkbox is not checked.");
            string checkboxClass = m_User.GetsAttributeOf(DraftGenerationPage.PreTranslationDraftingEnabledCheckbox, "class");
            Assert.That(checkboxClass.Contains("checkbox-checked"), Is.False);

            Log("   Click the “Pre - Translation Drafting Enabled” checkbox so it is now checked.");
            m_User.ClicksOn(DraftGenerationPage.PreTranslationDraftingEnabledCheckbox);
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("18.Verify that the ‘Configure sources’ button appeared on the ‘Generate back translation drafts’ page");
            Log("19.Click on the ‘Configure sources’ button");
            m_User.ClicksOn(DraftGenerationPage.ConfigureSourcesButton);

            Log("20.Verify that the page redirects to Configure Draft Sources");
            m_User.WaitsForUrl(ConfigureSourcesPage.UrlSuffix);
            m_User.WaitsFor(() => m_User.GetsTextOf(ConfigureSourcesPage.Title).Contains("Configure draft sources"));

            Log("21.Select the DBL resource ‘DHH94’ as the source in the ‘Reference’ dropdown");
            m_User.ClicksOn(ConfigureSourcesPage.ReferenceInput(1));
            m_User.SetsTextOfTo(ConfigureSourcesPage.ReferenceInput(1), "DHH94");
            m_User.ClicksOn(ConfigureSourcesPage.ReferenceSelection("DHH94"), first: true);

            Log("22.Select the DBL resource ‘DHH94’ as the source in the ‘Source’ dropdown.");
            m_User.ClicksOn(ConfigureSourcesPage.SourceInput);
            m_User.SetsTextOfTo(ConfigureSourcesPage.SourceInput, "DHH94");
            m_User.ClicksOn(ConfigureSourcesPage.SourceSelection("DHH94"), first: true);

            Log("23.Verify that the warning message appears in blue, highlighted with the following text: \"Incorrect language codes will dramatically reduce draft quality. Please make sure all the language codes are correct before continuing. Language codes can be changed in Paratext by going to Project Settings > Project Properties > Language.\"");
            string notice = m_User.GetsTextOf(ConfigureSourcesPage.WarningMessage);
            Assert.That(notice, Contains.Substring("Incorrect language codes will dramatically reduce draft quality."), "Proper warning appears");
            Assert.That(notice, Contains.Substring("Before continuing, please make sure all language codes accurately represent the language of each project or resource."), "Proper warning appears");
            Assert.That(notice, Contains.Substring("Language codes can be changed in Paratext by going to Project Settings > Project Properties > Language."), "Proper warning appears");

            Log("24.Click on the Reference Projects dropdown");
            m_User.ClicksOn(ConfigureSourcesPage.ReferenceInput(1));

            Log("25.Select the DBL resource ‘CCB’ as the source in the ‘Reference projects’ dropdown");
            m_User.SetsTextOfTo(ConfigureSourcesPage.ReferenceInput(1), "Tgg");
            m_User.ClicksOn(ConfigureSourcesPage.ReferenceSelection("Tgg"), first: true);

            Log("26.Verify that the warning message appears in red, highlighted with the following text: \"All source and reference projects must be in the same language\"");
            notice = m_User.GetsTextOf(ConfigureSourcesPage.WarningMessage);
            Assert.That(notice, Contains.Substring("All source and reference projects must be in the same language"), "Proper warning appears");

            Log("27.Select the DBL resource ‘GlossFR’ as the source in the ‘Reference projects’ dropdown");
            m_User.SetsTextOfTo(ConfigureSourcesPage.ReferenceInput(1), "RSV");
            m_User.ClicksOn(ConfigureSourcesPage.ReferenceSelection("RSV"), first: true);

            Log("28.Select the DBL resource ‘GlossFR’ as the source in the ‘Draft source’ dropdown");
            m_User.ClicksOn(ConfigureSourcesPage.SourceInput);
            m_User.SetsTextOfTo(ConfigureSourcesPage.SourceInput, "RSV");
            m_User.ClicksOn(ConfigureSourcesPage.SourceSelection("RSV"), first: true);

            Log("29.Verify that the warning message appears in yellow, highlighted with the following text: \"Source and target languages are both French.”");
            notice = m_User.GetsTextOf(ConfigureSourcesPage.WarningMessage);
            Assert.That(notice, Contains.Substring("Source and target languages are both American English"), "Proper warning appears");

            Log("   Cancel out so we can delete the project.");
            m_User.ClicksOn(ConfigureSourcesPage.CancelButton);
            m_User.ClicksOn(ConfigureSourcesPage.LeaveButton);

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK387_VerifyMisconfigurations has completed!");
        }


        /// <dokimiondate>6/4/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK393_PastingSpaces()
        {
            // Was not in TestLodge
            Log("In DOK393_PastingSpaces...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/  ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the project \"Project SIL\".");
            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select the DBL resources or any project as the Source project.");
            Log("10.Verify that the \"Community Checking\" checkbox is checked.");
            Log("11.Click on the “Connect” button");
            Log("12.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("13.Click on the Edit and Review");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("14.Click on any verse");
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Matthew"));

            m_User.ClicksOn(TranslatePage.ChapterSelector);
            m_User.ClicksOn(TranslatePage.SelectChapter(1));

            m_User.ClicksOn(TranslatePage.TargetVerseText(1, 1));

            Log("15.Copy the following text from notepad.");
            Log("line1");
            Log("line2");
            Log("            line3");

            Log("   Put text on clipboard");
            ClipboardService.SetText("line1\r\nline2\r\n\t\tline3");

            Log("Paste text into SF");
            m_User.PressKey("v", "Control");

            Log("16.Verify that the text has been pasted in the verse as “line1 line2 line3”");

            m_User.WaitsFor(() => m_User.GetsTextOf(TranslatePage.TargetVerseText(1, 1)) == "line1 line2 line3", 
                    conditionName:"Text has proper spacing");

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK393_PastingSpaces has completed!");
        }



        /// <dokimiondate>5/21/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK402_PermissionBanner()
        {
            // Was not in TestLodge
            Log("In DOK402_PermissionBanner...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/  ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the project \"Project SIL\".");
            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select the DBL resources or any project as the Source project.");
            Log("10.Verify that the \"Community Checking\" checkbox is checked.");
            Log("11.Click on the “Connect” button");
            Log("12.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("13.Click on the “Edit and Review” from the navigation drawer");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("14.Select the book “Ruth” from the drop-down list");
            // Our book without permissions is Acts
            m_User.ClicksOn(TranslatePage.BookSelector);
            m_User.ClicksOn(TranslatePage.SelectBook("Acts"));
            m_User.ClicksOn(TranslatePage.ChapterSelector);
            m_User.ClicksOn(TranslatePage.SelectChapter(1));
            m_User.WaitsFor(() => m_User.GetsTextOf(TranslatePage.TargetChapterNumber) == "1");

            Log("15.Verify that “You don't have permission to edit this chapter, even though you have the Administrator role. Permissions can only be changed in Paratext.” message appears");
            string desired = "You don't have permission to edit this chapter, even though you have the Administrator role. Permissions can only be changed in Paratext";
            m_User.WaitsForVisible(TranslatePage.WarningNotice);
            string actual = m_User.GetsTextOf(TranslatePage.WarningNotice);
            Assert.That(actual, Contains.Substring(desired), "Warning matches expected.");

            Log("16.Verify that the user cannot add / edit the text in the verses of any chapter in the book “Ruth”");
            string originalText = m_User.GetsTextOf(TranslatePage.TargetVerseText(1, 1));
            m_User.PressKeysOn(TranslatePage.TargetVerseText(1, 1), "This is my new text.");
            string newText = m_User.GetsTextOf(TranslatePage.TargetVerseText(1, 1));
            Assert.That(newText, Is.EqualTo(originalText), "Text is not changed.");

            Log("17.Scroll down to the bottom of the screen and verify that the last verse is visible");
            m_User.ScrollTo(TranslatePage.TargetVerseText(1, 26));

            Log("18.Verify that the “You don't have permission to edit this chapter, even though you have the Administrator role. Permissions can only be changed in Paratext.” message does not hide");
            Thread.Sleep(TimeSpan.FromSeconds(2));
            bool isVisible = m_User.AsksIsVisible(TranslatePage.WarningNotice);
            Assert.That(isVisible, Is.True, "Warning is visible");

            Log("19.Refresh the web page");
            m_User.RefreshesPage();

            Log("20.Verify that the “You don't have permission to edit this chapter, even though you have the Administrator role. Permissions can only be changed in Paratext.” message does not disappear");
            Thread.Sleep(TimeSpan.FromSeconds(2));
            isVisible = m_User.AsksIsVisible(TranslatePage.WarningNotice);
            Assert.That(isVisible, Is.True, "Warning is visible");

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK402_PermissionBanner has completed!");
        }


        /// <dokimiondate>6/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK403_MultipleSourceLanguages()
        {
            // Was not in TestLodge
            Log("In DOK403_MultipleSourceLanguages...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");

            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/  ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("     Delete the drafting project we want to use so we start clean");
            m_Task.DeleteCurrentProject(Settings["DraftingProjectName"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the project \"Project SIL\".");
            Log("8.Verify that the \"Community Checking\" checkbox is checked.");
            Log("9.Click on the “Connect” button");
            Log("10.Verify that the project is connected successfully.");
            m_Task.ConnectToProject(Settings["DraftingProjectName"], null);

            Log("11.Navigate to the \"Generate Draft\" page.");
            Thread.Sleep(TimeSpan.FromSeconds(2));
            m_User.ClicksOn(PageCommon.TranslateGenerateDraft);
            m_User.WaitsForUrl(DraftGenerationPage.UrlSuffix);

            // Since we are not using a back-translation project, we need to enable drafting:
            Log("   Verify that the \"Sign up for drafting\" button appeared");
            m_User.WaitsForVisible(DraftGenerationPage.SignUpForDraftingButton);

            Log("   Click on the “Serval Administration” dropdown.");
            m_User.ClicksOn(DraftGenerationPage.ServalAdministrationToggle);

            Log("   Verify that the “Pre - Translation Drafting Enabled” checkbox is not checked.");
            string checkboxClass = m_User.GetsAttributeOf(DraftGenerationPage.PreTranslationDraftingEnabledCheckbox, "class");
            Assert.That(checkboxClass.Contains("checkbox-checked"), Is.False);

            Log("   Click the “Pre - Translation Drafting Enabled” checkbox so it is now checked.");
            m_User.ClicksOn(DraftGenerationPage.PreTranslationDraftingEnabledCheckbox);
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("12.Click the \"Configure Sources\" button.");
            m_User.ClicksOn(DraftGenerationPage.ConfigureSourcesButton);

            Log("13.Verify that the page redirects to \"Configure Draft Sources\".");
            m_User.WaitsForUrl(ConfigureSourcesPage.UrlSuffix);
            m_User.WaitsFor(() => m_User.GetsTextOf(ConfigureSourcesPage.Title).Contains("Configure draft sources"));

            Log("14.From the Draft Source dropdown, select \"HERV - Hindi: पवित्र बाइबल\".");
            m_User.ClicksOn(ConfigureSourcesPage.SourceInput);
            m_User.SetsTextOfTo(ConfigureSourcesPage.SourceInput, "HERV");
            m_User.ClicksOn(ConfigureSourcesPage.SourceSelection("HERV"), first: true);

            Log("15.From the Reference Projects dropdown, select \"aau - Abau NT\".");
            m_User.ClicksOn(ConfigureSourcesPage.ReferenceInput(1));
            m_User.SetsTextOfTo(ConfigureSourcesPage.ReferenceInput(1), "aau");
            m_User.ClicksOn(ConfigureSourcesPage.ReferenceSelection("aau"), first: true);

            Log("16.Verify that a red warning message appears with the following text:");
            Log("All source and reference projects must be in the same language. Currently, the source projects are in the following languages:");
            Log("hi - Hindi");
            Log("aau - Abau");
            Log("Please select different source or reference projects.If you're not sure how to fix this problem, please contact us at help@scriptureforge.org.");
            string notice = m_User.GetsTextOf(ConfigureSourcesPage.WarningMessage);
            Assert.That(notice, Contains.Substring("All source and reference projects must be in the same language"), "Proper warning appears");
            Assert.That(notice, Contains.Substring("Currently the source projects are in the following languages:"), "Proper warning appears");
            Assert.That(notice, Contains.Substring("hi - Hindi"), "Proper warning appears");
            Assert.That(notice, Contains.Substring("aau - aau"), "Proper warning appears");
            Assert.That(notice, Contains.Substring("Please select different source or reference projects."), "Proper warning appears");
            Assert.That(notice, Contains.Substring("If you're not sure how to fix this problem, please contact us at  help@scriptureforge.org"), "Proper warning appears");

            Log("17.Click the \"Save & Sync\" button.");
            m_User.ClicksOn(ConfigureSourcesPage.SaveButton);

            Log("18.Verify that an alert dialog opens with the message:");
            Log("\"All source and reference projects must be in the same language. Please select different source or reference projects.\"");
            m_User.WaitsForVisible(PageCommon.ErrorMessage);
            string message = m_User.GetsTextOf(PageCommon.ErrorMessage);
            Assert.That(message, Contains.Substring("All source and reference projects must be in the same language"), "Proper warning appears");
            Assert.That(message, Contains.Substring("Please select different source or reference projects"), "Proper warning appears");

            Log("19.Close the dialog box.");
            m_User.ClicksOn(PageCommon.CloseButton);

            Log("20.Remove project  \"aau - Abau NT\" and Select \"HINOVBSI - Hindi OV (Re-edited) Bible (BSI)\" from the Reference Projects dropdown.");
            m_User.ClicksOn(ConfigureSourcesPage.ReferenceInput(1));
            m_User.SetsTextOfTo(ConfigureSourcesPage.ReferenceInput(1), "HINOVBSI");
            m_User.ClicksOn(ConfigureSourcesPage.ReferenceSelection("HINOVBSI"), first: true);

            Log("21.Verify that a blue warning message appears with the following text:");
            Log("\"Incorrect language codes will dramatically reduce draft quality.");
            Log("Before continuing, please make sure all language codes accurately represent the language of each project or resource.");
            Log("Language codes can be changed in Paratext by going to Project Settings > Project Properties > Language.\"");
            notice = m_User.GetsTextOf(ConfigureSourcesPage.WarningMessage);
            Assert.That(notice, Contains.Substring("Incorrect language codes will dramatically reduce draft quality"), "Proper warning appears");
            Assert.That(notice, Contains.Substring("Before continuing, please make sure all language codes accurately represent the language of each project or resource"), "Proper warning appears");
            Assert.That(notice, Contains.Substring("Language codes can be changed in Paratext by going to Project Settings > Project Properties > Language"), "Proper warning appears");

            Log("22.Click the \"Save & Sync\" button.");
            m_User.ClicksOn(ConfigureSourcesPage.SaveButton);

            Log("23.Verify that a confirmation dialog appears with the message:\"Please confirm that the language codes are correct before saving.\"");
            m_User.WaitsForVisible(PageCommon.ErrorMessage);
            message = m_User.GetsTextOf(PageCommon.ErrorMessage);
            Assert.That(message, Contains.Substring("Please confirm that the language codes are correct before saving"), "Proper warning appears");

            Log("24.Close the dialog box.");
            m_User.ClicksOn(PageCommon.CloseButton);

            Log("25.Check the box: \"All the language codes are correct\".");
            m_User.ClicksOn(ConfigureSourcesPage.LangCodesCorrectCheckbox);

            Log("26.Click the \"Save & Sync\" button.");
            m_User.ClicksOn(ConfigureSourcesPage.SaveButton);

            Log("27.Verify that the page is redirected to \"Saving Draft Sources\" and that synchronization completes successfully.");
            m_User.WaitsForVisible(ConfigureSourcesPage.SavingSourcesText);
            string title = m_User.GetsTextOf(ConfigureSourcesPage.SavingSourcesText);
            Assert.That(title, Contains.Substring("Saving draft sources"));

            Log("28.Click \"Close\".");
            m_User.WaitsForVisible(PageCommon.CloseButton, waitSeconds: 600);
            m_User.ClicksOn(PageCommon.CloseButton);

            Log("29.Verify that the page is redirected to \"Generate Back Translation Drafts\".");
            m_User.WaitsForUrl(DraftGenerationPage.UrlSuffix);

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK403_MultipleSourceLanguages has completed!");
        }


        // BROKEN: Email sent to Santhosh on 6/10/26
        /// <dokimiondate>4/8/25</dokimiondate>
        [Test]
        [Category("Broken")]
        public void DOK408_CopyrightNotice()
        {
            // Was not in TestLodge
            Log("In DOK408_CopyrightNotice...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");
            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/  ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the project \"Sample French\".");
            Log("8.Verify that the \"Community Checking\" checkbox is checked.");
            Log("9.Click on the “Connect” button");
            Log("10.Verify that the project is connected successfully.");
            m_Task.ConnectToProject(Settings["ProjectName"], null);

            Log("11.Navigate to the \"Edit & Review\" page.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("12.Click the \"Plus\" tab and choose \"Resource.\"");
            m_User.ClicksOn(TranslatePage.TargetAddTab);
            Log("   Click on “Resources…” ");
            m_User.WaitsForVisible(TranslatePage.ResourceChoice);
            m_User.ClicksOn(TranslatePage.ResourceChoice);

            Log("13.Verify that the \"Open Resource Tab\" dialog box is open.");
            m_User.WaitsForVisible(TranslatePage.OpenResourceTabTitle);

            Log("14.Select the project \"ESVUS11 - English Standard Version\" from the dropdown menu.");
            Log("   Click on “Project or resource” input field");
            m_User.ClicksOn(TranslatePage.OpenResourceTabDropdown);

            Log("   Verify that list of Projects and DBL resources are appeared");
            m_User.WaitsForVisible(TranslatePage.OpenResourceTabSelector(1));

            Log("   Type the text ‘ESVUS11’ in the ‘Project or resource’ input field");
            m_User.SetsTextOfTo(TranslatePage.OpenResourceTabInput, "ESVUS11");

            Log("   Click on the DBL resource ‘ESVUS11’");
            string resourceName = m_User.GetsTextOf(TranslatePage.OpenResourceTabSelector(1));
            Assert.That(resourceName, Contains.Substring("English Standard Version"), "Right resource shows at top of list.");
            m_User.ClicksOn(TranslatePage.OpenResourceTabSelector(1));

            Log("   Verify that the resource is selected in the input field");
            resourceName = m_User.GetsInputValueOf(TranslatePage.OpenResourceTabInput);
            Assert.That(resourceName, Contains.Substring("English Standard Version"), "Right resource is selected.");

            Log("15.Click the \"Select\" button.");
            m_User.ClicksOn(TranslatePage.OpenResourceTabSelectButton);

            Assert.Fail("SF sometimes gos to the /projects page instead of staying on the Edits page");

            Log("16.Verify that the project is loaded and opened in a new tab, displaying the message:");
            Log("17.“The English text of the ESV Bible may not be translated into any other language or used as the basis of a derivative work or as the sole base English text from which any translation of the Bible is made.More Info…”");
            m_User.WaitsForVisible(TranslatePage.ResourceTab("ESVUS11"));
            string notice = m_User.GetsTextOf("//app-notice");
            Assert.That(notice, Contains.Substring("The English text of the ESV Bible may not be translated into any other language"), "Copyright notice has correct text.");
            Assert.That(notice, Contains.Substring("or used as the basis of a derivative work"), "Copyright notice has correct text.");
            Assert.That(notice, Contains.Substring("or as the sole base English text from which any translation of the Bible is made."), "Copyright notice has correct text.");
            Assert.That(notice, Contains.Substring("More Info"), "Copyright notice has correct text.");

            Log("     Delete the project.");
            m_Task.DeleteCurrentProject(Settings["ProjectName"]);

            Log("DOK408_CopyrightNotice has completed!");
        }


        /// <dokimiondate>6/11/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK412_LoggedInUser()
        {
            // Was not in TestLodge
            Log("In DOK412_LoggedInUser...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");
            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/  ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the project \"Project SIL\".");
            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select the DBL resources or any project as the Source project.");
            Log("10.Verify that the \"Community Checking\" checkbox is checked.");
            Log("11.Click on the “Connect” button");
            Log("12.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("Open a second browser");
            IPlaywright playwright = Playwright.CreateAsync().Result;
            m_Browser2 = playwright.Chromium.LaunchAsync(BrowserOptions).Result;
            m_Context2 = m_Browser2.NewContextAsync(ContextOptions).Result;

            m_Page2 = m_Context2.NewPageAsync().Result;
            m_User2 = new User(m_Page2);
            m_Task2 = new Task(m_User2, m_Page2);

            Log("13.Navigate to the User Page.");
            m_User.ClicksOn(PageCommon.Users);
            m_User.WaitsForUrl(UsersPage.UrlSuffix);

            Log("14.Click the Share button.");
            Log("15.Verify that the Share dialog box appears");
            Log("16.Click the change button and select the role \"Community Checker\" from the \"Anyone with the link can\" dropdown.");
            Log("17.Click the change button and select \"Anyone with the link\" from the \"Link can be used by\" dropdown.");
            Log("18.Click the change button and select \"7 days\" from the \"Link expires in\" dropdown.");
            Log("19.Click the change button and select \"English (US)\" from the \"Invitation will be shared in\" dropdown.");
            Log("20.Click the Copy link button.");
            string link = m_Task.GetLink();

            Log("21.Paste the copied link URL in another browser(Mozilla).");
            m_User2.GoesToUrl(link);

            Log("22.Verify that the page redirects to the \"You've been invited to join\" page.");
            Log("23.Type \"Testuser1\" in the name field.");
            Log("24.Click the Join button.");
            Log("25.Verify that the user Joins the project successfully.");
            m_Task2.LogsInWithLink(Settings["CheckerName"], link);

            Log("26.Switch to the Admin browser(Chrome).");
            Log("27.Navigate to the Users page.");
            m_User.ClicksOn(PageCommon.Users);
            m_User.WaitsForUrl(UsersPage.UrlSuffix);

            Log("28.Verify that the Testuser1 appears on the users list");
            string username = m_User.GetsTextOf(UsersPage.GuestUserName(1));
            Assert.That(username, Contains.Substring(Settings["CheckerName"]), "User is on list of guests.");

            Log("29.Click the three dots for Testuser1.");
            m_User.ClicksOn(UsersPage.GuestOptions(1));

            Log("30.Click \"Remove from the Project\".");
            m_User.ClicksOn(UsersPage.RemoveOption);

            Log("31.Verify that a dialog box appears with the message \"Are you sure you want to remove Testuser1 from the project?\" and options for Cancel and Remove User.");
            m_User.WaitsForVisible(PageCommon.ErrorMessage);
            Assert.That(m_User.GetsTextOf(PageCommon.ErrorMessage), Contains.Substring("Are you sure you want to remove"), "Dialog has correct text");
            Assert.That(m_User.GetsTextOf(PageCommon.ErrorMessage), Contains.Substring("from the project?"), "Dialog has correct text");

            Log("32.Click on the \"Remove User\" button.");
            m_User.ClicksOn(UsersPage.ConfirmRemoveUser);

            Log("33.Verify that Testuser1 is removed from the Users page.");
            m_User.WaitsForNotVisible(UsersPage.GuestUserName(1));

            Log("34.Switch to Testuser1's browser (Mozilla).");
            Log("35.Verify that the \"The project has been deleted or is no longer accessible\" dialog popup is displayed.");
            m_User2.WaitsForVisible(PageCommon.ErrorMessage);
            Assert.That(m_User2.GetsTextOf(PageCommon.ErrorMessage), Contains.Substring("The project has been deleted or is no longer accessible"), "Dialog has correct text");

            Log("36.Close the dialog.");
            // We sometimes get an error dialog in addition to the one we want to close.
            // We don't know which is on top, so try closing them in different orders and ignore any failures to click.
            Thread.Sleep(TimeSpan.FromSeconds(10)); // Give second error a chance to appear.
            try { m_User2.ClicksOn(PageCommon.CloseErrorButton); }
            catch { }
            try { m_User2.ClicksOn(PageCommon.CloseErrorDialogButton); }
            catch { }
            try { m_User2.ClicksOn(PageCommon.CloseErrorButton); }
            catch { }

            Log("37.Switch to the Admin browser.");
            Log("38.Navigate to the Users page.");
            m_User.ClicksOn(PageCommon.Users);
            m_User.WaitsForUrl(UsersPage.UrlSuffix);

            Log("39.Click the Share button.");
            Log("40.Verify that the ‘Share’ dialog box opens.");
            Log("41.Click the change button and select the role \"Community Checker\" from the \"Anyone with the link can\" dropdown.");
            Log("42.Click the change button and select \"Anyone with the link\" from the \"Link can be used by\" dropdown.");
            Log("43.Click the change button and select \"7 days\" from the \"Link expires in\" dropdown.");
            Log("44.Click the change button and select \"English (US)\" from the \"Invitation will be shared in\" dropdown.");
            Log("45.Click the Copy link button.");
            link = m_Task.GetLink();

            Log("46.Paste the copied link URL in the same browser(Mozilla).");
            m_Task2.LogsInWithLink(Settings["CheckerName"], link);

            Log("47.Verify that the \"The project has been deleted or is no longer accessible\" dialog does not appear and the user joins the project successfully.");
            m_User2.WaitsForVisible(PageCommon.ProjectName);

            Log("Shut down second browser.");
            m_Page2.CloseAsync().Wait();
            m_Page2 = null;
            m_Context2.CloseAsync().Wait();
            m_Context2 = null;
            m_Browser2.CloseAsync().Wait();
            m_Browser2 = null;

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK412_LoggedInUser has completed!");
        }


        /// <dokimiondate>6/16/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK413_ClearingFirstReference()
        {
            // Was not in TestLodge
            Log("In DOK413_ClearingFirstReference...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("     Delete the drafting project we want to use so we start clean");
            m_Task.DeleteCurrentProject(Settings["DraftingProjectName"]);

            Log("     Setup Drafting Project...");
            m_Task.SetupDraftingProject(Settings["DraftingProjectName"], Settings["SourceProjectName"], "DHH94", "GlossSP", "DHH94");

            Log("25.Click on the ‘All the language codes are correct’ checkbox in the language notice section");
            m_User.ClicksOn(ConfigureSourcesPage.LangCodesCorrectCheckbox);

            Log("26.Click on the ‘Save & sync’ button");
            m_User.ClicksOn(ConfigureSourcesPage.SaveButton);

            Log("27.Verify that the page redirects to Saving Draft Sources and synchronization completes successfully");
            m_User.WaitsFor(() => m_User.GetsTextOf(ConfigureSourcesPage.SavingSourcesText).Contains("Saving draft sources"));

            // It may do a sync with Source B so give it some extra time:
            m_User.WaitsForVisible(ConfigureSourcesPage.CloseButton, waitSeconds: 10 * 60);

            Log("28.Click the ‘Close’ button");
            m_User.ClicksOn(ConfigureSourcesPage.CloseButton);

            Log("29.Verify that the page redirects to Generate Back Translation Drafts");
            m_User.WaitsForUrl(DraftGenerationPage.UrlSuffix);

            Log("30.Click on the ‘Configure sources’ button");
            m_User.ClicksOn(DraftGenerationPage.ConfigureSourcesButton);

            Log("31.Verify that the page redirects to Configure Draft Sources");
            m_User.WaitsForUrl(ConfigureSourcesPage.UrlSuffix);
            m_User.WaitsFor(() => m_User.GetsTextOf(ConfigureSourcesPage.Title).Contains("Configure draft sources"));

            Log("32.Remove the DBL resource ‘DHH94’ as the source in the first ‘Reference projects’ dropdown");
            m_User.WaitsForVisible(PageCommon.InactiveProgressBar);
            m_User.ClicksOn(ConfigureSourcesPage.ReferenceInput(1));
            m_User.PressKey("Delete");

            Log("33.Click on the ‘All the language codes are correct’ checkbox in the language notice section");
            m_User.ClicksOn(ConfigureSourcesPage.LangCodesCorrectCheckbox);

            Log("34.Click on the ‘Save & sync’ button");
            m_User.ClicksOn(ConfigureSourcesPage.SaveButton);

            Log("35.Verify that the page redirects to Saving Draft Sources and synchronization completes successfully");
            m_User.WaitsFor(() => m_User.GetsTextOf(ConfigureSourcesPage.SavingSourcesText).Contains("Saving draft sources"));

            // It may do a sync with Source B so give it some extra time:
            m_User.WaitsForVisible(ConfigureSourcesPage.CloseButton, waitSeconds: 10 * 60);

            Log("36.Click the ‘Close’ button.");
            m_User.ClicksOn(ConfigureSourcesPage.CloseButton);

            Log("37.Click on the ‘Configure sources’ button");
            m_User.ClicksOn(DraftGenerationPage.ConfigureSourcesButton);

            Log("38.Verify that the page redirects to Configure Draft Sources");
            m_User.WaitsForUrl(ConfigureSourcesPage.UrlSuffix);
            m_User.WaitsFor(() => m_User.GetsTextOf(ConfigureSourcesPage.Title).Contains("Configure draft sources"));

            Log("39.Verify that the ‘DHH94’ should not appear in the first ‘Reference projects’ dropdown.");
            string projectName = m_User.GetsInputValueOf(ConfigureSourcesPage.ReferenceInput(1));
            Assert.That(projectName, Does.Not.Contain("DHH94"), "DHH94 does not appear in project list");

            Log("40.Verify that the ‘GlossSP’ should appear in the first ‘Reference projects’ dropdown.");
            m_User.WaitsFor(() => m_User.GetsInputValueOf(ConfigureSourcesPage.ReferenceInput(1)).Contains("GlossSP"));

            Log("41.Verify that the “Add another reference project” button should appear.");
            m_User.WaitsForVisible(ConfigureSourcesPage.AddAnotherRefButton);


            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK413_ClearingFirstReference has completed!");
        }


        /// <dokimiondate>6/19/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK414_ConfigureSourcesWithNoInternet()
        {
            // Was not in TestLodge
            Log("In DOK414_ConfigureSourcesWithNoInternet...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("Delete the drafting project we want to use so we start clean");
            m_Task.DeleteCurrentProject(Settings["DraftingProjectName"]);

            Log("     Setup Drafting Project...");
            m_Task.SetupDraftingProject(Settings["DraftingProjectName"], Settings["SourceProjectName"], "DHH94", "GlossSP", "DHH94");

            // If there is a progress bar, wait for it to go away before we go offline
            m_Task.WaitForProgressToFinish();

            Log("25.Disable the internet connection");
            m_Context.SetOfflineAsync(true).Wait();

            Log("26.Verify that the \"Save & Sync\" button is disabled and the following message is displayed: \"You are offline. Please connect to the internet to save and sync your draft sources.\"");
            m_User.WaitsFor(()=> false == m_User.AsksIsEnabled(ConfigureSourcesPage.SaveButton));
            string error = m_User.GetsTextOf(ConfigureSourcesPage.ErrorMessage);
            Assert.That(error, Contains.Substring("You are offline. Please connect to the internet to save and sync your draft sources"), "Right error message appears.");

            Log("27.Enable the internet connection.");
            m_Context.SetOfflineAsync(false).Wait();

            Log("28.Check the box that says \"All the language codes are correct.\"");
            m_User.ClicksOn(ConfigureSourcesPage.LangCodesCorrectCheckbox);

            Log("29.Click the \"Save & Sync\" button.");
            m_User.ClicksOn(ConfigureSourcesPage.SaveButton);

            Log("30.Verify that the page is redirected to \"Saving Draft Sources\" without any errors.");
            m_User.WaitsFor(() => m_User.GetsTextOf(ConfigureSourcesPage.SavingSourcesText).Contains("Saving draft sources"));

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK414_ConfigureSourcesWithNoInternet has completed!");
        }


        /// <dokimiondate>6/19/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK415_NoTrainingBooks()
        {
            // Was not in TestLodge
            Log("In DOK415_NoTrainingBooks...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("Delete the drafting project we want to use so we start clean");
            m_Task.DeleteCurrentProject(Settings["DraftingProjectName"]);

            Log("     Setup Drafting Project...");
            m_Task.SetupDraftingProject(Settings["DraftingProjectName"], Settings["SourceProjectName"], "DHH94", null, "DHH94");

            Log("23.Click on the ‘All the language codes are correct’ checkbox in the language notice section.");
            m_User.ClicksOn(ConfigureSourcesPage.LangCodesCorrectCheckbox);

            Log("24.Click on the ‘Save & sync’ button.");
            m_User.ClicksOn(ConfigureSourcesPage.SaveButton);

            Log("25.Verify that the page redirects to Saving Draft Sources and synchronization completes successfully.");
            m_User.WaitsFor(() => m_User.GetsTextOf(ConfigureSourcesPage.SavingSourcesText).Contains("Saving draft sources"));

            // It may do a sync with Source B so give it some extra time:
            m_User.WaitsForVisible(ConfigureSourcesPage.CloseButton, waitSeconds: 10 * 60);

            Log("26.Click the ‘Close’ button.");
            m_User.ClicksOn(ConfigureSourcesPage.CloseButton);

            Log("27.Verify that the page redirects to Generate Back Translation Drafts.");
            m_User.WaitsForUrl(DraftGenerationPage.UrlSuffix);

            Log("28.Click the Generate Draft button.");
            m_User.ClicksOn(DraftGenerationPage.GenerateDraftButton);
            m_User.WaitsForVisible(DraftGenerationPage.ReviewSetupTitle);

            Log("29.Verify that the page redirects to the Review Draft Setup page.");
            m_User.WaitsForVisible(DraftGenerationPage.ReviewSetupTitle);

            Log("30.Click the \"Next\" button in the Review Draft Setup section.");
            m_User.ClicksOn(DraftGenerationPage.ReviewNextButton);

            Log("31.Verify that the page redirects to the Select Books to Draft page.");
            m_User.WaitsForVisible(DraftGenerationPage.SelectDraftTitle);

            Log("32.Select the books(Genesis, Matthew, Ruth, and John) to draft.");
            SelectBook(DraftGenerationPage.SelectDraftBookButton("Matthew"));
            SelectBook(DraftGenerationPage.SelectDraftBookButton("Acts"));

            Log("33.Click the \"Next\" button.");
            m_User.ClicksOn(DraftGenerationPage.SelectDraftNextButton);

            Log("34.Verify that the page redirects to the Select Books to Train On page.");
            m_User.WaitsForVisible(DraftGenerationPage.SelectTrainingTitle);

            Log("35.Click the \"Next\" button on the Select Books to Train On page.");
            m_User.ClicksOn(DraftGenerationPage.SelectTrainingNextButton);

            Log("36.Verify that a red alert message is displayed: \"No books are available for training. Your project must have at least one translated book to use for training.\"");
            m_User.WaitsForVisible(DraftGenerationPage.ReferenceError);
            string error = m_User.GetsTextOf(DraftGenerationPage.ReferenceError);
            Assert.That(error, Contains.Substring("No books selected. Select training books to continue."), "Error message is correct.");


            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK415_NoTrainingBooks has completed!");
        }

        /// <dokimiondate>6/19/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK417_NoChanges()
        {
            // Was not in TestLodge
            Log("In DOK417_NoChanges...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("Delete the drafting project we want to use so we start clean");
            m_Task.DeleteCurrentProject(Settings["DraftingProjectName"]);

            Log("     Setup Drafting Project...");
            m_Task.SetupDraftingProject(Settings["DraftingProjectName"], Settings["SourceProjectName"], "DHH94", "GlossSP", "DHH94");

            Log("23.Click on the ‘All the language codes are correct’ checkbox in the language notice section");
            m_User.ClicksOn(ConfigureSourcesPage.LangCodesCorrectCheckbox);

            Log("24.Click on the ‘Save & sync’ button");
            m_User.ClicksOn(ConfigureSourcesPage.SaveButton);

            Log("25.Verify that the page redirects to Saving Draft Sources and synchronization completed successfully");
            m_User.WaitsFor(() => m_User.GetsTextOf(ConfigureSourcesPage.SavingSourcesText).Contains("Saving draft sources"));

            // It may do a sync with Source B so give it some extra time:
            m_User.WaitsForVisible(ConfigureSourcesPage.CloseButton, waitSeconds: 10 * 60);

            Log("26.Click the ‘Close’ button");
            m_User.ClicksOn(ConfigureSourcesPage.CloseButton);

            Log("27.Verify that the page redirects to Generate Back Translation Drafts");
            m_User.WaitsForUrl(DraftGenerationPage.UrlSuffix);

            Log("28.Click on the ‘Configure sources’ button");
            m_User.ClicksOn(DraftGenerationPage.ConfigureSourcesButton);
            m_User.WaitsForUrl(ConfigureSourcesPage.UrlSuffix);
            m_User.WaitsFor(() => m_User.GetsTextOf(ConfigureSourcesPage.Title).Contains("Configure draft sources"));

            Log("29.Click on the 'Cancel’ button without changing any sources");
            m_User.ClicksOn(ConfigureSourcesPage.CancelButton);

            Log("30.Verify that the ‘Are you sure you want to leave the page with unsaved changes?’ prompt does not appear");
            // Give prompt a chance to show up.
            Thread.Sleep(TimeSpan.FromSeconds(5));
            bool visible = m_User.AsksIsVisible(PageCommon.ErrorMessage);
            Assert.That(visible, Is.False, "Prompt should not appear");

            Log("31.Verify that the page redirects to Generate Back Translation Drafts");
            m_User.WaitsForUrl(DraftGenerationPage.UrlSuffix);

            Log("32.Click on the ‘Configure sources’ button");
            m_User.ClicksOn(DraftGenerationPage.ConfigureSourcesButton);

            Log("33.Verify that the page redirects to Configure Draft Sources");
            m_User.WaitsForUrl(ConfigureSourcesPage.UrlSuffix);
            m_User.WaitsFor(() => m_User.GetsTextOf(ConfigureSourcesPage.Title).Contains("Configure draft sources"));

            Log("34.Select the DBL resource ‘‘engEMTV’ as the source in the ‘Reference projects’ dropdown");
            m_User.ClicksOn(ConfigureSourcesPage.ReferenceInput(1));
            m_User.SetsTextOfTo(ConfigureSourcesPage.ReferenceInput(1), "Tgg");
            m_User.ClicksOn(ConfigureSourcesPage.ReferenceSelection("Tgg"), first: true);

            Log("35.Click on the cancel button");
            m_User.ClicksOn(ConfigureSourcesPage.CancelButton);

            Log("36.Verify that the ‘Are you sure you want to leave the page with unsaved changes?’ prompt appeared");
            m_User.WaitsForVisible(PageCommon.ErrorMessage);
            string errorMessage = m_User.GetsTextOf(PageCommon.ErrorMessage);
            Assert.That(errorMessage, Contains.Substring("Are you sure you want to leave the page with unsaved changes?"), "Prompt appears");

            Log("37.Click on ‘Leave and Discard changes’ button");
            m_User.ClicksOn(PageCommon.LeavePageButton);

            Log("38.Verify that the page redirects to Generate Back Translation Drafts");
            m_User.WaitsForUrl(DraftGenerationPage.UrlSuffix);

            Log("39.Click on the ‘Configure sources’ button");
            m_User.ClicksOn(DraftGenerationPage.ConfigureSourcesButton);

            Log("   Verify that the page redirects to Configure Draft Sources");
            m_User.WaitsForUrl(ConfigureSourcesPage.UrlSuffix);
            m_User.WaitsFor(() => m_User.GetsTextOf(ConfigureSourcesPage.Title).Contains("Configure draft sources"));

            Log("40.Verify that the changes are discarded.");
            Log("   Verify that the reference is what we initially set.");
            string reference = m_User.GetsInputValueOf(ConfigureSourcesPage.ReferenceInput(1));
            Assert.That(reference, Contains.Substring("DHH94"), "Reference is correct.");


            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK417_NoChanges has completed!");
        }


        /// <dokimiondate>6/25/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK420_OpenProjectInSourceList()
        {
            // Was not in TestLodge
            Log("In DOK420_OpenProjectInSourceList...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");


            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/  ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("   Delete the drafting project we want to use so we start clean");
            m_Task.DeleteCurrentProject(Settings["DraftingProjectName"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the project \"Project SIL\".");
            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select the DBL resources or any project as the Source project.");
            Log("10.Verify that the \"Community Checking\" checkbox is checked.");
            Log("11.Click on the “Connect” button");
            Log("12.Verify that the project is connected successfully.");
            m_Task.ConnectToProject(Settings["DraftingProjectName"], Settings["SourceProjectName"]);

            Log("13.Click the Generate draft.");
            Thread.Sleep(TimeSpan.FromSeconds(2));
            m_User.ClicksOn(PageCommon.TranslateGenerateDraft);

            Log("14.Verify that the page redirected to Generate back translation drafts.");
            m_User.WaitsForUrl(DraftGenerationPage.UrlSuffix);

            Log("   See if this project is set up for drafting:");
            Thread.Sleep(TimeSpan.FromSeconds(5));
            if (false == m_User.AsksIsVisible(DraftGenerationPage.ConfigureSourcesButton))
            {
                // Since we are not using a back-translation project, we need to enable drafting:
                SFTests.Log("   Verify that the \"Sign up for drafting\" button appeared");
                m_User.WaitsForVisible(DraftGenerationPage.SignUpForDraftingButton);

                SFTests.Log("   Click on the “Serval Administration” dropdown.");
                m_User.ClicksOn(DraftGenerationPage.ServalAdministrationToggle);

                SFTests.Log("   Verify that the “Pre - Translation Drafting Enabled” checkbox is not checked.");
                string checkboxClass = m_User.GetsAttributeOf(DraftGenerationPage.PreTranslationDraftingEnabledCheckbox, "class");
                Assert.That(checkboxClass.Contains("checkbox-checked"), Is.False);

                SFTests.Log("   Click the “Pre - Translation Drafting Enabled” checkbox so it is now checked.");
                m_User.ClicksOn(DraftGenerationPage.PreTranslationDraftingEnabledCheckbox);
                Thread.Sleep(TimeSpan.FromSeconds(2));
            }

            Log("15.Click Configure source.");
            m_User.ClicksOn(DraftGenerationPage.ConfigureSourcesButton);

            Log("16.Verify that the page redirected to Configure draft sources");
            m_User.WaitsForUrl(ConfigureSourcesPage.UrlSuffix);
            m_User.WaitsFor(() => m_User.GetsTextOf(ConfigureSourcesPage.Title).Contains("Configure draft sources"));

            Log("17.Type the current project name \"Sample French\" in the Reference section.");
            m_User.ClicksOn(ConfigureSourcesPage.ReferenceInput(1));
            m_User.SetsTextOfTo(ConfigureSourcesPage.ReferenceInput(1), Settings["DraftingProjectName"]);

            Log("18.Move the focus outside the “Primary reference project”.(Click outside list box)");
            m_User.PressKey("Tab");

            Log("19.Verify that the red alert message displayed with this message \"Please select a valid project or resource\"");
            m_User.WaitsForVisible(ConfigureSourcesPage.ErrorMessage);
            string errorMessage = m_User.GetsTextOf(ConfigureSourcesPage.ErrorMessage);
            Assert.That(errorMessage, Contains.Substring("Please select a valid project or resource"), "Error message is correct.");

            Log("   Remove the Reference input");
            m_User.ClicksOn(ConfigureSourcesPage.ReferenceInput(1));
            m_User.SetsTextOfTo(ConfigureSourcesPage.ReferenceInput(1), "");

            Log("   Wait for error to go away");
            m_User.WaitsForNotVisible(ConfigureSourcesPage.ErrorMessage);

            Log("20.Type the current project name \"Sample French\" in the Source section..");
            m_User.ClicksOn(ConfigureSourcesPage.SourceInput);
            m_User.SetsTextOfTo(ConfigureSourcesPage.SourceInput, Settings["DraftingProjectName"]);

            Log("21.Move the focus outside the “Primary reference project”.(Click outside list box)");
            m_User.PressKey("Tab");

            Log("22.Verify that the red alert message displayed with this message \"Please select a valid project or resource\"");
            m_User.WaitsForVisible(ConfigureSourcesPage.ErrorMessage);
            errorMessage = m_User.GetsTextOf(ConfigureSourcesPage.ErrorMessage);
            Assert.That(errorMessage, Contains.Substring("Please select a valid project or resource"), "Error message is correct.");

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK420_OpenProjectInSourceList has completed!");
        }


        /// <dokimiondate>6/25/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK422_PromptToSave()
        {
            // Was not in TestLodge
            Log("In DOK422_PromptToSave...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");

            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Login\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter the Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter the password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("Delete the drafting project we want to use so we start clean");
            m_Task.DeleteCurrentProject(Settings["DraftingProjectName"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click the \"Connect\" button on the \"Scriptureforge QA\" project.");
            Log("12.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Click on the \"Connect\" button.");
            Log("14.Verify that the project is connected successfully.");
            Log("15.Click on the Generate draft");
            Log("16.Verify that the user is navigated to “Generate back translation drafts” page");
            Log("17.Click on the ‘configure sources’ button");
            Log("18.Verify that the user is redirected to ‘Configure draft sources’ page");
            Log("19.Select the DBL resource ‘DHH94’ as the source in the ‘Reference’ dropdown.");
            Log("20.Select the DBL resource ‘DHH94’ as the source in the ‘Source’ dropdown.");
            m_Task.SetupDraftingProject(Settings["DraftingProjectName"], Settings["SourceProjectName"], "DHH94", null, "DHH94");

            Log("21.Click on the ‘All the language codes are correct’ checkbox in the language notice section");
            m_User.ClicksOn(ConfigureSourcesPage.LangCodesCorrectCheckbox);

            Log("22.Click on the ‘Save & sync’ button");
            m_User.ClicksOn(ConfigureSourcesPage.SaveButton);

            Log("23.Verify that the page redirects to Saving Draft Sources and synchronization completed successfully");
            m_User.WaitsFor(() => m_User.GetsTextOf(ConfigureSourcesPage.SavingSourcesText).Contains("Saving draft sources"));

            // It may do a sync with Source B so give it some extra time:
            m_User.WaitsForVisible(ConfigureSourcesPage.CloseButton, waitSeconds: 10 * 60);

            Log("24.Click the ‘Close’ button");
            m_User.ClicksOn(ConfigureSourcesPage.CloseButton);

            Log("25.Verify that the page redirects to Generate Back Translation Drafts");
            m_User.WaitsForUrl(DraftGenerationPage.UrlSuffix);

            Log("26.Click on the ‘configure sources’ button");
            m_User.ClicksOn(DraftGenerationPage.ConfigureSourcesButton);

            Log("27.Verify that the user is redirected to ‘Configure draft sources’ page");
            m_User.WaitsForUrl(ConfigureSourcesPage.UrlSuffix);
            m_User.WaitsFor(() => m_User.GetsTextOf(ConfigureSourcesPage.Title).Contains("Configure draft sources"));

            Log("28.Remove the source ‘DHH94’ from the ‘Reference’ dropdown");
            m_User.ClicksOn(ConfigureSourcesPage.ReferenceInput(1));
            m_User.SetsTextOfTo(ConfigureSourcesPage.ReferenceInput(1), "");
            // Need to type a Tab for message to show:
            m_User.PressKey("Tab");

            Log("29.Click on the Cancel button at the bottom of the page");
            m_User.ClicksOn(ConfigureSourcesPage.CancelButton);

            Log("30.Verify that the ‘Are you sure you want to leave the page with unsaved changes?’ dialog box appears with two buttons, ‘Stay on page’ and ‘Leave and discard changes’");
            m_User.WaitsForVisible(PageCommon.ErrorMessage);
            string errorMessage = m_User.GetsTextOf(PageCommon.ErrorMessage);
            Assert.That(errorMessage, Contains.Substring("Are you sure you want to leave the page with unsaved changes?"), "Prompt appears");

            Log("31.Click on the ‘Stay on page’ button");
            m_User.ClicksOn(PageCommon.StayOnPageButton);

            Log("32.Verify that the dialog box is closed and the user stays on the page");
            m_User.WaitsForNotVisible(PageCommon.ErrorMessage);

            Log("33.Click on the ‘Edit and Review’ or ‘Overview’ or other pages from the navigation menu on the left");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);

            Log("34.Verify that the ‘Are you sure you want to leave the page with unsaved changes?’ dialog box appears with two buttons ‘Stay on page’ and ‘Leave and discard changes’");
            m_User.WaitsForVisible(PageCommon.ErrorMessage);
            errorMessage = m_User.GetsTextOf(PageCommon.ErrorMessage);
            Assert.That(errorMessage, Contains.Substring("Are you sure you want to leave the page with unsaved changes?"), "Prompt appears");

            Log("35.Click on the ‘Stay on page’ button");
            m_User.ClicksOn(PageCommon.StayOnPageButton);

            Log("36.Verify that the dialog box is closed and the user stays on the page");
            m_User.WaitsForNotVisible(PageCommon.ErrorMessage);

            Log("37.Reload the page");
            m_User.RefreshesPage();

            Log("38.Verify that the dialog box does not appear and the changes made in the page are discarded");
            Thread.Sleep(TimeSpan.FromSeconds(5));
            bool visible = m_User.AsksIsVisible(PageCommon.ErrorMessage);
            Assert.That(visible, Is.False, "Dialog should not be visible");
            string reference = m_User.GetsInputValueOf(ConfigureSourcesPage.ReferenceInput(1));
            Assert.That(reference, Contains.Substring("DHH94"), "Reference is restored.");

            Log("39.Remove the source ‘DHH94’ from the ‘Source’ dropdown");
            m_User.ClicksOn(ConfigureSourcesPage.SourceInput);
            m_User.SetsTextOfTo(ConfigureSourcesPage.SourceInput, "");
            // Need to type a Tab for message to show:
            m_User.PressKey("Tab");

            Log("40.Click on the navigate back button in the browser");
            m_User.GoesBack();

            Log("41.Verify that the ‘Are you sure you want to leave the page with unsaved changes?’ dialog box appears with two buttons ‘Stay on page’ and ‘Leave and discard changes’");
            m_User.WaitsForVisible(PageCommon.ErrorMessage);
            errorMessage = m_User.GetsTextOf(PageCommon.ErrorMessage);
            Assert.That(errorMessage, Contains.Substring("Are you sure you want to leave the page with unsaved changes?"), "Prompt appears");

            Log("42.Click on the ‘Stay on page’ button");
            m_User.ClicksOn(PageCommon.StayOnPageButton);

            Log("43.Verify that the dialog box is closed and the user stays on the page");
            m_User.WaitsForNotVisible(PageCommon.ErrorMessage);

            Log("44.Click on the ‘Edit and Review’ from the navigation menu on the left");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);

            Log("45.Verify that the ‘Are you sure you want to leave the page with unsaved changes?’ dialog box appears with two buttons ‘Stay on page’ and ‘Leave and discard changes’");
            m_User.WaitsForVisible(PageCommon.ErrorMessage);
            errorMessage = m_User.GetsTextOf(PageCommon.ErrorMessage);
            Assert.That(errorMessage, Contains.Substring("Are you sure you want to leave the page with unsaved changes?"), "Prompt appears");

            Log("46.Click on the ‘Leave and discard changes’ button");
            m_User.ClicksOn(PageCommon.LeavePageButton);

            Log("47.Verify that the Dialog box is closed and user navigated to the ‘Edit and Review’ page");
            m_User.WaitsForNotVisible(PageCommon.ErrorMessage);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("48.Click on the Generate draft page");
            m_User.ClicksOn(PageCommon.TranslateGenerateDraft);

            Log("49.Verify that the user is navigated to “Generate back translation drafts” page");
            m_User.WaitsForUrl(DraftGenerationPage.UrlSuffix);

            Log("50.Click on the ‘configure sources’ button");
            m_User.ClicksOn(DraftGenerationPage.ConfigureSourcesButton);

            Log("51.Verify that the user is redirected to ‘Configure draft sources’ page");
            m_User.WaitsForUrl(ConfigureSourcesPage.UrlSuffix);
            m_User.WaitsFor(() => m_User.GetsTextOf(ConfigureSourcesPage.Title).Contains("Configure draft sources"));

            Log("52.Check the ‘All the language codes are correct’ checkbox at the bottom of the page(above ‘Save and sync’ button)");
            m_User.ClicksOn(ConfigureSourcesPage.LangCodesCorrectCheckbox);

            Log("53.Click on the ‘Save and Sync’ button");
            m_User.ClicksOn(ConfigureSourcesPage.SaveButton);

            Log("54.Verify that the page redirects to Saving Draft Sources and synchronization completed successfully");
            m_User.WaitsFor(() => m_User.GetsTextOf(ConfigureSourcesPage.SavingSourcesText).Contains("Saving draft sources"));

            // It may do a sync with Source B so give it some extra time:
            m_User.WaitsForVisible(ConfigureSourcesPage.CloseButton, waitSeconds: 10 * 60);

            Log("55.Click the ‘Close’ button");
            m_User.ClicksOn(ConfigureSourcesPage.CloseButton);

            Log("56.Verify that the page redirects to Generate Back Translation Drafts");
            m_User.WaitsForUrl(DraftGenerationPage.UrlSuffix);

            Log("     Delete the project.");
            m_Task.DeleteCurrentProject(Settings["DraftingProjectName"]);

            Log("DOK422_PromptToSave has completed!");
        }


        /// <dokimiondate>6/25/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK425_InsightStatusIndicator()
        {
            // Was not in TestLodge
            Log("In DOK425_InsightStatusIndicator...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click the \"Connect\" button for the \"Scriptureforge QA\" project.");
            Log("12.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("14.Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("15.Click on the \"Connect\" button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);


            Log("17.Click on the “Settings” page");
            m_User.ClicksOn(PageCommon.Settings);
            m_User.WaitsForUrl(SettingsPage.UrlSuffix);

            Log("18.Check the “Enable auto-corrections” and “Enable assessments” options in the “Insights” section");
            m_User.SetCheckedState(SettingsPage.AutoCorrectionsCheckBox, true);
            m_User.SetCheckedState(SettingsPage.AssessmentsCheckBox, true);

            Log("19.Click on the “Edit & review” page");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("20.Verify that the ‘insight status indicator’ appears on the top right corner of the target pane");
            m_User.WaitsForVisible(TranslatePage.InsightStatusIndicator);

            Log("21.Click on the Share button");
            m_User.ClicksOn(TranslatePage.ShareButton);

            Log("22.Verify that the Share dialog appeared");
            m_User.WaitsForVisible(ShareDialog.DialogTitle);
            // If I fly through these steps, sometimes the link can't be used by multiple people
            Thread.Sleep(TimeSpan.FromMilliseconds(500));

            Log("23.Select Change in the “Anyone with the link...” option and choose “Commenter”.");
            m_User.ClicksOn(ShareDialog.ChangeRoleButton);
            m_User.WaitsForVisible(ShareDialog.CommenterChoice);
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            m_User.ClicksOn(ShareDialog.CommenterChoice);

            Log("24.Select Change in the “Invitation will be shared...” option and choose “English UK”.");
            m_User.WaitsForVisible(ShareDialog.ChangeLanguageButton);
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            m_User.ClicksOn(ShareDialog.ChangeLanguageButton);

            m_User.WaitsForVisible(ShareDialog.EnglishUSChoice);
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            m_User.ClicksOn(ShareDialog.EnglishUSChoice);

            Log("25.Click on the Copy link button");
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            m_User.ClicksOn(ShareDialog.CopyLinkButton);

            Log("26.Verify that the snackbar message “Link copied to clipboard” is appeared");
            m_User.WaitsForVisible(PageCommon.SnackBar);
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            string text = m_User.GetsTextOf(PageCommon.SnackBar);
            Assert.That(text.Contains("Link copied to clipboard"));

            string? link = m_Page.EvaluateAsync<string>("navigator.clipboard.readText()").Result;
            Assert.That(string.IsNullOrEmpty(link), Is.False, "We got a valid link");

            SFTests.Log("   Click the Share dialog close button");
            m_User.ClicksOn(ShareDialog.CloseButton);

            SFTests.Log("   Wait for dialog to close");
            m_User.WaitsFor(() => false == m_User.AsksIsVisible(ShareDialog.DialogTitle));

            Log("Commenter");
            Log("27.Open the Firefox browser");
            IPlaywright playwright = Playwright.CreateAsync().Result;
            m_Browser2 = playwright.Chromium.LaunchAsync(BrowserOptions).Result;
            m_Context2 = m_Browser2.NewContextAsync(ContextOptions).Result;

            m_Page2 = m_Context2.NewPageAsync().Result;
            m_User2 = new User(m_Page2);
            m_Task2 = new Task(m_User2, m_Page2);

            Log("28.Paste the copied link and hit Enter");
            Log("29.Verify that the page landed on the “Join a project” page");
            Log("30.Type the name and Click join button");
            m_Task2.LogsInWithLink(Settings["CheckerName"], link, urlSuffix: TranslatePage.UrlSuffix);

            Log("31.Verify that the user is joined to  ‘Scriptureforge QA’  project’ successfully");
            m_User2.WaitsForVisible(PageCommon.ProjectName);
            m_User2.WaitsFor(() => m_User2.GetsTextOf(PageCommon.ProjectName) == Settings["ProjectName"]);

            Log("32.Click on the Edit and Review from navigation drawer");
            m_User2.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User2.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("33.Verify that the ‘insight status indicator’ is not available on the target pane for non - PT user.");
            // Give the indicator a chance to appear:
            Thread.Sleep(TimeSpan.FromSeconds(5));
            Assert.That(m_User2.AsksIsVisible(TranslatePage.InsightStatusIndicator), Is.False, "Indicator should not appear.");

            Log("Shut down second browser.");
            m_Page2.CloseAsync().Wait();
            m_Context2.CloseAsync().Wait();
            m_Browser2.CloseAsync().Wait();


            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK425_InsightStatusIndicator has completed!");
        }


        /// <dokimiondate>6/26/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK426_InsightPanel()
        {
            // Was not in TestLodge
            Log("In DOK426_InsightPanel...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click the \"Connect\" button for the \"Scriptureforge QA\" project.");
            Log("12.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("14.Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("15.Click on the \"Connect\" button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("17.Navigate to the Settings page.");
            m_User.ClicksOn(PageCommon.Settings);
            m_User.WaitsForUrl(SettingsPage.UrlSuffix);

            Log("18.In the Insights section, check the options “Enable auto-corrections” and “Enable assessments”.");
            m_User.SetCheckedState(SettingsPage.AutoCorrectionsCheckBox, true);
            m_User.SetCheckedState(SettingsPage.AssessmentsCheckBox, true);

            Log("19.Navigate to the Edit & Review page.");
            m_User.ClicksOn(PageCommon.TranslateEditAndReview);
            m_User.WaitsForUrl(TranslatePage.UrlSuffix);

            Log("20.Click on the book dropdown");
            m_User.ClicksOn(TranslatePage.BookSelector);

            Log("21.Select the book Genesis");
            m_User.ClicksOn(TranslatePage.SelectBook("Matthew"));
            // Chapter 9 has some issues to display
            m_User.ClicksOn(TranslatePage.ChapterSelector);
            m_User.ClicksOn(TranslatePage.SelectChapter(9));
            m_User.WaitsFor(() => m_User.GetsTextOf(TranslatePage.TargetChapterNumber) == "9");

            Log("22.Verify that the insight status indicator appears on the top-right corner of the target pane.");
            m_User.WaitsForVisible(TranslatePage.InsightStatusIndicator);

            Log("23.Click on the insight status indicator");
            m_User.ClicksOn(TranslatePage.InsightStatusIndicator);

            Log("24.Verify that the insight panel opens on the bottom of the target pane");
            m_User.WaitsForVisible(TranslatePage.InsightsPanel);

            Log("25.Verify that clickable tabs Chapter, Book, and Project appear on the insight panel.");
            m_User.WaitsForVisible(TranslatePage.InsightsChapterTab);
            m_User.WaitsForVisible(TranslatePage.InsightsBookTab);
            m_User.WaitsForVisible(TranslatePage.InsightsProjectTab);

            Log("26.Click the Visibility (eye icon) in the Insights tab.");
            m_User.WaitsForVisible(TranslatePage.VisibilityButton);
            m_User.ClicksOn(TranslatePage.VisibilityButton);

            Log("27.Verify that the options appear: Show (Notices, Warnings, Errors) and Order by (Severity, Appearance in text).");
            m_User.WaitsForVisible(TranslatePage.VisibilityNoticesOption);
            m_User.WaitsForVisible(TranslatePage.VisibilityWarningsOption);
            m_User.WaitsForVisible(TranslatePage.VisibilityErrorsOption);
            m_User.WaitsForVisible(TranslatePage.VisibilitySeverityOption);
            m_User.WaitsForVisible(TranslatePage.VisibilityAppearanceOption);

            Log("   Select all visibility options so the next check passes.");
            TranslatePage.SetVisibilityOption(m_User, "Notices", true);
            TranslatePage.SetVisibilityOption(m_User, "Warnings", true);
            TranslatePage.SetVisibilityOption(m_User, "Errors", true);

            Log("   Press Escape key to close the Insights panel.");
            m_User.PressKey("Escape");

            Log("28.Click on the Chapter tab in the Insights panel.");
            m_User.ClicksOn(TranslatePage.InsightsChapterTab);

            Log("29.Verify that all problems in the current chapter are shown.");
            // Give SF a chance to respond to the changes in Visibility
            Thread.Sleep(TimeSpan.FromSeconds(2));
            
            int problems = m_User.GetsCountOf(TranslatePage.ProblemTypes);
            Assert.That(problems, Is.EqualTo(2), "The correct number of problem types is shown.");

            Log("30.Click on the Book tab in the Insights panel.");
            m_User.ClicksOn(TranslatePage.InsightsBookTab);

            Log("31.Verify that all problems in the current book are shown.");
            problems = m_User.GetsCountOf(TranslatePage.ProblemTypes);
            Assert.That(problems, Is.EqualTo(3), "The correct number of problem types is shown.");

            Log("32.Click on the Project tab in the Insights panel.");
            m_User.ClicksOn(TranslatePage.InsightsProjectTab);

            Log("33.Verify that all problems in the current project are shown.");
            problems = m_User.GetsCountOf(TranslatePage.ProblemTypes);
            Assert.That(problems, Is.EqualTo(3), "The correct number of problem types is shown.");

            Log("   Go back to the Chapter tab in the Insights panel.");
            m_User.ClicksOn(TranslatePage.InsightsChapterTab);

            Log("34.Click on the  Visibility (eye icon) button.");
            m_User.ClicksOn(TranslatePage.VisibilityButton);

            Log("35.Select only Warnings and uncheck all other options in Show Options.");
            TranslatePage.SetVisibilityOption(m_User, "Notices", false);
            TranslatePage.SetVisibilityOption(m_User, "Warnings", true);
            TranslatePage.SetVisibilityOption(m_User, "Errors", false);

            Log("36.Verify that only warnings are displayed in the insight panel across all tabs (Chapter, Book, Project).");
            int warnings = m_User.GetsCountOf(TranslatePage.WarningGroup);
            Assert.That(warnings, Is.GreaterThan(0), "The correct number of warnings is shown.");

            int errors = m_User.GetsCountOf(TranslatePage.ErrorGroup);
            Assert.That(errors, Is.EqualTo(0), "The correct number of errors is shown.");

            Log("37.Select only Errors and uncheck all other options.");
            TranslatePage.SetVisibilityOption(m_User, "Notices", false);
            TranslatePage.SetVisibilityOption(m_User, "Warnings", false);
            TranslatePage.SetVisibilityOption(m_User, "Errors", true);

            Log("38.Verify that only errors are displayed in the insight panel across all tabs.");
            warnings = m_User.GetsCountOf(TranslatePage.WarningGroup);
            Assert.That(warnings, Is.EqualTo(0), "The correct number of warnings is shown.");

            errors = m_User.GetsCountOf(TranslatePage.ErrorGroup);
            Assert.That(errors, Is.GreaterThan(0), "The correct number of errors is shown.");

            Log("39.Select both Warnings and Errors, unchecking other options.");
            TranslatePage.SetVisibilityOption(m_User, "Notices", false);
            TranslatePage.SetVisibilityOption(m_User, "Warnings", true);
            TranslatePage.SetVisibilityOption(m_User, "Errors", true);

            Log("40.Verify that only warnings and errors are displayed in the insight panel across all tabs.");
            warnings = m_User.GetsCountOf(TranslatePage.WarningGroup);
            Assert.That(warnings, Is.GreaterThan(0), "The correct number of warnings is shown.");

            errors = m_User.GetsCountOf(TranslatePage.ErrorGroup);
            Assert.That(errors, Is.GreaterThan(0), "The correct number of errors is shown.");

            Log("41.In the Visibility  (eye icon)options, choose ordered by Severity.");
            TranslatePage.SetVisibilityOption(m_User, "Severity", true);

            Log("42.Verify that errors appear first, followed by warnings. ");
            // This project contains 1 error and 1 warning.
            string severity = m_User.GetsAttributeOf(TranslatePage.ProblemGroup(1), "class");
            Assert.That(severity, Contains.Substring("error"));
            severity = m_User.GetsAttributeOf(TranslatePage.ProblemGroup(2), "class");
            Assert.That(severity, Contains.Substring("warning"));

            Log("43.In the Visibility (eye icon)options , choose ordered by Appearance in text.");
            TranslatePage.SetVisibilityOption(m_User, "Appearance", true);

            Log("44.Verify that the text is arranged by book, based on verse number");
            // The warning is on an earlier verse than the error.
            severity = m_User.GetsAttributeOf(TranslatePage.ProblemGroup(1), "class");
            Assert.That(severity, Contains.Substring("warning"));
            severity = m_User.GetsAttributeOf(TranslatePage.ProblemGroup(2), "class");
            Assert.That(severity, Contains.Substring("error"));

            Log("45.Click on any warning shown in the insight panel.");
            TranslatePage.ExpandProblemType(m_User, 1, true);
            m_User.WaitsForVisible(TranslatePage.Problem(1));
            m_User.ClicksOn(TranslatePage.Problem(1));

            Log("46.Verify that the user is taken to the respective verse and the Quick Fix Warning dialog opens.");
            // The scripture text is "hidden" by the Quick Fix dialog, so I can't tell if the right verse shows up.
            m_User.WaitsForVisible(TranslatePage.QuickFixWarningDialog);

            Log("Close the quick fix dialog so we can get to the other stuff.");
            m_User.ClicksOn(TranslatePage.ProblemGroup(1));

            Log("47.Verify that the number of warnings and errors is displayed in the top-right corner of the target pane.");
            string warningCount = m_User.GetsTextOf(TranslatePage.InsightWarningCount);
            Assert.That(int.TryParse(warningCount, out warnings), Is.True, $"We can parse {warningCount} as an integer.");
            Assert.That(warnings, Is.GreaterThan(0), "The warnings are actually displayed");

            string errorCount = m_User.GetsTextOf(TranslatePage.InsightErrorCount);
            Assert.That(int.TryParse(errorCount, out errors), Is.True, $"We can parse {errorCount} as an integer.");
            Assert.That(errors, Is.GreaterThan(0), "The errors are actually displayed");

            Log("48.Click on the insight status indicator on the top-right corner of the target pane.");
            m_User.ClicksOn(TranslatePage.InsightStatusIndicator);

            Log("49.Verify that the insight panel closes.");
            m_User.WaitsForNotVisible(TranslatePage.InsightsPanel);

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK426_InsightPanel has completed!");
        }


        /// <dokimiondate>6/25/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK428_DeleteReference()
        {
            // Was not in TestLodge
            Log("In DOK428_DeleteReference...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("Delete the drafting project we want to use so we start clean");
            m_Task.DeleteCurrentProject(Settings["DraftingProjectName"]);

            Log("     Setup Drafting Project...");
            m_Task.SetupDraftingProject(Settings["DraftingProjectName"], Settings["SourceProjectName"], "DHH94", "GlossSP", "DHH94");

            Log("24.Check the checkbox labeled \"All the language codes are correct\".");
            m_User.ClicksOn(ConfigureSourcesPage.LangCodesCorrectCheckbox);

            Log("25.Click the \"Save & Sync\" button.");
            m_User.ClicksOn(ConfigureSourcesPage.SaveButton);

            Log("26.Verify that the page redirects to \"Saving draft sources\" and synchronization is successful.");
            m_User.WaitsFor(() => m_User.GetsTextOf(ConfigureSourcesPage.SavingSourcesText).Contains("Saving draft sources"));

            // It may do a sync with Source B so give it some extra time:
            m_User.WaitsForVisible(ConfigureSourcesPage.CloseButton, waitSeconds: 10 * 60);

            Log("27.Click the \"Close\" button.");
            m_User.ClicksOn(ConfigureSourcesPage.CloseButton);

            Log("28.Verify that the page redirects to \"Generate Back Translation Drafts\".");
            m_User.WaitsForUrl(DraftGenerationPage.UrlSuffix);

            Log("29.Click the Configure Sources button.");
            m_User.ClicksOn(DraftGenerationPage.ConfigureSourcesButton);

            Log("30.Verify that the page is redirected to the Configure Draft Sources page.");
            m_User.WaitsForUrl(ConfigureSourcesPage.UrlSuffix);
            m_User.WaitsFor(() => m_User.GetsTextOf(ConfigureSourcesPage.Title).Contains("Configure draft sources"));

            Log("31.In the Reference Project field, remove \"DHH94\" from the first field.");
            m_User.ClicksOn(ConfigureSourcesPage.ReferenceInput(1));
            m_User.SetsTextOfTo(ConfigureSourcesPage.ReferenceInput(1), "");
            // Need to type a Tab for message to show:
            m_User.PressKey("Tab");

            Log("32.Verify that the first Reference Project field is empty.");
            string reference = m_User.GetsInputValueOf(ConfigureSourcesPage.ReferenceInput(1));
            Assert.That(string.IsNullOrEmpty(reference), Is.True, "Reference input is clear");

            Log("33.In the second Reference Project field, type any character and click outside");
            m_User.ClicksOn(ConfigureSourcesPage.ReferenceInput(2));
            m_User.SetsTextOfTo(ConfigureSourcesPage.ReferenceInput(2), "X");
            // Need to type a Tab for message to show:
            m_User.PressKey("Tab");

            Log("34.Verify that the alert message displays: \"Please select a valid project or resource\".");
            m_User.WaitsForVisible(ConfigureSourcesPage.ErrorMessage);
            string errorMessage = m_User.GetsTextOf(ConfigureSourcesPage.ErrorMessage);
            Assert.That(errorMessage, Contains.Substring("Please select a valid project or resource"), "Message has correct contents");

            Log("35.Verify that the first Reference Project field still appears.");
            reference = m_User.GetsInputValueOf(ConfigureSourcesPage.ReferenceInput(1));
            Assert.That(string.IsNullOrEmpty(reference), Is.True, "Reference input is clear");
            reference = m_User.GetsInputValueOf(ConfigureSourcesPage.ReferenceInput(2));
            Assert.That(string.IsNullOrEmpty(reference), Is.False, "Reference input is not clear");

            Log("    Cancel changes on page");
            m_User.ClicksOn(ConfigureSourcesPage.CancelButton);
            m_User.WaitsForVisible(ConfigureSourcesPage.LeaveButton);
            m_User.ClicksOn(ConfigureSourcesPage.LeaveButton);

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK428_DeleteReference has completed!");
        }


        /// <dokimiondate>6/25/26</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK431_QuestionVerseRange()
        {
            // Was not in TestLodge
            Log("In DOK431_QuestionVerseRange...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");
            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/  ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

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
            m_User.WaitsForUrl(ManageQuestionsPage.UrlSuffix);

            Log("14.Click on the “Add Question” button.");
            // We need to wait some time or else the dialog doesn't know what books are in the project.
            Thread.Sleep(System.TimeSpan.FromMilliseconds(3000));
            m_User.ClicksOn(ManageQuestionsPage.AddQuestionButton);

            Log("15.Verify that the New Question dialog appeared");
            m_User.WaitsForVisible(AddQuestionDialog.StartReferenceInput);

            Log("16.Click on the dropdown in the Scripture reference");
            m_User.ClicksOn(AddQuestionDialog.StartReferenceDropdown);

            Log("17.Verify that the “Choose book” dialog box appeared");
            m_User.WaitsForVisible(AddQuestionDialog.ChooseBookTitle);

            Log("18.Select the Ruth book");
            m_User.ClicksOn(AddQuestionDialog.BookButton("Mark"));

            Log("19.Verify that the “Choose chapter” dialog box appeared");
            m_User.WaitsForVisible(AddQuestionDialog.ChooseChapterTitle);

            Log("20.Select the number 1");
            m_User.ClicksOn(AddQuestionDialog.ChapterButton(1));

            Log("21.Verify that the “Choose verse” dialog box appeared");
            m_User.WaitsForVisible(AddQuestionDialog.ChooseVerseTitle);

            Log("22.Select the number 2");
            m_User.ClicksOn(AddQuestionDialog.VerseButton(2));

            Log("23.Verify that the Scripture reference box updated with “RUT 1:2”");
            string reference = m_User.GetsInputValueOf(AddQuestionDialog.StartReferenceInput);
            Assert.That(reference, Is.EqualTo("MRK 1:2"), "Start reference is what we selected.");

            Log("24.Click on the dropdown in the End reference");
            m_User.ClicksOn(AddQuestionDialog.EndReferenceDropdown);

            Log("25.Verify that the “Choose end verse” dialog box appeared");
            m_User.WaitsForVisible(AddQuestionDialog.ChooseEndVerseTitle);

            Log("26.Select the number 6");
            m_User.ClicksOn(AddQuestionDialog.VerseButton(6));

            Log("27.Verify that the End reference box updated with “RUT 1:6”");
            reference = m_User.GetsInputValueOf(AddQuestionDialog.EndReferenceInput);
            Assert.That(reference, Is.EqualTo("MRK 1:6"), "End reference is what we selected.");

            Log("28.Add a text question by clicking on the Question text box");
            string question = "What should I ask?";
            m_User.SetsTextOfTo(AddQuestionDialog.QuestionText, question);

            Log("29.Click on the Save button");
            m_User.ClicksOn(AddQuestionDialog.SaveButton);
            m_User.WaitsFor(() => m_User.AsksIsVisible(AddQuestionDialog.QuestionText) == false);

            Log("30.Verify that the Ruth book name appeared in the Manage Questions page");
            m_User.WaitsForVisible(ManageQuestionsPage.BookIcon("Mark"));

            Log("31.Click on the Ruth book name");
            m_User.ClicksOn(ManageQuestionsPage.BookIcon("Mark"));

            Log("32.Verify that the book name appeared along with the chapter number(Eg: Ruth 1 )");
            m_User.WaitsForVisible(ManageQuestionsPage.ChapterIcon("Mark", 1));

            Log("33.Click on the book name with chapter number");
            m_User.ClicksOn(ManageQuestionsPage.ChapterIcon("Mark", 1));

            Log("34.Verify that the question, verse range appeared along with the edit icon");
            m_User.WaitsForVisible(ManageQuestionsPage.QuestionText("Mark", 1, 1));
            string text = m_User.GetsTextOf(ManageQuestionsPage.QuestionText("Mark", 1, 1));
            Assert.That(text, Contains.Substring(question), "Question text is correct.");

            Log("35.Verify that the selected Scripture and End reference appeared in the verse range(Eg: v2 - 6)");
            text = m_User.GetsTextOf(ManageQuestionsPage.QuestionVerse("Mark", 1, 1));
            Assert.That(text, Contains.Substring("v2-6"), "Verse range is correct.");

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK431_QuestionVerseRange has completed!");
        }


        /// <dokimiondate>6/1/25</dokimiondate>
        [Test]
        [Category("Daily")]
        public void DOK433_InvalidEmail()
        {
            // Was TestLodge TCxxx
            // Was not in TestLodge
            Log("In DOK433_InvalidEmail...");

            Log("Setup steps");
            Log("... many steps ...");
            Log("   Automation does none of the above; it uses an existing Paratext project.");


            Log("Action Steps:");
            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/  ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the project \"Project SIL\".");
            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select the DBL resources or any project as the Source project.");
            Log("10.Verify that the \"Community Checking\" checkbox is checked.");
            Log("11.Click on the “Connect” button");
            Log("12.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);

            Log("13.Navigate to the Users page.");
            m_User.ClicksOn(PageCommon.Users);
            m_User.WaitsForUrl(UsersPage.UrlSuffix);

            Log("14.Enter \"@test@test.com\" in the Email field under Invite People.");
            m_User.SetsTextOfTo(UsersPage.EmailInput, "@test@test.com");

            Log("15.Select \"Community Checker\" from the Role dropdown list.");
            m_User.ClicksOn(UsersPage.RoleSelector);
            m_User.ClicksOn(UsersPage.ChooseCommChecker);

            Log("16.Select \"English(US)\" from the Invitation Language dropdown list.");
            m_User.ClicksOn(UsersPage.InviteLanguage);
            m_User.ClicksOn(UsersPage.ChooseEnglish);

            Log("17.Click the Send button.");
            m_User.ClicksOn(UsersPage.SendButton);

            Log("18.Verify that the system displays a snackbar message: \"Not inviting: Invalid email address.\"");
            m_User.WaitsForVisible(PageCommon.SnackBar);
            Assert.That(m_User.GetsTextOf(PageCommon.SnackBar), Contains.Substring("Not inviting: Invalid email address"), 
                "Should display 'Not inviting'.");


            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOK433_InvalidEmail has completed!");
        }


        /// <dokimiondate>1/1/01</dokimiondate>
        [Test]
        [Category("Drafting")]
        public void UseCase_001()
        {
            Log("In UseCase_001...");

            string[] sourceAbooks = m_NewTestament.Concat(new string[] { "Genesis" }).ToArray();

            UseCase_nnn(new string[] { "Ayta Abellen for SF Testing", "Tagalog" },  // Projects to delete
                "Ayta Abellen for SF Testing", "Tagalog", null,                     // Target, source projects
                sourceAbooks,                                                       // Books in Source A
                m_NewTestament,                                                       // Books to train on
                "Genesis", "GEN"                                                    // Book to draft
                );

            Log("Cleanup Steps:");
            // Don't delete the projects so we can do post analysis.

            Log("UseCase_001 has completed!");
        }


        /// <dokimiondate>1/1/01</dokimiondate>
        [Test]
        [Category("Drafting")]
        public void UseCase_002()
        {
            Log("In UseCase_002...");

            string[] sourceAbooks = m_NewTestament.Concat(new string[] { "Genesis" }).ToArray();

            UseCase_nnn(new string[] { "Use Case 2 Target C", "Use Case 2 Source A", "Use Case 2 Source B" },// Projects to delete
                "Use Case 2 Target C", "Use Case 2 Source A", "UC2SB",                                      // Target, source projects
                sourceAbooks,                                                                               // Books in Source A
                m_NewTestament,                                                                               // Books to train on
                "Genesis", "GEN"                                                                            // Book to draft
                );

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

            string[] sourceAbooks = m_NewTestament.Concat(new string[] { "Genesis", "Psalms" }).ToArray();
            string[] trainingBooks = m_NewTestament.Concat(new string[] { "Genesis" }).ToArray();

            UseCase_nnn(new string[] { "Use Case 3 Target C", "Use Case 3 Source A", "Use Case 3 Source B" },// Projects to delete
                "Use Case 3 Target C", "Use Case 3 Source A", "Use Case 3 Source B",                        // Target, source projects
                sourceAbooks,                                                                               // Books in Source A
                trainingBooks,                                                                              // Books to train on
                "Psalms", "PSA"                                                                             // Book to draft
                );

            Log("Cleanup Steps:");
            // Don't delete the projects so we can do post analysis.

            Log("UseCase_003 has completed!");
        }

        public void SelectBook(string locator, bool desiredState = true)
        {
            string selectedState = m_User.GetsAttributeOf(locator+"//ancestor::button", "aria-selected");
            if (selectedState == "false")
            {
                if (desiredState)
                {
                    m_User.ClicksOn(locator);
                }
            }
            else // Current state is "true"
            {
                if (false == desiredState)
                {
                    m_User.ClicksOn(locator);
                }
            }
        }

        public void UseCase_nnn(string[] projectsToDelete,
            string targetName, string sourceAName, string? sourceBName,
            string[] booksInSourceA,
            string[] booksToTrainOn,
            string bookToDraft,
            string draftAbbreviation)
        {
            Log("Setup Steps:");
            Log("... many steps ...");
            Log("We will use a pre-configured Paratext project that is already on the Paratext server:");

            Log("Action Steps:");
            Log("1.Launch the Chrome browser.");
            Log("2.Navigate to the https://qa.scriptureforge.org/");
            Log("3.Click the Login button on the “landing” page.");
            Log("4.Click the “Log In With Paratext” button.");
            Log("5.Enter the project admin credentials.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login");
            m_User.WaitsFor(() => m_User.CurrentUrl.EndsWith(ProjectsPage.UrlSuffix));

            Log("7.Delete our projects so we start clean");
            foreach (string project in projectsToDelete)
            {
                Log($"Deleting project {project}");
                m_Task.DeleteCurrentProject(targetName);
            }

            Log("7.Click on the connect button on the target project");
            //Wait for "Connect" button to show
            m_User.WaitsForVisible(ProjectsPage.ConnectOtherProjectButtonByName(targetName), waitSeconds: 300);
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
            // Not a checkbox?
            //m_User.SetCheckedState(ConnectProjectPage.CommunityCheckingCheckbox, true);

            Log("13.Click on the Connect button");
            m_User.ClicksOn(ConnectProjectPage.ConnectProjectButton);

            Log("14.Verify that the page redirected to the “Use Case 3 Target C” project page");
            // It will do a sync on the two projects, so give it time:
            LocatorTextContentOptions textOptions = new() { Timeout = 10 * 60 * 1000 }; // 10 minutes in milliseconds
            m_User.WaitsFor(() => m_User.GetsTextOf(PageCommon.ProjectName, null, textOptions).Contains(targetName));
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("15.Navigate to the Generate draft page");
            m_User.ClicksOn(PageCommon.TranslateGenerateDraft);
            m_User.WaitsForUrl(DraftGenerationPage.UrlSuffix);

            Log("16.Verify that the \"Sign up for drafting\" button appeared");
            m_User.WaitsForVisible(DraftGenerationPage.SignUpForDraftingButton);

            Log("17.Click on the “Serval Administration” dropdown.");
            m_User.ClicksOn(DraftGenerationPage.ServalAdministrationToggle);

            Log("18.Verify that the “Pre - Translation Drafting Enabled” checkbox is not checked.");
            checkboxClass = m_User.GetsAttributeOf(DraftGenerationPage.PreTranslationDraftingEnabledCheckbox, "class");
            Assert.That(checkboxClass.Contains("checkbox-checked"), Is.False);

            Log("19.Click the “Pre - Translation Drafting Enabled” checkbox so it is now checked.");
            m_User.ClicksOn(DraftGenerationPage.PreTranslationDraftingEnabledCheckbox);
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("20.Set Serval Configuration if provided");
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
                Log("20a.Set Serval Configuration");
                m_User.SetsTextOfTo(SettingsPage.ServalConfiguration, servalConfig);
                m_User.ClicksOn(DraftGenerationPage.SaveServalConfigButton);
            }

            Log("21.Click on the Configure Sources button");
            m_User.ClicksOn(DraftGenerationPage.ConfigureSourcesButton);

            Log("22.Wait for the Configure Sources page");
            m_User.WaitsForUrl(ConfigureSourcesPage.UrlSuffix);
            m_User.WaitsFor(() => m_User.GetsTextOf(ConfigureSourcesPage.Title).Contains("Configure draft sources"));

            Log("23.Open Reference section");
            m_User.ClicksOn(ConfigureSourcesPage.ReferenceSection);

            Log("24.Select reference project");
            m_User.ClicksOn(ConfigureSourcesPage.ReferenceInput(1));
            m_User.SetsTextOfTo(ConfigureSourcesPage.ReferenceInput(1), sourceAName);
            m_User.ClicksOn(ConfigureSourcesPage.ChooseProject(sourceAName), first: true);

            Log("25.Select second reference project");
            if (sourceBName != null)
            {
                m_User.ClicksOn(ConfigureSourcesPage.AddAnotherRefButton);
                m_User.ClicksOn(ConfigureSourcesPage.ReferenceInput(2));
                m_User.SetsTextOfTo(ConfigureSourcesPage.ReferenceInput(2), sourceBName);
                m_User.ClicksOn(ConfigureSourcesPage.ChooseProject(sourceBName), first: true);
            }

            //Log("26.Open Draft Source section");
            //m_User.ClicksOn(ConfigureSourcesPage.SourceSection);

            Log("27.Select draft source project");
            m_User.ClicksOn(ConfigureSourcesPage.SourceInput);
            m_User.SetsTextOfTo(ConfigureSourcesPage.SourceInput, sourceAName);
            m_User.ClicksOn(ConfigureSourcesPage.ChooseProject(sourceAName), first: true);

            Log("28.Click on 'All language codes are correct' checkbox");
            m_User.ClicksOn(ConfigureSourcesPage.LangCodesCorrectCheckbox);

            Log("29.Click 'Save and sync' button");
            m_User.ClicksOn(ConfigureSourcesPage.SaveButton);

            Log("30.Wait for the 'Close' button to appear");
            // It may do a sync with Source B so give it some extra time:
            m_User.WaitsForVisible(ConfigureSourcesPage.CloseButton, waitSeconds: 10 * 60);

            Log("31.Click on the 'Close' button");
            m_User.ClicksOn(ConfigureSourcesPage.CloseButton);

            Log("32.Wait to return to main page");
            m_User.WaitsFor(() => m_User.GetsTextOf(DraftGenerationPage.Title).Contains("Generate translation drafts"));

            Log("33.Wait for the 'Generate Draft' button to reappear");
            m_User.WaitsForVisible(DraftGenerationPage.GenerateDraftButton);
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("34.Click the 'Generate Draft' button");
            m_User.ClicksOn(DraftGenerationPage.GenerateDraftButton);

            Log("35.Wait for the Review page");
            m_User.WaitsForVisible(DraftGenerationPage.ReviewSetupTitle);
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("36.Click the 'Next' button");
            m_User.ClicksOn(DraftGenerationPage.ReviewNextButton);

            Log("37.Wait for the 'Select books to draft' page");
            m_User.WaitsForVisible(DraftGenerationPage.SelectDraftTitle);
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("38.Verify that “Back” and “Next” buttons are appeared");
            m_User.WaitsForVisible(DraftGenerationPage.SelectDraftBackButton);
            m_User.WaitsForVisible(DraftGenerationPage.SelectDraftNextButton);

            Log("39.Verify that all books in the Source project appeared");
            foreach (string book in booksInSourceA)
            {
                m_User.WaitsForVisible(DraftGenerationPage.SelectDraftBookButton(book));
            }

            Log("40.Select the book from drafting section to translate");
            SelectBook(DraftGenerationPage.SelectDraftBookButton(bookToDraft));

            Log("41.Click on the “Next” button");
            m_User.ClicksOn(DraftGenerationPage.SelectDraftNextButton);

            Log("42.Verify that the page redirected to the training page");
            m_User.WaitsForVisible(DraftGenerationPage.SelectTrainingTitle);
            Thread.Sleep(TimeSpan.FromSeconds(2));

            Log("43.Verify that all books to train on appear");
            foreach (string book in booksToTrainOn)
            {
                m_User.WaitsForVisible(DraftGenerationPage.SelectTrainingBookButton(book));
            }

            Log("44.Book to draft should not appear in the training list");
            Assert.That(m_User.AsksIsVisible(DraftGenerationPage.SelectTrainingBookButton(bookToDraft)), Is.False, $"{bookToDraft} should not be visible");

            Log("45.Select books for training");
            foreach (string book in booksToTrainOn)
            {
                SelectBook(DraftGenerationPage.SelectTrainingBookButton(book));
            }

            Log("46.Click on the “Next” button");
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.ClicksOn(DraftGenerationPage.SelectTrainingNextButton);

            Log("47.Verify that the page redirected to the summary page");
            m_User.WaitsForVisible(DraftGenerationPage.SummaryTitle);
            Thread.Sleep(TimeSpan.FromSeconds(1));

            Log("48.Click on the “Generate draft” button");
            m_User.ClicksOn(DraftGenerationPage.GenerateDraftButton);

            Log("49.Verify that the progress dialog with a Cancel button appears");
            m_User.WaitsForVisible(DraftGenerationPage.ProgressDialog);
            m_User.WaitsForVisible(DraftGenerationPage.CancelButton);

            Log("50.Wait until the draft completed");
            m_User.WaitsForVisible(DraftGenerationPage.DraftReady, waitSeconds: (24 * 60 * 60));
            m_User.WaitsFor(() => m_User.GetsTextOf(DraftGenerationPage.DraftReady).Contains("draft is ready"));

            Log("51.Determine if Error notice is visible");
            if (m_User.AsksIsVisible(DraftGenerationPage.ErrorNotice))
            {
                Log("51a.Clear Error notice");
                m_User.ClicksOn(DraftGenerationPage.CloseButton);
            }

            Log("52.Select formatting options");
            m_User.ClicksOn(DraftGenerationPage.FormattingOptionsButton);

            Log("53.Save Formatting Options");
            m_User.ClicksOn(DraftGenerationPage.SaveOptionsButton);

            Log("54.Verify that the draft is generated Successfully for PSA book");
            m_User.WaitsForVisible(DraftGenerationPage.PreviewDraftForBook(bookToDraft));
            m_User.ClicksOn(DraftGenerationPage.PreviewDraftForBook(bookToDraft));
            m_User.WaitsForUrl($"/translate/{draftAbbreviation}/1?draft-active=true");

        }

        // These are placeholders for tests I cannot or will not do for various reasons.
        // They have dates so I can determine if the test case in Dokimion has changed so I can check 
        // if the change allows me to automate the test.

        /// <dokimiondate>8/15/25</dokimiondate>
        public void DOK001_DummyTestcase() { }

        /// <dokimiondate>8/13/25</dokimiondate>
        public void DOK002_DummyTestcase() { }

        /// <dokimiondate>8/15/25</dokimiondate>
        public void DOK004_DummyTestcase() { }

        /// <dokimiondate>3/4/26</dokimiondate>
        public void DOK005_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK007_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK008_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK009_DummyTestcase() { }

        /// <dokimiondate>1/16/26</dokimiondate>
        public void DOK010_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK011_DummyTestcase() { }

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

        /// <dokimiondate>12/12/25</dokimiondate>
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

        // This has been deprecated.
        /// <dokimiondate>3/4/26</dokimiondate>
        public void DOK036_DummyTestcase() { }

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

        // This has been deprecated.
        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK044_DummyTestcase() { }
        
        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK046_DummyTestcase() { }

        /// <dokimiondate>12/1/24</dokimiondate>
        public void DOK047_DummyTestcase() { }

        /// <dokimiondate>7/25/25</dokimiondate>
        public void DOK050_DummyTestcase() { }

        /// <dokimiondate>8/3/25</dokimiondate>
        public void DOK051_DummyTestcase() { }

        /// <dokimiondate>12/1/24</dokimiondate>
        public void DOK053_DummyTestcase() { }

        /// <dokimiondate>8/3/25</dokimiondate>
        public void DOK054_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>3/4/26</dokimiondate>
        public void DOK055_DummyTestcase() { }

        /// <dokimiondate>12/1/24</dokimiondate>
        public void DOK056_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>3/4/26</dokimiondate>
        public void DOK057_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/3/25</dokimiondate>
        public void DOK058_DummyTestcase() { }

        /// <dokimiondate>8/3/25</dokimiondate>
        public void DOK059_DummyTestcase() { }

        /// <dokimiondate>8/3/25</dokimiondate>
        public void DOK061_DummyTestcase() { }

        /// <dokimiondate>12/1/24</dokimiondate>
        public void DOK062_DummyTestcase() { }

        /// <dokimiondate>12/1/24</dokimiondate>
        public void DOK063_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>12/12/25</dokimiondate>
        public void DOK064_DummyTestcase() { }

        /// <dokimiondate>8/3/25</dokimiondate>
        public void DOK067_DummyTestcase() { }

        /// <dokimiondate>1/16/26</dokimiondate>
        public void DOK068_DummyTestcase() { }

        /// <dokimiondate>1/16/26</dokimiondate>
        public void DOK069_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>12/12/25</dokimiondate>
        public void DOK070_DummyTestcase() { }

        /// <dokimiondate>8/3/25</dokimiondate>
        public void DOK071_SFNotes() { }

        /// <dokimiondate>8/3/25</dokimiondate>
        public void DOK072_SFNotes() { }

        /// <dokimiondate>8/3/25</dokimiondate>
        public void DOK073_SFNotes() { }

        /// <dokimiondate>8/3/25</dokimiondate>
        public void DOK074_SFNotes() { }

        // This has been deprecated.
        /// <dokimiondate>8/3/25</dokimiondate>
        public void DOK076_DummyTestcase() { }

        /// <dokimiondate>8/3/25</dokimiondate>
        public void DOK078_DummyTestcase() { }

        /// <dokimiondate>8/3/25</dokimiondate>
        public void DOK079_DummyTestcase() { }

        /// <dokimiondate>8/3/25</dokimiondate>
        public void DOK080_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>12/1/24</dokimiondate>
        public void DOK081_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/15/25</dokimiondate>
        public void DOK082_DummyTestcase() { }

        /// <dokimiondate>8/15/25</dokimiondate>
        public void DOK083_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK084_DummyTestcase() { }

        /// <dokimiondate>8/15/25</dokimiondate>
        public void DOK085_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>3/4/26</dokimiondate>
        public void DOK087_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK089_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/15/25</dokimiondate>
        public void DOK090_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>4/25/25</dokimiondate>
        public void DOK091_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/15/25</dokimiondate>
        public void DOK092_DummyTestcase() { }

        /// <dokimiondate>5/15/26</dokimiondate>
        public void DOK093_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/22/25</dokimiondate>
        public void DOK094_DummyTestcase() { }

        /// <dokimiondate>8/15/25</dokimiondate>
        public void DOK095_DummyTestcase() { }

        /// <dokimiondate>8/15/25</dokimiondate>
        public void DOK096_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK098_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/15/25</dokimiondate>
        public void DOK099_DummyTestcase() { }

        /// <dokimiondate>5/15/26</dokimiondate>
        public void DOK100_DummyTestcase() { }

        /// <dokimiondate>5/15/26</dokimiondate>
        public void DOK101_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/15/25</dokimiondate>
        public void DOK102_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/15/25</dokimiondate>
        public void DOK103_DummyTestcase() { }

        /// <dokimiondate>5/15/26</dokimiondate>
        public void DOK104_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/15/25</dokimiondate>
        public void DOK105_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/15/25</dokimiondate>
        public void DOK108_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/15/25</dokimiondate>
        public void DOK110_DummyTestcase() { }

        /// <dokimiondate>1/16/26</dokimiondate>
        public void DOK111_DummyTestcase() { }

        /// <dokimiondate>5/15/26</dokimiondate>
        public void DOK112_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>12/12/25</dokimiondate>
        public void DOK113_DummyTestcase() { }

        /// <dokimiondate>8/22/25</dokimiondate>
        public void DOK114_DummyTestcase() { }

        /// <dokimiondate>1/2/26</dokimiondate>
        public void DOK118_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/22/25</dokimiondate>
        public void DOK120_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/3/25</dokimiondate>
        public void DOK122_DummyTestcase() { }

        /// <dokimiondate>8/22/25</dokimiondate>
        public void DOK123_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK124_DummyTestcase() { }

        /// <dokimiondate>8/22/25</dokimiondate>
        public void DOK126_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/22/25</dokimiondate>
        public void DOK127_DummyTestcase() { }

        /// <dokimiondate>8/22/25</dokimiondate>
        public void DOK129_DummyTestcase() { }

        /// <dokimiondate>8/22/25</dokimiondate>
        public void DOK131_DummyTestcase() { }

        /// <dokimiondate>8/22/25</dokimiondate>
        public void DOK132_DummyTestcase() { }

        /// <dokimiondate>6/19/26</dokimiondate>
        public void DOK133_DummyTestcase() { }

        /// <dokimiondate>5/15/26</dokimiondate>
        public void DOK134_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/3/25</dokimiondate>
        public void DOK135_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/22/25</dokimiondate>
        public void DOK136_DummyTestcase() { }

        /// <dokimiondate>5/15/26</dokimiondate>
        public void DOK137_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/22/25</dokimiondate>
        public void DOK139_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK140_DummyTestcase() { }

        /// <dokimiondate>8/29/25</dokimiondate>
        public void DOK141_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/29/25</dokimiondate>
        public void DOK143_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK144_DummyTestcase() { }

        /// <dokimiondate>8/29/25</dokimiondate>
        public void DOK146_DummyTestcase() { }

        /// <dokimiondate>8/29/25</dokimiondate>
        public void DOK147_DummyTestcase() { }

        /// <dokimiondate>8/29/25</dokimiondate>
        public void DOK148_DummyTestcase() { }

        /// <dokimiondate>8/29/25</dokimiondate>
        public void DOK149_DummyTestcase() { }

        /// <dokimiondate>8/29/25</dokimiondate>
        public void DOK150_DummyTestcase() { }

        /// <dokimiondate>8/29/25</dokimiondate>
        public void DOK151_DummyTestcase() { }

        /// <dokimiondate>8/29/25</dokimiondate>
        public void DOK152_DummyTestcase() { }

        /// <dokimiondate>8/29/25</dokimiondate>
        public void DOK153_DummyTestcase() { }

        /// <dokimiondate>8/29/25</dokimiondate>
        public void DOK154_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK155_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK156_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK157_DummyTestcase() { }

        /// <dokimiondate>8/29/25</dokimiondate>
        public void DOK158_DummyTestcase() { }

        /// <dokimiondate>1/9/26</dokimiondate>
        public void DOK159_DummyTestcase() { }

        /// <dokimiondate>1/9/26</dokimiondate>
        public void DOK160_DummyTestcase() { }

        /// <dokimiondate>8/29/25</dokimiondate>
        public void DOK162_DeleteCommentUnderAnswer() { }

        /// <dokimiondate>8/29/25</dokimiondate>
        public void DOK163_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>3/4/26</dokimiondate>
        public void DOK164_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/29/25</dokimiondate>
        public void DOK165_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/29/25</dokimiondate>
        public void DOK166_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/29/25</dokimiondate>
        public void DOK167_DummyTestcase() { }

        /// <dokimiondate>8/29/25</dokimiondate>
        public void DOK168_DummyTestcase() { }

        /// <dokimiondate>8/29/25</dokimiondate>
        public void DOK169_DummyTestcase() { }

        /// <dokimiondate>8/29/25</dokimiondate>
        public void DOK170_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK171_DummyTestcase() { }

        /// <dokimiondate>9/12/25</dokimiondate>
        public void DOK173_DummyTestcase() { }

        /// <dokimiondate>9/12/25</dokimiondate>
        public void DOK175_DummyTestcase() { }

        /// <dokimiondate>9/15/25</dokimiondate>
        public void DOK176_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK177_DummyTestcase() { }

        /// <dokimiondate>9/12/25</dokimiondate>
        public void DOK181_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>9/12/25</dokimiondate>
        public void DOK182_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>9/12/25</dokimiondate>
        public void DOK183_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>9/12/25</dokimiondate>
        public void DOK184_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK186_DummyTestcase() { }

        /// <dokimiondate>9/12/25</dokimiondate>
        public void DOK188_DummyTestcase() { }

        /// <dokimiondate>9/12/25</dokimiondate>
        public void DOK189_DummyTestcase() { }

        /// <dokimiondate>8/29/25</dokimiondate>
        public void DOK191_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK192_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK193_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>12/12/25</dokimiondate>
        public void DOK195_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>12/12/25</dokimiondate>
        public void DOK196_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>1/2/26</dokimiondate>
        public void DOK198_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK199_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>12/12/25</dokimiondate>
        public void DOK200_DummyTestcase() { }

        /// <dokimiondate>5/15/26</dokimiondate>
        public void DOK203_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>12/12/25</dokimiondate>
        public void DOK204_DummyTestcase() { }

        /// <dokimiondate>1/23/26</dokimiondate>
        public void DOK205_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK207_DummyTestcase() { }

        /// <dokimiondate>12/12/25</dokimiondate>
        public void DOK209_DummyTestcase() { }

        /// <dokimiondate>12/12/25</dokimiondate>
        public void DOK212_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK217_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>3/4/26</dokimiondate>
        public void DOK219_DummyTestcase() { }

        /// <dokimiondate>9/12/25</dokimiondate>
        public void DOK220_DummyTestcase() { }

        /// <dokimiondate>9/12/25</dokimiondate>
        public void DOK221_DummyTestcase() { }

        /// <dokimiondate>1/23/26</dokimiondate>
        public void DOK222_DummyTestcase() { }

        /// <dokimiondate>9/12/25</dokimiondate>
        public void DOK223_DummyTestcase() { }

        /// <dokimiondate>9/12/25</dokimiondate>
        public void DOK224_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK225_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK227_DummyTestcase() { }

        /// <dokimiondate>9/12/25</dokimiondate>
        public void DOK228_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>11/14/25</dokimiondate>
        public void DOK229_FilterUsers() { }

        /// <dokimiondate>1/23/26</dokimiondate>
        public void DOK235_DummyTestcase() { }

        /// <dokimiondate>1/23/26</dokimiondate>
        public void DOK237_DummyTestcase() { }

        /// <dokimiondate>1/23/26</dokimiondate>
        public void DOK238_DummyTestcase() { }

        /// <dokimiondate>1/23/26</dokimiondate>
        public void DOK239_DummyTestcase() { }

        /// <dokimiondate>2/1/26</dokimiondate>
        public void DOK240_DummyTestcase() { }

        /// <dokimiondate>2/1/26</dokimiondate>
        public void DOK241_DummyTestcase() { }

        /// <dokimiondate>2/1/26</dokimiondate>
        public void DOK242_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/22/25</dokimiondate>
        public void DOK243_DummyTestcase() { }

        /// <dokimiondate>2/1/26</dokimiondate>
        public void DOK244_DummyTestcase() { }

        /// <dokimiondate>1/2/26</dokimiondate>
        public void DOK245_DummyTestcase() { }

        /// <dokimiondate>2/1/26</dokimiondate>
        public void DOK247_DummyTestcase() { }

        /// <dokimiondate>2/1/26</dokimiondate>
        public void DOK249_DummyTestcase() { }

        /// <dokimiondate>2/1/26</dokimiondate>
        public void DOK250_DummyTestcase() { }

        /// <dokimiondate>2/1/26</dokimiondate>
        public void DOK251_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK252_DummyTestcase() { }

        /// <dokimiondate>9/12/25</dokimiondate>
        public void DOK254_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK255_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK256_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK258_DummyTestcase() { }

        /// <dokimiondate>1/9/26</dokimiondate>
        public void DOK259_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK260_DummyTestcase() { }

        /// <dokimiondate>1/9/26</dokimiondate>
        public void DOK261_DummyTestcase() { }

        /// <dokimiondate>1/9/26</dokimiondate>
        public void DOK262_DummyTestcase() { }

        /// <dokimiondate>1/9/26</dokimiondate>
        public void DOK263_DummyTestcase() { }

        /// <dokimiondate>2/7/25</dokimiondate>
        public void DOK264_DummyTestcase() { }

        /// <dokimiondate>2/7/25</dokimiondate>
        public void DOK265_DummyTestcase() { }

        /// <dokimiondate>2/7/25</dokimiondate>
        public void DOK266_DummyTestcase() { }

        /// <dokimiondate>2/7/25</dokimiondate>
        public void DOK267_DummyTestcase() { }

        /// <dokimiondate>2/7/25</dokimiondate>
        public void DOK268_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>6/26/26</dokimiondate>
        public void DOK269_DummyTestcase() { }

        /// <dokimiondate>2/7/25</dokimiondate>
        public void DOK270_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK271_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK272_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK273_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK274_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK275_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK276_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK277_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK278_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK279_DummyTestcase() { }

        /// <dokimiondate>4/8/25</dokimiondate>
        public void DOK280_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK281_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK282_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK283_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK284_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK285_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK286_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK287_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK290_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK291_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK292_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK293_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK294_DummyTestcase() { }

        /// <dokimiondate>9/12/25</dokimiondate>
        public void DOK295_DummyTestcase() { }

        /// <dokimiondate>9/12/25</dokimiondate>
        public void DOK297_DummyTestcase() { }

        /// <dokimiondate>9/12/25</dokimiondate>
        public void DOK298_DummyTestcase() { }

        /// <dokimiondate>5/7/25</dokimiondate>
        public void DOK299_DummyTestcase() { }

        /// <dokimiondate>8/22/25</dokimiondate>
        public void DOK300_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK301_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK302_DummyTestcase() { }

        /// <dokimiondate>8/22/25</dokimiondate>
        public void DOK303_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK305_DummyTestcase() { }

        /// <dokimiondate>1/9/26</dokimiondate>
        public void DOK306_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK307_DummyTestcase() { }

        /// <dokimiondate>1/9/26</dokimiondate>
        public void DOK308_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK310_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK311_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK312_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK313_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK314_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/23/24</dokimiondate>
        public void DOK315_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/23/24</dokimiondate>
        public void DOK316_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/23/24</dokimiondate>
        public void DOK317_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/23/24</dokimiondate>
        public void DOK318_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/23/24</dokimiondate>
        public void DOK319_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/23/24</dokimiondate>
        public void DOK320_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/23/24</dokimiondate>
        public void DOK321_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/23/24</dokimiondate>
        public void DOK322_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/23/24</dokimiondate>
        public void DOK323_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/23/24</dokimiondate>
        public void DOK324_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/23/24</dokimiondate>
        public void DOK325_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/23/24</dokimiondate>
        public void DOK326_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/23/24</dokimiondate>
        public void DOK327_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/23/24</dokimiondate>
        public void DOK328_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/23/24</dokimiondate>
        public void DOK329_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/23/24</dokimiondate>
        public void DOK330_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/23/24</dokimiondate>
        public void DOK331_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/23/24</dokimiondate>
        public void DOK332_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/23/24</dokimiondate>
        public void DOK333_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/23/24</dokimiondate>
        public void DOK334_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>9/12/25</dokimiondate>
        public void DOK336_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>4/8/25</dokimiondate>
        public void DOK337_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK338_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK339_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>4/8/25</dokimiondate>
        public void DOK340_DummyTestcase() { }

        /// <dokimiondate>5/15/26</dokimiondate>
        public void DOK342_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK343_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK345_DummyTestcase() { }

        /// <dokimiondate>12/2/24</dokimiondate>
        public void DOK348_DummyTestcase() { }

        /// <dokimiondate>1/9/26</dokimiondate>
        public void DOK349_DummyTestcase() { }

        /// <dokimiondate>1/2/26</dokimiondate>
        public void DOK352_DummyTestcase() { }

        /// <dokimiondate>6/19/26</dokimiondate>
        public void DOK355_DummyTestcase() { }

        /// <dokimiondate>1/2/26</dokimiondate>
        public void DOK357_DummyTestcase() { }

        /// <dokimiondate>1/2/26</dokimiondate>
        public void DOK358_DummyTestcase() { }

        /// <dokimiondate>1/2/26</dokimiondate>
        public void DOK359_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>6/26/26</dokimiondate>
        public void DOK362_DummyTestcase() { }

        /// <dokimiondate>5/15/26</dokimiondate>
        public void DOK363_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/3/25</dokimiondate>
        public void DOK364_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/29/25</dokimiondate>
        public void DOK365_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>1/2/26</dokimiondate>
        public void DOK367_DummyTestcase() { }

        /// <dokimiondate>12/8/24</dokimiondate>
        public void DOK368_DummyTestcase() { }

        /// <dokimiondate>6/19/26</dokimiondate>
        public void DOK369_DummyTestcase() { }

        /// <dokimiondate>1/2/26</dokimiondate>
        public void DOK371_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/3/25</dokimiondate>
        public void DOK374_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>10/17/25</dokimiondate>
        public void DOK375_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/29/25</dokimiondate>
        public void DOK376_DummyTestcase() { }

        /// <dokimiondate>1/27/25</dokimiondate>
        public void DOK377_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/29/25</dokimiondate>
        public void DOK381_DummyTestcase() { }

        /// <dokimiondate>5/15/26</dokimiondate>
        public void DOK382_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>5/25/25</dokimiondate>
        public void DOK385_DummyTestcase() { }

        /// <dokimiondate>1/2/26</dokimiondate>
        public void DOK386_DummyTestcase() { }

        /// <dokimiondate>5/15/26</dokimiondate>
        public void DOK388_DummyTestcase() { }

        /// <dokimiondate>2/21/25</dokimiondate>
        public void DOK389_DummyTestcase() { }

        /// <dokimiondate>5/15/26</dokimiondate>
        public void DOK390_DummyTestcase() { }

        /// <dokimiondate>6/19/26</dokimiondate>
        public void DOK391_DummyTestcase() { }

        /// <dokimiondate>2/28/25</dokimiondate>
        public void DOK392_DummyTestcase() { }

        /// <dokimiondate>5/15/26</dokimiondate>
        public void DOK394_DummyTestcase() { }

        /// <dokimiondate>5/15/26</dokimiondate>
        public void DOK395_DummyTestcase() { }

        /// <dokimiondate>12/12/25</dokimiondate>
        public void DOK396_DummyTestcase() { }

        /// <dokimiondate>5/15/26</dokimiondate>
        public void DOK397_DummyTestcase() { }

        /// <dokimiondate>3/7/25</dokimiondate>
        public void DOK398_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>3/13/26</dokimiondate>
        public void DOK399_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>12/5/25</dokimiondate>
        public void DOK400_DummyTestcase() { }

        /// <dokimiondate>1/2/26</dokimiondate>
        public void DOK401_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/29/25</dokimiondate>
        public void DOK404_DummyTestcase() { }

        /// <dokimiondate>12/5/25</dokimiondate>
        public void DOK405_DummyTestcase() { }

        /// <dokimiondate>3/28/25</dokimiondate>
        public void DOK406_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>8/29/25</dokimiondate>
        public void DOK407_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>4/8/25</dokimiondate>
        public void DOK409_DummyTestcase() { }

        /// <dokimiondate>4/7/25</dokimiondate>
        public void DOK410_DummyTestcase() { }

        /// <dokimiondate>6/19/26</dokimiondate>
        public void DOK411_DummyTestcase() { }

        /// <dokimiondate>5/15/26</dokimiondate>
        public void DOK416_DummyTestcase() { }
        
        /// <dokimiondate>12/5/25</dokimiondate>
        public void DOK418_DummyTestcase() { }

        /// <dokimiondate>4/24/26</dokimiondate>
        public void DOK419_DummyTestcase() { }

        /// <dokimiondate>6/19/26</dokimiondate>
        public void DOK421_DummyTestcase() { }

        /// <dokimiondate>5/16/25</dokimiondate>
        public void DOK423_DummyTestcase() { }

        /// <dokimiondate>12/5/25</dokimiondate>
        public void DOK424_DummyTestcase() { }

        /// <dokimiondate>5/15/26</dokimiondate>
        public void DOK427_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>12/12/25</dokimiondate>
        public void DOK429_DummyTestcase() { }

        /// <dokimiondate>6/1/25</dokimiondate>
        public void DOK430_DummyTestcase() { }

        // This has been deprecated.
        /// <dokimiondate>5/15/26</dokimiondate>
        public void DOK432_DummyTestcase() { }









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


            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("11.Click the \"Connect\" button for the \"Scriptureforge QA\" project.");
            Log("12.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            Log("13.Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            Log("14.Verify that the \"Enable Community Checking\" checkbox is checked.");
            Log("15.Click on the \"Connect\" button.");
            Log("16.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);


            Log("1.Open the browser and navigate to https://qa.scriptureforge.org/  ");
            Log("2.Click the \"Login\" button.");
            Log("3.Click on the \"Login with Paratext\" on the login page.");
            Log("4.Enter the Paratext admin credentials and click \"Login\".");
            Log("5.Verify that the admin user is logged in successfully.");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("6.Verify that the user lands on the \"My Projects\" page upon successful login.");
            Log("7.Click \"Connect\" on the project \"Project SIL\".");
            Log("8.Verify that the user is redirected to the \"Connect Paratext Project\" page.");
            Log("9.Select the DBL resources or any project as the Source project.");
            Log("10.Verify that the \"Community Checking\" checkbox is checked.");
            Log("11.Click on the “Connect” button");
            Log("12.Verify that the project is connected successfully.");
            m_Task.SetUpTestCase(true, Settings["SourceProjectName"]);


            Log("Action Steps:");
            Log("1.Open a web browser");
            Log("2.Open the URL https://qa.scriptureforge.org/");
            Log("3.Click on the \"Log in\" button.");
            Log("4.Click \"Log in with Paratext\" on the login page.");
            Log("5.Verify that the page redirected to the “Authorise Application” page");
            Log("6.Enter valid Paratext email id and hit \"Enter\"");
            Log("7.Verify that the page redirected to the “Google sign in” page");
            Log("8.Click the Next button on the “Google sign in” page");
            Log("9.Enter valid password and Click the Next button");
            m_Task.LogsIn(Settings["AdminEmail"], Settings["AdminName"], Settings["AdminPassword"]);

            Log("Delete the drafting project we want to use so we start clean");
            m_Task.DeleteCurrentProject(Settings["DraftingProjectName"]);

            Log("     Setup Drafting Project...");
            m_Task.SetupDraftingProject(Settings["DraftingProjectName"], Settings["SourceProjectName"], "DHH94", "GlossSP", "DHH94");


            Assert.Fail("This test is incomplete");

            Log("     Delete the project.");
            TryToDeleteCurrentProject();

            Log("DOKxxx_FailingTest has completed!");
        }


    }
}
