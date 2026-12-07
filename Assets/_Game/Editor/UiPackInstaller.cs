using System;
using System.Collections.Generic;
using System.IO;
using GulagRunners.Game;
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
    /// Puts the UI packs into the game. Every pack is a folder (pack.json, sprites/, fonts/);
    /// its art goes into one shared UiArt asset, and the screen it is for is built into its
    /// scene, wired and saved. Running it again replaces what it built last time.
    ///
    /// Core carries the chrome, icons, rank insignia, nameplates and fonts every screen
    /// uses, so it always goes in first. "Install every UI pack" does the whole game in one
    /// pass: all the art, then every screen, in an order where each screen can find the
    /// ones it opens.
    ///
    /// Packs are built from UI Packs/_source by docs/refs/build_ui_pack.py.
    /// </summary>
    public static class UiPackInstaller
    {
        public const string PacksDir = "Assets/_Game/UI/Packs";
        public const string ArtPath = PacksDir + "/UiArt.asset";
        public const string MenuScene = "Assets/Scenes/Menu.unity";

        /// <summary>Install order. A screen that opens another is built after it.</summary>
        static readonly string[] Order = { "core", "hud", "items", "loading", "settings", "shop", "trophy-road", "friends", "main-menu" };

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
            [NonSerialized] public string folder = "";
        }

        static string PacksRoot()
        {
            // Beside Assets when the repository is the project; one up when the project is a folder in it.
            string near = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "UI Packs"));
            return Directory.Exists(near) ? near : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "UI Packs"));
        }

        [MenuItem("Tools/Gulag Runners/UI/Install every UI pack", false, 0)]
        public static void InstallAll()
        {
            List<Pack> packs = new List<Pack>();
            string root = PacksRoot();
            if (Directory.Exists(root))
                foreach (string dir in Directory.GetDirectories(root))
                {
                    Pack p = Read(dir);
                    if (p != null) packs.Add(p);
                }
            if (packs.Count == 0)
            {
                EditorUtility.DisplayDialog("UI packs", $"No packs in\n{root}", "OK");
                return;
            }
            packs.Sort((a, b) => Rank(a.kind).CompareTo(Rank(b.kind)));
            Run(packs);
        }

        [MenuItem("Tools/Gulag Runners/UI/Install one UI pack...", false, 1)]
        public static void Pick()
        {
            string start = PacksRoot();
            string folder = EditorUtility.OpenFolderPanel("Install a UI pack", Directory.Exists(start) ? start : "", "");
            if (!string.IsNullOrEmpty(folder)) Install(folder);
        }

        /// <summary>One pack, and Core with it when Core is not in yet.</summary>
        public static void Install(string folder)
        {
            Pack pack = Read(folder);
            if (pack == null)
            {
                EditorUtility.DisplayDialog("UI pack", $"No readable pack.json in\n{folder}", "OK");
                return;
            }
            List<Pack> packs = new List<Pack>();
            UiArt have = AssetDatabase.LoadAssetAtPath<UiArt>(ArtPath);
            if (pack.kind != "core" && (have == null || have.display == null))
            {
                Pack core = Read(Path.Combine(Path.GetDirectoryName(folder) ?? "", "Core"));
                if (core != null) packs.Add(core);
            }
            packs.Add(pack);
            Run(packs);
        }

        static int Rank(string kind)
        {
            int i = Array.IndexOf(Order, kind);
            return i < 0 ? Order.Length : i;
        }

        static Pack Read(string folder)
        {
            string manifest = Path.Combine(folder, "pack.json");
            if (!File.Exists(manifest)) return null;
            Pack p = JsonUtility.FromJson<Pack>(File.ReadAllText(manifest));
            if (p == null || string.IsNullOrEmpty(p.name)) return null;
            p.folder = folder;
            if (string.IsNullOrEmpty(p.scene)) p.scene = MenuScene;
            return p;
        }

        static void Run(List<Pack> packs)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            string back = SceneManager.GetActiveScene().path;
            List<string> report = new List<string>();
            List<string> trace = new List<string>();
            try
            {
                UiArt art = null;
                for (int i = 0; i < packs.Count; i++)
                {
                    EditorUtility.DisplayProgressBar("UI packs", $"Importing {packs[i].name}", 0.4f * i / packs.Count);
                    art = ImportArt(packs[i]);
                }
                for (int i = 0; i < packs.Count; i++)
                {
                    Pack p = packs[i];
                    EditorUtility.DisplayProgressBar("UI packs", $"Building {p.name}", 0.4f + 0.6f * i / packs.Count);
                    string built;
                    // Fresh for every screen, for the same reason HudSkin reloads its list: an
                    // asset saved and then reimported is a new object, and the old one is dead.
                    UiArt live = AssetDatabase.LoadAssetAtPath<UiArt>(ArtPath);
                    if (live != null) art = live;
                    try { built = Build(p, art); }
                    catch (Exception e)
                    {
                        Debug.LogException(e);
                        built = "FAILED: " + e.Message;
                        trace.Add($"--- {p.name}\n{e}");
                    }
                    report.Add($"{p.name} v{p.version} ({p.sprites.Length} sprites): {built}");
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                AssetDatabase.SaveAssets();
            }
            if (!string.IsNullOrEmpty(back) && File.Exists(back))
                EditorSceneManager.OpenScene(back, OpenSceneMode.Single);
            Debug.Log("UI packs installed:\n  " + string.Join("\n  ", report));
            // Kept beside the packs, so a failure can be read (and sent) after the dialog is gone.
            try
            {
                File.WriteAllText(Path.Combine(PacksRoot(), "install-log.txt"),
                    $"{DateTime.Now:u}\n\n{string.Join("\n", report)}\n\n{string.Join("\n\n", trace)}\n");
            }
            catch (Exception e) { Debug.LogWarning("Could not write the install log: " + e.Message); }
            EditorUtility.DisplayDialog("UI packs", string.Join("\n\n", report), "OK");
        }

        static string Build(Pack p, UiArt art) => p.kind switch
        {
            "core" => CoreDefaults(art),
            "hud" => HudSkin.Build(art, p.sprites.Length > 0 ? PacksDir + "/" + p.name + "/Sprites" : null),
            "items" => CosmeticsInstaller.Build(art),
            "loading" => LoadingBuilder.Build(p.scene, art),
            "settings" => SettingsBuilder.Build(p.scene, art),
            "shop" => ShopScreenBuilder.Build(p.scene, art),
            "trophy-road" => TrophyRoadBuilder.Build(p.scene, art),
            "friends" => FriendsBuilder.Build(p.scene, art),
            "main-menu" => MainMenuBuilder.Build(p.scene, art),
            _ => $"no builder for '{p.kind}'",
        };

        /// <summary>Rubik becomes the face any new text starts in, Oswald its fallback.</summary>
        static string CoreDefaults(UiArt art)
        {
            TMP_Settings settings = Resources.Load<TMP_Settings>("TMP Settings");
            if (settings == null || art.body == null) return "art imported; no TMP Settings to give the fonts to";
            SerializedObject so = new SerializedObject(settings);
            SerializedProperty def = so.FindProperty("m_defaultFontAsset");
            if (def != null) def.objectReferenceValue = art.body;
            SerializedProperty fall = so.FindProperty("m_fallbackFontAssets");
            if (fall != null && art.display != null)
            {
                bool there = false;
                for (int i = 0; i < fall.arraySize; i++)
                    there |= fall.GetArrayElementAtIndex(i).objectReferenceValue == art.display;
                if (!there)
                {
                    fall.InsertArrayElementAtIndex(fall.arraySize);
                    fall.GetArrayElementAtIndex(fall.arraySize - 1).objectReferenceValue = art.display;
                }
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(settings);
            return "art imported; Rubik is TextMeshPro's default face";
        }

        // ------------------------------------------------------------------ art

        static UiArt ImportArt(Pack pack)
        {
            string dest = $"{PacksDir}/{pack.name}";
            Directory.CreateDirectory(Path.Combine(dest, "Sprites"));
            if (pack.fonts.Length > 0) Directory.CreateDirectory(Path.Combine(dest, "Fonts"));

            foreach (SpriteDef s in pack.sprites)
                File.Copy(Path.Combine(pack.folder, s.file), Path.Combine(dest, "Sprites", Path.GetFileName(s.file)), true);
            foreach (KeyFile f in pack.fonts)
                File.Copy(Path.Combine(pack.folder, f.file), Path.Combine(dest, "Fonts", Path.GetFileName(f.file)), true);
            string fonts = Path.Combine(pack.folder, "fonts");
            if (Directory.Exists(fonts))
                foreach (string licence in Directory.GetFiles(fonts, "*.txt"))
                    File.Copy(licence, Path.Combine(dest, "Fonts", Path.GetFileName(licence)), true);
            AssetDatabase.Refresh();

            UiArt art = AssetDatabase.LoadAssetAtPath<UiArt>(ArtPath);
            if (art == null)
            {
                art = ScriptableObject.CreateInstance<UiArt>();
                AssetDatabase.CreateAsset(art, ArtPath);
            }

            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (SpriteDef s in pack.sprites)
                {
                    string path = $"{dest}/Sprites/{Path.GetFileName(s.file)}";
                    TextureImporter ti = AssetImporter.GetAtPath(path) as TextureImporter;
                    if (ti == null) continue;
                    ti.textureType = TextureImporterType.Sprite;
                    ti.spriteImportMode = SpriteImportMode.Single;
                    ti.npotScale = TextureImporterNPOTScale.None;
                    ti.mipmapEnabled = false;
                    ti.alphaIsTransparency = true;
                    ti.wrapMode = TextureWrapMode.Clamp;
                    ti.filterMode = FilterMode.Bilinear;
                    // Painted art compresses; thin chrome and rings stay exact.
                    bool picture = s.key.StartsWith("bg.") || s.key.StartsWith("loading.");
                    ti.textureCompression = picture ? TextureImporterCompression.CompressedHQ
                                                    : TextureImporterCompression.Uncompressed;
                    ti.maxTextureSize = 2048;
                    ti.spritePixelsPerUnit = 100f;
                    // pack.json writes borders left, bottom, right, top -- Unity's own order
                    int[] b = s.border ?? new int[0];
                    ti.spriteBorder = b.Length == 4 ? new Vector4(b[0], b[1], b[2], b[3]) : Vector4.zero;
                    ti.SaveAndReimport();
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            foreach (SpriteDef s in pack.sprites)
                art.Set(s.key, AssetDatabase.LoadAssetAtPath<Sprite>($"{dest}/Sprites/{Path.GetFileName(s.file)}"));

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

        /// <summary>Pinned to a corner or edge of the parent: anchor (0..1, 0..1), offset from it.</summary>
        public static RectTransform Pin(RectTransform rt, Vector2 anchor, Vector2 offset, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = anchor;
            rt.anchoredPosition = offset;
            rt.sizeDelta = size;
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

        public static RectTransform Centre(RectTransform rt, float size, float cx = -1f, float cy = -1f)
        {
            if (cx < 0f)
            {
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = Vector2.zero;
            }
            else
            {
                rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = new Vector2(cx, -cy);
            }
            rt.sizeDelta = new Vector2(size, size);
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

        /// <summary>A picture that keeps its shape inside the rect it is given.</summary>
        public static Image Pic(string name, Transform parent, Sprite sprite, Color? tint = null)
        {
            Image img = Img(name, parent, sprite, tint);
            img.type = Image.Type.Simple;
            img.preserveAspect = true;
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
            if (go.GetComponent<UiPress>() == null) go.AddComponent<UiPress>();
            return b;
        }

        public static void Wire(Button b, UnityEngine.Events.UnityAction call)
        {
            Clear(b);
            UnityEventTools.AddPersistentListener(b.onClick, call);
        }

        public static void Wire(Button b, UnityEngine.Events.UnityAction<int> call, int value)
        {
            Clear(b);
            UnityEventTools.AddIntPersistentListener(b.onClick, call, value);
        }

        static void Clear(Button b)
        {
            for (int i = b.onClick.GetPersistentEventCount() - 1; i >= 0; i--)
                UnityEventTools.RemovePersistentListener(b.onClick, i);
        }

        /// <summary>A button: a sliced plate with a label (and an optional glyph left of it).</summary>
        public static Button Btn(string name, Transform parent, UiArt art, string plate, string label,
                                 float size, Color ink, string glyph = null)
        {
            Image bg = Img(name, parent, art.Get(plate), null, true);
            TextMeshProUGUI t = Txt("Label", bg.transform, label, art.display, size, ink);
            Fill(t.rectTransform, glyph != null ? size * 1.9f : 0f, 0, 0, 5);
            if (glyph != null)
            {
                Image g = Pic("Glyph", bg.transform, art.Get(glyph), ink);
                RectTransform gr = g.rectTransform;
                gr.anchorMin = gr.anchorMax = new Vector2(0f, 0.5f);
                gr.pivot = new Vector2(0f, 0.5f);
                gr.anchoredPosition = new Vector2(size * 0.8f, 2f);
                gr.sizeDelta = new Vector2(size, size);
            }
            return Press(bg.gameObject, bg);
        }

        /// <summary>A square button carrying one glyph.</summary>
        public static Button IconBtn(string name, Transform parent, UiArt art, string plate, string glyph, Color ink, float glyphSize)
        {
            Image bg = Img(name, parent, art.Get(plate), null, true);
            Centre(Pic("Glyph", bg.transform, art.Get(glyph), ink).rectTransform, glyphSize);
            return Press(bg.gameObject, bg);
        }

        /// <summary>A currency readout in the top-right corner, `right` px in from the edge.</summary>
        public static TextMeshProUGUI Wallet(RectTransform parent, UiArt art, string name, string icon, float right, float top = 34f)
        {
            Image pill = Img(name, parent, art.Get("pill"));
            Pin(pill.rectTransform, new Vector2(1f, 1f), new Vector2(right, -top), new Vector2(230f, 64f));
            At(Pic("Icon", pill.rectTransform, art.Get(icon)).rectTransform, 8, 6, 52, 52);
            TextMeshProUGUI amount = Txt("Amount", pill.rectTransform, "0", art.display, 28, art.Colour("text", Color.white),
                                         TextAlignmentOptions.Right, false);
            At(amount.rectTransform, 64, 8, 146, 46);
            return amount;
        }

        /// <summary>The player's nameplate, 356 x 89, every layer in place for NameplateView.</summary>
        public static NameplateView Nameplate(RectTransform parent, UiArt art, float x, float y)
        {
            RectTransform np = At(Rect("Nameplate", parent), x, y, 356, 89);
            NameplateView view = np.gameObject.AddComponent<NameplateView>();
            view.banner = Img("Banner", np, art.Get("plate.default"));
            view.banner.type = Image.Type.Simple;
            Fill(view.banner.rectTransform);
            view.frame = Img("Frame", np, art.Get("plate.frame.plain"));
            view.frame.type = Image.Type.Simple;
            Fill(view.frame.rectTransform);
            view.badge = Pic("Badge", np, art.Get("rank.silver"));
            At(view.badge.rectTransform, 10, 10, 68, 68);
            view.playerName = Txt("Name", np, "RUNNER", art.display, 28, art.Colour("text", Color.white), TextAlignmentOptions.Left, false);
            At(view.playerName.rectTransform, 86, 10, 260, 38);
            view.title = Txt("Title", np, "Silver II", art.bold, 16, art.Colour("amber", Color.white), TextAlignmentOptions.Left);
            At(view.title.rectTransform, 86, 50, 260, 24);
            return view;
        }

        /// <summary>
        /// A full-screen overlay: its own canvas over the menu, a CanvasGroup to fade, the yard
        /// wall behind it and a "Sheet" to lay the screen out on. Replaces one built before.
        /// </summary>
        public static GameObject Overlay(Scene scene, string rootName, UiArt art, int order,
                                         out CanvasGroup group, out RectTransform sheet, bool backdrop = true)
        {
            GameObject old = FindInScene(scene, rootName);
            if (old != null) UnityEngine.Object.DestroyImmediate(old);

            GameObject rootGo = new GameObject(rootName, typeof(RectTransform), typeof(Canvas),
                                               typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(CanvasGroup))
            { layer = 5 };
            SceneManager.MoveGameObjectToScene(rootGo, scene);
            Canvas canvas = rootGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;
            CanvasScaler scaler = rootGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            group = rootGo.GetComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;

            if (backdrop)
            {
                RectTransform back = Fill(Rect("Backdrop", rootGo.transform));
                Image wall = Img("Wall", back, art.Get("bg.hall"), null, true);
                Fill(wall.rectTransform);
                AspectRatioFitter fit = wall.gameObject.AddComponent<AspectRatioFitter>();
                fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                Sprite hs = art.Get("bg.hall");
                fit.aspectRatio = hs != null ? hs.rect.width / hs.rect.height : 16f / 9f;
                Fill(Img("Shade", back, art.Get("shade")).rectTransform);
                Fill(Img("Vignette", back, art.Get("vignette")).rectTransform);
            }
            sheet = Fill(Rect("Sheet", rootGo.transform));
            EnsureEventSystem(scene);
            return rootGo;
        }

        /// <summary>
        /// A screen MenuUI opens and closes as one of its panels: an always-on canvas with the
        /// panel under it (PanelRise brings it in), the yard wall behind when asked for. The
        /// panel is returned switched on; switch it off when it is built.
        /// </summary>
        public static RectTransform MenuPanel(Scene scene, string canvasName, string panelName, UiArt art, int order, bool backdrop)
        {
            GameObject old = FindInScene(scene, panelName);
            if (old != null && old.GetComponentInParent<Canvas>() != null && old.transform.parent != null
                && old.transform.parent.name != canvasName)
                UnityEngine.Object.DestroyImmediate(old);
            GameObject canvasGo = Overlay(scene, canvasName, art, order, out CanvasGroup cg, out RectTransform sheet, false);
            cg.alpha = 1f;
            cg.blocksRaycasts = true;
            UnityEngine.Object.DestroyImmediate(sheet.gameObject);
            RectTransform panel = Fill(Rect(panelName, canvasGo.transform));
            panel.gameObject.AddComponent<CanvasGroup>();
            panel.gameObject.AddComponent<PanelRise>();
            if (backdrop)
            {
                Image wall = Img("Wall", panel, art.Get("bg.hall"), null, true);
                Fill(wall.rectTransform);
                AspectRatioFitter fit = wall.gameObject.AddComponent<AspectRatioFitter>();
                fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                Sprite hs = art.Get("bg.hall");
                fit.aspectRatio = hs != null ? hs.rect.width / hs.rect.height : 16f / 9f;
                Fill(Img("Shade", panel, art.Get("shade")).rectTransform);
                Fill(Img("Vignette", panel, art.Get("vignette")).rectTransform);
            }
            return panel;
        }

        /// <summary>The screen's title and its way back, top-left, the same on every screen.</summary>
        public static void TitleBar(RectTransform sheet, UiArt art, string title, string subtitle,
                                    UnityEngine.Events.UnityAction back)
        {
            Button b = IconBtn("Back", sheet, art, "btn.secondary", "glyph.arrow-left", art.Colour("text", Color.white), 34);
            At((RectTransform)b.transform, 40, 28, 72, 72);
            Wire(b, back);
            At(Txt("Title", sheet, title, art.display, 50, art.Colour("text", Color.white), TextAlignmentOptions.Left)
               .rectTransform, 136, 20, 900, 60);
            if (!string.IsNullOrEmpty(subtitle))
                At(Txt("Subtitle", sheet, subtitle, art.body, 18, art.Colour("muted", Color.grey),
                       TextAlignmentOptions.Left, false).rectTransform, 138, 84, 1100, 26);
        }

        public static void EnsureEventSystem(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
                if (root.GetComponentInChildren<UnityEngine.EventSystems.EventSystem>(true) != null) return;
            GameObject es = new GameObject("EventSystem", typeof(UnityEngine.EventSystems.EventSystem),
                                           typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));
            SceneManager.MoveGameObjectToScene(es, scene);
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

        public static T FindInScene<T>(Scene scene) where T : Component
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                T c = root.GetComponentInChildren<T>(true);
                if (c != null) return c;
            }
            return null;
        }

        /// <summary>
        /// Every screen canvas keeps its buttons off the notch and the home bar. Backdrops,
        /// dims and flashes still fill the glass, so nothing behind shows through a strip at
        /// the edge.
        /// </summary>
        static void SafeAreas(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                Canvas canvas = root.GetComponent<Canvas>();
                if (canvas == null || canvas.renderMode == RenderMode.WorldSpace) continue;
                SafeArea safe = root.GetComponent<SafeArea>();
                if (safe == null) safe = root.AddComponent<SafeArea>();
                List<RectTransform> bleed = new List<RectTransform>();
                foreach (Transform c in root.transform)
                    if (c is RectTransform rt && Spans(rt, true) && Backdrop(rt))
                        bleed.Add(rt);
                safe.bleed = bleed.ToArray();
                EditorUtility.SetDirty(safe);
            }
        }

        /// <summary>Pictures only, each spread over its parent one way or the other.</summary>
        static bool Backdrop(RectTransform rt)
        {
            foreach (Component c in rt.GetComponents<Component>())
                if (!(c is RectTransform || c is CanvasRenderer || c is Image || c is RawImage
                      || c is AspectRatioFitter || c is CanvasGroup))
                    return false;
            foreach (Transform k in rt)
                if (!(k is RectTransform kr) || !Spans(kr, false) || !Backdrop(kr)) return false;
            return true;
        }

        static bool Spans(RectTransform rt, bool both)
        {
            bool x = Mathf.Approximately(rt.anchorMin.x, 0f) && Mathf.Approximately(rt.anchorMax.x, 1f);
            bool y = Mathf.Approximately(rt.anchorMin.y, 0f) && Mathf.Approximately(rt.anchorMax.y, 1f);
            return both ? x && y : x || y || rt.GetComponent<AspectRatioFitter>() != null;
        }

        public static Scene OpenMenu(string scenePath) =>
            EditorSceneManager.OpenScene(string.IsNullOrEmpty(scenePath) ? MenuScene : scenePath, OpenSceneMode.Single);

        public static void Save(Scene scene)
        {
            SafeAreas(scene);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
    }
}
