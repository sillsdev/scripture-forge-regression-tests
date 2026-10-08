using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SFTests
{
    internal class ImportDialog
    {
        public static string Title = "//*[contains(text(),'Import Questions')]";

        public static string ImportFromTransceleratorButton = "//button//*[contains(text(),'Transcelerator')]";
        public static string ImportFromSpreadsheetButton = "//button//*[contains(text(),'spreadsheet')]";
        public static string TransceleratorLearnMore = "//button//*[contains(text(),'Transcelerator')]//ancestor::button//following-sibling::a";
        public static string SpreadsheetLearnMore = "//button//*[contains(text(),'spreadsheet')]//ancestor::button//following-sibling::a";
        public static string TransceleratorError = "//mat-card[1]//span[contains(@class,'offline-text')]";
        public static string ParatextError = "//mat-card[3]//span[contains(@class,'offline-text')]";
        public static string CloseButton = "//button[@mat-dialog-close]";
        public static string Background = "//div[@class='cdk-overlay-container']";

    }
}
