using System.Collections.Generic;

namespace GulagRunners.Meta
{
    /// <summary>
    /// What a fighter is wearing, as it travels between two players: the worn ids, one per slot,
    /// joined with '|' -- the same list PlayerProgress saves. Nothing in it is trusted: every id
    /// is looked up in this device's own catalogue and checked against the slot it claims, so a
    /// look that names something unknown, or the wrong kind of thing, falls back to the default.
    /// </summary>
    public static class Looks
    {
        /// <summary>Longer than any real look; anything beyond it is not read.</summary>
        public const int MaxLength = 512;

        public static string Encode(List<string> equipped)
        {
            if (equipped == null || equipped.Count == 0) return "";
            string said = string.Join(CosmeticCatalogue.Separator.ToString(), equipped);
            return said.Length > MaxLength ? said.Substring(0, MaxLength) : said;
        }

        public static List<string> Decode(string said)
        {
            List<string> ids = new List<string>();
            if (string.IsNullOrEmpty(said)) return ids;
            if (said.Length > MaxLength) said = said.Substring(0, MaxLength);
            ids.AddRange(said.Split(CosmeticCatalogue.Separator));
            return ids;
        }

        /// <summary>The item worn in a slot: the one named if it is real and of that slot, else the default.</summary>
        public static Cosmetic Worn(CosmeticCatalogue catalogue, List<string> equipped, Slot slot) =>
            catalogue != null ? catalogue.Find(Wardrobe.WornIn(catalogue, equipped, slot)) : null;

        /// <summary>
        /// A look for a bot, from the match seed, so the same bot wears the same things all match
        /// and different bots look different. A third of the time it is the default in a slot:
        /// a yard where every opponent is in legendary gear makes legendary mean nothing.
        /// </summary>
        public static List<string> Bot(CosmeticCatalogue catalogue, uint seed)
        {
            List<string> look = new List<string>();
            if (catalogue == null) return look;
            uint s = seed == 0 ? 0x9E3779B9u : seed;
            foreach (Slot slot in CosmeticCatalogue.Slots)
            {
                while (look.Count <= (int)slot) look.Add("");
                List<Cosmetic> all = catalogue.InSlot(slot);
                s = s * 1664525u + 1013904223u;
                if (all.Count == 0 || (s >> 8) % 3 == 0) continue;
                s = s * 1664525u + 1013904223u;
                look[(int)slot] = all[(int)((s >> 8) % (uint)all.Count)].id;
            }
            return look;
        }
    }
}
