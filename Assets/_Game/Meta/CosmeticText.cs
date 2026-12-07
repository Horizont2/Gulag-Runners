using GulagRunners.Game;

namespace GulagRunners.Meta
{
    /// <summary>
    /// What a cosmetic IS and where it shows, in words, for every card that sells or gives one.
    /// A name like "EMBER" or "SECTOR SEVEN" says nothing about whether it is a colour, a lock
    /// part or an effect; these lines do, and they promise only what the game actually draws.
    /// </summary>
    public static class CosmeticText
    {
        /// <summary>The kind, in full: "WEAPON FINISH", "LOCK · KEYS".</summary>
        public static string Kind(Cosmetic c)
        {
            if (c == null) return "";
            return c.slot switch
            {
                Slot.Runner => Loc.T("RUNNER COLOURWAY"),
                Slot.Weapon => Loc.T("WEAPON FINISH"),
                Slot.Knockout => Loc.T("KNOCKOUT EFFECT"),
                Slot.Pose => Loc.T("MENU POSE"),
                Slot.Plate => Loc.T("NAMEPLATE") + " · " + CosmeticCatalogue.Name(c.platePart),
                _ => Loc.T("LOCK") + " · " + CosmeticCatalogue.Name(c.part),
            };
        }

        /// <summary>The kind in a word or two, for the corner of a small card.</summary>
        public static string Short(Cosmetic c)
        {
            if (c == null) return "";
            return c.slot switch
            {
                Slot.Runner => Loc.T("COLOURWAY"),
                Slot.Weapon => Loc.T("FINISH"),
                Slot.Knockout => Loc.T("KNOCKOUT"),
                Slot.Pose => Loc.T("POSE"),
                Slot.Plate => CosmeticCatalogue.Name(c.platePart),
                _ => Loc.T("LOCK") + " " + CosmeticCatalogue.Name(c.part),
            };
        }

        /// <summary>One sentence: what it changes and who sees it.</summary>
        public static string About(Cosmetic c)
        {
            if (c == null) return "";
            switch (c.slot)
            {
                case Slot.Runner:
                    return c.isDefault
                        ? Loc.T("Your side's own colour: blue or red. Both fighters see it.")
                        : Loc.T("Your fighter's colour in every match. Your opponent sees it too.");
                case Slot.Weapon:
                    return c.isDefault
                        ? Loc.T("Weapons as they lie in the arena, unfinished.")
                        : Loc.T("Every weapon you pick up in a match wears this finish. Both of you see it.");
                case Slot.Knockout:
                    return c.isDefault
                        ? Loc.T("A plain thud when your opponent hits the floor.")
                        : Loc.T("Bursts over your opponent when you knock them out. Both of you see it.");
                case Slot.Pose:
                    return Armed(c)
                        ? Loc.T("How your fighter stands in the menu, blade in hand in your finish.")
                        : Loc.T("How your fighter stands in the main menu.");
                case Slot.Plate:
                    return c.platePart switch
                    {
                        PlatePart.Banner => Loc.T("Behind your name on your nameplate, in the menu and on your profile."),
                        PlatePart.Frame => Loc.T("Around your nameplate, in the menu and on your profile."),
                        PlatePart.Title => c.isDefault ? Loc.T("No line under your name.") : Loc.T("A line under your name on your nameplate."),
                        PlatePart.Ink => Loc.T("The colour your name is written in."),
                        _ => c.isDefault ? Loc.T("Your current rank, beside your name.") : Loc.T("The mark beside your name."),
                    };
                default:
                    return c.part switch
                    {
                        LockPart.Plate => Loc.T("The plate of every lock you pick in a match. Only you see your lock."),
                        LockPart.Bezel => c.isDefault ? Loc.T("No border round your lock.") : Loc.T("A border round your lock while you pick it."),
                        LockPart.Keys => Loc.T("The keys you press to pick a lock. The symbols read just the same."),
                        LockPart.Bolts => Loc.T("The four bolts in the corners of your lock."),
                        _ => c.isDefault ? Loc.T("No light behind your lock.") : Loc.T("The light behind your lock while you pick it."),
                    };
            }
        }

        /// <summary>A pose that is held with a weapon, so the menu fighter is given one.</summary>
        public static bool Armed(Cosmetic c) =>
            c != null && c.slot == Slot.Pose && !string.IsNullOrEmpty(c.applies) && c.applies.Contains("Armed");
    }
}
