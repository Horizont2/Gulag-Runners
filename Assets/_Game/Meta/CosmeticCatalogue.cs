using System;
using System.Collections.Generic;
using UnityEngine;
using GulagRunners.Game;

namespace GulagRunners.Meta
{
    /// <summary>
    /// Everything that can be bought, as one asset.
    ///
    /// An asset and not a folder of files: the shop has to show a CATEGORY in an order
    /// somebody chose, and a folder has no order. It is also the one list a check can read
    /// to say "every id is unique, every slot has exactly one default, no price disagrees
    /// with docs/09" -- shop_check does exactly that, and none of it is possible when the
    /// catalogue is a search over the project.
    ///
    /// Make one with Assets > Create > Gulag Runners > Cosmetic catalogue.
    /// </summary>
    [CreateAssetMenu(menuName = "Gulag Runners/Cosmetic catalogue", fileName = "Cosmetics")]
    public sealed class CosmeticCatalogue : ScriptableObject
    {
        [Tooltip("Everything on sale, in the order the shop lists it within each slot.")]
        public Cosmetic[] items = Array.Empty<Cosmetic>();

        /// <summary>The character an id may not contain, because the save joins on it.</summary>
        public const char Separator = '|';

        public Cosmetic Find(string id)
        {
            if (string.IsNullOrEmpty(id) || items == null) return null;
            for (int i = 0; i < items.Length; i++)
                if (items[i] != null && items[i].id == id) return items[i];
            return null;
        }

        /// <summary>Everything in one slot, in catalogue order.</summary>
        public List<Cosmetic> InSlot(Slot slot)
        {
            List<Cosmetic> found = new List<Cosmetic>();
            if (items == null) return found;
            foreach (Cosmetic c in items)
                if (c != null && c.slot == slot) found.Add(c);
            return found;
        }

        /// <summary>The free one in that slot: what is worn before anything is bought.</summary>
        public Cosmetic DefaultIn(Slot slot)
        {
            if (items == null) return null;
            foreach (Cosmetic c in items)
                if (c != null && c.slot == slot && c.isDefault) return c;
            return null;
        }

        /// <summary>How many slots there are, once, so nothing counts the enum by hand.</summary>
        public static readonly Slot[] Slots =
        {
            Slot.Runner, Slot.Weapon, Slot.Knockout, Slot.Plate, Slot.Lock, Slot.Pose,
        };

        /// <summary>The pieces of a lock, in the order the save indexes them by.</summary>
        public static readonly PlatePart[] PlateParts =
        {
            PlatePart.Banner, PlatePart.Frame, PlatePart.Title, PlatePart.Ink, PlatePart.Badge,
        };

        public static string Name(PlatePart part) => part switch
        {
            PlatePart.Banner => Loc.T("BANNER"),
            PlatePart.Frame => Loc.T("FRAME"),
            PlatePart.Title => Loc.T("TITLE"),
            PlatePart.Ink => Loc.T("INK"),
            _ => Loc.T("BADGE"),
        };

        public List<Cosmetic> InPart(PlatePart part)
        {
            List<Cosmetic> found = new List<Cosmetic>();
            if (items == null) return found;
            foreach (Cosmetic c in items)
                if (c != null && c.slot == Slot.Plate && c.platePart == part) found.Add(c);
            return found;
        }

        public Cosmetic DefaultIn(PlatePart part)
        {
            if (items == null) return null;
            foreach (Cosmetic c in items)
                if (c != null && c.slot == Slot.Plate && c.platePart == part && c.isDefault)
                    return c;
            return null;
        }

        public static readonly LockPart[] Parts =
        {
            LockPart.Plate, LockPart.Bezel, LockPart.Keys, LockPart.Bolts, LockPart.Glow,
        };

        /// <summary>What to call a piece of the lock, on its row.</summary>
        public static string Name(LockPart part) => part switch
        {
            LockPart.Plate => Loc.T("BODY"),
            LockPart.Bezel => Loc.T("RIM"),
            LockPart.Keys => Loc.T("KEYS"),
            LockPart.Bolts => Loc.T("BOLTS"),
            _ => Loc.T("GLOW"),
        };

        /// <summary>Everything in the Lock slot that is this piece, in catalogue order.</summary>
        public List<Cosmetic> InPart(LockPart part)
        {
            List<Cosmetic> found = new List<Cosmetic>();
            if (items == null) return found;
            foreach (Cosmetic c in items)
                if (c != null && c.slot == Slot.Lock && c.part == part) found.Add(c);
            return found;
        }

        /// <summary>The free piece everybody starts with, for one part of the lock.</summary>
        public Cosmetic DefaultIn(LockPart part)
        {
            if (items == null) return null;
            foreach (Cosmetic c in items)
                if (c != null && c.slot == Slot.Lock && c.part == part && c.isDefault)
                    return c;
            return null;
        }

        /// <summary>What to call a slot on a tab.</summary>
        public static string Name(Slot slot) => slot switch
        {
            Slot.Runner => Loc.T("RUNNERS"),
            Slot.Weapon => Loc.T("WEAPONS"),
            Slot.Knockout => Loc.T("KNOCKOUTS"),
            Slot.Plate => Loc.T("PLATES"),
            Slot.Lock => Loc.T("LOCKS"),
            _ => Loc.T("POSES"),
        };
    }
}
