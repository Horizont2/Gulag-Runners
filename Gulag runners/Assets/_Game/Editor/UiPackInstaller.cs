using System;
using System.Collections.Generic;
using System.IO;
using GulagRunners.Game;
using GulagRunners.Meta;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

namespace GulagRunners.GameEditor
{
    /// <summary>
    /// Puts a UI pack into the game: point it at a pack folder (pack.json, sprites/, fonts/)
    /// and it imports the art with its 9-slice borders, makes the fonts, writes a UiArt asset,
    /// builds the screen the pack is for into its scene, wires every button and reference, and
    /// saves. Running it again replaces what it built last time, so a new version of a pack is
    /// installed the same way as the first.
    ///
    /// Packs are built from UI Packs/_source by docs/refs/build_ui_pack.py.
    /// </summary>
    public static class UiPackInstaller
    {
        const string PacksDir = "Assets/_Game/UI/Packs";

        [Serializable] class KeyFile { public string key = ""; public string file = ""; }
        [Serializable] class KeyHex { public string key = ""; public string hex = ""; }
        [Serializable] class SpriteDef { public string key = ""; public string file = ""; public int[] border = new int[0]; }

        [Serializable]
        class Pack
        {
            public string name = "";
            public string kind = "";
            public int version;
            public string scene = "";
            public KeyFile[] fonts = new KeyFile[0];
            public KeyHex[] colors = new KeyHex[0];
            public SpriteDef[] sprites = new SpriteDef[0];
        }

