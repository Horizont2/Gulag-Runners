using System.Collections.Generic;
using System.IO;
using GulagRunners.Game;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using static GulagRunners.GameEditor.UiPackInstaller;

namespace GulagRunners.GameEditor
{
    /// <summary>
    /// The HUD pack's installer. Puts the pack's sprites into the HUD's sprite list (the
    /// item icons and everything else the pack does not draw stay as they are), rebuilds
    /// the HUD in every arena with HudBuilder, gives the touch controls what the settings
    /// need (ControlLayout and a CanvasGroup each) and dresses the result screen in the
    /// same steel, with the trophies counting on it.
    /// </summary>
    public static class HudSkin
    {
        const string SetName = "HUD Sprites";

        public static string Build(UiArt art, string spritesDir)
        {
            UiSpriteSet set = FindSet();
            if (set == null) return $"no UiSpriteSet called '{SetName}' -- open Build the combat HUD once to make it";

            int put = 0;
            foreach (UiArt.Entry e in art.sprites)
                if (e != null && e.sprite != null && e.key.StartsWith("hud/"))
                {
                    set.Put(e.key, e.sprite);
                    put++;
                }
            EditorUtility.SetDirty(set);
            AssetDatabase.SaveAssets();

            List<string> done = new List<string>();
            foreach (string path in Arenas())
            {
                Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                if (Object.FindFirstObjectByType<PlayerController>(FindObjectsInactive.Include) == null) continue;
                HudBuilder.BuildHeadless(set);
                HudView view = Object.FindFirstObjectByType<HudView>(FindObjectsInactive.Include);
                if (view == null) continue;
                Controls(view);
                Result(view.transform, art);
                Save(scene);
                done.Add(scene.name);
            }
            return $"{put} HUD sprites in '{set.name}'; rebuilt in {done.Count} arena(s): {string.Join(", ", done)}";
        }

        static UiSpriteSet FindSet()
        {
            UiSpriteSet any = null;
            foreach (string guid in AssetDatabase.FindAssets("t:UiSpriteSet"))
            {
                UiSpriteSet s = AssetDatabase.LoadAssetAtPath<UiSpriteSet>(AssetDatabase.GUIDToAssetPath(guid));
                if (s == null) continue;
                if (s.name == SetName) return s;
                if (any == null && s.Has("hud/bar/frame")) any = s;
            }
            return any;
        }

        static IEnumerable<string> Arenas()
        {
            HashSet<string> seen = new HashSet<string>();
            foreach (EditorBuildSettingsScene s in EditorBuildSettings.scenes)
                if (s.enabled && Path.GetFileName(s.path).StartsWith("Arena_") && seen.Add(s.path)) yield return s.path;
            foreach (string guid in AssetDatabase.FindAssets("t:Scene Arena_", new[] { "Assets/Scenes" }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileName(p).StartsWith("Arena_") && seen.Add(p)) yield return p;
            }
        }

        /// <summary>The sticks and buttons, each under a CanvasGroup the opacity setting can turn.</summary>
        static void Controls(HudView view)
        {
            ControlLayout layout = view.GetComponent<ControlLayout>();
            if (layout == null) layout = view.gameObject.AddComponent<ControlLayout>();
            layout.controls.Clear();
            foreach (VirtualJoystick j in view.GetComponentsInChildren<VirtualJoystick>(true))
                Add(layout, (RectTransform)j.transform);
            foreach (Graphic g in new[] { view.aim.ring, view.action.ring, view.jump.ring })
                if (g != null) Add(layout, g.rectTransform);
            EditorUtility.SetDirty(layout);
        }

        static void Add(ControlLayout layout, RectTransform rt)
        {
            if (rt == null || layout.controls.Contains(rt)) return;
            layout.controls.Add(rt);
            if (rt.GetComponent<CanvasGroup>() == null) rt.gameObject.AddComponent<CanvasGroup>();
        }

        // ------------------------------------------------------------------ the result screen

