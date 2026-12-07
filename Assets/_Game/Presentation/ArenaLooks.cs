using System;
using System.Collections.Generic;
using UnityEngine;
using GulagRunners.Meta;

namespace GulagRunners.Game
{
    /// <summary>
    /// Puts what each fighter bought onto them in the arena: the colourway on the body, the
    /// finish on every weapon they pick up, and their knockout effect over the opponent they
    /// put down. The lock is the player's own and PuzzleView fits it.
    ///
    /// The local look comes from the save. The opponent's comes with the match: a real
    /// player's from the matchmaking ticket (Looks), a bot's dealt from the match seed. A look
    /// is only ever ids, looked up in this device's own catalogue, so it cannot carry
    /// anything the game does not already have.
    ///
    /// Cosmetic only. Nothing here touches the simulation, and the two phones may well draw
    /// the same match differently: each one keeps its own player in their own colours.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ArenaLooks : MonoBehaviour
    {
        [Serializable]
        public class KnockoutShow
        {
            [Tooltip("The knockout cosmetic this effect is, e.g. knockout.embers.")]
            public string id = "";

            [Tooltip("The effect, already in the scene and not playing.")]
            public ParticleSystem effect;
        }

        [Header("Wiring")]
        public CosmeticCatalogue catalogue;

        [Tooltip("The round. Leave empty to find the one in the scene.")]
        public MatchState matchState;

        [Tooltip("The weapon pack's own atlas, the material a finish stands in for.")]
        public Material weaponAtlas;

        [Header("Knockouts")]
        [Tooltip("One effect per knockout cosmetic. Played over the fighter who went down, in " +
                 "the colours of the one who put them there.")]
        public KnockoutShow[] knockouts = Array.Empty<KnockoutShow>();

        [Tooltip("How far above the downed body's origin the effect goes off, in metres.")]
        public float knockoutHeight = 0.45f;

        [Header("Telling the two apart")]
        [Tooltip("Each side's own colour, player one first. An opponent's colourway that comes " +
                 "within Clash of the local player's look is dropped for their side's colour: " +
                 "two fighters the same colour is a fight nobody can follow.")]
        public Color[] sides = { new Color(0.21f, 0.41f, 0.86f), new Color(0.84f, 0.27f, 0.24f) };

        [Range(0f, 1f)] public float clash = 0.22f;

        [Header("Debug")]
        [Tooltip("What each fighter is wearing, written when they are dressed.")]
        public string[] wearing = new string[2];

        readonly List<string>[] _looks = new List<string>[2];
        readonly DeathFall[] _falls = new DeathFall[2];
        int _local = -1;

        void Awake()
        {
            if (matchState == null) matchState = FindFirstObjectByType<MatchState>();
            foreach (KnockoutShow k in knockouts)
                if (k != null && k.effect != null) k.effect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        // In Start, so the save (PlayerProgress, Awake) has been read.
        void Start() => Dress();

        void OnDisable()
        {
            for (int i = 0; i < _falls.Length; i++)
                if (_falls[i] != null) _falls[i].Landed -= OnLanded;
        }

        void LateUpdate()
        {
            // A networked match settles which fighter is ours after the scene starts.
            if (matchState != null && matchState.LocalFighter != _local) Dress();
        }

        /// <summary>Puts both looks on both fighters. Safe to call again.</summary>
        public void Dress()
        {
            if (matchState == null || matchState.fighters == null) return;
            _local = matchState.LocalFighter;
            // Two on two is read by side: blue and red, nobody's personal colours.
            if (matchState.Squads) return;
            int other = 1 - Mathf.Clamp(_local, 0, 1);

            List<string> mine = PlayerProgress.Instance != null
                ? PlayerProgress.Instance.equipped
                : new List<string>();
            _looks[Mathf.Clamp(_local, 0, 1)] = mine;
            _looks[other] = Theirs();

            int me = 1 - other;
            Color own = Colourway(_looks[me]);
            Color mineShown = own.a > 0.001f ? own : Side(me);
            for (int i = 0; i < 2 && i < matchState.fighters.Count; i++)
            {
                PlayerController f = matchState.fighters[i];
                if (f == null) continue;
                List<string> look = _looks[i];

                Color tint = Colourway(look);
                if (i == other && Near(tint.a > 0.001f ? tint : Side(other), mineShown))
                {
                    // Their side's colour, unless that is what we are wearing; then ours,
                    // which nobody is wearing.
                    Color side = Near(Side(other), mineShown) ? Side(me) : Side(other);
                    tint = new Color(side.r, side.g, side.b, 1f);
                }

                FighterDamageView body = f.GetComponentInChildren<FighterDamageView>(true);
                if (body != null) body.colourway = tint;

                Cosmetic finish = Looks.Worn(catalogue, look, Slot.Weapon);
                PlayerLoadoutView hands = f.GetComponentInChildren<PlayerLoadoutView>(true);
                if (hands != null)
                {
                    hands.atlas = weaponAtlas;
                    hands.finish = finish != null ? finish.material : null;
                }

                DeathFall fall = f.GetComponentInChildren<DeathFall>(true);
                if (_falls[i] != fall)
                {
                    if (_falls[i] != null) _falls[i].Landed -= OnLanded;
                    _falls[i] = fall;
                    if (fall != null) fall.Landed += OnLanded;
                }

                Cosmetic ko = Looks.Worn(catalogue, look, Slot.Knockout);
                wearing[i] = $"{(i == _local ? "you" : "them")}: " +
                             $"{Looks.Worn(catalogue, look, Slot.Runner)?.id} " +
                             $"{(tint.a > 0.001f ? "" : "(side colour) ")}/ {finish?.id} / {ko?.id}";
            }
        }

        /// <summary>The opponent's look: a real player's from the ticket, a bot's from the seed.</summary>
        List<string> Theirs()
        {
            if (!MatchHandover.Waiting)
                return Looks.Bot(catalogue, (uint)Environment.TickCount);
            MatchFound found = MatchHandover.Current;
            return found.AgainstBot
                ? Looks.Bot(catalogue, found.Seed)
                : Looks.Decode(found.OpponentLook);
        }

        Color Colourway(List<string> look)
        {
            Cosmetic c = Looks.Worn(catalogue, look, Slot.Runner);
            return c != null && !c.isDefault ? c.tint : new Color(1f, 1f, 1f, 0f);
        }

        Color Side(int i) => sides != null && i >= 0 && i < sides.Length ? sides[i] : Color.grey;

        bool Near(Color a, Color b)
        {
            float dr = a.r - b.r, dg = a.g - b.g, db = a.b - b.b;
            return Mathf.Sqrt(dr * dr + dg * dg + db * db) < clash;
        }

        void OnLanded(DeathFall fall)
        {
            int down = Array.IndexOf(_falls, fall);
            if (down < 0) return;
            List<string> winner = _looks[1 - down];
            Cosmetic ko = Looks.Worn(catalogue, winner, Slot.Knockout);
            KnockoutShow show = Find(ko != null ? ko.id : "");
            if (show == null || show.effect == null) return;

            Transform at = show.effect.transform;
            at.position = fall.transform.position + Vector3.up * knockoutHeight;
            show.effect.Clear(true);
            show.effect.Play(true);
        }

        KnockoutShow Find(string id)
        {
            KnockoutShow fallback = null;
            foreach (KnockoutShow k in knockouts)
            {
                if (k == null || k.effect == null) continue;
                if (k.id == id) return k;
                Cosmetic c = catalogue != null ? catalogue.Find(k.id) : null;
                if (c != null && c.isDefault) fallback = k;
            }
            return fallback;
        }
    }
}
