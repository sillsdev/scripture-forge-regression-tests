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

        // Default constructor is private to avoid it being used.
        private Task()
        {
        }

        // Provide the user who will be performing these tasks
        public Task (User user)
        {
            m_User = user;
        }

        public void LogsIn(string userEmail, string desiredUserName)
        {
            SFTests.Log("Trying to log in: "+ desiredUserName);

            m_User.GoesToUrl(SFTests.UrlBase);

            // Wait for Scripture Forge to decide where to go.
            Thread.Sleep(TimeSpan.FromSeconds(5));

            if (m_User.CurrentUrl.ToLower().Contains("/project"))
            {
                // Someone is logged in; lets see if it is the desired userName
                m_User.ClicksOn(PageCommon.UserMenu);
                string username = m_User.GetsTextOf(PageCommon.LoggedInAs);
                if (username != desiredUserName)
                {
                    // Log that person out and log in the right person
                    SFTests.Log("First logging out: "+ username);
                    LogsOut();
                    LogsIn(userEmail, desiredUserName);
                }
                else
                {
                    // Do nothing; we are logged in already
                    SFTests.Log(desiredUserName + " is already logged in");
                }
            }
            else if (m_User.CurrentUrl.ToLower().Contains(SFTests.UrlBase))
            {
                m_User.ClicksOn(LoginPages.LoginButton);
                // Wait for Scripture Forge to decide where to go.
                Thread.Sleep(TimeSpan.FromSeconds(5));
                if (m_User.CurrentUrl.ToLower().Contains("/project"))
                {
                    SFTests.Log("Somebody is already logged in");
                }
                else if (m_User.CurrentUrl.ToLower().Contains("auth0.com"))
                {
                    SFTests.Log("No one is logged in");
                    m_User.ClicksOn(LoginPages.WithParatextButton);
                    m_User.WaitsForUrl("paratext.org");
                    m_User.SetsTextOfTo(LoginPages.ParatextEmailInput, userEmail);
                    m_User.ClicksOn(LoginPages.ParatextSubmitButton);
                    m_User.WaitsForUrl(ProjectsPage.UrlSuffix);
                    Thread.Sleep(TimeSpan.FromSeconds(5));
                }
            }
            else
            {
                Assert.Fail($"Don't know how to log in from {m_User.CurrentUrl}");
            }

        }

        public void LogsInWithLink(string userEmail, string link)
        {
            m_User.GoesToUrl(link);
            m_User.WaitsForUrl("auth0.com");
            m_User.ClicksOn(LoginPages.SignUpWithGoogleButton);
            m_User.WaitsForUrl("accounts.google.com");
            m_User.ClicksOn(LoginPages.GoogleUserButton(userEmail));
            m_User.WaitsForUrl(SFTests.UrlBase);
            m_User.WaitsForUrl("/projects");
        }

        public void LogsOut()
        {
            // Log out
            var options = new LocatorClickOptions();
            // Sometimes the icon is almost off the screen, so specify a position instead of using the middle.
            options.Position = new Position();
            options.Position.X = 2;
            options.Position.Y = 5;
            m_User.ClicksOn(PageCommon.UserMenu, null, options);
            Thread.Sleep(TimeSpan.FromMilliseconds(100));
            bool logoutVisible = m_User.AsksIsVisible(PageCommon.LogoutButton);
            if (false == logoutVisible)
            {
                m_User.ClicksOn(PageCommon.UserMenu);
            }
            m_User.ClicksOn(PageCommon.LogoutButton);
            m_User.WaitsForUrl(SFTests.UrlBase, true);
        }


        public void DeleteCurrentProject()
        {
            // Only the Admin user can delete the project
            m_User.ClicksOn(PageCommon.UserMenu);
            string username = m_User.GetsTextOf(PageCommon.LoggedInAs);
            if (username == SFTests.Settings["AdminName"])
            {
                SFTests.Log($"\"{username}\" is deleting the project");
                m_User.ClicksOn(PageCommon.Settings);
                m_User.ClicksOn(SettingsPage.DeleteProjectButton);
                m_User.SetsTextOfTo(SettingsPage.DeleteProjectNameInput, SFTests.ProjectName);
                m_User.ClicksOn(SettingsPage.ReallyDeleteButton);

                // Give time for the notice to show
                m_User.WaitsForVisible(SettingsPage.DeletedNotification);
                m_User.ClicksOn(SettingsPage.NotificationDispatchButton);
                // bool notificationVisible = m_User.AsksIsVisible(SettingsPage.DeletedNotification);
                // if (notificationVisible)
                // {
                //     m_User.ClicksOn(SettingsPage.NotificationDispatchButton);
                // }            
            }
            else
            {
                SFTests.Log($"\"{username}\" cannot is to allowed to delete the project");
            }
        }

        public void ConnectToProject(string projectName)
        {
            m_User.ClicksOn(ProjectsPage.ConnectProjectButton);
            m_User.WaitsForUrl(ConnectProjectPage.UrlSuffix);
            m_User.ClicksOn(ConnectProjectPage.ProjectDropdown);
            m_User.ClicksOn(ConnectProjectPage.SelectProject(projectName));
            m_User.ClicksOn(ConnectProjectPage.ConnectProjectButton);
            m_User.WaitsForUrl(ProjectsPage.UrlSuffix);
        }

        public void ExpandTwisty(string iconSelectorString)
        {
            string twistState = m_User.GetsTextOf(iconSelectorString);
            if (twistState.Contains("right"))
            {
                m_User.ClicksOn(iconSelectorString);
                Thread.Sleep(TimeSpan.FromMilliseconds(500));
            }
        }

        public void SetUpTestCase(bool doDelete)
        {
            // If we don't have a project open, we will be on the ProjectsPage.
            if (doDelete && (false == m_User.CurrentUrl.EndsWith(ProjectsPage.UrlSuffix)))
            {
                // Delete the current project
                DeleteCurrentProject();
                m_User.WaitsForUrl( ProjectsPage.UrlSuffix );
            }

            SFTests.Log("In SetupTestCase, where we expect it to be the project page, the URL is: " + m_User.CurrentUrl);
            // Reconnect to our project
            ConnectToProject(SFTests.ProjectName);

            // I need to expand both the Translate and Community Checking for the Locators to work correctly
            // (It looks like it wasn't immediately ready to be checked or clicked on, so do a Sleep.)
            m_User.WaitsForVisible(PageCommon.TranslateTwisty);
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            
            ExpandTwisty(PageCommon.TranslateTwisty);
            ExpandTwisty(PageCommon.CommunityCheckingTwisty);
            
        }

        public void AddQuestion(string startRef, string endRef, string question)
        {
            SFTests.Log("   a. Navigate to the Overview page.");
            m_User.ClicksOn(PageCommon.CommunityCheckingOverview);

            // Sometimes the AddQuestion dialog didn't know what book it was working on (usually on Qa server), so add a delay:
            m_User.WaitsForVisible(CheckingPage.AddQuestionButton);
            Thread.Sleep(TimeSpan.FromMilliseconds(1000));

            SFTests.Log("   b. Click on the Add Question Button");
            m_User.ClicksOn(CheckingPage.AddQuestionButton);

            SFTests.Log("   c. Select the Scripture reference dropdown listbox");
            m_User.ClicksOn(AddQuestionDialog.StartReferenceDropdown);

            SFTests.Log("   d. Choose Book, Chapter and Verse");
            m_User.SetsTextOfTo(AddQuestionDialog.StartReferenceDropdown, startRef);
            
            SFTests.Log("   e. Choose \"End Verse\"");
            m_User.ClicksOn(AddQuestionDialog.EndReferenceDropdown);
            m_User.SetsTextOfTo(AddQuestionDialog.EndReferenceDropdown, endRef);
            
            SFTests.Log("   f. Enter the Question Text in Question field");
            string desiredQuestionText = question;
            m_User.SetsTextOfTo(AddQuestionDialog.QuestionText, desiredQuestionText);
            
            SFTests.Log("   g. Click on the Save button");
            m_User.ClicksOn(AddQuestionDialog.SaveButton);
        }

        public string GetLink()
        {
            string link = "";
            int tries = 100;    // 10 seconds if sleep is 100 ms
            do
            {
                // Do the click so we know the link is actually there.
                m_User.ClicksOn(UsersPage.CopyLinkButton);

                // Wait for the link to show up otherwise we sometimes get an empty string
                Thread.Sleep(TimeSpan.FromMilliseconds(100));

                // .Net Does not have an OS-independent way to paste from clipboard, so we get the link ourselves:
                link = m_User.GetsInputValueOf(UsersPage.ShareLinkInput);

                tries--;
            } while (string.IsNullOrEmpty(link) && (tries > 0));

            // Report what we got
            SFTests.Log("Link: " + link);

            return link;
        }

    }
}