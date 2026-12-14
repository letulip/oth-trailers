using System;
using System.Collections.Generic;
using System.Text;
using Il2Cpp;
using Il2CppTMPro;
using MelonLoader;
using UnityEngine.Localization.Settings;

namespace TestTrailer
{
    // Spec 58: the lines on the screen and the settings file's comments in Chinese while the game is in Simplified Chinese
    // (zh-Hans; the locale says it, not a string: zh-Hant and Japanese write the same characters) and the HUD's font with
    // its fallbacks has every character of the lines (the game loads its Chinese font, NotoSansSC, as a fallback after the
    // switch; a character it lacked would show as a box) – decided as RealFuel and TireShop decide it. Asked again every few
    // seconds (the language can change in the settings); on a change the settings file's comments follow it.
    internal static class Chinese
    {
        private static float _at = -100f;
        private static bool _on, _fits;
        private static string _said;
        private static MelonPreferences_Category _prefs;
        private static readonly Dictionary<string, string> English = new();

        public static void Use(MelonPreferences_Category prefs) => _prefs = prefs;

        // The line as the player sees it: in Chinese when the game is, else as it is
        public static string Line(string text)
        {
            try
            {
                return On() ? Zh.Line(text) ?? text : text;
            }
            catch (Exception e)
            {
                Once.Warn("chinese line", $"a line not put into Chinese: {e.Message}");
                return text;
            }
        }

        public static bool On()
        {
            float now = UnityEngine.Time.unscaledTime;
            if (now - _at < 5f)
                return _on;
            _at = now;
            bool was = _on;
            _on = Simplified() && Fits();
            if (_on != was)
                Describe(_on);
            return _on;
        }

        private static bool Simplified()
        {
            string code = null, name = null;
            try
            {
                var locale = LocalizationSettings.SelectedLocale;
                if (locale == null)
                    return false;
                name = locale.name;
                code = locale.Identifier.Code;
            }
            catch (Exception)
            {
                // the name alone, «Chinese (Simplified) (zh-Hans)», when the code can't be read
            }
            string said = (code ?? "") + " " + (name ?? "");
            bool zh = said.Contains("zh-Hans", StringComparison.OrdinalIgnoreCase) ||
                      said.Contains("zh-CN", StringComparison.OrdinalIgnoreCase) ||
                      said.Contains("zh-SG", StringComparison.OrdinalIgnoreCase);
            if (!zh)
            {
                _fits = false; // asked again, and said again, on the way back: the fallback goes with the language
                _said = null;
            }
            return zh;
        }

        private static bool Fits()
        {
            if (_fits)
                return true;
            TMP_FontAsset font = null;
            try
            {
                font = HUDManager.Instance?.drivingModeSelector?.Text4L?.font;
            }
            catch (Exception)
            {
                // no HUD yet: TMP's default
            }
            if (font == null)
                font = TMP_Settings.defaultFontAsset;
            if (font == null)
                return false;
            var missing = new StringBuilder();
            string error = null;
            try
            {
                foreach (char c in Zh.Characters())
                    if (!font.HasCharacter(c, true, true))
                        missing.Append(c);
            }
            catch (Exception e)
            {
                error = e.Message;
            }
            _fits = missing.Length == 0 && error == null;
            int all = Zh.Characters().Length;
            string said = _fits
                ? $"Test Trailer: the game is in Simplified Chinese: the lines are in Chinese ('{font.name}' and its fallbacks have all {all} characters)"
                : error != null
                    ? $"Test Trailer: the game is in Simplified Chinese, but asking '{font.name}' for the characters failed ({error}): the lines stay in English"
                    : $"Test Trailer: the game is in Simplified Chinese, but '{font.name}' and its fallbacks lack {missing.Length} of the {all} characters " +
                      $"({(missing.Length > 12 ? missing.ToString(0, 12) + "…" : missing.ToString())}): the lines stay in English, asked again in a few seconds";
            if (said != _said)
            {
                _said = said;
                MelonLogger.Msg(said);
            }
            return _fits;
        }

        // The settings file's comments in the game's language, written to the file at once (MelonLoader writes it again on
        // quitting)
        private static void Describe(bool chinese)
        {
            try
            {
                if (_prefs == null)
                    return;
                int changed = 0;
                foreach (var entry in _prefs.Entries)
                {
                    if (!English.ContainsKey(entry.Identifier))
                        English[entry.Identifier] = entry.Description;
                    string words = chinese ? Zh.Setting(entry.Identifier) ?? English[entry.Identifier] : English[entry.Identifier];
                    if (entry.Description != words)
                    {
                        entry.Description = words;
                        changed++;
                    }
                }
                if (changed == 0)
                    return;
                _prefs.SaveToFile(false);
                MelonLogger.Msg($"Test Trailer: the settings file's comments are in {(chinese ? "Chinese" : "English")} now ({changed} of {_prefs.Entries.Count})");
            }
            catch (Exception e)
            {
                Once.Warn("chinese settings", $"the settings file's comments not put into the game's language: {e.Message}");
            }
        }
    }
}
