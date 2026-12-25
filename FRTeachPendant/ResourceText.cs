using System;
using System.Globalization;
using FRTeachPendant.Lang;

namespace FRTeachPendant
{
    /// <summary>
    /// Thin facade over FRTeachPendant.Lang.dll. The active language comes from
    /// config.xml (auto = Windows UI culture) and can be changed at runtime from
    /// the device manager's Language menu.
    /// </summary>
    internal static class ResourceText
    {
        private static string LanguageCode
        {
            get { return ConfigStore.GetLanguageCode(); }
        }

        public static CultureInfo CurrentCulture
        {
            get { return LangText.Culture(LanguageCode); }
        }

        public static string Get(string key)
        {
            return LangText.Get(LanguageCode, key);
        }

        public static string Format(string key, params object[] args)
        {
            return LangText.Format(LanguageCode, key, args);
        }
    }
}
