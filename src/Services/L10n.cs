using System;

namespace AstaPSLauncher.Services
{
    /// <summary>
    /// Zero-overhead runtime bilingual localization helper (Simplified Chinese / English).
    /// </summary>
    public static class L10n
    {
        public const string LangZh = "zh-CN";
        public const string LangEn = "en-US";

        private static bool _isEnglish;

        public static bool IsEnglish
        {
            get { return _isEnglish; }
        }

        public static string CurrentLanguage
        {
            get { return _isEnglish ? LangEn : LangZh; }
        }

        public static void SetLanguage(string langCode)
        {
            _isEnglish = !string.IsNullOrWhiteSpace(langCode) &&
                         langCode.StartsWith("en", StringComparison.OrdinalIgnoreCase);
        }

        public static string T(string zh, string en)
        {
            return _isEnglish ? en : zh;
        }

        public static string Tf(string zhFormat, string enFormat, params object[] args)
        {
            return string.Format(_isEnglish ? enFormat : zhFormat, args);
        }
    }
}
