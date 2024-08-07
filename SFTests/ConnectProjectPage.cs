using System.Threading;
using System;
using Microsoft.Playwright;
using NUnit.Framework;

namespace SFTests
{
    /// <summary>
    /// This class holds xpaths for items on the Connect Project page.
    /// </summary>
    public static class ConnectProjectPage
    {
        public const string UrlSuffix = "/connect-project";
        public static string ProjectDropdown = $"//*[@id='project-select']/div";
        public static string SelectProject(string project) => $"//mat-option/span[contains(text(), '{project}')]";
        public static string ConnectProjectButton = $"id=connect-submit-button";

        public static string ProjectSettingsHeader = "//mat-card-title";
        public static string SourceTextInput = "//input[@type='text']";
        public static string SourceTextSelector(int i) => $"//mat-option[{i}]";
        public static string TranslationSuggestionsCheckState = "//mat-checkbox[@id='translation-suggestions-checkbox']";
        public static string TranslationSuggestionsClickTarget = "//mat-checkbox[@id='translation-suggestions-checkbox']//label";
        public static string CommunityCheckingCheckbox = "//mat-checkbox[@id='checking-checkbox']";


        static public void NavigateToConnectToProject(User user)
        {
            SFTests.Log("   a.Verify the URL included as “Connect - Project” or existing “project” page");
            user.WaitsFor(() => user.CurrentUrl.EndsWith(ProjectsPage.UrlSuffix));

            SFTests.Log("   b.Wait for our project to show up.");
            user.WaitsForVisible(ProjectsPage.ProjectName(SFTests.Settings["ProjectName"]));
            Thread.Sleep(TimeSpan.FromSeconds(2));

            SFTests.Log("   c.Determine if our project is connected or not");
            if (user.AsksIsVisible(ProjectsPage.ConnectProjectButton))
            {
                SFTests.Log("   d.Connect to our project");
                user.ClicksOn(ProjectsPage.ConnectProjectButton);
            }
            else
            {
                SFTests.Log("   d.Open our already connected project");
                user.ClicksOn(ProjectsPage.OpenProjectButton(1));
            }
            SFTests.Log("   e.Wait for the connect page to open");
            user.WaitsForUrl(ConnectProjectPage.UrlSuffix);
        }

        static public void SelectSourceProject(User user, string projectName, bool alsoDropdown = true)
        {
            SFTests.Log("   Select a project from the “Paratext Project” list box");
            SFTests.Log("   Verify the Dropdown list box is displayed with a list of projects");
            user.ClicksOn(ConnectProjectPage.ProjectDropdown);

            SFTests.Log("   Select the Paratext project in the dropdown list box");
            user.ClicksOn(ConnectProjectPage.SelectProject(projectName));

            // Wait for dropdown to go away, so Playwright doesn't see two "mat-option[1]" elements later:
            LocatorWaitForOptions hidden = new LocatorWaitForOptions() { State = WaitForSelectorState.Hidden, Timeout = 120 * 1000 };
            user.WaitsForVisible(ConnectProjectPage.SelectProject(projectName), null, hidden);

            SFTests.Log("   Verify the Project Settings section is displayed");
            user.WaitsFor(() => user.GetsTextOf(ConnectProjectPage.ProjectSettingsHeader) == "Project Settings");

            SFTests.Log("   Verify the Source text field is displayed");
            user.WaitsForVisible(ConnectProjectPage.SourceTextInput);

            if (alsoDropdown)
            {
                GetSourceProjectDropdownReady(user);
            }

        }

        static public void GetSourceProjectDropdownReady(User user)
        {
            SFTests.Log("   Select the source Project in the Source text field");
            bool readyToClick = false;
            for (int retry = 10; retry > 0; retry--)
            {
                Thread.Sleep(TimeSpan.FromSeconds(0.5));
                user.ClicksOn(ConnectProjectPage.SourceTextInput);
                user.SetsTextOfTo(ConnectProjectPage.SourceTextInput, " ");
                Thread.Sleep(TimeSpan.FromSeconds(0.5));
                user.SetsTextOfTo(ConnectProjectPage.SourceTextInput, "");
                Thread.Sleep(TimeSpan.FromSeconds(0.5));
                if (user.AsksIsVisible(ConnectProjectPage.SourceTextSelector(1)))
                {
                    readyToClick = true;
                    break;
                }
                SFTests.Log("   Retrying getting a source project to show up.");

                // Click somewhere else before clicking the dropdown again
                user.ClicksOn(ConnectProjectPage.ProjectSettingsHeader);
            }
            Assert.That(readyToClick, Is.True, "Source project shows up");
        }

        static public bool VerifyProjectConnected(User user, string projectName)
        {
            bool projectLoaded = false;
            for (double timeToAppear = 0.0; timeToAppear < 600 * 10; timeToAppear++)      // 10 minutes in 100 ms
            {
                if (user.AsksIsVisible(PageCommon.ProjectName))
                {
                    if (user.GetsTextOf(PageCommon.ProjectName).Contains(projectName))
                    {
                        SFTests.Log($"   It took {timeToAppear / 10.0} seconds to connect to the project.");
                        projectLoaded = true;
                        break;
                    }
                }
                Thread.Sleep(TimeSpan.FromMilliseconds(100));
            }

            if (false == projectLoaded)
            {
                SFTests.Log("We waiting 10 minutes and the project never connected.");
            }

            return projectLoaded;
        }

    }
}
