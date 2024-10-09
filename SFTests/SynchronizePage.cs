using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SFTests
{
    internal class SynchronizePage
    {
        public static string UrlSuffix = "/sync";
        public static string SynchronizeButton = "//button[@id='btn-sync']";
        public static string CancelButton = "//button[@id='btn-cancel-sync']";
        public static string LastSyncTimestamp = "//mat-hint[@id='date-last-sync']";
        public static string SyncProgressBar = "//app-sync-progress";
        public static string SynchronizeMessage = "//mat-hint[@id='sync-message']";
        public static string SynchronizeSuccessMessage = "//div[contains(text(),'Successfully synchronized')]";

    }
}
