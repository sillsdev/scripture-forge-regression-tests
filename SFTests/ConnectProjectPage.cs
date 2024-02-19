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
        public static string TranslationSuggestionsClickTarget = "//mat-checkbox[@id='translation-suggestions-checkbox']/label";
        public static string CommunityCheckingCheckbox = "//mat-checkbox[@id='checking-checkbox']";


        static public void NavigateToConnectToProject(User user)
        {
            SFTests.Log("   a.Verify the URL included as “Connect - Project” or existing “project” page");
            user.WaitsForUrl("/projects/");

            // We seem to need to click on a project so projects show up as possible "source projects"
            SFTests.Log("   b.Click on a project");
            user.ClicksOn(PageCommon.ProjectDropdown);
            Thread.Sleep(TimeSpan.FromSeconds(2));
            user.ClicksOn(PageCommon.ProjectSelect("grcBYZ"));
            Thread.Sleep(TimeSpan.FromSeconds(2));

            SFTests.Log("   c.Click on a different project");
            user.ClicksOn(PageCommon.ProjectDropdown);
            Thread.Sleep(TimeSpan.FromSeconds(2));
            user.ClicksOn(PageCommon.ProjectSelect("kudNT"));
            Thread.Sleep(TimeSpan.FromSeconds(2));

            SFTests.Log("   d.Navigate to the “Connect - Project” page");
            user.ClicksOn(PageCommon.ProjectDropdown);
            Thread.Sleep(TimeSpan.FromSeconds(2));
            user.ClicksOn(PageCommon.ConnectToProject);
            user.WaitsForUrl(ConnectProjectPage.UrlSuffix);

            // All too often, the "source" field is empty, so attempt some things to get it populated:
            SFTests.Log("   e.Click on a few things to get \"Source\" field populated");
            Thread.Sleep(TimeSpan.FromSeconds(2));
            user.ClicksOn(PageCommon.UserMenu);
            user.ClicksOn(PageCommon.ProjectHomeButton);
            user.ClicksOn(PageCommon.ProjectDropdown);
            Thread.Sleep(TimeSpan.FromSeconds(2));
            user.ClicksOn(PageCommon.ConnectToProject);
            user.WaitsForUrl(ConnectProjectPage.UrlSuffix);
        }

        static public void SelectSourceProject(User user, string projectName)
        {
            SFTests.Log("   Select a project from the “Paratext Project” list box");
            SFTests.Log("   Verify the Dropdown list box is displayed with a list of projects");
            user.ClicksOn(ConnectProjectPage.ProjectDropdown);

            SFTests.Log("   Select the Paratext project in the dropdown list box");
            user.ClicksOn(ConnectProjectPage.SelectProject(projectName));

            // Wait for dropdown to go away, so Playwright doesn't see two "mat-option[1]" elements later:
            LocatorWaitForOptions hidden = new LocatorWaitForOptions() { State = WaitForSelectorState.Hidden };
            user.WaitsForVisible(ConnectProjectPage.SelectProject(projectName), null, hidden);

            SFTests.Log("   Verify the Project Settings section is displayed");
            user.WaitsFor(() => user.GetsTextOf(ConnectProjectPage.ProjectSettingsHeader) == "Project Settings");

            SFTests.Log("   Verify the Source text field is displayed");
            user.WaitsForVisible(ConnectProjectPage.SourceTextInput);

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


    }
}
