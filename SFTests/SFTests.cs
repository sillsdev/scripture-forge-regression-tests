using System;
using System.Threading;

using Microsoft.Playwright;
using NUnit.Framework;

namespace SFTests
{
    public class SFTests
    {
        public static string UrlBase = "http://localhost:5000";
        private IPage m_OwnerPage;
        private IBrowserContext m_Context;
        private IPlaywright m_Playwright;
        public const string ProjectName = "Scripture Forge Test Project1";
        private User m_Owner;
        private bool m_TracingActive;

        public SFTests()
        {
            // Get the browser
            m_Playwright = Playwright.CreateAsync().Result;
            var options = new BrowserTypeLaunchPersistentContextOptions
                    { Headless = false, 
                    SlowMo = 1000, 
                    Channel="chrome"};

            m_Context = m_Playwright.Chromium.LaunchPersistentContextAsync(
                "/home/vagrant/.config/google-chrome",
                options).Result;
            
            // Start the tracing capability
            m_Context.Tracing.StartAsync(new()
                {
                    Screenshots = true,
                    Snapshots = true,
                    Sources = true
                }).Wait();

            m_TracingActive = false;

            // Get a browser page for the Owner
            m_OwnerPage = m_Context.NewPageAsync().Result;
            
            // Give the page to the owner            
            m_Owner = new User(m_OwnerPage);
            
        }

        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
            // Start new trace for setup:
            m_Context.Tracing.StartChunkAsync().Wait();
            m_TracingActive = true;

            m_Owner.LogsIn();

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

            m_Owner.LogsOut();

            // Save the teardown trace
            if (m_TracingActive)
            {
                m_Context.Tracing.StopChunkAsync(new()
                    {
                        Path = "Teardown.zip"
                    }).Wait();
                m_TracingActive = false;
            }

            // Close the browser page we've been using
            m_OwnerPage.CloseAsync().Wait();
        }

        [SetUp]
        public void SetupForEachTest()
        {
            // Start new trace for this test case:
            m_Context.Tracing.StartChunkAsync().Wait();
            m_TracingActive = true;

            // If we don't have a project open, we will be on the ProjectsPage.
            if (false == m_Owner.CurrentUrl.EndsWith(ProjectsPage.UrlSuffix))
            {
                // Delete the current project
                m_Owner.DeleteCurrentProject();
                m_Owner.WaitsForUrl( ProjectsPage.UrlSuffix );
            }

            // Reconnect to our project
            m_Owner.ConnectToProject(ProjectName);

        }

        [TearDown]
        public void TeardownAfterEachTest()
        {
            // Delete the current project
            m_Owner.DeleteCurrentProject();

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
        public void TC031_AddTextQuestionOnBookPage()
        {
            // #Setup
            // 1. Launch the chrome browser.
            // 2. Navigate to the https://qa.scriptureforge.org/ 
            // 3. Click the Login button on the “landing” page.
            // 4. Click the “Log In With Paratext” button.
            // 5. Enter the project admin credentials.
            // Above is done in [OneTimeSetup]
            
            // 6. Select the project which already has a community checker task and transcelelator import dialog.
            // This is done is [Setup]

            // Action Steps:
            // 1. Navigate to the Overview page.
            // I need to expand both the Translate and Community Checking for the Locators to work correctly
            // (It looks like it wasn't immediately ready to be checked or clicked on, so do a Sleep.)
            m_Owner.WaitsForVisible(PageCommon.TranslateIcon);
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            
            string twistState = m_Owner.GetsTextOf(PageCommon.TranslateIcon);
            if (twistState.Contains("right"))
            {
                m_Owner.ClicksOn(PageCommon.TranslateIcon);
            }
            
            twistState = m_Owner.GetsTextOf(PageCommon.CommunityCheckingIcon);
            if (twistState.Contains("right"))
            {
                m_Owner.ClicksOn(PageCommon.CommunityCheckingIcon);
            }
            
            // Now, I can navigate to the Community Checking Overview page
            m_Owner.ClicksOn(PageCommon.CommunityCheckingOverview);

            // 2. Click on the Add Question Button
            m_Owner.ClicksOn(CheckingPage.AddQuestionButton);

            // 3. Select the Scripture reference dropdown listbox
            m_Owner.ClicksOn(AddQuestionDialog.StartReferenceDropdown);

            // 4. Choose Book, Chapter and Verse
            m_Owner.SetsTextOfTo(AddQuestionDialog.StartReferenceDropdown, "MAT 1:1");
            
            // 5. Choose “End Verse”
            m_Owner.ClicksOn(AddQuestionDialog.EndReferenceDropdown);
            m_Owner.SetsTextOfTo(AddQuestionDialog.EndReferenceDropdown, "MAT 1:2");
            
            // 6. Enter the Question Text in Question field
            string desiredQuestionText = "This is my question.";
            m_Owner.SetsTextOfTo(AddQuestionDialog.QuestionText, desiredQuestionText);
            
            // 7. Click on the Save button
            m_Owner.ClicksOn(AddQuestionDialog.SaveButton);

            // 8. Verify the Question is added with text in the overview page without any issues
            twistState = m_Owner.GetsTextOf(CheckingOverviewPage.BookIcon);
            if (twistState.Contains("right"))
            {
                m_Owner.ClicksOn(CheckingOverviewPage.BookIcon);
            }

            twistState = m_Owner.GetsTextOf(CheckingOverviewPage.ChapterIcon);
            if (twistState.Contains("right"))
            {
                m_Owner.ClicksOn(CheckingOverviewPage.ChapterIcon);
            }

            string questionFromSf = m_Owner.GetsTextOf(CheckingOverviewPage.QuestionText);
            Assert.That(questionFromSf, Is.EqualTo(desiredQuestionText), "Question matches what was set.");

            // 9. Navigate to the Book page.
            m_Owner.ClicksOn(PageCommon.CommunityCheckingBook("Matthew"));

            // 10. Click on the Add Question Button
            m_Owner.ClicksOn(CheckingBookPage.AddQuestionButton);

            // 11. Select the Scripture reference dropdown listbox
            // 12. Choose Book, Chapter and Verse
            m_Owner.SetsTextOfTo(AddQuestionDialog.StartReferenceDropdown, "MAT 1:3");

            // 13. Choose “End Verse”
            m_Owner.SetsTextOfTo(AddQuestionDialog.EndReferenceDropdown, "MAT 1:3");

            // 14. Enter the Question Text in Question field
            desiredQuestionText = "This is my other question.";
            m_Owner.SetsTextOfTo(AddQuestionDialog.QuestionText, desiredQuestionText);
            
            // 15. Click on the Save button
            m_Owner.ClicksOn(AddQuestionDialog.SaveButton);

            // 16. Verify the Question is added with text in the Book page without any issues
            questionFromSf = m_Owner.GetsTextOf(CheckingBookPage.QuestionText(2));
            Assert.That(questionFromSf, Is.EqualTo(desiredQuestionText), "Question matches what was set.");

            // Cleanup steps
            // 1. Launch the chrome browser.
            // 2. Navigate to the https://qa.scriptureforge.org/ 
            // 3. Login as a project admin user. 
            // 4. Go to the user page.
            // 5. Remove the checker user by clicking the “X” button.        
 
        }

        [Test]
        public void PassingTest()
        {
            Assert.That(true, "Passing Test");
        }

        [Test]
        public void FailingTest()
        {
            Assert.That(false, "Failing Test");
        }
    }
}
