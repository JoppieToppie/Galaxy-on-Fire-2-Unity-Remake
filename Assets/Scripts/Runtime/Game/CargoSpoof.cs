// CargoSpoof.cs
// Remake (a Discord suggestion, 2026-12-01 "Cargo protection"): the cargo spoofer, equipment that makes a scan of the hold
// read a harmless cover load. Base content gof2:cargo_spoofer (Masquerade Mk I) and gof2:cargo_spoofer_mk2 (Mk II): item
// attribute 149 ("cargoSpoof") is the chance in percent that a customs scan is fooled (the events' `spoofed` word:
// Random Inspection's confiscation, The Smuggler's Run's papers); other players' scanners always read the cover load
// (NetPlayer's shown cargo, CombatRadar.ReadShip). Shops of Dangerous systems only (Shop.GenerateItems). The original has
// no rule against cargo; the game rule SavedGameRules.CargoSpoofer (Settings.CargoSpoofer, part of the remake extras) turns
// them off for a game that plays as the original. docs/notes/shop.md "Cargo spoofer".

using System.Collections.Generic;

namespace GoF2Remake.Data
{
    public static class CargoSpoof
    {
        /// <summary>ItemStats "cargoSpoof": the chance in percent that a customs scan reads the cover load.</summary>
        public const int PenetrationAttr = 205;
        // -1 is an empty manifest, encoded the same way as an empty hold.
        static readonly int[] CoverGoods = { 97, 98, 105, 118, 120, 125, -1 };
        public const int ChanceAttr = 149;   // (146-148 are the repair bots and shield injectors)

        /// <summary>What a fooled scan reads: Basic Food, the whole hold's tonnage of it.</summary>
        public const int CoverGood = 106;

        /// <summary>Equipment with a spoofing chance (its own one-per-ship kind, Shop.SpooferKind).</summary>
        public static bool IsSpoofer(ItemData it) => it != null && it.TypeId == 3 && it.Attr(ChanceAttr) > 0;

        /// <summary>The best chance among the mounted items (0..100; 0 = no spoofer).</summary>
        public static int ChanceOf(Database db, IReadOnlyList<ItemStack> equipment)
        {
            int best = 0;
            if (db != null && equipment != null && Settings.CargoSpoofer)   // (the game rule off: a mounted one does nothing)
                for (int i = 0; i < equipment.Count; i++)
                {
                    var it = equipment[i] != null ? db.Item(equipment[i].item) : null;
                    if (IsSpoofer(it)) best = System.Math.Max(best, System.Math.Min(100, it.Attr(ChanceAttr)));
                }
            return best;
        }

        public const string MkIKey = "gof2:cargo_spoofer", MkIIKey = "gof2:cargo_spoofer_mk2";

        /// <summary>The item is a Masquerade and this game has the rule off (Settings.CargoSpoofer): no shop, loot or agent has
        /// it (ModUnlocks.ItemAvailable).</summary>
        public static bool Off(int item) => item >= 0 && !Settings.CargoSpoofer
            && (item == Modding.ModContent.ItemIndexOf(MkIKey) || item == Modding.ModContent.ItemIndexOf(MkIIKey));

        /// <summary>A scan is fooled: 'roll' 0..99 below the chance.</summary>
        public static bool Fools(int chance, int roll) => roll < chance;

        /// <summary>What another pilot's scanner reads of a hold: its first entry, or with a spoofer (chance &gt; 0) the cover
        /// load of the same tonnage; null for an empty hold.</summary>
        public static ItemStack Shown(IReadOnlyList<ItemStack> hold, int chance) => Unpack(ShownPacked(hold, chance));

        /// <summary>Shown as Pack gives it, without allocating (NetPlayer checks it every frame).</summary>
        public static long ShownPacked(IReadOnlyList<ItemStack> hold, int chance, int? coverSeed = null)
        {
            if (hold == null) return 0;
            int tons = 0;
            ItemStack first = null;
            for (int i = 0; i < hold.Count; i++)
            {
                var c = hold[i];
                if (c == null || c.amount <= 0) continue;
                first ??= c;
                tons += c.amount;
            }
            if (first == null) return 0;
            int cover = coverSeed.HasValue ? CoverGoods[(int)((uint)coverSeed.Value % CoverGoods.Length)] : CoverGood;
            if (chance <= 0) return Pack(first.item, first.amount);
            return cover < 0 ? 0 : Pack(cover, tons);
        }

        /// <summary>The highest unit-value cargo entry. Equal prices retain the hold's order.</summary>
        public static ItemStack HighestValue(Database db, IReadOnlyList<ItemStack> hold)
        {
            if (db == null || hold == null) return null;
            ItemStack best = null;
            int bestPrice = -1;
            foreach (var stack in hold)
            {
                if (stack == null || stack.amount <= 0) continue;
                var item = db.Item(stack.item);
                if (item == null) continue;
                int price = AgentGenerator.SinglePrice(item);
                if (price <= bestPrice) continue;
                best = stack;
                bestPrice = price;
            }
            return best;
        }

        public static int PenetrationOf(ItemData scanner)
        {
            if (scanner == null || scanner.Attr(31) <= 0) return 0;
            string key = Modding.ModContent.ItemKey(scanner.index) ?? scanner.index.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return Modding.ModContent.RemakeFeatureValue("cargoSpoofScanner:" + key,
                System.Math.Clamp(scanner.Attr(PenetrationAttr), 0, 100));
        }

        /// <summary>A shop in a system of this security (0 Dangerous .. 3 Secure, GalaxyMap.SecurityOf) may stock a spoofer.</summary>
        public static bool SoldAt(int security) => security == 0;

        /// <summary>Shown as one number for the network: (item + 1) &lt;&lt; 32 | amount, 0 = nothing.</summary>
        public static long Pack(ItemStack s) => s == null ? 0 : Pack(s.item, s.amount);

        static long Pack(int item, int amount) => amount <= 0 ? 0 : ((long)(item + 1) << 32) | (uint)amount;

        public static ItemStack Unpack(long v) => v == 0 ? null : new ItemStack((int)(v >> 32) - 1, (int)(uint)v);
    }
}
