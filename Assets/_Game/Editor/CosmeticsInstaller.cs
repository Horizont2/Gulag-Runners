using System.Collections.Generic;
using GulagRunners.Game;
using GulagRunners.Meta;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using static GulagRunners.GameEditor.UiPackInstaller;

namespace GulagRunners.GameEditor
{
    /// <summary>
    /// The Items pack's installer: makes what the shop sells show up in the arena. In every
    /// arena it builds the knockout effects in, puts an ArenaLooks on the scene to dress both
    /// fighters, gives the lock panel the art and the extra pieces (rim, glow, bolts) to wear
    /// the player's own lock, and makes sure the arena can read and write the save at all.
    /// </summary>
    public static class CosmeticsInstaller
    {
        const string Catalogue = "Assets/_Game/Shop/Cosmetics.asset";
        const string Atlas = "Assets/ThirdParty/FlexUnit/MedievalWeaponPack/Materials/Atlas.mat";
        const string LooksName = "Arena Looks";
        const string SaveName = "Player Progress";

        public static string Build(UiArt art)
        {
            CosmeticCatalogue catalogue = AssetDatabase.LoadAssetAtPath<CosmeticCatalogue>(Catalogue);
            if (catalogue == null) return $"no catalogue at {Catalogue}";
            Material atlas = AssetDatabase.LoadAssetAtPath<Material>(Atlas);

            Dictionary<string, GameObject> effects = KnockoutFxBuilder.Build();
            int missing = 0;
            foreach (Cosmetic c in catalogue.InSlot(Slot.Knockout))
                if (!effects.ContainsKey(c.id)) missing++;

            List<string> done = new List<string>();
            foreach (string path in HudSkin.Arenas())
            {
                Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                MatchState match = Object.FindFirstObjectByType<MatchState>(FindObjectsInactive.Include);
                if (match == null || Object.FindFirstObjectByType<PlayerController>(FindObjectsInactive.Include) == null)
                    continue;
                // Fresh after every scene open: a reimport makes the one held before a dead object.
                UiArt live = AssetDatabase.LoadAssetAtPath<UiArt>(ArtPath);
                if (live != null) art = live;
                catalogue = AssetDatabase.LoadAssetAtPath<CosmeticCatalogue>(Catalogue);

                bool save = Progress();
                Looks(match, catalogue, atlas, effects);
                bool lockBuilt = Panel(art);
                bool lockDressed = Lock(art, catalogue);
                Save(scene);
                done.Add(scene.name + (save ? " (+save)" : "") + (lockBuilt ? " (+lock panel)" : "")
                         + (lockDressed ? "" : " (no lock panel)"));
            }

            return $"{effects.Count} knockout effects" +
                   (missing > 0 ? $", {missing} knockout(s) with no effect" : "") +
                   $"; looks in {done.Count} arena(s): {string.Join(", ", done)}";
        }

        /// <summary>
        /// The save, in the arena. There was none: the only PlayerProgress lived in the menu,
        /// so MatchRecorder found nothing to record a match on, and the arena could not know
        /// what the player was wearing. It reads the same PlayerPrefs the menu writes.
        /// </summary>
        static bool Progress()
        {
            PlayerProgress found = Object.FindFirstObjectByType<PlayerProgress>(FindObjectsInactive.Include);
            bool made = false;
            if (found == null)
            {
                GameObject go = new GameObject(SaveName);
                found = go.AddComponent<PlayerProgress>();
                made = true;
            }
            found.persist = true;
            EditorUtility.SetDirty(found);

            foreach (MatchRecorder r in Object.FindObjectsByType<MatchRecorder>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                r.progress = found;
                EditorUtility.SetDirty(r);
                PrefabUtility.RecordPrefabInstancePropertyModifications(r);
            }
            return made;
        }

