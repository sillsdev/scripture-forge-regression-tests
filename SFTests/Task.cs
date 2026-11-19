using System;
using System.Threading;

using Microsoft.Playwright;
using NUnit.Framework;

namespace SFTests
{
    /// <summary>
    /// This class provides the methods for activities that are not trivial
    /// </summary>
    public class Task
    {
        private User m_User;
        private IPage m_Page;

        // Default constructor is private to avoid it being used.
        // This code should never be called so we can ignore this warning:
#pragma warning disable CS8618
        private Task()
        {
#pragma warning disable CS8625 // Cannot convert null literal to non-nullable reference type.
            // This code should never be called so we can ignore this warning.
            m_User = new(null);
#pragma warning restore CS8625 // Cannot convert null literal to non-nullable reference type.
        }
#pragma warning restore CS8618

        // Provide the user who will be performing these tasks
        public Task (User user, IPage page)
        {
            m_User = user;
            m_Page = page;
        }

        public void LogsIn(string userEmail, string desiredUserName, string password)
        {
            SFTests.Log("Trying to log in: " + desiredUserName);

            m_User.GoesToUrl(SFTests.UrlBase);

            // Wait for Scripture Forge to decide where to go.
            // The home page only sends someone on to their projects if it finds Auth0 tokens in local storage,
            // so a fresh browser has nothing to wait for.
            if (HasAuth0Tokens())
            {
                // If the tokens are no good, there is no redirect and we log in as usual.
                WaitsUpTo(10, () => m_User.CurrentUrl.ToLower().Contains("/project"), "logged-in user to be sent to their projects");
                if (m_User.CurrentUrl.ToLower().Contains("/project"))
                {
                    WaitsUpTo(30, () => m_User.AsksIsVisible(PageCommon.UserMenu), "user menu to show");
                }
            }

            // If there is a progress bar, wait for it to go away
            WaitForProgressToFinish();

            SFTests.Log($"Determine what to do next.  We are at {m_User.CurrentUrl}");
            if (m_User.CurrentUrl.ToLower().Contains("/project"))
            {
                SFTests.Log("Someone is logged in; lets see if it is the desired userName");
                m_User.ClicksOn(PageCommon.UserMenu);
                string username = m_User.GetsTextOf(PageCommon.LoggedInAs);
                m_User.ClicksOn(PageCommon.MenuBackdrop);   // Close menu
                Thread.Sleep(TimeSpan.FromMilliseconds(500));
                if (username != desiredUserName)
                {
                    // Log that person out and log in the right person
                    SFTests.Log("First logging out: " + username);
                    LogsOut();
                    LogsIn(userEmail, desiredUserName, password);
                }
                else
                {
                    // Do nothing; we are logged in already
                    SFTests.Log(desiredUserName + " is already logged in");
                }
            }
            else if (m_User.CurrentUrl.ToLower().Contains(SFTests.UrlBase))
            {
                SFTests.Log($"Click home page's Login button");
                m_User.ClicksOn(LoginPages.LoginButton);
                // Wait for Scripture Forge to decide where to go.
                WaitsUpTo(30, () => m_User.CurrentUrl.ToLower().Contains(ProjectsPage.UrlSuffix) || m_User.AsksIsVisible(LoginPages.WithParatextButton),
                    "Auth0 login page or projects page");
                string url = m_User.CurrentUrl;
                if (url.ToLower().Contains(ProjectsPage.UrlSuffix))
                {
                    SFTests.Log("Somebody is already logged in");
                    Thread.Sleep(TimeSpan.FromSeconds(5));
                }
                else if (url.ToLower().Contains("auth0.com"))
                {
                    SFTests.Log("No one is logged in");
                    SFTests.Log("Click Log in with Paratext");
                    m_User.ClicksOn(LoginPages.WithParatextButton);
                    m_User.WaitsForUrl("paratext.org", false, 120);
                    LocatorWaitForOptions waitForOptions = new();
                    m_User.WaitsForVisible(LoginPages.ParatextEmailInput, null, 300);
                    Thread.Sleep(TimeSpan.FromMilliseconds(500));
                    if (m_User.AsksIsChecked(LoginPages.ParatextRememberMeCheckbox))
                    {
                        SFTests.Log("Deselecting \"Remember Me\"");
                        m_User.ClicksOn(LoginPages.ParatextRememberMeCheckbox);
                        Thread.Sleep(TimeSpan.FromMilliseconds(500));
                    }
                    SFTests.Log("Enter User email");
                    m_User.SetsTextOfTo(LoginPages.ParatextEmailInput, userEmail);
                    Thread.Sleep(TimeSpan.FromMilliseconds(1000));
                    SFTests.Log("Click Submit");
                    LocatorClickOptions options = new LocatorClickOptions();
                    options.Timeout = 120 * 1000;
                    m_User.ClicksOn(LoginPages.ParatextSubmitButton, null, options);
                    m_User.WaitsForVisible(LoginPages.ParatextPasswordInput);
                    Thread.Sleep(TimeSpan.FromMilliseconds(500));
                    SFTests.Log("Enter User password");
                    m_User.SetsTextOfTo(LoginPages.ParatextPasswordInput, password);

                    bool worked = m_User.ClickAndWaitWithRetry(LoginPages.ParatextSubmitButton, options,
                        () => m_Page.Locator(LoginPages.ParatextAcceptButton).First.IsVisibleAsync().Result,
                        conditionName: "Paratext 'Accept' to show");

                    if (false == worked)
                    {
                        throw new Exception("Clicking submit for the password did not work.");
                    }

                    worked = m_User.ClickAndWaitWithRetry(LoginPages.ParatextAcceptButton, options,
                        () => m_User.CurrentUrl.Contains(ProjectsPage.UrlSuffix),
                        conditionName: $"Wait for url to contain {ProjectsPage.UrlSuffix}");

                    if (false == worked)
                    {
                        if (m_User.AsksIsVisible(PageCommon.ErrorMessage))
                        {
                            string errorText = m_User.GetsTextOf(PageCommon.ErrorMessage);
                            if (errorText.Contains("An error occurred during login"))
                            {
                                SFTests.Log("Login failed. Trying again.");
                                m_User.ClicksOn(LoginPages.TryAgainButton);
                                LogsIn(userEmail, desiredUserName, password);
                                return;
                            }
                        }
                        else if (m_User.AsksIsVisible(LoginPages.ParatextAcceptButton))
                        {
                            SFTests.Log("It seems the click didn't take, so click again");
                            m_User.ClicksOn(LoginPages.ParatextAcceptButton, null, options);
                            SFTests.Log($"Wait for url to contain {ProjectsPage.UrlSuffix}");
                        }
                        else
                        {
                            SFTests.Log("We don't know what to do, so throw an exception");
                            throw new Exception("Unexpected state after clicking Accept on login.");
                        }
                    }
                    // Wait for Scripture Forge to show the logged-in user, then give it a moment to settle.
                    WaitsUpTo(30, () => m_User.AsksIsVisible(PageCommon.UserMenu), "user menu to show");
                    Thread.Sleep(TimeSpan.FromSeconds(2));
                }
                else
                {
                    SFTests.Log($"Unexpected URL: {url}");
                }
            }
            else
            {
                Assert.Fail($"Don't know how to log in from {m_User.CurrentUrl}");
            }

        }

