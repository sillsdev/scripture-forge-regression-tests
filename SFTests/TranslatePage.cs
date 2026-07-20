
using System.Threading;
using System;
using NUnit.Framework;
using System.Net.NetworkInformation;
using Microsoft.Playwright;

namespace SFTests
{
    internal class TranslatePage
    {
        public static string UrlSuffix = "/translate";

        // Overview
        public static string ProgressArea = "//mat-card[1]";
        public static string BookName(int bookNum) => ProgressArea + $"//mat-list-item[{bookNum}]/span/span[1]";
        public static string BookStatus(int bookNum) => ProgressArea + $"//mat-list-item[{bookNum}]/span/span[2]";

        // Edit and Review
        public static string BookSelector = "//mat-select[@panelclass='book-select-menu']";
        public static string SelectedBookName = BookSelector + "//*[contains(@class,'mat-mdc-select-min-line')]";
        public static string BookInDropDown(int n) => $"//mat-option[{n}]//span[@class='mdc-list-item__primary-text']";
        public static string SelectBook(string book) => $"//span[@class='mdc-list-item__primary-text'][text()='{book}']";
        public static string ChapterSelector = "//mat-select[@panelclass='chapter-select-menu']";
        public static string SelectChapter(int chap) => $"//span[@class='mdc-list-item__primary-text'][text()='{chap}']";
        public static string PreviousChapter = "//mat-icon[text()= 'keyboard_arrow_left']/ancestor::button";
        public static string NextChapter = "//mat-icon[text()= 'keyboard_arrow_right']/ancestor::button";
        public static string TranslatorSettings = "//button[@id='settings-btn']";
        public static string ShareButton = "//button[@id='share-btn']";

        // Insights
        public static string InsightStatusIndicator = "app-lynx-insight-status-indicator";
        public static string InsightWarningCount = "//span[@class='warning']";
        public static string InsightErrorCount = "//span[@class='error']";
        public static string InsightsPanel = "//app-lynx-insights-panel";
        public static string InsightsChapterTab = "//div[@role='tab']//span[contains(text(),'Chapter')]";
        public static string InsightsBookTab = "//div[@role='tab']//span[contains(text(),'Book')]";
        public static string InsightsProjectTab = "//div[@role='tab']//span[contains(text(),'Project')]";
        public static string VisibilityButton = "//app-lynx-insights-panel-header//button";
        public static string VisibilityOptions = "//div[@class='mat-mdc-menu-content']";
        public static string VisibilityNoticesOption = "//div[@class='mat-mdc-menu-content']//span[contains(text(),'Notices')]";
        public static string VisibilityWarningsOption = "//div[@class='mat-mdc-menu-content']//span[contains(text(),'Warnings')]";
        public static string VisibilityErrorsOption = "//div[@class='mat-mdc-menu-content']//span[contains(text(),'Errors')]";
        public static string VisibilitySeverityOption = "//div[@class='mat-mdc-menu-content']//span[contains(text(),'Severity')]";
        public static string VisibilityAppearanceOption = "//div[@class='mat-mdc-menu-content']//span[contains(text(),'Appearance')]";
        public static string ProblemTypes = "//mat-tree-node";
        public static string ProblemType(int n) => $"//mat-tree-node[{n}]";
        public static string ErrorGroup = "//mat-icon[contains(@class,'error')]";
        public static string WarningGroup = "//mat-icon[contains(@class,'warning')]";
        public static string ProblemGroups = "//mat-tree//div/mat-icon";
        public static string ProblemGroup(int n) => $"//mat-tree-node[{n}]//div/mat-icon";
        public static string Problem(int n) => $"//mat-tree-node[@aria-level='2'][{n}]";

        // QuickFix
        public static string QuickFixWarningDialog = "app-lynx-insight-overlay";

        // The major panes:
        public static string SourcePane = "//*[@id='source-text-area']";
        public static string TargetPane = "//*[@id='target-text-area']";

        // The tabs:
        private static string ProjectTab = "//app-tab-header[1]";
        private static string AddTab = "//app-tab-header[contains(@class,'add-tab')]";
        private static string CloseTab(int n) => $"//app-tab-header[{n}]/button";

        public static string SourceProjectTab = SourcePane + ProjectTab;
        public static string SourceAddTab = SourcePane + AddTab;
        public static string SourceCloseTab(int n) => SourcePane + CloseTab(n);

