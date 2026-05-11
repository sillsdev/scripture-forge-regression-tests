using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Metadata.Ecma335;
using System.Text;
using System.Threading.Tasks;

namespace SFTests
{
    internal class ConfigureSourcesPage
    {
        // As of 5/11/26, this page has been redone.

        public static string UrlSuffix = "draft-generation/configure-sources";
        public static string Title = "//h1[text() = 'Configure draft sources']";

        public static string ReferenceSection = "//mat-card[1]/mat-card-content";
        public static string ReferenceInput = ReferenceSection + "/div[2]//input";
        public static string ReferenceSelection(string name) => $"//div[@class='cdk-overlay-container']//span[contains(text(),'{name}')]";
        public static string AddAnotherRefButton = "//button//span[contains(text(),'Add another reference project')]";

        public static string SourceSection = "//mat-card[2]/mat-card-content";
        public static string SourceInput = SourceSection + "/div[2]//input";
        public static string SourceSelection(string name) => ReferenceSelection(name);

        public static string LangCodesCorrectCheckbox = "//app-notice//input";
        public static string SaveButton = "//button//span[contains(text(),'Save')]";
        public static string CancelButton = "//button//span[contains(text(),'Cancel')]";

        // This appears after saving the source configurations:
        public static string SavingSourcesText = "//mat-card-title";
        public static string CloseButton = "//button//span[contains(text(),'Close')]";


        // The rest of this file might be old:

        // This works for both the Reference and the Source projects:
        public static string ChooseProject(string projectName) =>
                $"//div[@class='cdk-overlay-container']//span[contains(text(),'{projectName}')]";

        public static string ReferenceProjectName(int which) => ReferenceSection + $"//app-project-select[{which}]//input";

        public static string SourceProjectName = SourceSection + "//input";

        public static string TargetSection = "//mat-card/div[contains(@class,'step')][3]";
    }
}