        [MenuItem("Tools/Gulag Runners/UI/Install UI pack...")]
        public static void Pick()
        {
            string start = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "UI Packs"));
            string folder = EditorUtility.OpenFolderPanel("Install a UI pack", Directory.Exists(start) ? start : "", "");
            if (!string.IsNullOrEmpty(folder)) Install(folder);
        }

        [MenuItem("Tools/Gulag Runners/UI/Install the trophy road pack")]
        public static void InstallTrophyRoad() =>
            Install(Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "UI Packs", "TrophyRoad")));

        public static void Install(string folder)
        {
            string manifest = Path.Combine(folder, "pack.json");
            if (!File.Exists(manifest))
            {
                EditorUtility.DisplayDialog("UI pack", $"No pack.json in\n{folder}", "OK");
                return;
            }
            Pack pack = JsonUtility.FromJson<Pack>(File.ReadAllText(manifest));
            if (pack == null || string.IsNullOrEmpty(pack.name))
            {
                EditorUtility.DisplayDialog("UI pack", "pack.json has no name.", "OK");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            try
            {
                EditorUtility.DisplayProgressBar("UI pack", "Importing art", 0.1f);
                UiArt art = ImportArt(folder, pack);

                EditorUtility.DisplayProgressBar("UI pack", "Building the screen", 0.6f);
                string built;
                switch (pack.kind)
                {
                    case "trophy-road": built = TrophyRoadBuilder.Build(pack.scene, art); break;
                    default:
                        EditorUtility.DisplayDialog("UI pack", $"This installer has no builder for '{pack.kind}' yet.", "OK");
                        return;
                }
                Debug.Log($"UI pack '{pack.name}' v{pack.version} installed: {pack.sprites.Length} sprites, "
                          + $"{pack.fonts.Length} fonts. {built}");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        // ------------------------------------------------------------------ art

        static UiArt ImportArt(string folder, Pack pack)
        {
            string dest = $"{PacksDir}/{pack.name}";
            Directory.CreateDirectory(Path.Combine(dest, "Sprites"));
            Directory.CreateDirectory(Path.Combine(dest, "Fonts"));

            foreach (SpriteDef s in pack.sprites)
                File.Copy(Path.Combine(folder, s.file), Path.Combine(dest, "Sprites", Path.GetFileName(s.file)), true);
            foreach (KeyFile f in pack.fonts)
                File.Copy(Path.Combine(folder, f.file), Path.Combine(dest, "Fonts", Path.GetFileName(f.file)), true);
            string licence = Path.Combine(folder, "fonts", "OFL.txt");
            if (File.Exists(licence)) File.Copy(licence, Path.Combine(dest, "Fonts", "OFL.txt"), true);
            AssetDatabase.Refresh();

            string artPath = $"{dest}/UiArt.asset";
            UiArt art = AssetDatabase.LoadAssetAtPath<UiArt>(artPath);
            if (art == null)
            {
                art = ScriptableObject.CreateInstance<UiArt>();
                AssetDatabase.CreateAsset(art, artPath);
            }

            foreach (SpriteDef s in pack.sprites)
            {
                string path = $"{dest}/Sprites/{Path.GetFileName(s.file)}";
                TextureImporter ti = AssetImporter.GetAtPath(path) as TextureImporter;
                if (ti == null) continue;
                ti.textureType = TextureImporterType.Sprite;
                ti.spriteImportMode = SpriteImportMode.Single;
                ti.mipmapEnabled = false;
                ti.alphaIsTransparency = true;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.filterMode = FilterMode.Bilinear;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.spritePixelsPerUnit = 100f;
                // pack.json writes borders left, bottom, right, top -- Unity's own order
                int[] b = s.border ?? new int[0];
                ti.spriteBorder = b.Length == 4 ? new Vector4(b[0], b[1], b[2], b[3]) : Vector4.zero;
                ti.SaveAndReimport();
                art.Set(s.key, AssetDatabase.LoadAssetAtPath<Sprite>(path));
            }

            foreach (KeyHex c in pack.colors)
                if (ColorUtility.TryParseHtmlString(c.hex, out Color colour)) art.SetColour(c.key, colour);

            foreach (KeyFile f in pack.fonts)
            {
                TMP_FontAsset fa = FontFor($"{dest}/Fonts/{Path.GetFileName(f.file)}");
                if (f.key == "display") art.display = fa;
                else if (f.key == "bold") art.bold = fa;
                else art.body = fa;
            }

            EditorUtility.SetDirty(art);
            AssetDatabase.SaveAssets();
            return art;
        }

        /// <summary>A dynamic TMP font asset beside the TTF, made once and then reused.</summary>
        static TMP_FontAsset FontFor(string ttf)
        {
            string path = Path.ChangeExtension(ttf, null) + " SDF.asset";
            TMP_FontAsset existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            if (existing != null) return existing;

            Font font = AssetDatabase.LoadAssetAtPath<Font>(ttf);
            if (font == null) return null;
            TMP_FontAsset fa = TMP_FontAsset.CreateFontAsset(font, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024,
                                                             AtlasPopulationMode.Dynamic, true);
            fa.name = Path.GetFileNameWithoutExtension(path);
            AssetDatabase.CreateAsset(fa, path);
            fa.material.name = fa.name + " Material";
            AssetDatabase.AddObjectToAsset(fa.material, fa);
            foreach (Texture2D atlas in fa.atlasTextures)
            {
                atlas.name = fa.name + " Atlas";
                AssetDatabase.AddObjectToAsset(atlas, fa);
            }
            AssetDatabase.SaveAssets();
            return fa;
        }

        // ------------------------------------------------------------------ building blocks

        public static RectTransform Rect(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform)) { layer = 5 };
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        /// <summary>Placed by its top-left corner, in reference pixels, from the parent's top-left.</summary>
        public static RectTransform At(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        public static RectTransform Fill(RectTransform rt, float l = 0, float t = 0, float r = 0, float b = 0)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(l, b);
            rt.offsetMax = new Vector2(-r, -t);
            return rt;
        }

        public static Image Img(string name, Transform parent, Sprite sprite, Color? tint = null, bool raycast = false)
        {
            Image img = Rect(name, parent).gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = tint ?? Color.white;
            img.raycastTarget = raycast;
            if (sprite != null && sprite.border.sqrMagnitude > 0f) img.type = Image.Type.Sliced;
            return img;
        }

        public static TextMeshProUGUI Txt(string name, Transform parent, string text, TMP_FontAsset font,
                                          float size, Color colour,
                                          TextAlignmentOptions align = TextAlignmentOptions.Center, bool caps = true)
        {
            TextMeshProUGUI t = Rect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
            if (font != null) t.font = font;
            t.text = text;
            t.fontSize = size;
            t.color = colour;
            t.alignment = align;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Overflow;
            t.raycastTarget = false;
            if (caps) t.fontStyle = FontStyles.UpperCase;
            return t;
        }

        public static Button Press(GameObject go, Graphic target)
        {
            // Not ??: in the editor a missing component comes back as a fake null object.
            Button b = go.GetComponent<Button>();
            if (b == null) b = go.AddComponent<Button>();
            b.targetGraphic = target;
            ColorBlock cb = b.colors;
            cb.pressedColor = new Color(0.82f, 0.82f, 0.82f, 1f);
            cb.highlightedColor = Color.white;
            cb.fadeDuration = 0.06f;
            b.colors = cb;
            return b;
        }

        public static void Wire(Button b, UnityEngine.Events.UnityAction call)
        {
            for (int i = b.onClick.GetPersistentEventCount() - 1; i >= 0; i--)
                UnityEventTools.RemovePersistentListener(b.onClick, i);
            UnityEventTools.AddPersistentListener(b.onClick, call);
        }

        public static GameObject FindInScene(Scene scene, string name)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == name) return root;
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                    if (t.name == name) return t.gameObject;
            }
            return null;
        }
    }
}