        public static string TargetProjectTab = TargetPane + ProjectTab;
        public static string TargetAddTab = TargetPane + AddTab;
        public static string TargetCloseTab(int n) => TargetPane + CloseTab(n);
        public static string AddTabBackdrop = "//div[contains(@class,'cdk-overlay-backdrop')]";

        public static string BiblicalTermsChoice = "//*[text() = 'Biblical Terms']//ancestor::button";
        public static string HistoryChoice = "//*[text() = 'History']//ancestor::button";
        public static string ResourceChoice = "//*[text() = 'Resource...']//ancestor::button";
        public static string NoChoice = "//*[text()='No tabs available.']";

        public static string BiblicalTermsTab = "//*[@data-mat-icon-name='biblical_terms']//ancestor::app-tab-header";
        public static string HistoryTab = "//mat-icon[text()='history']";
        public static string ResourceTab(string name) => $"//div[contains(text(),'{name}')]";

        public static string TabTooltipIdHolder(string pane, int tabNumber) => $"//div[@id='{pane}']//app-tab-header[{tabNumber}]/div";
        public static string ToolTipIdAttribute = "aria-describedby";
        public static string ToolTipLookup(string id) => $"//div[@id='{id}']";

        public static string TargetChapterNumber = TargetPane + "//usx-chapter/span";
        public static string MobileTargetChapterNumber = TargetPane + "//app-tab-body[2]//usx-chapter/span";
        public static string TargetBook = TargetPane + "//usx-book";

        // This may show up for different reasons:
        public static string AppNotice = "//app-notice";
        public static string WarningNotice = "//*[@class='notice-content']";

        // Text and markup in panes:
        public static string ChapterNumberText = "//usx-chapter/span";
        public static string SourceVerseText(int chapter, int verse) => SourcePane + $"//app-tab-body[@class='active']//usx-segment[@data-segment = 'verse_{chapter}_{verse}']";
        public static string TargetVerseText(int chapter, int verse) => TargetPane + $"//app-tab-body[@class='active']//usx-segment[@data-segment = 'verse_{chapter}_{verse}']";
        public static string TargetSegment(string segment) => TargetPane + $"//app-tab-body[@class='active']//usx-segment[@data-segment = '{segment}']";
        public static string TargetVerseText(int chapter, string verse) => TargetPane + $"//app-tab-body[@class='active']//usx-segment[contains(@data-segment, 'verse_{chapter}_{verse}')]";
        public static string SourceVerseNote(int chapter, int verse, int note=1) => SourceVerseText(chapter, verse) + $"//display-note[{note}]";
        public static string TargetVerseNote(int chapter, int verse, int note=1) => TargetVerseText(chapter, verse) + $"//display-note[{note}]";
        public static string TargetVerseNote(int chapter, string verse, int note = 1) => TargetVerseText(chapter, verse) + $"//display-note[{note}]";
        public static string TargetSfmSegment(string id) => TargetPane + $"//usx-segment[@data-segment='{id}']";

        // Adding comments to Scripture text:
        public static string AddCommentButton = "//mat-icon[text()='add_comment']/ancestor::button";

        // These work for comments in Scripture text and notes in Biblical Terms:
        public static string AddCommentDialogTitle = "//h1";
        public static string AddCommentLabel = "//mat-label[text()='Your comment']";
        public static string AddCommentTextArea = "//textarea";
        public static string CommentCloseButton = "//mat-dialog-actions//button[contains(@class,'close-button')]";
        public static string CommentSaveButton = "//mat-dialog-actions//mat-button-toggle[contains(@class,'save-button')]";
        public static string CommentSaveOptionsButton = "//mat-dialog-actions//mat-button-toggle[contains(@class,'save-options-trigger')]";
        public static string CommentSaveAndResolveButton = "//*[text() = 'Save and resolve']";
        public static string CommentEditButton = "//button[contains(@class,'edit-button')]";
        public static string CommentDeleteButton = "//button[contains(@class,'delete-button')]";
        public static string CommentStateIcon = "//div[@class='note']//img";
        public static string CommentTimeStamp = "//*[@class='date-created']";
        public static string NoteText(int note) => $"//div[@class='note'][{note}]//div[@class='note-content']";

