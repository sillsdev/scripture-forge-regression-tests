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

        public void SetCheckedState(string selector, bool desiredState, PageLocatorOptions? locateOptions=null, LocatorSetCheckedOptions? setCheckedOptions=null) =>
            m_Page.Locator(selector, locateOptions).SetCheckedAsync(desiredState, setCheckedOptions).Wait();

        public bool AsksIsVisible(string selector, PageLocatorOptions? locateOptions=null, LocatorIsVisibleOptions? visibilityOptions = null) =>
            m_Page.Locator(selector, locateOptions).IsVisibleAsync(visibilityOptions).Result;

        public string GetsTextOf(string selector, PageLocatorOptions? locateOptions=null, LocatorTextContentOptions? textOptions = null)
        {
            var text = m_Page.Locator(selector, locateOptions).TextContentAsync(textOptions).Result;
            return (text == null) ? "" : text;
        }

        public string GetsContent()
        {
            string content = m_Page.ContentAsync().Result;
            return (content == null) ? "" : content;
        }

        public string GetsAttributeOf(string selector, string attributeName, PageLocatorOptions? locateOptions=null, LocatorGetAttributeOptions? attrOptions=null)
        {
            string? attributeValue = m_Page.Locator(selector, locateOptions).GetAttributeAsync(attributeName, attrOptions).Result;
            return (attributeValue == null) ? "" : attributeValue;
        }

        public string GetsInputValueOf(string selector, PageLocatorOptions? locateOptions=null)
        {
            var text = m_Page.Locator(selector, locateOptions).InputValueAsync().Result;
            return (text == null) ? "" : text;
        }

        public void SetsTextOfTo(string selector, string text, PageLocatorOptions? locateOptions=null, LocatorFillOptions? textOptions = null) =>
            m_Page.Locator(selector, locateOptions).FillAsync(text, textOptions).Wait();


        public void WaitsForUrl(string urlSubset, bool exactMatch = false)
        {
            for (int i=0; i<300; i++)
            {
                string currentUrl = CurrentUrl.ToLower();
                if (exactMatch)
                {
                    if (currentUrl == urlSubset.ToLower())
                    {
                        return;
                    }
                }
                else
                {
                    if (currentUrl.Contains(urlSubset.ToLower()))
                    {
                        return;
                    }
                }
                Thread.Sleep(TimeSpan.FromMilliseconds(100));
            }
            Assert.Fail($"URL {urlSubset} did not appear");
        }

        public void WaitsForVisible(string selector, PageLocatorOptions? locateOptions=null, LocatorWaitForOptions? options = null) =>
            m_Page.Locator(selector, locateOptions).WaitForAsync(options).Wait();

        public void WaitsFor(Func<bool> f)
        {
            // Wait up to 30 seconds, checking every 1/10 second
            int tries = 300;
            while (tries > 0)
            {
                if (f())
                {
                    return;
                }
                Thread.Sleep(TimeSpan.FromMilliseconds(100));
                tries--;
            }
            Assert.Fail("Timed out waiting for condition");
        }

    }
}
