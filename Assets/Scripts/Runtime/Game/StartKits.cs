// StartKits.cs
// Remake (the user's request 2026-11-30, from the Discord suggestion "Multiplayer: New Server Gamemode Idea"): a new
// multiplayer pilot picks how they start (the main menu's start picker, NetGame.ChooseStart).
//   a race      its bottom ship with its gear, docked at one of its stations in its safest systems (the highest security
//               level among them; never Loma's pirates or Shima's Kaamo Club), and a slight favour with it (StartFavour on
//               its standing axis, so its rival likes the pilot that much less; the other axis neutral)
//   Freelancer  a random ship, gun and secondary from the four race kits, docked at any station of a Secure system
//               (security level 3), neutral with everyone
// Every start is worth the same, Worth: the ship's price + the items at their minimum price + the credits (NetAudit's measure).
// The pilot builds up from the bottom: each race's cheapest hull (Terran Inflict, Nivelian Night Owl, Midorian Betty);
// the Vossk's cheapest, the H'Soc (120 000), is four times the others, so the Vossk start flies a Hector (the user's pick)
// and works up to it. One gun (12-13 damage a second), a secondary and the three basics each: what the Betty has room for.

using System.Collections.Generic;
using GoF2Remake.Flight;

namespace GoF2Remake.Data
{
    public static class StartKits
    {
        public const int Freelancer = -1;
        public const int Worth = 60000, StartFavour = 25, SecureLevel = 3;

        public class Kit
        {
            public int ship;
            public List<ItemStack> gear = new List<ItemStack>();
        }

        // Per race (0 Terran, 1 Vossk, 2 Nivelian, 3 Midorian):
        static readonly int[] Ships = { 5, 6, 35, 0 };     // Inflict, Hector, Night Owl, Betty (1+ primary, 1+ secondary, 3+ equipment)
        static readonly int[] Guns = { 1, 12, 23, 23 };    // Nirai Impulse EX 2, N'saan, Micro Gun MKII, Micro Gun MKII
        static readonly int[] Secondary = { 36, 31, 41, 32 }, Rounds = { 10, 15, 5, 15 };   // Edo, G'liissk, EMP GL I, Jet Rocket
        static readonly int[] Common = { 50, 81, 86 };      // Targe Shield, Telta Quickscan, IMT Extract 1.3 (every kit)

        /// <summary>The ship of race 0..3's start (the picker names it).</summary>
        public static int ShipOf(int race) => Ships[race];

        /// <summary>The kit for 'race' 0..3, or Freelancer's random mix (each part from any race's kit).</summary>
        public static Kit Make(int race, System.Random rnd)
        {
            int Pick() => race >= 0 && race <= 3 ? race : rnd.Next(4);
            var k = new Kit { ship = Ships[Pick()] };
            int sec = Pick();
            k.gear.Add(new ItemStack(Guns[Pick()], 1));
            k.gear.Add(new ItemStack(Secondary[sec], Rounds[sec]));
            foreach (int c in Common) k.gear.Add(new ItemStack(c, 1));
            return k;
        }

        /// <summary>The kit's ship and gear at NetAudit's prices (its credits make up the rest of Worth).</summary>
        public static long Value(Database db, Kit k)
        {
            long v = db.Ship(k.ship)?.price ?? 0;
            foreach (var g in k.gear) v += (long)(db.Item(g.item)?.minPrice ?? 0) * g.amount;
            return v;
        }

        /// <summary>Where 'race' starts (Freelancer: the Secure systems): the stations of its safest systems.</summary>
        public static List<int> Stations(Database db, int race)
        {
            bool Ours(SystemData s) => race < 0 ? s.securityLevel >= SecureLevel
                                                : s.raceId == race && s.index != GalaxyMap.LomaSystem && s.index != GalaxyMap.ShimaSystem;
            int best = -1;
            foreach (var s in db.Systems) if (Ours(s) && s.securityLevel > best) best = s.securityLevel;
            var list = new List<int>();
            foreach (var s in db.Systems)
            {
                if (!Ours(s) || s.securityLevel != best || s.stations == null) continue;
                foreach (int st in s.stations)
                    if (!World.OrbitLayout.IsEmptyOrbit(st, Story.Index) && !PirateBases.StationHasBase(st) && st != KaamoClub.Station) list.Add(st);
            }
            return list;
        }

        /// <summary>Sets up the session's new pilot for 'race' (0..3) or Freelancer: ship, gear, credits, station, standing.</summary>
        public static void Apply(Database db, int race, System.Random rnd)
        {
            var kit = Make(race, rnd);
            Session.ShipIndex = kit.ship;
            Session.Equipment = kit.gear;
            Session.Credits = Worth - Value(db, kit);
            var stations = Stations(db, race);
            if (stations.Count > 0) Session.StationIndex = stations[rnd.Next(stations.Count)];
            Session.Standing = new[] { 0, 0 };
            if (race >= 0) Standing.Move(race, StartFavour, true);
        }
    }
}
