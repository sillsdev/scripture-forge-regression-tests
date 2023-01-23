using System;
using System.Threading;

using Microsoft.Playwright;
using NUnit.Framework;


namespace SFTests
{
    /// <summary>
    /// This class provides the methods for a user to interact with a page/tab in the browser.
    /// </summary>
    public class User
    {
        private IPage m_Page;

        /// <summary>
        /// Constructs the User instance
        /// </summary>
        /// <param name="page">The browser page/tab to use for this user.</param>
        public User(IPage page)
        {
            m_Page = page;
        }

        public string CurrentUrl => m_Page.Url;

        public IResponse? GoesToUrl(string url, PageGotoOptions? options=null)
        {
            return m_Page.GotoAsync(url, options).Result;
        }

        public void ClicksOn(string selector, PageLocatorOptions? locateOptions=null, LocatorClickOptions? clickOptions=null) =>
            m_Page.Locator(selector, locateOptions).ClickAsync(clickOptions).Wait();

        public void ScrollTo(string selector, PageLocatorOptions? locateOptions=null, LocatorScrollIntoViewIfNeededOptions? scrollOptions=null) =>
            m_Page.Locator(selector, locateOptions).ScrollIntoViewIfNeededAsync(scrollOptions).Wait();

        public void FillsInputWith(string selector, string text, PageLocatorOptions? locateOptions=null, LocatorFillOptions? fillOptions = null) =>
            m_Page.Locator(selector, locateOptions).FillAsync(text, fillOptions);

        public bool AsksIsChecked(string selector, PageLocatorOptions? locateOptions=null, LocatorIsCheckedOptions? checkedOptions = null) =>
            m_Page.Locator(selector, locateOptions).IsCheckedAsync(checkedOptions).Result;

        public bool AsksIsVisible(string selector, PageLocatorOptions? locateOptions=null, LocatorIsVisibleOptions? visibilityOptions = null) =>
            m_Page.Locator(selector, locateOptions).IsVisibleAsync(visibilityOptions).Result;

        public string GetsTextOf(string selector, PageLocatorOptions? locateOptions=null, LocatorTextContentOptions? textOptions = null)
        {
            var text = m_Page.Locator(selector, locateOptions).TextContentAsync(textOptions).Result;
            return (text == null) ? "" : text;
        }
        public void SetsTextOfTo(string selector, string text, PageLocatorOptions? locateOptions=null, LocatorFillOptions? textOptions = null) =>
            m_Page.Locator(selector, locateOptions).FillAsync(text, textOptions).Wait();

        // public IResponse? WaitsForUrl(string url, PageWaitForNavigationOptions? options = null) =>
        //     m_Page.WaitForNavigationAsync( new PageWaitForNavigationOptions {UrlString=url}).Result;

        // public IResponse? WaitsForUrl(Regex urlRegex, PageWaitForNavigationOptions? options = null) =>
        //     m_Page.WaitForNavigationAsync( new PageWaitForNavigationOptions {UrlRegex=urlRegex}).Result;
        public void WaitsForUrl(string urlSubset)
        {
            for (int i=0; i<300; i++)
            {
                string currentUrl = CurrentUrl.ToLower();
                if (currentUrl.Contains(urlSubset.ToLower()))
                {
                    return;
                }
                Thread.Sleep(TimeSpan.FromMilliseconds(100));
            }
            Assert.Fail($"URL {urlSubset} did not appear");
        }

        public void WaitsForVisible(string selector, PageLocatorOptions? locateOptions=null, LocatorWaitForOptions? options = null) =>
            m_Page.Locator(selector, locateOptions).WaitForAsync(options).Wait();

        public void LogsIn()
        {
            GoesToUrl(SFTests.UrlBase);

            // Wait for Scripture Forge to decide where to go.
            Thread.Sleep(TimeSpan.FromSeconds(5));

            if (m_Page.Url.ToLower().Contains("/project"))
            {
                // We are already logged in
            }
            else if (m_Page.Url.ToLower().Contains(SFTests.UrlBase))
            {
                ClicksOn(LoginPages.LoginButton);
                WaitsForUrl("auth0.com");
                ClicksOn(LoginPages.WithParatextButton);
                WaitsForUrl("paratext.org");
                SetsTextOfTo(LoginPages.ParatextEmailInput, "SFTesterA@gmail.com");
                ClicksOn(LoginPages.ParatextSubmitButton);
                WaitsForUrl(ProjectsPage.UrlSuffix);
            }
            else
            {
                Assert.Fail($"Don't know how to log in from {m_Page.Url}");
            }

        }

        public void LogsOut()
        {
            // Log out
            ClicksOn(PageCommon.UserMenu);
            bool logoutVisible = AsksIsVisible(PageCommon.LogoutButton);
            if (false == logoutVisible)
            {
                ClicksOn(PageCommon.UserMenu);
            }
            ClicksOn(PageCommon.LogoutButton);
            WaitsForUrl(SFTests.UrlBase);
        }

        public void DeleteCurrentProject()
        {
            ClicksOn(PageCommon.Settings);
            ClicksOn(SettingsPage.DeleteProjectButton);
            SetsTextOfTo(SettingsPage.DeleteProjectNameInput, SFTests.ProjectName);
            ClicksOn(SettingsPage.ReallyDeleteButton);

            // Give time for the notice to show
            Thread.Sleep(TimeSpan.FromSeconds(2));
            bool notificationVisible = AsksIsVisible(SettingsPage.DeletedNotification);
            if (notificationVisible)
            {
                ClicksOn(SettingsPage.NotificationDispatchButton);
            }            
        }

        public void ConnectToProject(string projectName)
        {
            ClicksOn(ProjectsPage.ConnectProjectButton);
            WaitsForUrl(ConnectProjectPage.UrlSuffix);
            ClicksOn(ConnectProjectPage.ProjectDropdown);
            ClicksOn(ConnectProjectPage.SelectProject(projectName));
            ClicksOn(ConnectProjectPage.ConnectProjectButton);
            WaitsForUrl(ProjectsPage.UrlSuffix);
        }
    }
}
