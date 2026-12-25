using System;
using System.Globalization;
using System.Resources;

namespace FRTeachPendant.Lang
{
    /// <summary>
    /// Bilingual string resources stored in this dedicated assembly.
    /// Strings.resx holds English (neutral), StringsZh.resx holds Chinese.
    /// The caller passes the effective language code from config.xml; adding
    /// another language only requires another .resx plus one case here.
    /// </summary>
    public static class LangText
    {
        private static readonly ResourceManager English =
            new ResourceManager("FRTeachPendant.Lang.Strings", typeof(LangText).Assembly);

        private static readonly ResourceManager Chinese =
            new ResourceManager("FRTeachPendant.Lang.StringsZh", typeof(LangText).Assembly);

        public static CultureInfo Culture(string languageCode)
        {
            return CultureInfo.GetCultureInfo(
                string.Equals(languageCode, "zh", StringComparison.OrdinalIgnoreCase) ? "zh-CN" : "en-US");
        }

        public static string Get(string languageCode, string key)
        {
            if (string.IsNullOrEmpty(key))
                return key;

            ResourceManager manager = string.Equals(languageCode, "zh", StringComparison.OrdinalIgnoreCase)
                ? Chinese
                : English;
            return manager.GetString(key, Culture(languageCode)) ?? English.GetString(key) ?? key;
        }

        public static string Format(string languageCode, string key, params object[] args)
        {
            return string.Format(Culture(languageCode), Get(languageCode, key), args);
        }
    }
}
