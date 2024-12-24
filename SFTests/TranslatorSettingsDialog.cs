using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SFTests
{
    internal class TranslatorSettingsDialog
    {
        public static string SuggestionsEnabledSwitch = "//button[@id='suggestions-enabled-switch-button']";
        public static string NumberSuggestionsSelect = "//mat-select[@id='num-suggestions-select']";
        public static string ShowBiblicalTermsSwitch = "//button[@id='biblical-terms-enabled-switch-button']";
        public static string TransliterateBiblicalTermsSwitch = "//button[@id='transliterate-biblical-terms-switch-button']";
        public static string CloseButton = "//span[contains(text(),'Close')]";
    }
}