        /// <summary>
        /// Whether this browser has Auth0 tokens in local storage, which the home page uses to send a logged-in user to their projects.
        /// </summary>
        private bool HasAuth0Tokens()
        {
            try
            {
                return m_Page.EvaluateAsync<bool>("() => Object.keys(localStorage).some(k => k.startsWith('@@auth0spajs@@'))").Result;
            }
            catch
            {
                // If we can't tell, assume there are tokens so we wait as before.
                return true;
            }
        }

        /// <summary>
        /// Waits for a condition like WaitsFor, but carries on (as a fixed sleep would) if it isn't met in time.
        /// </summary>
        private void WaitsUpTo(int timeoutSeconds, Func<bool> f, string conditionName)
        {
            try
            {
                m_User.WaitsFor(() =>
                {
                    try { return f(); }
                    catch { return false; }
                }, timeoutSeconds, conditionName, failIfTimeout: false);
            }
            catch
            {
                SFTests.Log($"     Gave up waiting for {conditionName}; carrying on.");
            }
        }

        public void WaitForProgressToFinish()
        {
            if (m_User.AsksIsVisible(PageCommon.ProgressBar))
            {
                SFTests.Log("There is a progress bar; wait for it to go away");
                bool closed = false;
                for (double timeToGoAway = 0.0; timeToGoAway < 3000; timeToGoAway++)   // Give progress bar 5 minutes (5*60*10 0.1 seconds) to go away
                {
                    if (m_User.AsksIsVisible(PageCommon.InactiveProgressBar))
                    {
                        SFTests.Log($"It took {timeToGoAway / 10.0} seconds for the progress bar to go away.");
                        closed = true;
                        break;
                    }
                    Thread.Sleep(TimeSpan.FromMilliseconds(100));
                }
                if (!closed)
                {
                    Assert.Fail("Progress bar did not go away");
                }
            }
        }

