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
        private Task() {  }

        // Provide the user who will be performing these tasks
        public Task (User user)
        {
            m_User = user;
        }

        public void LogsIn(string userEmail, string desiredUserName)
        {
            Console.WriteLine("Trying to log in: "+ desiredUserName);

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
                    Console.WriteLine("First logging out: "+ username);
                    LogsOut();
                    LogsIn(userEmail, desiredUserName);
                }
                else
                {
                    // Do nothing; we are logged in already
                    Console.WriteLine(desiredUserName + " is already logged in");
                }
            }
            else if (m_User.CurrentUrl.ToLower().Contains(SFTests.UrlBase))
            {
                m_User.ClicksOn(LoginPages.LoginButton);
                m_User.WaitsForUrl("auth0.com");
                m_User.ClicksOn(LoginPages.WithParatextButton);
                m_User.WaitsForUrl("paratext.org");
                m_User.SetsTextOfTo(LoginPages.ParatextEmailInput, userEmail);
                m_User.ClicksOn(LoginPages.ParatextSubmitButton);
                m_User.WaitsForUrl(ProjectsPage.UrlSuffix);
            }
            else
            {
                Assert.Fail($"Don't know how to log in from {m_User.CurrentUrl}");
            }

        }

        public void LogsOut()
        {
            // Log out
            m_User.ClicksOn(PageCommon.UserMenu);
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
                Console.WriteLine($"\"{username}\" is deleting the project");
                m_User.ClicksOn(PageCommon.Settings);
                m_User.ClicksOn(SettingsPage.DeleteProjectButton);
                m_User.SetsTextOfTo(SettingsPage.DeleteProjectNameInput, SFTests.ProjectName);
                m_User.ClicksOn(SettingsPage.ReallyDeleteButton);

                // Give time for the notice to show
                m_User.WaitsForVisible(SettingsPage.DeletedNotification);
                m_User.ClicksOn(SettingsPage.NotificationDispatchButton);
                // Thread.Sleep(TimeSpan.FromSeconds(2));
                // bool notificationVisible = m_User.AsksIsVisible(SettingsPage.DeletedNotification);
                // if (notificationVisible)
                // {
                //     m_User.ClicksOn(SettingsPage.NotificationDispatchButton);
                // }            
            }
            else
            {
                Console.WriteLine($"\"{username}\" cannot is to allowed to delete the project");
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

        public void SetUpTestCase(bool doDelete)
        {
            // If we don't have a project open, we will be on the ProjectsPage.
            if (doDelete && (false == m_User.CurrentUrl.EndsWith(ProjectsPage.UrlSuffix)))
            {
                // Delete the current project
                DeleteCurrentProject();
                m_User.WaitsForUrl( ProjectsPage.UrlSuffix );
            }

            Console.WriteLine("In SetupTestCase, where we expect it to be the project page, the URL is: " + m_User.CurrentUrl);
            // Reconnect to our project
            ConnectToProject(SFTests.ProjectName);

            // I need to expand both the Translate and Community Checking for the Locators to work correctly
            // (It looks like it wasn't immediately ready to be checked or clicked on, so do a Sleep.)
            m_User.WaitsForVisible(PageCommon.TranslateIcon);
            Thread.Sleep(TimeSpan.FromMilliseconds(500));
            
            string twistState = m_User.GetsTextOf(PageCommon.TranslateIcon);
            if (twistState.Contains("right"))
            {
                m_User.ClicksOn(PageCommon.TranslateIcon);
            }
            
            twistState = m_User.GetsTextOf(PageCommon.CommunityCheckingIcon);
            if (twistState.Contains("right"))
            {
                m_User.ClicksOn(PageCommon.CommunityCheckingIcon);
            }
            
        }

        public void AddQuestion(string startRef, string endRef, string question)
        {
            // 1. Navigate to the Overview page.
            m_User.ClicksOn(PageCommon.CommunityCheckingOverview);

            // 2. Click on the Add Question Button
            m_User.ClicksOn(CheckingPage.AddQuestionButton);

            // 3. Select the Scripture reference dropdown listbox
            m_User.ClicksOn(AddQuestionDialog.StartReferenceDropdown);

            // 4. Choose Book, Chapter and Verse
            m_User.SetsTextOfTo(AddQuestionDialog.StartReferenceDropdown, startRef);
            
            // 5. Choose “End Verse”
            m_User.ClicksOn(AddQuestionDialog.EndReferenceDropdown);
            m_User.SetsTextOfTo(AddQuestionDialog.EndReferenceDropdown, endRef);
            
            // 6. Enter the Question Text in Question field
            string desiredQuestionText = question;
            m_User.SetsTextOfTo(AddQuestionDialog.QuestionText, desiredQuestionText);
            
            // 7. Click on the Save button
            m_User.ClicksOn(AddQuestionDialog.SaveButton);
        }

    }
}