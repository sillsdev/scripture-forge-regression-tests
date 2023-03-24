using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SFTests
{
    internal class ShareDialog
    {
        public static string DialogTitle = "//h1[contains(@class, 'mat-dialog-title')]";
        public static string CopyLinkButton = "//button[@id='copy-btn']";
        public static string ChangeNumLinkUsersButton = "//a[contains(@title, 'how the link can be used')]";
        public static string OnlyRecipientChoice = "//div[@class='mat-list-text'][contains(text(),'Only')]";
        public static string AnyoneChoice = "//div[@class='mat-list-text'][contains(text(),'Anyone')]";
        public static string CloseButton = "//h1[contains(@class, 'mat-dialog-title')]//button";
    }
}
