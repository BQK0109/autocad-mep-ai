using System;

namespace AutoCADMepAi.Services
{
    /// <summary>
    /// Quản lý song ngữ Việt / Anh (VI / EN) cho toàn bộ Ribbon, ChatPanel và hộp thoại.
    /// </summary>
    public static class LocalizationService
    {
        public static event Action<string> LanguageChanged;

        private static string _currentLang;

        public static string CurrentLanguage
        {
            get
            {
                if (string.IsNullOrEmpty(_currentLang))
                {
                    var s = SettingsService.Load();
                    _currentLang = string.Equals(s.Language, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "vi";
                }
                return _currentLang;
            }
        }

        public static bool IsEnglish => string.Equals(CurrentLanguage, "en", StringComparison.OrdinalIgnoreCase);

        public static string T(string vi, string en) => IsEnglish ? en : vi;

        public static void SetLanguage(string lang)
        {
            var normalized = string.Equals(lang, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "vi";
            _currentLang = normalized;

            var settings = SettingsService.Load();
            settings.Language = normalized;
            SettingsService.Save(settings);

            LanguageChanged?.Invoke(normalized);
        }

        public static string ToggleLanguage()
        {
            var next = IsEnglish ? "vi" : "en";
            SetLanguage(next);
            return next;
        }
    }
}
