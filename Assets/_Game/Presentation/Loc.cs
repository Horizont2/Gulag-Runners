using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GulagRunners.Game
{
    /// <summary>
    /// Every word the player reads, in the language they chose.
    ///
    /// THE ENGLISH IS THE KEY. Screens are built in English and code says what it means in
    /// English, so there is no second name for any string to drift from the first: a label
    /// that says "Shop" is looked up as "Shop", and a string nobody translated yet simply
    /// stays English rather than showing a key. The table is Resources/Localization.txt,
    /// one row per English string and one tab-separated column per language.
    ///
    /// Labels built into a scene are translated as the scene loads and again whenever the
    /// language changes, without a component on any of them. A label code has written to
    /// since is left to that code -- it says what it says through <see cref="T"/> and
    /// redraws on <see cref="Changed"/>.
    /// </summary>
    public static class Loc
    {
        public struct Language
        {
            public string Code;
            public string Name;
            public SystemLanguage System;

            public Language(string code, string name, SystemLanguage system)
            {
                Code = code;
                Name = name;
                System = system;
            }
        }

        /// <summary>
        /// Latin and Cyrillic only: Oswald and Rubik carry every letter of these, and a
        /// language the fonts cannot draw is boxes on a phone, not a translation.
        /// </summary>
        public static readonly Language[] Languages =
        {
            new Language("en", "English", SystemLanguage.English),
            new Language("uk", "Українська", SystemLanguage.Ukrainian),
            new Language("pl", "Polski", SystemLanguage.Polish),
            new Language("de", "Deutsch", SystemLanguage.German),
            new Language("fr", "Français", SystemLanguage.French),
            new Language("es", "Español", SystemLanguage.Spanish),
            new Language("pt", "Português", SystemLanguage.Portuguese),
            new Language("it", "Italiano", SystemLanguage.Italian),
            new Language("tr", "Türkçe", SystemLanguage.Turkish),
            new Language("cs", "Čeština", SystemLanguage.Czech),
            new Language("nl", "Nederlands", SystemLanguage.Dutch),
            new Language("id", "Bahasa Indonesia", SystemLanguage.Indonesian),
        };

        /// <summary>Raised after the language changed and every scene label was redrawn.</summary>
        public static event Action Changed;

        public static string Current => _current;

        static string _current = "en";
        static int _column;
        static Dictionary<string, string[]> _rows;
        static Dictionary<string, string[]> _fold;
        static Dictionary<string, string> _back;
        static int _backColumn = -1;

        readonly struct Written
        {
            public readonly string Source;
            public readonly string Shown;
            public Written(string source, string shown) { Source = source; Shown = shown; }
        }

        static readonly Dictionary<TMP_Text, Written> _labels = new Dictionary<TMP_Text, Written>();
        static readonly List<TMP_Text> _dead = new List<TMP_Text>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget()
        {
            Changed = null;
            _rows = null;
            _fold = null;
            _back = null;
            _backColumn = -1;
            _labels.Clear();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            SceneManager.sceneLoaded -= Loaded;
            SceneManager.sceneLoaded += Loaded;
            GameSettings.EnsureLoaded();
            Use(GameSettings.Language, false);
        }

        public static int IndexOf(string code)
        {
            for (int i = 0; i < Languages.Length; i++)
                if (Languages[i].Code == code) return i;
            return -1;
        }

        public static string NameOf(string code)
        {
            int i = IndexOf(code);
            return i >= 0 ? Languages[i].Name : code;
        }

        /// <summary>The language this phone is set to, when the game speaks it.</summary>
        public static string FromSystem(SystemLanguage system)
        {
            foreach (Language l in Languages)
                if (l.System == system) return l.Code;
            return "en";
        }

        /// <summary>Switches every label in every loaded scene, then tells the screens.</summary>
        public static void Use(string code, bool announce = true)
        {
            if (IndexOf(code) < 0) code = "en";
            bool same = code == _current && _rows != null;
            _current = code;
            Load();
            if (same) return;
            Redraw();
            if (announce) Changed?.Invoke();
        }

        /// <summary>This English string in the current language; itself when untranslated.</summary>
        public static string T(string english)
        {
            if (string.IsNullOrEmpty(english) || _column == 0) return english;
#if UNITY_EDITOR
            // Builders run between plays: what they write into a scene is always the key.
            if (!Application.isPlaying) return english;
#endif
            Load();
            if (Has(_rows, english, out string said)) return said;
            // "SHOP" on a caps label reads the row written for "Shop", in capitals.
            if (Has(_fold, english, out said)) return Shouted(english) ? Caps(said) : said;
            return english;
        }

        /// <summary>Capitals the way the current language writes them: a Turkish i keeps its dot.</summary>
        public static string Caps(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            if (_current == "tr") text = text.Replace('i', '\u0130');
            return text.ToUpperInvariant();
        }

        static bool Has(Dictionary<string, string[]> rows, string english, out string said)
        {
            said = null;
            if (!rows.TryGetValue(english, out string[] row) || _column >= row.Length ||
                string.IsNullOrEmpty(row[_column])) return false;
            said = row[_column];
            return true;
        }

        static bool Shouted(string text)
        {
            bool letter = false;
            foreach (char c in text)
            {
                if (char.IsLower(c)) return false;
                if (char.IsLetter(c)) letter = true;
            }
            return letter;
        }

        /// <summary><see cref="T"/>, then the arguments put into its {0}, {1}...</summary>
        public static string F(string english, params object[] args)
        {
            string pattern = T(english);
            try { return string.Format(CultureInfo.InvariantCulture, pattern, args); }
            catch (FormatException) { return string.Format(CultureInfo.InvariantCulture, english, args); }
        }

        /// <summary>Translates the labels under one object, for UI made after its scene loaded.</summary>
        public static void Apply(GameObject root)
        {
            if (root == null) return;
            foreach (TMP_Text t in root.GetComponentsInChildren<TMP_Text>(true)) Adopt(t);
        }

        // ------------------------------------------------------------------ the scene labels

        static void Loaded(Scene scene, LoadSceneMode mode)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
                foreach (TMP_Text t in root.GetComponentsInChildren<TMP_Text>(true))
                    Adopt(t);
        }

        static void Adopt(TMP_Text t)
        {
            if (t == null) return;
            string now = t.text;
            if (string.IsNullOrEmpty(now)) return;

            if (_labels.TryGetValue(t, out Written had) && had.Shown == now)
            {
                Write(t, had.Source);
                return;
            }

            string source = SourceOf(now);
            if (source == null) return;
            Write(t, source);
        }

        static void Write(TMP_Text t, string source)
        {
            string shown = T(source);
            if (t.text != shown) t.text = shown;
            _labels[t] = new Written(source, shown);
        }

        /// <summary>The English a label is showing: itself, or what its current text translates.</summary>
        static string SourceOf(string shown)
        {
            Load();
            if (_rows.ContainsKey(shown)) return shown;
            if (_fold.ContainsKey(shown)) return shown;
            if (_column == 0) return null;
            if (_backColumn != _column)
            {
                _back = new Dictionary<string, string>();
                foreach (KeyValuePair<string, string[]> row in _rows)
                    if (_column < row.Value.Length && !string.IsNullOrEmpty(row.Value[_column]))
                        _back[row.Value[_column]] = row.Key;
                _backColumn = _column;
            }
            return _back.TryGetValue(shown, out string english) ? english : null;
        }

        static void Redraw()
        {
            _dead.Clear();
            foreach (KeyValuePair<TMP_Text, Written> pair in _labels)
            {
                if (pair.Key == null) { _dead.Add(pair.Key); continue; }
                // Written to by code since: that code owns it now.
                if (pair.Key.text != pair.Value.Shown) continue;
                _dead.Add(pair.Key);
            }

            // Two passes: a dictionary cannot be written while it is walked.
            foreach (TMP_Text t in _dead)
            {
                if (t == null) { _labels.Remove(t); continue; }
                Write(t, _labels[t].Source);
            }
            _dead.Clear();

            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene s = SceneManager.GetSceneAt(i);
                if (s.isLoaded) Loaded(s, LoadSceneMode.Additive);
            }
        }

        // ------------------------------------------------------------------ the table

        static void Load()
        {
            if (_rows != null)
            {
                _column = Column(_current);
                return;
            }

            _rows = new Dictionary<string, string[]>(StringComparer.Ordinal);
            _fold = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
            _backColumn = -1;
            TextAsset table = Resources.Load<TextAsset>("Localization");
            if (table == null)
            {
                _column = 0;
                return;
            }

            string[] lines = table.text.Split('\n');
            string[] header = lines.Length > 0 ? lines[0].TrimEnd('\r').Split('\t') : new string[0];
            _codes = header;
            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i].TrimEnd('\r');
                if (line.Length == 0) continue;
                string[] cells = line.Split('\t');
                for (int c = 0; c < cells.Length; c++) cells[c] = Unescape(cells[c]);
                if (cells[0].Length == 0) continue;
                _rows[cells[0]] = cells;
                if (!_fold.ContainsKey(cells[0])) _fold[cells[0]] = cells;
            }
            _column = Column(_current);
        }

        static string[] _codes = new string[0];

        static int Column(string code)
        {
            for (int i = 0; i < _codes.Length; i++)
                if (_codes[i].Trim() == code) return i;
            return 0;
        }

        static string Unescape(string cell) =>
            cell.IndexOf('\\') < 0 ? cell : cell.Replace("\\n", "\n").Replace("\\t", "\t");
    }
}
