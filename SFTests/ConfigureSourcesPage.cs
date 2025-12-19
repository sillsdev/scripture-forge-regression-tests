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
        public static string UrlSuffix = "draft-generation/sources";
        public static string Title = "//h1[text() = 'Configure draft sources']";
        // This works for both the Reference and the Source projects:
        public static string ChooseProject(string projectName) =>
                $"//div[@class='cdk-overlay-container']//span[contains(text(),'{projectName}')]";
        public static string AddAnotherRefButton = "//button//span[contains(text(),'Add another reference project')]";
        public static string LangCodesCorrectCheckbox = "//app-notice//input";
        public static string SaveButton = "//button//span[contains(text(),'Save')]";
        public static string CancelButton = "//button//span[contains(text(),'Cancel')]";
        // This appears after saving the source configurations:
        public static string CloseButton = "//button//span[contains(text(),'Close')]";

        public static string ReferenceSection = "//mat-card/div[contains(@class,'step')][1]";
        public static string ReferenceProjectName(int which) => ReferenceSection + $"//app-project-select[{which}]//input";

        public static string SourceSection = "//mat-card/div[contains(@class,'step')][2]";
        public static string SourceProjectName = SourceSection + "//input";

        public static string TargetSection = "//mat-card/div[contains(@class,'step')][3]";
    }
}
