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
                Slot.Runner => "RUNNER COLOURWAY",
                Slot.Weapon => "WEAPON FINISH",
                Slot.Knockout => "KNOCKOUT EFFECT",
                Slot.Pose => "MENU POSE",
                Slot.Plate => "NAMEPLATE · " + CosmeticCatalogue.Name(c.platePart),
                _ => "LOCK · " + CosmeticCatalogue.Name(c.part),
            };
        }

        /// <summary>The kind in a word or two, for the corner of a small card.</summary>
        public static string Short(Cosmetic c)
        {
            if (c == null) return "";
            return c.slot switch
            {
                Slot.Runner => "COLOURWAY",
                Slot.Weapon => "FINISH",
                Slot.Knockout => "KNOCKOUT",
                Slot.Pose => "POSE",
                Slot.Plate => CosmeticCatalogue.Name(c.platePart),
                _ => "LOCK " + CosmeticCatalogue.Name(c.part),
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
                        ? "Your side's own colour: blue or red. Both fighters see it."
                        : "Your fighter's colour in every match. Your opponent sees it too.";
                case Slot.Weapon:
                    return c.isDefault
                        ? "Weapons as they lie in the arena, unfinished."
                        : "Every weapon you pick up in a match wears this finish. Both of you see it.";
                case Slot.Knockout:
                    return c.isDefault
                        ? "A plain thud when your opponent hits the floor."
                        : "Bursts over your opponent when you knock them out. Both of you see it.";
                case Slot.Pose:
                    return Armed(c)
                        ? "How your fighter stands in the menu, blade in hand in your finish."
                        : "How your fighter stands in the main menu.";
                case Slot.Plate:
                    return c.platePart switch
                    {
                        PlatePart.Banner => "Behind your name on your nameplate, in the menu and on your profile.",
                        PlatePart.Frame => "Around your nameplate, in the menu and on your profile.",
                        PlatePart.Title => c.isDefault ? "No line under your name." : "A line under your name on your nameplate.",
                        PlatePart.Ink => "The colour your name is written in.",
                        _ => c.isDefault ? "Your current rank, beside your name." : "The mark beside your name.",
                    };
                default:
                    return c.part switch
                    {
                        LockPart.Plate => "The plate of every lock you pick in a match. Only you see your lock.",
                        LockPart.Bezel => c.isDefault ? "No border round your lock." : "A border round your lock while you pick it.",
                        LockPart.Keys => "The keys you press to pick a lock. The symbols read just the same.",
                        LockPart.Bolts => "The four bolts in the corners of your lock.",
                        _ => c.isDefault ? "No light behind your lock." : "The light behind your lock while you pick it.",
                    };
            }
        }

        /// <summary>A pose that is held with a weapon, so the menu fighter is given one.</summary>
        public static bool Armed(Cosmetic c) =>
            c != null && c.slot == Slot.Pose && !string.IsNullOrEmpty(c.applies) && c.applies.Contains("Armed");
    }
}