        public void LogsInWithLink(string userName, string link, string? urlSuffix = null)
        {
            Thread.Sleep(TimeSpan.FromSeconds(2));
            SFTests.Log($"  a. Going to {link}");
            m_User.GoesToUrl(link);
            m_User.WaitsFor(() => (m_User.CurrentUrl.Contains(JoinProjectPage.UrlSuffix) || 
                (m_User.CurrentUrl.Contains("/project") && false == m_User.CurrentUrl.Contains("sharing")) ||
                (m_User.CurrentUrl.Contains("/translate"))));
            // A user who is already logged in is sent from the join page straight into the project,
            // so wait to see whether that happens or the name field appears.
            m_User.WaitsFor(() => false == m_User.CurrentUrl.Contains("/join/") || m_User.AsksIsVisible(JoinProjectPage.NameInput, first: true));
            string currentUrl = m_User.CurrentUrl;
            SFTests.Log($"  b. Went to {currentUrl}");
            if ((currentUrl.Contains("/project")) || (currentUrl.Contains("/translate")))
            {
                SFTests.Log("    We are already logged in");
                return;
            }

            SFTests.Log($"  c. Enter user name: {userName}");
            m_User.SetsTextOfTo(JoinProjectPage.NameInput, userName);

            SFTests.Log($"  d. Click on Join button");
            m_User.ClicksOn(JoinProjectPage.JoinButton);

            SFTests.Log($"  e. Waiting for navigation");
            if (urlSuffix == null)
            {
                urlSuffix = ManageQuestionsPage.UrlSuffix;
            }
            m_User.WaitsForUrl(SFTests.UrlBase);
            m_User.WaitsForUrl(urlSuffix);
        }

        public void LogsOut()
        {
            // Log out
            // Sometimes the menu is going away when entering this function, so
            // give it time to complete going away before we try to reopen it.
            Thread.Sleep(TimeSpan.FromMilliseconds(1000));
            if (m_User.AsksIsVisible(LoginPages.LoginButton))
            {
                // We are already logged out, so just return
                return;
            }
            if (false == m_User.AsksIsVisible(PageCommon.LogoutButton))
            {
                SFTests.Log("   Click on user menu the first time");
                m_User.ClicksOn(PageCommon.UserMenu);
                Thread.Sleep(TimeSpan.FromMilliseconds(1000));
            }
            if (false == m_User.AsksIsVisible(PageCommon.LogoutButton))
            {
                SFTests.Log("   Click on user menu the second time");
                m_User.ClicksOn(PageCommon.UserMenu);
                Thread.Sleep(TimeSpan.FromMilliseconds(1000));
            }
            SFTests.Log("   Click on logout button");
            m_User.ClicksOn(PageCommon.LogoutButton);
            // Give SF some time to decide if it will prompt for confirmation
            Thread.Sleep(TimeSpan.FromSeconds(2));
            // "linked" user will be asked for confirmation:
            if (m_User.AsksIsVisible(LoginPages.LogoutConfirmButton))
            {
                SFTests.Log("   Confirming logout of user who logged in with a link");
                m_User.ClicksOn(LoginPages.LogoutConfirmButton);
            }
            m_User.WaitsForUrl(SFTests.UrlBase, true);
            WaitsUpTo(30, () => m_User.AsksIsVisible(LoginPages.LoginButton), "home page's Login button");
            Thread.Sleep(TimeSpan.FromSeconds(1));
        }


