using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace GulagRunners.Game
{
    /// <summary>
    /// Everything a UI pack brought: its sprites by key, its colours by key, its fonts. Written
    /// by the installer (Tools > Gulag Runners > UI > Install UI pack), read by the screens.
    /// A screen asks for "icon.coins" or "plate.banner.gold" and never for a file.
    /// </summary>
    [CreateAssetMenu(menuName = "Gulag Runners/UI art", fileName = "UiArt")]
    public sealed class UiArt : ScriptableObject
    {
        [Serializable]
        public class Entry
        {
            public string key = "";
            public Sprite sprite;
        }

        [Serializable]
        public class Tone
        {
            public string key = "";
            public Color colour = Color.white;
        }

        public List<Entry> sprites = new List<Entry>();
        public List<Tone> colours = new List<Tone>();

        [Header("Fonts")]
        public TMP_FontAsset display;
        public TMP_FontAsset bold;
        public TMP_FontAsset body;

        Dictionary<string, Sprite> _sprites;
        Dictionary<string, Color> _colours;

        public Sprite Get(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (_sprites == null)
            {
                _sprites = new Dictionary<string, Sprite>();
                foreach (Entry e in sprites)
                    if (e != null && !string.IsNullOrEmpty(e.key)) _sprites[e.key] = e.sprite;
            }
            return _sprites.TryGetValue(key, out Sprite s) ? s : null;
        }

        public Color Colour(string key, Color fallback)
        {
            if (_colours == null)
            {
                _colours = new Dictionary<string, Color>();
                foreach (Tone t in colours)
                    if (t != null && !string.IsNullOrEmpty(t.key)) _colours[t.key] = t.colour;
            }
            return _colours.TryGetValue(key, out Color c) ? c : fallback;
        }

        public void Set(string key, Sprite sprite)
        {
            Entry e = sprites.Find(x => x.key == key);
            if (e == null) sprites.Add(new Entry { key = key, sprite = sprite });
            else e.sprite = sprite;
            _sprites = null;
        }

        public void SetColour(string key, Color colour)
        {
            Tone t = colours.Find(x => x.key == key);
            if (t == null) colours.Add(new Tone { key = key, colour = colour });
            else t.colour = colour;
            _colours = null;
        }

        void OnValidate()
        {
            _sprites = null;
            _colours = null;
        }
    }
}
