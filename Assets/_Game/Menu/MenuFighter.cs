using System;
using UnityEngine;
using GulagRunners.Sim;

namespace GulagRunners.Game
{
    /// <summary>One runner skin: the model, already in the scene, switched off.</summary>
    [Serializable]
    public class MenuSkin
    {
        [Tooltip("What this skin is called. Whatever the shop and the save file will call " +
                 "it — the name is the key, so it only has to agree with itself.")]
        public string id = "default";

        [Tooltip("The model, parented under the fighter and switched off. Nothing is " +
                 "instantiated: every skin a player can own is already here.")]
        public GameObject root;
    }

    /// <summary>
    /// The fighter standing in the menu.
    ///
    /// He is the shop. Gold in this game buys cosmetics and nothing else (docs/09), so the
    /// one thing the menu has to do well is show the skin the player owns, at full height,
    /// in good light, before they press anything.
    ///
    /// He is NOT a <see cref="PlayerController"/>. The simulation is not running here and
    /// there is nothing to collide with: this is a model, an animator and a pose. Putting
    /// a controller on him would start a motor with no world and draw him wherever its
    /// spawn logic decided.
    ///
    /// Nothing is created at play time. Every skin, every weapon, every piece of armour the
    /// menu can show is already parented here and switched off, which is the same rule the
    /// match follows and the only arrangement where a designer can see the whole wardrobe
    /// in the inspector.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class MenuFighter : MonoBehaviour
    {
        [Header("Wiring")]
        [Tooltip("The model's Animator. Found in the children when empty.")]
        public Animator animator;

        [Tooltip("What turns on the spot. Leave empty to turn this object.")]
        public Transform turntable;

        [Header("Pose")]
        [Tooltip("The animator state he stands in.\n\n" +
                 "A name rather than a clip, because that is how everything else in this " +
                 "project drives the animator (see PlayerAnimator) and because the menu " +
                 "and the match then share one controller: a skin posed here is posed in " +
                 "the same stance it will be seen fighting in.")]
        public string poseState = "Idle";

        [Tooltip("Hold a single frame instead of letting the state play.\n\n" +
                 "On for a portrait pose — a sword raised, a shoulder turned — which no " +
                 "idle loop will hold still for. Off for a breathing idle, which is better " +
                 "when the clip is made for it.")]
        public bool freeze;

        [Tooltip("Which frame, as a fraction of the clip. Only used while Freeze is on.")]
        [Range(0f, 1f)] public float poseFrame = 0.25f;

        [Tooltip("Playback speed while Freeze is off. Under 1 reads as calm, which is what " +
                 "a man waiting for a door to open should read as.")]
        [Range(0.1f, 2f)] public float playbackSpeed = 0.8f;

        [Header("Turntable")]
        [Tooltip("Rock slowly from side to side so the silhouette is never quite still.\n\n" +
                 "A sweep and not a full spin: a model revolving on the spot is a shop, and " +
                 "this is a man in a cell. A few degrees is enough to stop the frame looking " +
                 "like a screenshot.")]
        public bool sway = true;

        [Range(0f, 40f)] public float swayDegrees = 7f;
        [Range(0.05f, 1f)] public float swayPerSecond = 0.12f;

        [Tooltip("Which way he faces at rest, in degrees. 180 faces the camera for a model " +
                 "built looking along +Z.")]
        [Range(-180f, 180f)] public float facing = 180f;

        [Header("What he is wearing")]
        [Tooltip("Every runner skin, already in the scene and switched off.")]
        public MenuSkin[] skins = Array.Empty<MenuSkin>();

        [Tooltip("Which one is on. Empty shows the first in the list.")]
        public string skin = "";

        [Tooltip("Optional. The weapon he holds, from the same table the match uses, so a " +
                 "weapon skin reads the same in both places.")]
        public ItemModel[] weapons = Array.Empty<ItemModel>();
        public ItemId weapon = ItemId.None;

        [Tooltip("Optional. The weapon finish worn (a cosmetic), put on the weapon he holds. Empty is " +
                 "the weapon as found. Set by the shop; see Cosmetic.material.")]
        public Material finish;

        [Tooltip("Optional. The weapon pack's own atlas: what a finish stands in for. Empty matches by name.")]
        public Material atlas;

        [Tooltip("Optional. Armour, likewise.")]
        public ItemModel[] armour = Array.Empty<ItemModel>();
        public ItemId wearing = ItemId.None;

        [Header("Debug")]
        [Tooltip("What is actually on screen, written while playing.")]
        public string showing;

        float _sway;
        int _posed;

        void Reset()
        {
            animator = GetComponentInChildren<Animator>(true);
            turntable = transform;
        }

        void Awake()
        {
            if (animator == null) animator = GetComponentInChildren<Animator>(true);
            if (turntable == null) turntable = transform;

            // The menu is not the simulation, so root motion has nothing to desync — but a
            // posed clip with root motion on walks the model out of its own cell.
            //
            // Only while playing: this runs in edit mode too, and a component that writes
            // to the scene the moment it loads leaves the scene permanently dirty, which
            // teaches everybody to ignore the asterisk.
            if (animator != null && Application.isPlaying) animator.applyRootMotion = false;
        }

        void Start() => Apply();

        void Update()
        {
            Pose();

            // Posing happens in edit mode as well, because a fighter who only stops
            // T-posing once you press play is a fighter nobody can dress. Swaying does
            // not: it writes a rotation every frame, and in edit mode that is an
            // unsaved change every frame.
            if (Application.isPlaying) Sway();
        }

        /// <summary>
        /// Shows the skin, the weapon and the armour that are selected, and poses him.
        ///
        /// Public and a context menu, so the scene can be dressed and looked at without
        /// pressing play: a wardrobe you have to enter play mode to see is a wardrobe
        /// nobody checks.
        /// </summary>
        [ContextMenu("Apply")]
        public void Apply()
        {
            GameObject worn = Skin(skin);
            Finish(ItemModels.Show(weapons, weapon));
            ItemModels.Show(armour, wearing);

            // The animator may belong to the skin that was just switched on.
            if (animator == null || !animator.gameObject.activeInHierarchy)
            {
                Animator found = worn != null
                    ? worn.GetComponentInChildren<Animator>(true)
                    : GetComponentInChildren<Animator>(true);
                if (found != null) animator = found;
            }

            _posed = 0;
            Pose();
            Paint(worn);

            showing = $"{(worn != null ? worn.name : "no skin")} / {weapon} / {wearing}";
        }

        /// <summary>
        /// The colourway, written over whatever the model was made with.
        ///
        /// WHY A TINT AND NOT A MODEL. The menu carries exactly one runner, and the shop
        /// sells four. Three of them could be bought and then not seen, which is the one
        /// thing a shop must never do -- and they are already NAMED as colours: ASH,
        /// COPPER, NIGHTJAR. A colourway needs no mesh, no texture and no prefab, so it is
        /// what those three are.
        ///
        /// Through a property block rather than by touching the material. A material
        /// assigned at run time is a material instance per renderer -- a draw call each,
        /// on a screen that already carries the whole menu -- and worse, editing
        /// sharedMaterial in the editor writes the tint into the ASSET, where it stays
        /// after play mode ends.
        ///
        /// Alpha zero is "leave it alone", which is what every default is, and which is
        /// also what clears a tint: the block is set either way, so taking a colourway off
        /// puts the original colours back rather than leaving the last one on.
        /// </summary>
        void Paint(GameObject worn)
        {
            GameObject on = worn != null ? worn : gameObject;
            bool wanted = tint.a > 0.001f;

            // NOTHING AT ALL WHEN THERE IS NO COLOURWAY, and that is the whole of the bug
            // this replaces. The first version wrote white into every renderer whenever
            // the tint was clear, reasoning that white is the neutral multiply -- and it
            // is, against a material whose own _BaseColor is white. These models' are
            // not: the fighter carries its skin tone in that property, and forcing it to
            // white threw the tone away and left the character reading yellow and raw.
            // Reported within the hour, which is what it deserved.
            //
            // So an untinted fighter is never touched, and one that HAS been tinted is put
            // back to what its materials said rather than to a guess at what they said.
            if (!wanted && !_painted) return;

            if (_block == null) _block = new MaterialPropertyBlock();

            foreach (Renderer r in on.GetComponentsInChildren<Renderer>(true))
            {
                // The colourway is the runner's, not the blade's: the weapon wears a finish.
                if (InWeapon(r)) continue;
                if (!_was.TryGetValue(r, out Color home))
                {
                    Material m = r.sharedMaterial;
                    home = m != null && m.HasProperty(BaseColour)
                        ? m.GetColor(BaseColour) : Color.white;
                    _was[r] = home;
                }

                r.GetPropertyBlock(_block);
                _block.SetColor(BaseColour, wanted
                    ? new Color(tint.r, tint.g, tint.b, home.a) : home);
                r.SetPropertyBlock(_block);
            }

            _painted = wanted;
        }

        readonly System.Collections.Generic.Dictionary<Renderer, Color> _was =
            new System.Collections.Generic.Dictionary<Renderer, Color>();
        bool _painted;

        static readonly int BaseColour = Shader.PropertyToID("_BaseColor");
        MaterialPropertyBlock _block;

        [Tooltip("The colourway worn, as a colour. Alpha zero wears none and the model " +
                 "keeps the colours it was made with. Set by the shop; see Cosmetic.tint.")]
        public Color tint = new Color(1f, 1f, 1f, 0f);

        readonly System.Collections.Generic.Dictionary<Renderer, Material[]> _asFound =
            new System.Collections.Generic.Dictionary<Renderer, Material[]>();

        /// <summary>The finish on the weapon shown, or the weapon as found when there is none.</summary>
        void Finish(GameObject shown)
        {
            if (shown == null) return;
            foreach (Renderer r in shown.GetComponentsInChildren<Renderer>(true))
            {
                if (!_asFound.TryGetValue(r, out Material[] was))
                {
                    was = r.sharedMaterials;
                    _asFound[r] = was;
                }
                Material[] now = (Material[])was.Clone();
                if (finish != null)
                    for (int i = 0; i < now.Length; i++)
                        if (PlayerLoadoutView.IsAtlas(now[i], atlas)) now[i] = finish;
                // Edit mode included: shared materials on a scene renderer are scene data,
                // not the asset, and Apply runs there so the wardrobe can be looked at.
                if (!SameMaterials(r.sharedMaterials, now)) r.sharedMaterials = now;
            }
        }

        static bool SameMaterials(Material[] a, Material[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        bool InWeapon(Renderer r)
        {
            if (weapons == null) return false;
            foreach (ItemModel m in weapons)
                if (m != null && m.root != null && r.transform.IsChildOf(m.root.transform)) return true;
            return false;
        }

        /// <summary>Wears a weapon finish. Null takes one off.</summary>
        public void Finish(Material material)
        {
            finish = material;
            Apply();
        }

        /// <summary>Wears a colourway. Alpha zero takes one off.</summary>
        public void Paint(Color colour)
        {
            tint = colour;
            Apply();
        }

        /// <summary>One skin on, the rest off. Returns the one that is showing.</summary>
        GameObject Skin(string id)
        {
            GameObject shown = null;
            if (skins == null) return null;

            // A colourway has no model of its own: it is a tint on the default one. An id
            // that names no skin here is treated as no skin, never as "switch them all off",
            // which is how picking a colourway in the shop used to make him vanish.
            bool none = string.IsNullOrEmpty(id) || !HasSkin(id);

            for (int i = 0; i < skins.Length; i++)
            {
                MenuSkin s = skins[i];
                if (s == null || s.root == null) continue;

                // An empty selection shows the FIRST one rather than nothing: a menu with
                // no character in it looks broken, and "no skin equipped" is not a state
                // this game has.
                bool on = none ? shown == null : s.id == id;
                if (on && shown == null) shown = s.root;
                else on = false;

                if (s.root.activeSelf != on) s.root.SetActive(on);
            }

            return shown;
        }

        bool HasSkin(string id)
        {
            foreach (MenuSkin s in skins)
                if (s != null && s.root != null && s.id == id) return true;
            return false;
        }

        /// <summary>Wears a skin by name, from a shop or a save.</summary>
        public void Wear(string id)
        {
            skin = id;
            Apply();
        }

        void Pose()
        {
            if (animator == null || string.IsNullOrEmpty(poseState)) return;

            int hash = Animator.StringToHash(poseState);
            if (!animator.HasState(0, hash))
            {
                if (_posed != -1)
                {
                    _posed = -1;
                    Debug.LogWarning(
                        $"{name}: the controller has no state called \"{poseState}\", so the " +
                        "fighter will hold whatever pose he arrived in. The names are the " +
                        "ones on PlayerAnimator — Idle, Idle Armed, Block Idle, Attack.",
                        this);
                }
                return;
            }

            if (freeze)
            {
                // Re-driven every frame, which is what holds a single frame still: a state
                // played once would carry on from there the moment anything ticks.
                animator.speed = 0f;
                animator.Play(hash, 0, poseFrame);
                Settle();
                _posed = hash;
                return;
            }

            animator.speed = playbackSpeed;
            if (_posed == hash) return;

            _posed = hash;
            animator.Play(hash, 0, 0f);
            Settle();
        }

        /// <summary>
        /// Makes the pose actually appear outside play mode.
        ///
        /// Animator.Play only queues a state; the animator evaluates it on its own update,
        /// and in edit mode there is no update to wait for. Without this the model stands
        /// in its bind pose in the scene view -- the T-pose -- however the field is set.
        /// </summary>
        void Settle()
        {
            if (!Application.isPlaying && animator != null) animator.Update(0f);
        }

        void Sway()
        {
            if (turntable == null) return;

            if (!sway)
            {
                turntable.localRotation = Quaternion.Euler(0f, facing, 0f);
                return;
            }

            _sway += Time.deltaTime * swayPerSecond * Mathf.PI * 2f;
            float angle = facing + Mathf.Sin(_sway) * swayDegrees;
            turntable.localRotation = Quaternion.Euler(0f, angle, 0f);
        }
    }
}