        // This is in the popup when clicking on the VerseNote in the text:
        public static string NotesDialog = "//mat-dialog-content";
        public static string NotesMenu = NotesDialog + "//*[@id='text-menu-button']";
        public static string NotesShowChangesMenuItem = "//*[contains(text(), 'Show changes')]";
        public static string NotesHideChangesMenuItem = "//*[contains(text(), 'Hide changes')]";
        public static string NotesVerseParts = NotesDialog + "//*[@class='text']/div";
        public static string NotesArea = NotesDialog + "//*[contains(@class,'notes')]";
        public static string NoteArea = NotesArea + "/div[1]";
        public static string CommentArea = NotesArea + "/div[2]";
        public static string NoteTextText = NoteArea + "//*[@class='note-content']";
        public static string NoteTextUserName = NoteArea + "//*[@class='user-name']";
        public static string NoteTextDate = NoteArea + "//*[@class='date-created']";
        public static string NoteCommentText = CommentArea + "//*[@class='note-content']";
        public static string NoteCommentUserName = CommentArea + "//*[@class='user-name']";
        public static string NoteCommentDate = CommentArea + "//*[@class='date-created']";
        public static string NoteCloseButton = "//button[contains(@class,'close-button')]";
        public static string NoteDeleteButton = "//button[contains(@class,'delete-button')]";
        public static string NoteConfirmTitle = "//h2";
        public static string NoteConfirmDeleteButton = "//button//*[contains(text(),'Delete')]";

        // Biblical Terms tab items:
        public static string BTSettingsButton = "//th/div/button";
        public static string BTOfflineMessage = "//span[@class='offline-message']";
        public static string BTSettingTransliterate = "//*[@class='cdk-overlay-container']//button";
        public static string BTShowDropdown = "//th//mat-form-field[1]//mat-select";
        public static string BTShowVerse = "//*[@class='cdk-overlay-container']//mat-option[1]";
        public static string BTShowChapter = "//*[@class='cdk-overlay-container']//mat-option[2]";
        public static string BTShowBook = "//*[@class='cdk-overlay-container']//mat-option[3]";
        public static string BTCategoryDropdown = "//th//mat-form-field[2]//mat-select";
        public static string BTCategoryN(int n) => $"//*[@class='cdk-overlay-container']//mat-option[{n}]";
        public static string BTCategoryAll = BTCategoryN(1);
        public static string BTCategoryAttributes = BTCategoryN(2);
        public static string BTCategoryBeings = BTCategoryN(3);
        public static string BTCategoryFauna = BTCategoryN(4);
        public static string BTCategoryFlora = BTCategoryN(5);
        public static string BTCategoryMisc = BTCategoryN(6);
        public static string BTCategoryName = BTCategoryN(7);
        public static string BTCategoryRealia = BTCategoryN(8);
        public static string BTCategoryRituals = BTCategoryN(9);

        public static string BiblicalTermsTable = "//tbody";
        public const int TermColumn = 1;
        public const int CategoryColumn = 2;
        public const int GlossColumn = 3;
        public const int RenderingsColumn = 4;
        public const int ActionColumn = 5;
        public static string Rows = BiblicalTermsTable + "/tr";
        public static string Term(int row) => BiblicalTermsTable + $"/tr[{row}]/td[{TermColumn}]";
        public static string Category(int row) => BiblicalTermsTable + $"/tr[{row}]/td[{CategoryColumn}]";
        public static string Gloss(int row) => BiblicalTermsTable + $"/tr[{row}]/td[{GlossColumn}]";
        public static string Renderings(int row) => BiblicalTermsTable + $"/tr[{row}]/td[{RenderingsColumn}]";
        public static string NotesButton(int row) => BiblicalTermsTable + $"/tr[{row}]/td[{ActionColumn}]/button[1]";
        public static string EditButton(int row) => BiblicalTermsTable + $"/tr[{row}]/td[{ActionColumn}]/button[2]";
        public static string NotesButtonText(int row) => BiblicalTermsTable + $"/tr[{row}]/td[{ActionColumn}]/button[1]/mat-icon";
        public static string EditButtonText(int row) => BiblicalTermsTable + $"/tr[{row}]/td[{ActionColumn}]/button[2]/mat-icon";

        // Biblical Terms Notes Dialog:

        // History tab
        public static string HistoryChooser = "//app-history-chooser//mat-select";
        public static string HistoryHideButton = "//app-history-chooser//button//span[contains(text(),'Hide')]";
        public static string HistoryShowDiffButtonLabel = "//button[contains(@class,'show-diff')]//span[@class='mdc-button__label']";
        public static string HistoryRestoreThisButtonLabel = "//button[contains(@class,'revert-history')]//span[@class='mdc-button__label']";
        public static string HistoryRestoreButton = "//app-history-chooser//button//span[contains(text(),'Restore')]";
        public static string HistoryEntryForCounting = $"//mat-option";
        public static string HistoryEntry(int n) => $"//mat-option[{n}]";
        public static string HistoryConfirmRestoreDialogTitle = "//app-generic-dialog//h2";
        public static string HistoryConfirmRestoreButton = "//app-generic-dialog//button//span[contains(text(),'Restore')]";
        public static string HistoryMessage = "//*[contains(text(),'Successfully restored previous version')]";
        public static string RestoredMessage = "//simple-snack-bar";