        static void Result(Transform hud, UiArt art)
        {
            Transform result = hud.Find("Result");
            if (result == null) return;

            Color text = art.Colour("text", Color.white);
            foreach (Image img in result.GetComponentsInChildren<Image>(true))
            {
                switch (img.name)
                {
                    case "Dimmer":
                        img.sprite = null;
                        img.color = new Color(0.03f, 0.035f, 0.05f, 0.82f);
                        break;
                    case "Plate":
                        Sliced(img, art.Get("panel"));
                        break;
                    case "Banner":
                        img.gameObject.SetActive(false);
                        break;
                    case "Divider":
                        img.sprite = null;
                        img.color = new Color(1f, 1f, 1f, 0.08f);
                        break;
                    case "Gold mark":
                        Picture(img, art.Get("icon.coins"));
                        break;
                    case "League mark":
                        img.gameObject.SetActive(false);
                        break;
                }
                if (img.name.StartsWith("Button / "))
                {
                    bool primary = img.name.EndsWith("Rematch");
                    Sliced(img, art.Get(primary ? "btn.primary" : "btn.secondary"));
                    img.color = Color.white;
                    foreach (TMP_Text t in img.GetComponentsInChildren<TMP_Text>(true))
                        t.color = primary ? art.Colour("amberInk", Color.black) : text;
                }
            }
            foreach (TMP_Text t in result.GetComponentsInChildren<TMP_Text>(true))
            {
                bool big = t.name == "Headline" || t.name == "Score" || t.transform.parent.name.StartsWith("Button / ");
                if (big ? art.display != null : art.bold != null) t.font = big ? art.display : art.bold;
            }

            Transform league = FindDeep(result, "League");
            Transform oldBlock = result.Find("Trophies");
            if (oldBlock != null) Object.DestroyImmediate(oldBlock.gameObject);
            if (league == null) return;
            league.gameObject.SetActive(false);

            RectTransform lr = (RectTransform)league;
            RectTransform block = Rect("Trophies", result);
            block.anchorMin = lr.anchorMin;
            block.anchorMax = lr.anchorMax;
            block.pivot = lr.pivot;
            block.anchoredPosition = lr.anchoredPosition + new Vector2(0f, 6f);
            block.sizeDelta = new Vector2(Mathf.Max(lr.sizeDelta.x, 600f), 64f);

            TrophyResult tr = block.gameObject.AddComponent<TrophyResult>();
            tr.art = art;
            tr.rank = Pic("Rank", block, art.Get("rank.silver"));
            Pin(tr.rank.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-230f, 0f), new Vector2(64f, 64f));
            tr.count = Txt("Count", block, "0", art.display, 44, art.Colour("amber", Color.white), TextAlignmentOptions.Left, false);
            Pin(tr.count.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-90f, 2f), new Vector2(200f, 60f));
            Image cup = Pic("Cup", block, art.Get("icon.cup"));
            Pin(cup.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-170f, 0f), new Vector2(40f, 40f));
            tr.change = Txt("Change", block, "+0", art.display, 32, art.Colour("claimed", Color.green), TextAlignmentOptions.Left, false);
            Pin(tr.change.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(60f, 0f), new Vector2(140f, 50f));
            tr.rankName = Txt("Rank name", block, "Silver", art.bold, 24, art.Colour("muted", Color.grey), TextAlignmentOptions.Left);
            Pin(tr.rankName.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(200f, 0f), new Vector2(220f, 40f));

            Image stamp = Img("Rank stamp", block, null);
            stamp.color = new Color(0f, 0f, 0f, 0f);
            Pin(stamp.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 96f), new Vector2(360f, 90f));
            stamp.rectTransform.localEulerAngles = new Vector3(0f, 0f, -8f);
            tr.stampText = Txt("Label", stamp.transform, "Rank up", art.display, 64, art.Colour("danger", Color.red));
            Fill(tr.stampText.rectTransform);
            ((TextMeshProUGUI)tr.stampText).outlineWidth = 0.12f;
            ((TextMeshProUGUI)tr.stampText).outlineColor = new Color32(20, 8, 4, 255);
            tr.stamp = stamp.rectTransform;
            stamp.gameObject.SetActive(false);
            EditorUtility.SetDirty(tr);
        }

        static void Sliced(Image img, Sprite s)
        {
            if (s == null) return;
            img.sprite = s;
            img.type = s.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            img.color = Color.white;
        }

        static void Picture(Image img, Sprite s)
        {
            if (s == null) return;
            img.sprite = s;
            img.type = Image.Type.Simple;
            img.preserveAspect = true;
            img.color = Color.white;
        }

        static Transform FindDeep(Transform root, string name)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            return null;
        }
    }
}