        public void DeleteCurrentProject(string? projectName = null)
        {
            // A project can be in one of states:
            // Disconnected
            // Connected
            // Open

            if (projectName == null)
            {
                projectName = SFTests.Settings["ProjectName"];
            }

            string currentUrl = m_User.CurrentUrl;
            if (currentUrl.EndsWith(ProjectsPage.UrlSuffix))
            {
                // Wait for SF to finish loading the connected projects before we look through them.
                WaitsUpTo(30, () => m_User.GetsCountOf(ProjectsPage.Page) > 0 && false == m_User.AsksIsVisible(ProjectsPage.LoadingCard), "connected projects to load");
            }
            else
            {
                Thread.Sleep(TimeSpan.FromSeconds(2));  // Give app a chance to settle down before getting text.
                currentUrl = m_User.CurrentUrl;
            }
            if (currentUrl.EndsWith(ConnectProjectPage.UrlSuffix))
            {
                // If we are on the "connect to a project" page, just go to the list of projects and continue.
                SFTests.Log("We are on the \"connect to a project\" page.");

                m_User.ClicksOn(PageCommon.SFLogo);
                m_User.WaitsForUrl(ProjectsPage.UrlSuffix);
                currentUrl = m_User.CurrentUrl;
            }

            if (currentUrl.EndsWith(ProjectsPage.UrlSuffix))
            {

                SFTests.Log("We are on the list of projects.");

                bool active = m_User.AsksIsVisible(ProjectsPage.ActiveProjectButton);
                string theActiveProjectName ="";
                if (active)
                {
                    theActiveProjectName = m_User.GetsTextOf(ProjectsPage.ActiveProjectName);
                }

                if (active && theActiveProjectName.Contains(projectName))
                {
                    SFTests.Log("Open the active project so we can delete it");
                    m_User.ClicksOn(ProjectsPage.ActiveProjectButton);
                    SFTests.Log("Wait for the project to show");
                    m_User.WaitsForVisible(PageCommon.ProjectName, waitSeconds:600);
                    Thread.Sleep(TimeSpan.FromSeconds(1));
                }
                else
                {
                    int projectNumber = ProjectsPage.GetConnectedProjectNumber(m_User, projectName);
                    if (projectNumber == 0)
                    {
                        SFTests.Log($"Project \"{projectName}\" is not connected, so we don't need to delete it");
                        return;
                    }
                    SFTests.Log("Open the connected project so we can delete it");
                    m_User.ClicksOn(ProjectsPage.OpenProjectButton(projectNumber));
                    SFTests.Log("Wait for the project to show");
                    m_User.WaitsForVisible(PageCommon.ProjectName, waitSeconds: 600);
                    Thread.Sleep(TimeSpan.FromSeconds(1));
                }
            }
            else
            {
                SFTests.Log("We have a project open already.");
                string theOpenProjectName = m_User.GetsTextOf(PageCommon.ProjectName);
                if (false == theOpenProjectName.Contains(projectName))
                {
                    SFTests.Log("The open project is not our project, so close it.");
                    m_User.ClicksOn(PageCommon.SFLogo);
                    m_User.WaitsFor(() => m_User.CurrentUrl.EndsWith("/projects"));

                    m_User.WaitsForVisible(ProjectsPage.ProjectName(projectName));

                    // If there is a Connect button, then the project is disconnected, otherwise open it so it can be deleted
                    bool connectable = m_User.AsksIsVisible(ProjectsPage.ConnectProjectButton);
                    if (connectable)
                    {
                        SFTests.Log($"Project \"{projectName}\" is not connected, so we don't need to delete it");
                        return;
                    }
                    SFTests.Log("Open the project so we can delete it");
                    m_User.ClicksOn(ProjectsPage.ConnectProjectButton);
                    SFTests.Log("Wait for the project to show");
                    m_User.WaitsForVisible(PageCommon.ProjectName, waitSeconds: 600);
                    Thread.Sleep(TimeSpan.FromSeconds(1));
                }
            }

            SFTests.Log("We have our project open, so we will delete it");
            // Only the Admin user can delete the project
            if (false == m_User.AsksIsVisible(PageCommon.LoggedInAs))
            {
                SFTests.Log("   Click on user menu to see who is logged in");
                m_User.ClicksOn(PageCommon.UserMenu);
                Thread.Sleep(TimeSpan.FromMilliseconds(500));
            }
            string username = m_User.GetsTextOf(PageCommon.LoggedInAs);
            if (m_User.AsksIsVisible(PageCommon.MenuBackdrop))
            {
                SFTests.Log("   Close the menu by clicking outside it");
                m_User.ClicksOn(PageCommon.MenuBackdrop);
            }
            else
            {
                Assert.Fail("Menu Background did not appear so we can't close menu.");
            }
            if (username == SFTests.Settings["AdminName"])
            {
                SFTests.Log($"   \"{username}\" is deleting project {projectName}");
                if (m_User.AsksIsVisible(PageCommon.SyncIcon))
                {
                    int tries = 0;
                    while (m_User.GetsAttributeOf(PageCommon.SyncIcon, "class").Contains("sync-in-progress"))
                    {
                        tries++;
                        SFTests.Log($"   Waiting for sync to finish before deleting project, try {tries}");
                        Thread.Sleep(TimeSpan.FromSeconds(10));
                        if (tries > 60)     // 10 minutes at 10 seconds per try
                            break;
                    }
                }
                SFTests.Log("   Click Project Settings button");
                m_User.ClicksOn(PageCommon.Settings);
                SFTests.Log("   Click Delete Project button");
                m_User.ScrollTo(SettingsPage.DeleteProjectButton);
                LocatorClickOptions options = new LocatorClickOptions();
                options.Timeout = 5 * 60 * 1000;        // 5 minutes to allow Paratext Sync to happen if needed, in milliseconds
                m_User.ClicksOn(SettingsPage.DeleteProjectButton, clickOptions: options);
                SFTests.Log("   Enter project name");
                m_User.SetsTextOfTo(SettingsPage.DeleteProjectNameInput, projectName);
                SFTests.Log("   Click Delete button");
                m_User.ClicksOn(SettingsPage.ReallyDeleteButton);
                // SF goes to the list of projects once the project is deleted. (Project URLs also contain "/projects", so check the end.)
                WaitsUpTo(60, () => m_User.CurrentUrl.EndsWith(ProjectsPage.UrlSuffix) && m_User.GetsCountOf(ProjectsPage.Page) > 0 && false == m_User.AsksIsVisible(ProjectsPage.LoadingCard), "list of projects after deleting");

                // Sometimes we get an error dialog, so see if we did and close it
                bool seeError = m_User.AsksIsVisible(PageCommon.ProjectErrorDialogTitle);
                if (seeError)
                {
                    SFTests.Log("An error dialog appeared; try to close it");
                    try
                    {
                        m_User.ClicksOn(PageCommon.CloseErrorButton);
                    }
                    catch
                    {
                        ;   // Ignore failure if we don't click the right close button.
                    }
                }
            }
            else
            {
                SFTests.Log($"   \"{username}\" is not allowed to delete the project");
            }

        }

