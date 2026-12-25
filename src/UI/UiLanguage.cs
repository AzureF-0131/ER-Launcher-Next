using System;
using System.Globalization;
using System.IO;
using System.Security;
using Microsoft.Win32;

namespace ErrorReportLauncher
{
    internal enum LanguagePreference { System, SimplifiedChinese, English }

    internal static class UiLanguage
    {
        private const string SettingsKey = @"Software\ErrorReportMain\Launcher";
        private const string LanguageSetting = "UiLanguage";
        private static bool _useChinese = IsSimplifiedChinese(CultureInfo.CurrentUICulture);

        public static LanguagePreference Preference { get; private set; }
        public static bool IsChinese => _useChinese;

        public static void Initialize()
        {
            Preference = ReadPreference();
            _useChinese = UsesChinese(Preference, CultureInfo.CurrentUICulture);
            var culture = CultureInfo.GetCultureInfo(_useChinese ? "zh-CN" : "en-US");
            CultureInfo.CurrentUICulture = culture;
            CultureInfo.DefaultThreadCurrentUICulture = culture;
        }

        private static bool UsesChinese(LanguagePreference preference, CultureInfo systemCulture) => preference switch
        {
            LanguagePreference.SimplifiedChinese => true,
            LanguagePreference.English => false,
            _ => IsSimplifiedChinese(systemCulture),
        };

        private static bool IsSimplifiedChinese(CultureInfo culture)
        {
            for (; culture.Name.Length != 0; culture = culture.Parent)
            {
                if (culture.Name is "zh-Hans" or "zh-CHS" or "zh-CN" or "zh-SG")
                {
                    return true;
                }
            }
            return false;
        }

        public static string Choose(string chinese, string english) => Choose(IsChinese, chinese, english);

        public static string Choose(bool useChinese, string chinese, string english) => useChinese ? chinese : english;

        public static bool TrySavePreference(LanguagePreference preference)
        {
            try
            {
                using RegistryKey? key = Registry.CurrentUser.CreateSubKey(SettingsKey);
                if (key is null) return false;
                key.SetValue(LanguageSetting, preference switch
                {
                    LanguagePreference.SimplifiedChinese => "zh-CN",
                    LanguagePreference.English => "en",
                    _ => "system",
                });
                Preference = preference;
                return true;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is SecurityException)
            {
                return false;
            }
        }

        private static LanguagePreference ReadPreference()
        {
            try
            {
                using RegistryKey? key = Registry.CurrentUser.OpenSubKey(SettingsKey);
                return key?.GetValue(LanguageSetting) switch
                {
                    "zh-CN" => LanguagePreference.SimplifiedChinese,
                    "en" => LanguagePreference.English,
                    _ => LanguagePreference.System,
                };
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is SecurityException)
            {
                return LanguagePreference.System;
            }
        }
    }
}