        // Open Resource Tab "dialog"
        public static string OpenResourceTabTitle = "//h1[@mat-dialog-title]";
        public static string OpenResourceTabDropdown = "//input";
        public static string OpenResourceTabInput = "//input";
        public static string OpenResourceTabSelector(int n) => $"//mat-optgroup/mat-option[{n}]";
        public static string OpenResourceTabCancelButton = "//mat-dialog-actions/button[1]";
        public static string OpenResourceTabSelectButton = "//mat-dialog-actions/button[2]";


        public static string[] EnterVerseText(int chapter, User user, bool justErase=false)
        {
            string[] verses = {
                "Now when Jesus was born in Bethlehem of Judaea in the days of Herod the king, behold, there came wise men from the east to Jerusalem,",
                "Saying, Where is he that is born King of the Jews? for we have seen his star in the east, and are come to worship him.",
                "When Herod the king had heard these things, he was troubled, and all Jerusalem with him.",
                "And when he had gathered all the chief priests and scribes of the people together, he demanded of them where Christ should be born.",
                "And they said unto him, In Bethlehem of Judaea: for thus it is written by the prophet,",
                "And thou Bethlehem, in the land of Juda, art not the least among the princes of Juda: for out of thee shall come a Governor, that shall rule my people Israel.",
                "Then Herod, when he had privily called the wise men, enquired of them diligently what time the star appeared.",
                "And he sent them to Bethlehem, and said, Go and search diligently for the young child; and when ye have found him, bring me word again, that I may come and worship him also.",
                "When they had heard the king, they departed; and, lo, the star, which they saw in the east, went before them, till it came and stood over where the young child was.",
                "When they saw the star, they rejoiced with exceeding great joy.",
                "And when they were come into the house, they saw the young child with Mary his mother, and fell down, and worshipped him: and when they had opened their treasures, they presented unto him gifts; gold, and frankincense and myrrh."
            };

            for (int i=0; i <verses.Length; i++)
            {
                user.ClicksOn(TargetVerseText(chapter, i+1));
                Thread.Sleep(TimeSpan.FromSeconds(1));

                // There might be existing text left over from a previous test, so clear it:
                user.ClearTextOf(TargetVerseText(chapter, i + 1));

                // SetsTextOfTo quit working for setting scripture verse text, so use this:
                if (false == justErase)
                {
                    user.PressKeysOn(TargetVerseText(chapter, i + 1), verses[i]);
                    Thread.Sleep(TimeSpan.FromSeconds(1));
                    user.ClicksOn(TargetVerseText(chapter, i + 2));
                }
                Thread.Sleep(TimeSpan.FromSeconds(1));
            }
            return verses;
        }

        public static void CheckVerses(User user, int chapter, string[] verses)
        {
            for (int i = 0; i < verses.Length; i++)
            {
                string text = user.GetsTextOf(TargetVerseText(chapter,  i+1));
                // Sometimes, there is an extra space added to the end of the content, so Trim it.
                Assert.That(text.Trim(), Is.EqualTo(verses[i]));
            }
        }

        public static void SetVisibilityOption(User user, string option, bool desiredState)
        {
            string selector = $"//div[@class='mat-mdc-menu-content']//span[contains(text(),'{option}')]//ancestor::button";
            bool currentState = user.GetsAttributeOf(selector, "class").Contains("selected");
            if (currentState != desiredState)
            {
                SFTests.Log($"Visibility option {option} is not in the desired state, so clicking it.");
                user.ClicksOn(selector);
            }
        }


        public static void ExpandProblemType(User user, int number, bool desiredState)
        {
            string selector = $"//mat-tree-node[@aria-level='1'][{number}]";
            bool currentState = user.GetsAttributeOf(selector, "aria-expanded").Contains("true");
            if (currentState != desiredState)
            {
                SFTests.Log($"Expanded state is not in the desired state, so clicking it.");
                user.ClicksOn(selector);
            }
        }
    }
}