        public void ConnectToProject(string projectName, string? sourceProjectShortName)
        {
            // Assumes we are on "My Projects" page

            // Determine if the project is already connected:
            int projectNumber = ProjectsPage.GetConnectedProjectNumber(m_User, projectName);
            if (projectNumber != 0)
            {
                SFTests.Log($"Project \"{projectName}\" is already connected, so just open it");
                m_User.ClicksOn(ProjectsPage.OpenProjectButton(projectNumber));
                SFTests.Log("Wait for the project to show");
                m_User.WaitsForVisible(PageCommon.ProjectName, waitSeconds: 600);
                Thread.Sleep(TimeSpan.FromSeconds(1));
                return;
            }

            SFTests.Log($"Project \"{projectName}\" is not connected, so connect to it.");
            SFTests.Log("   a. Wait for \"Connect\" button to show");
            string guid = SFTests.ProjectGuid;
            if (projectName == SFTests.Settings["DraftingProjectName"])
            {
                guid = SFTests.Settings["DraftingProjectGuid"];
            }
            m_User.WaitsForVisible(ProjectsPage.ConnectOtherProjectButtonByGuid(guid), waitSeconds: 120);

            SFTests.Log("   b. Click the \"Connect\" button");
            m_User.ClicksOn(ProjectsPage.ConnectOtherProjectButtonByGuid(guid));

            SFTests.Log("   c. Wait for Connect Paratext Project page to appear");
            m_User.WaitsForUrl(ConnectProjectPage.UrlSuffix);

            if (sourceProjectShortName != null)
            {
                SFTests.Log("   d. Enter Source Project short name");
                // The input stays disabled until SF has loaded the user's Paratext projects, which can take a while:
                m_User.WaitsFor(() => m_User.AsksIsEnabled(ConnectProjectPage.SourceTextInput), 120, "Source text input to be enabled");
                m_User.ClicksOn(ConnectProjectPage.SourceTextInput);
                // Give SF time to show the list of projects and resources:
                WaitsUpTo(30, () => m_User.AsksIsVisible(ConnectProjectPage.SourceTextSelector(1)), "source list to show");

                foreach (char c in sourceProjectShortName)
                {
                    m_User.PressKey(c);
                    Thread.Sleep(TimeSpan.FromMilliseconds(200));
                }
                // The list filters as we type (and fills in when the resources arrive), so wait for the first choice to be ours:
                WaitsUpTo(30, () => m_User.AsksIsVisible(ConnectProjectPage.SourceTextSelector(1)) &&
                    m_User.GetsTextOf(ConnectProjectPage.SourceTextSelector(1)).Contains(sourceProjectShortName, StringComparison.OrdinalIgnoreCase),
                    $"{sourceProjectShortName} to be the first choice");
                Thread.Sleep(TimeSpan.FromSeconds(1));
                m_User.ClicksOn(ConnectProjectPage.SourceTextSelector(1));
            }

            SFTests.Log("   e. Click on the Connect button");
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_User.ClicksOn(ConnectProjectPage.ConnectProjectButton);

            SFTests.Log("   f. Wait for the project name to show up");
            //m_User.WaitsForUrl(ProjectsPage.UrlSuffix, false, 120);
            Assert.That(ConnectProjectPage.VerifyProjectConnected(m_User, projectName), Is.True, "Should successfully connect");
        }

