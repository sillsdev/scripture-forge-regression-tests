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

        public void GoesToUrl(string url, bool shouldSucceed = true)
        {
            SFTests.Log("Going to URL: " + url);
            PageGotoOptions? options = new PageGotoOptions() { WaitUntil = WaitUntilState.DOMContentLoaded, Timeout = 60*1000 };
            IResponse? response= m_Page.GotoAsync(url, options).Result;
            Thread.Sleep(TimeSpan.FromSeconds(0.5));
            if (shouldSucceed)
            {
                Assert.That(response, Is.Not.Null, "Response should not be null when going to a web page.");
#pragma warning disable CS8602 // Dereference of a possibly null reference.
                // We verify that "response" is not null in the line above, so we can ignore this warning.
                SFTests.Log("Response to GoTo URL: " + response.StatusText);
                Assert.That(response.Ok, Is.True, $"Successfully went to desired URL: {url}");
#pragma warning restore CS8602 // Dereference of a possibly null reference.
            }
        }

        public void GoesBack()
        {
            m_Page.GoBackAsync().Wait();
        }

        public void ClicksOn(string selector, PageLocatorOptions? locateOptions = null, LocatorClickOptions? clickOptions = null, bool first = false)
        {
            ILocator? locator = null;
            if (first)
            {
                locator = m_Page.Locator(selector, locateOptions).First;
            }
            else
            {
                locator = m_Page.Locator(selector, locateOptions);
            }
            locator.ClickAsync(clickOptions).Wait();
            Thread.Sleep(TimeSpan.FromSeconds(0.5));
        }

        public void ClicksAt(string selector, int xOffset, int yOffset)
        {
            var box = m_Page.Locator(selector).BoundingBoxAsync().Result;
            if (box != null)
            {
                m_Page.Mouse.ClickAsync(box.X + xOffset, box.Y + yOffset).Wait();
            }
            Thread.Sleep(TimeSpan.FromSeconds(0.5));
        }

        public void QuickClicks(string selector, PageLocatorOptions? locateOptions=null, LocatorClickOptions? clickOptions=null, bool first=false)
        {
            if (first)
            {
                m_Page.Locator(selector, locateOptions).First.ClickAsync(clickOptions).Wait();

            }
            m_Page.Locator(selector, locateOptions).ClickAsync(clickOptions).Wait();
        }

        public void DragFromTo(string from, string to, PageLocatorOptions? locateOptions = null, LocatorDragToOptions? dragOptions = null)
        {
            ILocator target = m_Page.Locator(to, locateOptions);
            m_Page.Locator(from, locateOptions).ClickAsync().Wait();
            m_Page.Locator(from, locateOptions).DragToAsync(target, dragOptions).Wait();
        }

        public void ScrollTo(string selector, PageLocatorOptions? locateOptions=null, LocatorScrollIntoViewIfNeededOptions? scrollOptions=null) =>
            m_Page.Locator(selector, locateOptions).ScrollIntoViewIfNeededAsync(scrollOptions).Wait();

        public bool AsksIsChecked(string selector, PageLocatorOptions? locateOptions=null, LocatorIsCheckedOptions? checkedOptions = null) =>
            m_Page.Locator(selector, locateOptions).IsCheckedAsync(checkedOptions).Result;

        public void SetCheckedState(string selector, bool desiredState, PageLocatorOptions? locateOptions=null, LocatorSetCheckedOptions? setCheckedOptions=null)
        {
            if (m_Page.Locator(selector, locateOptions).IsCheckedAsync().Result == desiredState)
            {
                SFTests.Log("Checkbox is in the correct state already, so we won't change it");
            }
            else
            {
                SFTests.Log($"Changing checkbox to {desiredState}");
                m_Page.Locator(selector, locateOptions).SetCheckedAsync(desiredState, setCheckedOptions).Wait();
            }
        }

        public void SelectOption(string selector, string choice, PageLocatorOptions? locateOptions = null)
        {
            m_Page.Locator(selector, locateOptions).SelectOptionAsync(choice).Wait();
        }

        public bool AsksIsVisible(string selector, PageLocatorOptions? locateOptions=null, LocatorIsVisibleOptions? visibilityOptions = null, bool first=false)
        {
            if (first)
            {
                return m_Page.Locator(selector, locateOptions).First.IsVisibleAsync(visibilityOptions).Result;
            }
            return m_Page.Locator(selector, locateOptions).IsVisibleAsync(visibilityOptions).Result;
        }

        public bool AsksIsEnabled(string selector, PageLocatorOptions? locateOptions=null, LocatorIsEnabledOptions? enabledOptions = null) =>
            m_Page.Locator(selector, locateOptions).IsEnabledAsync(enabledOptions).Result;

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

        public int GetsCountOf(string selector, PageLocatorOptions? locateOptions = null)
        {
            int count = m_Page.Locator(selector, locateOptions).CountAsync().Result;
            return count;
        }

        public void ClearTextOf(string selector, PageLocatorOptions? locateOptions = null, LocatorClearOptions? textOptions = null)
        {
            ClicksOn(selector);
            Thread.Sleep(TimeSpan.FromSeconds(1));
            m_Page.Locator(selector, locateOptions).ClearAsync(textOptions).Wait();
        }

        public void SetsTextOfTo(string selector, string text, PageLocatorOptions? locateOptions=null, LocatorFillOptions? textOptions = null) =>
            m_Page.Locator(selector, locateOptions).FillAsync(text, textOptions).Wait();

        /// <summary>
        /// Fills in a value that must stay out of the logs and test results, such as a password.
        /// Playwright's error for a failed fill quotes the value, so the error is rethrown without it.
        /// </summary>
        public void SetsSecretTextOfTo(string selector, string secret, LocatorFillOptions? textOptions = null)
        {
            try
            {
                m_Page.Locator(selector).FillAsync(secret, textOptions).Wait();
            }
            catch (Exception e)
            {
                // Not passed as the inner exception, because NUnit reports those too.
                throw new Exception($"Could not fill in {selector}: {e.GetBaseException().Message.Replace(secret, "***")}");
            }
        }


        // For some reason, the FillAsync quit working when entering scripture verse content,
        // so this approach is being used.
        public void PressKeysOn(string selector, string text, PageLocatorOptions? locateOptions = null, LocatorPressOptions? textOptions = null)
        {
            m_Page.Locator(selector, locateOptions).ClickAsync().Wait();
            foreach (char c in text)
            {
                m_Page.Keyboard.DownAsync(c.ToString()).Wait();
                m_Page.Keyboard.UpAsync(c.ToString()).Wait();
            }
            // Press a tab key so that the last few characters actually get entered.
            m_Page.Keyboard.DownAsync("Tab").Wait();
            m_Page.Keyboard.UpAsync("Tab").Wait();
        }

        public void PressKey(char c)
        {
                m_Page.Keyboard.DownAsync(c.ToString()).Wait();
                m_Page.Keyboard.UpAsync(c.ToString()).Wait();
        }


        public void PressKey(string s, string? shift=null)
        {
            if (shift != null)
            {
                m_Page.Keyboard.DownAsync(shift).Wait();
            }
            m_Page.Keyboard.DownAsync(s).Wait();
            m_Page.Keyboard.UpAsync(s).Wait();
            if (shift != null)
            {
                m_Page.Keyboard.UpAsync(shift).Wait();
            }
        }


        public void AddsTextTo(string selector, string text, PageLocatorOptions? locateOptions=null)
        {
            var locator = m_Page.Locator(selector, locateOptions);
            locator.ClickAsync().Wait();
            locator.PressAsync("End").Wait();
            locator.PressSequentiallyAsync(text).Wait();
        }


        public void WaitsForUrl(string urlSubset, bool exactMatch = false, int waitSeconds = 30)
        {
            string desiredUrl = urlSubset.ToLower();
            if (exactMatch)
            {
                WaitsFor(() => CurrentUrl.ToLower() == desiredUrl, waitSeconds, $"URL to equal {urlSubset}");
            }
            else
            {
                WaitsFor(() => CurrentUrl.ToLower().Contains(desiredUrl), waitSeconds, $"URL to contain {urlSubset}");
            }
        }


        public void WaitsForVisible(string selector, PageLocatorOptions? locateOptions = null, int waitSeconds = 30)
        {
            WaitsFor(() => m_Page.Locator(selector, locateOptions).First.IsVisibleAsync().Result, waitSeconds, "Locator to be visible");
        }


        public void WaitsForNotVisible(string selector, PageLocatorOptions? locateOptions = null, int waitSeconds = 30)
        {
            WaitsFor(() => m_Page.Locator(selector, locateOptions).First.IsVisibleAsync().Result == false, waitSeconds, "Locator to be NOT visible");
        }


        public void WaitsFor(Func<bool> f, int timeoutSeconds = 30, string? conditionName = null, bool failIfTimeout = true)
        {
            string condition = conditionName == null ? "condition to be met" : conditionName;
            DateTime start = DateTime.Now;
            DateTime end = start + TimeSpan.FromSeconds(timeoutSeconds);
            // Wait up to timeoutSeconds, checking every 1/10 second
            int tries = 1;
            while (DateTime.Now < end)
            {
                if (f())
                {
                    var duration = DateTime.Now - start;
                    SFTests.Log($"     It took {tries} tries and {duration.TotalSeconds} seconds for {condition}.");
                    return;
                }
                Thread.Sleep(TimeSpan.FromMilliseconds(100));
                tries++;
            }
            if (failIfTimeout)
            {
                Assert.Fail($"Timed out waiting for {condition}");
            }
            else
            {
                throw new Exception($"Timeout waiting for {condition}");
            }
        }

        public bool ClickAndWaitWithRetry(string button, LocatorClickOptions options, Func<bool> f, int timeoutSeconds = 30, string? conditionName = null)
        {
            SFTests.Log("Wait for button to be ready to click");
            // Just do actionability checks (attempt to fix clicking not taking effect)
            options.Trial = true;
            ClicksOn(button, null, options);
            Thread.Sleep(TimeSpan.FromSeconds(2));

            options.Trial = false;
            SFTests.Log("Do the click");
            ClicksOn(button, null, options);
            SFTests.Log($"Wait for {conditionName}");
            bool tryAgain = false;
            try
            {
                WaitsFor(f, timeoutSeconds, conditionName, false);
            }
            catch
            {
                if (AsksIsVisible(button))
                {
                    tryAgain = true;
                }
                else
                {
                    SFTests.Log("Condition not met, but button is gone so we can't retry.");
                    return false;
                }
            }
            if (tryAgain)
            {
                try
                {
                    SFTests.Log("It seems the click didn't take, so click again.");
                    ClicksOn(button, null, options);
                    SFTests.Log($"Wait again for {conditionName}");
                    WaitsFor(f, timeoutSeconds, conditionName);
                }
                catch
                {
                    SFTests.Log("It seems the click didn't take the second time, so give up.");
                    return false;
                }
            }
            return true;
        }

        public void RefreshesPage()
        {
            m_Page.ReloadAsync().Wait();
        }

    }
}
