namespace SFTests
{
    /// <summary>
    /// This class holds xpaths for items on the Checking page for a specific book.
    /// </summary>
    public static class CheckingBookPage
    {
        public static string UrlSuffix = "/checking/";
        public static string Header = "//app-checking/div/div[1]/header";

        public static string AddQuestionButton = $"//button[contains(@class,'add-question-button')][2]";
        public static string AddQuestionButtonLabel = AddQuestionButton + "//*[contains(@class,'mdc-button__label')]";

        public static string QuestionFilterDropdown = "//button[contains(@class,'active-question-scope-button')]";
        public static string SelectAllBooks = "//button/span[contains(text(), 'All books')]";

        // Questions at top left of page
        public static string FilterButton = "//div[@id='questions-panel']//header/button";
        public static string AllBooksButton = "//span[@class='mat-mdc-menu-item-text'][contains(text(),'All books')]";
        public static string CurrentBookButton = "//span[@class='mat-mdc-menu-item-text'][contains(text(),'Current book')]";
        public static string CurrentChapterButton = "//span[@class='mat-mdc-menu-item-text'][contains(text(),'Current chapter')]";
        public static string ShowAllButton = "//span[@class='mat-mdc-menu-item-text'][contains(text(),'Show all')]";
        public static string HasAnswersButton = "//span[@class='mat-mdc-menu-item-text'][contains(text(),'Has answers')]";
        public static string NoAnswersButton = "//span[@class='mat-mdc-menu-item-text'][contains(text(),'No answers')]";
        public static string UnreviewedButton = "//span[@class='mat-mdc-menu-item-text'][contains(text(),'Unreviewed answers')]";
        public static string NeedReviewButton = "//span[@class='mat-mdc-menu-item-text'][contains(text(),'Answers flagged for review')]";
        public static string ResolvedButton = "//span[@class='mat-mdc-menu-item-text'][contains(text(),'Answers marked resolved')]";

        public static string QuestionListItems = $"//app-checking-questions//mat-list-item";
        public static string SelectQuestion(int q) => $"//app-checking-questions//button[{q}]";
        public static string QuestionText(int q) => SelectQuestion(q) + "//div[@class='question-text']";
        public static string QuestionIsSelected(int q) => SelectQuestion(q) + "[contains(@class,'selected')]";
        public static string QuestionIsUnread(int q) => SelectQuestion(q) + "[contains(@class,'question-unread')]";
        public static string QuestionHasAnswers(int q) => SelectQuestion(q) + "[contains(@class,'question-has-answers')]";
        public static string NumberUnreadItems(int q) => SelectQuestion(q) + "//a//span";
        public static string NumberQuestions = "//h2/span";

        public static string BookDropdown = "//*[@id='book-select']";
        public static string SelectedBookName = BookDropdown + "//*[contains(@class,'mat-mdc-select-min-line')]";
        public static string BookInDropDown(int n) => $"//mat-option[{n}]//span[@class='mdc-list-item__primary-text']";
        public static string SelectBook(string book) => $"//span[@class='mdc-list-item__primary-text'][text()='{book}']";
        public static string ChapterSelect = "//*[@id='chapter-select']";
        public static string SelectChapter(int chap) => $"//span[@class='mdc-list-item__primary-text'][text()='{chap}']";
        public static string SelectedChapter = "//*[@id='chapter-select']//span[@class='mat-mdc-select-min-line']";

        // Buttons at top right of page, above scripture text:
        public static string ManageAudioButton = "//mat-icon[text()='audio_file']";
        public static string TextSizeButton = "//mat-icon[text()='format_size']";
        public static string ShareButton = "//mat-icon[text()='person_add']";

        // Scripture text at top right of page
        public static string ScriptureArea = "//app-checking-text";
        public static string QuestionIcon = "//usx-segment[contains(@class,'question-segment')]";
        public static string Verse(int chapter, int verse) => ScriptureArea + $"//usx-segment[@data-segment='verse_{chapter}_{verse}']";

        // Items on the bottom of the page
        public static string BottomQuestionText = "//app-checking-question//p";
        public static string EditQuestionButton = "//button[contains(@class,'edit-question-button')]";
        public static string ArchiveQuestionButton = "//button[contains(@class,'archive-question-button')]";
        public static string AddAnswerButton = "//button[@id='add-answer']";
        public static string AnswerTextArea = "//textarea[@formcontrolname='text']";
        public static string ShowUnreadAnswersButton = "//button[@id='show-unread-answers-button']";
        public static string NumAnswersText = "//h3[@id='totalAnswersMessage']";
        public static string CancelAnswerButton = "//button[@id='cancel-response']";
        public static string SaveAnswerButton = "//button[@id='save-response']";
        public static string DeleteAnswerButton = "//*[contains(@class,'answer-delete')]";
        public static string DeleteConfirmTitle = "//*[@mat-dialog-title]";
        public static string DeleteConfirmButton = "//div[contains(@id,'cdk-overlay')]//span[contains(text(),'Delete')]";
        public static string DeleteCancelButton = "//span[contains(text(), 'Cancel')]";
        public static string ConfirmNameTitle = "//h1[contains(text(),'Confirm your name')]";
        public static string ConfirmNameButton = "//button[@id='submit-button']";
        public static string CommentInput => $"//textarea";
        public static string EditCommentInput = "//textarea";
        public static string SaveCommentButton = "//button[contains(@id,'save-response')]";
        public static string CancelCommentButton = "//button[contains(@id,'cancel-response')]";
        public static string CommentText(int comment) => $"//app-checking-comments/div[1]//span[contains(@class,'comment-text')]";
        public static string CommentText(int question, int comment) => $"//div[contains(@class,'answer ')][{question}]//app-checking-comments/div[{comment}]//span[@class='comment-text']";
        public static string EditCommentButton = "//button[contains(@class,'comment-edit')]";
        public static string DeleteCommentButton = "//button[contains(@class,'comment-delete')]";
        public static string DeleteCommentConfirmTitle = "//*[@mat-dialog-title]";
        public static string AnswerScope(int answer) => $"//div[@class='answers-container']/div[contains(@class,'answer')][{answer}]";
        public static string HighlightedAnswer(int answer) => AnswerScope(answer) + "[contains(@class,'attention')]";
        public static string AnswerText(int answer) => AnswerScope(answer) + "//div[contains(@class,'answer-text')]";
        public static string AnswerLikeButton(int answer) => AnswerScope(answer) + "//button[contains(@class, 'like-answer')]";
        public static string AnswerIsLiked(int answer) => AnswerScope(answer) + "//button[contains(@class,'liked')]";
        public static string AnswerLikeCounts(int answer) => AnswerScope(answer) + "//span[contains(@class,'like-count')]";
        public static string AddCommentButton(int answer) => AnswerScope(answer) + "//*[contains(text(),' Add a comment ')]";
        public static string AnswerAuthor(int answer) => AnswerScope(answer) + "//div[@class='name']";

        public static string LikeError = "//div[@role=\"status\"][contains(text(),'Only Community Checkers can like answers')]";

        // Dialogs:
        public static string AudioDialog = "//app-chapter-audio-dialog";
        public static string AudioDialogWarning = AudioDialog + "//app-notice/span";
        public static string AudioDialogSaveButton = AudioDialog + "//button[@id='audio-save-btn']";
        public static string AudioDialogCancelButton = AudioDialog + "//button[@id='audio-cancel-btn']";
    }
}