        public void SetUpTestCase(bool doDelete, string? sourceProjectShortName = null)
        {
            SFTests.Log("In SetupTestCase, where we expect it to be the project page, the URL is: " + m_User.CurrentUrl);
            // If we don't have a project open, we will be on the Projects Page.
            if (doDelete && (false == m_User.CurrentUrl.EndsWith(ProjectsPage.UrlSuffix)))
            {
                // Delete the current project
                SFTests.Log("There is a project already open, so delete it");
                DeleteCurrentProject();
                m_User.WaitsForUrl( ProjectsPage.UrlSuffix );
                Thread.Sleep(TimeSpan.FromMilliseconds(1000));
                SFTests.Log("In SetupTestCase, after deleting the previous project, the URL is: " + m_User.CurrentUrl);
            }

            // Reconnect to our project
            SFTests.Log("Connect to project");
            ConnectToProject(SFTests.ProjectName, sourceProjectShortName);

            Thread.Sleep(TimeSpan.FromMilliseconds(500));
        }

        public void AddQuestion(string startRef, string endRef, string question)
        {
            SFTests.Log("   a. Navigate to the Overview page.");
            m_User.ClicksOn(PageCommon.CommunityCheckingManageQuestions);

            // Sometimes the AddQuestion dialog didn't know what book it was working on (usually on Qa server), so add a retry mechanism:
            for (int tries=0; tries < 10; tries++)
            {
                m_User.WaitsForVisible(ManageQuestionsPage.AddQuestionButton);

                SFTests.Log("   b. Click on the Add Question Button");
                m_User.ClicksOn(ManageQuestionsPage.AddQuestionButton);

                SFTests.Log("   c. Select the Scripture reference dropdown listbox");
                m_User.ClicksOn(AddQuestionDialog.StartReferenceControl);

                SFTests.Log("   d. Choose Book, Chapter and Verse");
                m_User.SetsTextOfTo(AddQuestionDialog.StartReferenceInput, startRef);

                Thread.Sleep(TimeSpan.FromMilliseconds(100));

                m_User.ClicksOn(AddQuestionDialog.EndReferenceControl);
                Thread.Sleep(TimeSpan.FromMilliseconds(100));

                if (m_User.AsksIsEnabled(AddQuestionDialog.EndReferenceInput))
                {
                    break;
                }
                SFTests.Log("     Retrying...");
                m_User.ClicksOn(AddQuestionDialog.CancelButton);

                // Sometimes, clicking cancel didn't close dialog...
                Thread.Sleep(TimeSpan.FromMilliseconds(100));
                if (m_User.AsksIsVisible(AddQuestionDialog.CancelButton))
                {
                    SFTests.Log("     Re-clicking cancel button");
                    try
                    {
                        m_User.ClicksOn(AddQuestionDialog.CancelButton);
                    }
                    catch
                    {
                        // Ignore failures to click; it might have closed
                    }
                }
            }

            SFTests.Log("   e. Choose \"End Verse\"");
            m_User.ClicksOn(AddQuestionDialog.EndReferenceControl);

            SFTests.Log("   f. Enter \"End Verse\"");
            m_User.SetsTextOfTo(AddQuestionDialog.EndReferenceInput, endRef);

            
            SFTests.Log("   g. Enter the Question Text in Question field");
            string desiredQuestionText = question;
            m_User.SetsTextOfTo(AddQuestionDialog.QuestionText, desiredQuestionText);
            
            SFTests.Log("   h. Click on the Save button");
            m_User.ClicksOn(AddQuestionDialog.SaveButton);
        }

