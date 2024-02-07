using System.Threading;
using System;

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

        // Translate overview page:
        //      Progress bar: //mat-progress-bar[contains class: mat-progress-bar--closed] when not showing progress
        //      Retrain button: //button[@id='retrain-button']
        //      Segment count: //span[@class='engine-card-segments-count']

        // Translate Book page:
        // verse content: //div[@id='target-text-area']//div[@class='ql-editor']//usx-segment[{verse}]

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

    }
}