        static void Looks(MatchState match, CosmeticCatalogue catalogue, Material atlas,
                          Dictionary<string, GameObject> effects)
        {
            GameObject root = GameObject.Find(LooksName);
            if (root == null) root = new GameObject(LooksName);
            ArenaLooks looks = root.GetComponent<ArenaLooks>();
            if (looks == null) looks = root.AddComponent<ArenaLooks>();

            looks.catalogue = catalogue;
            looks.matchState = match;
            looks.weaponAtlas = atlas;

            // The effects, rebuilt: whatever was there is the last install's.
            for (int i = root.transform.childCount - 1; i >= 0; i--)
                Object.DestroyImmediate(root.transform.GetChild(i).gameObject);

            List<ArenaLooks.KnockoutShow> shows = new List<ArenaLooks.KnockoutShow>();
            foreach (KeyValuePair<string, GameObject> kv in effects)
            {
                GameObject made = (GameObject)PrefabUtility.InstantiatePrefab(kv.Value, root.transform);
                made.transform.localPosition = Vector3.zero;
                shows.Add(new ArenaLooks.KnockoutShow { id = kv.Key, effect = made.GetComponent<ParticleSystem>() });
            }
            looks.knockouts = shows.ToArray();
            EditorUtility.SetDirty(looks);

            // The fighters' hands know the atlas too, so a finish swaps only what it should.
            foreach (PlayerLoadoutView hands in Object.FindObjectsByType<PlayerLoadoutView>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                hands.atlas = atlas;
                EditorUtility.SetDirty(hands);
                PrefabUtility.RecordPrefabInstancePropertyModifications(hands);
            }
        }

        /// <summary>
        /// The lock panel itself, and a pad on every fighter for its taps to go to. No arena
        /// had either, so a safe put a lock up that was never drawn and could not be answered.
        /// Built once, dressed by the HUD pack's look, and kept under the result screen.
        /// </summary>
        static bool Panel(UiArt art)
        {
            if (Object.FindFirstObjectByType<PuzzleView>(FindObjectsInactive.Include) != null)
            {
                PuzzleBuilder.Pads();
                return false;
            }
            if (!PuzzleBuilder.Headless()) return false;
            HudSkin.Lock(art);
            MatchResultView result = Object.FindFirstObjectByType<MatchResultView>(FindObjectsInactive.Include);
            if (result != null) result.transform.SetAsLastSibling();
            return true;
        }

        /// <summary>
        /// The lock panel's extra pieces. The glow first, so it is drawn under the rim; both
        /// sliced with no centre, sized to sit just outside the plate; the bolts last, on the
        /// corners, clear of the pips and the keys.
        /// </summary>
        static bool Lock(UiArt art, CosmeticCatalogue catalogue)
        {
            PuzzleView pv = Object.FindFirstObjectByType<PuzzleView>(FindObjectsInactive.Include);
            if (pv == null || pv.plate == null) return false;

            pv.art = art;
            pv.catalogue = catalogue;
            Transform plate = pv.plate;

            pv.glow = Piece(plate, "Lock Glow", 56f, 1f);
            pv.glow.transform.SetSiblingIndex(0);
            pv.rim = Piece(plate, "Lock Rim", 30f, 0.8f);
            pv.rim.transform.SetSiblingIndex(1);

            Image[] bolts = new Image[4];
            Vector2[] corners = { new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 0), new Vector2(1, 0) };
            for (int i = 0; i < 4; i++)
            {
                Image b = Child(plate, $"Lock Bolt {i + 1}");
                RectTransform rt = b.rectTransform;
                rt.anchorMin = rt.anchorMax = corners[i];
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(34f, 34f);
                rt.anchoredPosition = new Vector2(corners[i].x > 0.5f ? -14f : 14f, corners[i].y > 0.5f ? -14f : 14f);
                rt.SetSiblingIndex(2 + i);
                b.raycastTarget = false;
                b.preserveAspect = true;
                bolts[i] = b;
                b.gameObject.SetActive(false);
            }
            pv.bolts = bolts;

            EditorUtility.SetDirty(pv);
            return true;
        }

        static Image Piece(Transform plate, string name, float outside, float multiplier)
        {
            Image img = Child(plate, name);
            RectTransform rt = img.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(-outside, -outside);
            rt.offsetMax = new Vector2(outside, outside);
            img.type = Image.Type.Sliced;
            img.fillCenter = false;
            img.pixelsPerUnitMultiplier = multiplier;
            img.raycastTarget = false;
            img.gameObject.SetActive(false);
            return img;
        }

        static Image Child(Transform parent, string name)
        {
            Transform t = parent.Find(name);
            GameObject go = t != null ? t.gameObject : new GameObject(name, typeof(RectTransform), typeof(Image));
            if (t == null) go.transform.SetParent(parent, false);
            Image img = go.GetComponent<Image>();
            if (img == null) img = go.AddComponent<Image>();
            return img;
        }
    }
}