        public string GetLink(string? shareLinkButton = null, string? roleLocator = null)
        {
            if (shareLinkButton == null)
            {
                shareLinkButton = UsersPage.ShareLinkButton;
            }
            SFTests.Log("  a. Click Share Link button");
            m_User.ClicksOn(shareLinkButton);

            SFTests.Log("  b. Wait for dialog to show");
            m_User.WaitsForVisible(ShareDialog.DialogTitle);
            // If I fly through these steps, sometimes the link can't be used by multiple people
            Thread.Sleep(TimeSpan.FromMilliseconds(500));

            // We need to make sure we can use this link more than once for some test cases:
            SFTests.Log("  c. Click on change number of users button");
            m_User.ClicksOn(ShareDialog.ChangeNumLinkUsersButton);

            SFTests.Log("  d. Click on Anyone choice");
            m_User.WaitsForVisible(ShareDialog.AnyoneChoice);
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            m_User.ClicksOn(ShareDialog.AnyoneChoice);

            if (roleLocator != null)
            {
                m_User.ClicksOn(ShareDialog.ChangeRoleButton);
                m_User.WaitsForVisible(roleLocator);
                Thread.Sleep(TimeSpan.FromMilliseconds(500));
                m_User.ClicksOn(roleLocator);
            }

            SFTests.Log("  e. Select expiration");
            m_User.WaitsForVisible(ShareDialog.ChangeExpiriationButton);
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            m_User.ClicksOn(ShareDialog.ChangeExpiriationButton);

            SFTests.Log("  f. Select 7 days");
            m_User.WaitsForVisible(ShareDialog.Expiration7daysChoice);
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            m_User.ClicksOn(ShareDialog.Expiration7daysChoice);

            SFTests.Log("  g. Select Language");
            m_User.WaitsForVisible(ShareDialog.ChangeLanguageButton);
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            m_User.ClicksOn(ShareDialog.ChangeLanguageButton);

            SFTests.Log("  h. Select English");
            m_User.WaitsForVisible(ShareDialog.EnglishUSChoice);
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            m_User.ClicksOn(ShareDialog.EnglishUSChoice);

            SFTests.Log("  i. Click on Copy Link button");
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            m_User.ClicksOn(ShareDialog.CopyLinkButton);

            SFTests.Log("  j. Verify that the snackbar message appears: \"Link copied to clipboard\"");
            m_User.WaitsForVisible(PageCommon.SnackBar);
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            string text = m_User.GetsTextOf(PageCommon.SnackBar);
            Assert.That(text.Contains("Link copied to clipboard"));

            SFTests.Log("  k. Get link from clipboard");
            string? link = m_Page.EvaluateAsync<string>("navigator.clipboard.readText()").Result;
            if (string.IsNullOrEmpty(link))
            {
                return "";
            }
            SFTests.Log("     Link retrieved from clipboard: " + link);

            SFTests.Log("  l. Click the Share dialog close button");
            m_User.ClicksOn(ShareDialog.CloseButton);

            SFTests.Log("  m. Wait for dialog to close");
            m_User.WaitsFor(() => false == m_User.AsksIsVisible(ShareDialog.DialogTitle));
            return link;
        }


        /// <summary>
        /// Turns on pre-translation drafting from the project's Serval Administration page, optionally saving a Serval configuration.
        /// Assumes a project is open; leaves the browser on the Generate draft page.
        /// </summary>
        public void EnableDrafting(string? servalConfig = null)
        {
            SFTests.Log("   Click on \"Serval Administration\" in the navigation menu.");
            m_User.ClicksOn(DraftGenerationPage.ServalAdministrationNavItem);
            m_User.WaitsForUrl(DraftGenerationPage.ServalAdministrationUrlSuffix);
            m_User.WaitsForVisible(DraftGenerationPage.PreTranslationDraftingEnabledCheckbox);

            SFTests.Log("   Verify that the \"Pre-Translation Drafting Enabled\" checkbox is not checked.");
            Assert.That(m_User.AsksIsChecked(DraftGenerationPage.PreTranslationDraftingEnabledCheckbox), Is.False);

            SFTests.Log("   Click the \"Pre-Translation Drafting Enabled\" checkbox so it is now checked.");
            m_User.ClicksOn(DraftGenerationPage.PreTranslationDraftingEnabledCheckbox);
            m_User.WaitsFor(() => m_User.AsksIsChecked(DraftGenerationPage.PreTranslationDraftingEnabledCheckbox), conditionName: "Pre-Translation Drafting Enabled to be checked");
            Thread.Sleep(TimeSpan.FromSeconds(2));

            if (false == string.IsNullOrEmpty(servalConfig))
            {
                SFTests.Log("   Set Serval Configuration");
                m_User.SetsTextOfTo(DraftGenerationPage.ServalConfiguration, servalConfig);
                m_User.ClicksOn(DraftGenerationPage.SaveServalConfigButton);
                Thread.Sleep(TimeSpan.FromSeconds(2));
            }

            SFTests.Log("   Go back to the Generate draft page.");
            m_User.ClicksOn(PageCommon.TranslateGenerateDraft);
            m_User.WaitsForUrl(DraftGenerationPage.UrlSuffix);
        }

