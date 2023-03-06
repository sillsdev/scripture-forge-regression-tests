namespace SFTests
{
    // This class holds the xpaths for the Checking page.
    static class CheckingPage
    {
        public static string UrlSuffix = "/checking";
        public static string ImportButton = "//button[@id='import-btn']";
        public static string AddQuestionButton = "//button[@id='add-question-button']";
        public static string ImportSpreadsheetButton = "//span[contains(text(),'Import from spreadsheet')]";
        public static string ImportTransButton = "//span[contains(text(),'Import from Transcelerator')]";
        public static string SelectQuestion(int q) => $"//app-checking-questions/mdc-list/mdc-list-item[{q}]";
        public static string AddAnswerButton = "//button[@id='add-answer']";
        public static string AnswerText = "//mdc-textarea[@formcontrolname='answerText']/textarea";
        public static string NumAnswersText = "//h3[@id='totalAnswersMessage']";
        public static string CancelAnswerButton = "//button[@id='cancel-answer']";
        public static string SaveAnswerButton = "//button[@id='save-answer']";
        public static string DeleteAnswerButton = "//button[contains(text(),'Delete')]";
        public static string DeleteConfirmButton = "//span[contains(text(), 'Delete')]";
        public static string DeleteCancelButton = "//span[contains(text(), 'Cancel')]";
        public static string ConfirmNameTitle = "//h1[contains(text(),'Confirm your name')]";
        public static string ConfirmNameButton = "//button[@id='submit-button']";
        public static string AddCommentButton = "//button[contains(text(),' Add a comment ')]";
        public static string CommentInput = "//input[@id='mdc-input-1']";
        public static string EditCommentInput = "//mdc-text-field[@formcontrolname='commentText']/input";
        public static string SaveCommentButton = "//button[contains(@class,'save-comment')]";
        public static string CancelCommentButton = "//button[contains(@class,'cancel-comment')]";
        public static string CommentText = "//span[@class='comment-text']";
        public static string EditCommentButton = "//button[contains(@class,'comment-edit')]";
        public static string DeleteCommentButton = "//button[contains(@class,'comment-delete')]";
        public static string DeleteCommentConfirmTitle = "//h2[@class='mat-dialog-title']";
        public static string AnswerScope(int answer) => $"//div[contains(@class,'answer ')][{answer}]";
        public static string AnswerLikeButton(int answer) => AnswerScope(answer) + "//button[@icon='thumb_up']";
        public static string AnswerIsLiked(int answer) => AnswerScope(answer) + "//button[contains(@class,'liked')]";
        public static string AnswerLikeCounts(int answer) => AnswerScope(answer) + "//span[contains(@class,'like-count')]";


      


        // For the Import Questions dialog:
        public static string SelectAllCheckBox = "//input[@id='mat-checkbox-3-input']";
        public static string ImportQuestionsButton = "//button[@id='import-button']";
    }
}
