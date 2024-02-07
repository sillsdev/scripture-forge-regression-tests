
namespace SFTests
{
    internal class TranslatePage
    {
        public static string UrlSuffix = "/translate";

        // Overview
        public static string TrainedSegmentCount = "//span[@class='engine-card-segments-count']";
        public static string RetrainButton = "//button[@id='retrain-button']";

        // Edit and Review
        public static string BookSelector = "//mat-select[@panelclass='book-select-menu']";
        public static string SelectBook(string book) => $"//span[@class='mdc-list-item__primary-text'][text()='{book}']";
        public static string ChapterSelector = "//mat-select[@panelclass='chapter-select-menu']";
        public static string SelectChapter(int chap) => $"//span[@class='mdc-list-item__primary-text'][text()='{chap}']";
        
        public static string VerseText(int verse) => $"//div[@id='target-text-area']//usx-segment[{verse}]";

    }
}