        public void SetupDraftingProject(string projectName, string? sourceProjectName, string firstRefProject, string? secondRefProject, string draftSourceProject)
        {
            SFTests.Log("10.Verify that the user lands on the \"My Projects\" page upon successful login.");
            SFTests.Log("11.Click the \"Connect\" button for the \"Scriptureforge QA\" project.");
            SFTests.Log("12.Verify that the page is redirected to the \"Connect Paratext Project\" page.");
            SFTests.Log("13.Select the DBL resource ‘FRC97’ as the source in the ‘Source text’ field");
            SFTests.Log("14.Verify that the \"Enable Community Checking\" checkbox is checked.");
            SFTests.Log("15.Click on the \"Connect\" button.");
            SFTests.Log("16.Verify that the project is connected successfully.");
            ConnectToProject(projectName,sourceProjectName);

            SFTests.Log("17.Navigate to the \"Generate draft\" page.");
            Thread.Sleep(TimeSpan.FromSeconds(2));
            m_User.ClicksOn(PageCommon.TranslateGenerateDraft);
            m_User.WaitsForUrl(DraftGenerationPage.UrlSuffix);

            // See if this project is set up for drafting:
            Thread.Sleep(TimeSpan.FromSeconds(5));
            if (false == m_User.AsksIsVisible(DraftGenerationPage.ConfigureSourcesButton))
            {
                // Since we are not using a back-translation project, we need to enable drafting:
                SFTests.Log("   Verify that the \"Sign up for drafting\" button appeared");
                m_User.WaitsForVisible(DraftGenerationPage.SignUpForDraftingButton);

                EnableDrafting();
            }

            SFTests.Log("18.Verify that the ‘Configure sources’ button appeared on the ‘Generate back translation drafts’ page");
            m_User.WaitsForVisible(DraftGenerationPage.ConfigureSourcesButton);

            SFTests.Log("19.Click on the ‘Configure sources’ button");
            m_User.ClicksOn(DraftGenerationPage.ConfigureSourcesButton);

            SFTests.Log("20.Verify that the page redirects to Configure Draft Sources");
            m_User.WaitsForUrl(ConfigureSourcesPage.UrlSuffix);
            m_User.WaitsFor(() => m_User.GetsTextOf(ConfigureSourcesPage.Title).Contains("Configure draft sources"));

            SFTests.Log("21.Select the DBL resource ‘DHH94’ as the source in the ‘Reference’ dropdown.");
            m_User.ClicksOn(ConfigureSourcesPage.ReferenceInput(1));
            m_User.SetsTextOfTo(ConfigureSourcesPage.ReferenceInput(1), firstRefProject);
            m_User.ClicksOn(ConfigureSourcesPage.ReferenceSelection(firstRefProject), first: true);

            SFTests.Log("22.Click on the ‘Add another reference project’ button.");
            m_User.ClicksOn(ConfigureSourcesPage.AddAnotherRefButton);

            if (secondRefProject != null)
            {
                SFTests.Log("23.Select the DBL resource ‘GlossSP’ as the source in the ‘Reference’ dropdown.");
                m_User.ClicksOn(ConfigureSourcesPage.ReferenceInput(2));
                m_User.SetsTextOfTo(ConfigureSourcesPage.ReferenceInput(2), secondRefProject);
                m_User.ClicksOn(ConfigureSourcesPage.ReferenceSelection(secondRefProject), first: true);

            }
            SFTests.Log("24.Select the DBL resource ‘DHH94’ as the source in the ‘Source’ dropdown.");
            m_User.ClicksOn(ConfigureSourcesPage.SourceInput);
            m_User.SetsTextOfTo(ConfigureSourcesPage.SourceInput, draftSourceProject);
            m_User.ClicksOn(ConfigureSourcesPage.SourceSelection(draftSourceProject), first: true);

        }

    }
}