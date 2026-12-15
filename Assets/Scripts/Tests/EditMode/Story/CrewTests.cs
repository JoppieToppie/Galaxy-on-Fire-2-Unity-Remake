// CrewTests.cs
// Feature: docs/notes/bar-and-freelance.md "Crew" (remake, the user's design 2026-11-29, SavedGameRules.Crew): pilots kept
// from the bars, at most the original's three wingmen with the hired guns, paid by flight time, levelling on the
// player's scale with skills that grow by use, dying for good; their ship edited in the hangar in the flown ship's place.
// Expected values: Data.Crew's numbers (Reference/tools/crew/crewsim.py).

using System.Linq;
using GoF2Remake.Data;
using NUnit.Framework;

namespace GoF2Remake.Tests
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public class CrewTests : StoryAreaTestBase
    {
        Database db;
        DataUiTestKit.PrefsSnapshot prefs;

        [SetUp]
        public void NewGameWithCrew()
        {
            prefs = new DataUiTestKit.PrefsSnapshot();
            Session.ResetNewGame();
            Session.Difficulty = Session.DifficultyNormal;
            Session.FreePlay = true;
            Session.GameRules |= SavedGameRules.Crew;
            db = Database.Load();
        }

        [TearDown]
        public void NothingEdited()
        {
            try { Crew.EndEdit(); Crew.EndCargoSwap(); }
            finally { prefs?.Dispose(); }
        }

        static void SetPlayerLevel(int level) => Session.XpBonus += Session.RankStartXp(level) - Session.Xp;

        Agent Pilot(int level, string name = "Ada Quell") => new Agent
        {
            name = name, race = 0, male = false, station = 3, offer = AgentOffer.Crew, portrait = new[] { 10, 1, 2, 3, 0 },
            crewLevel = level, costs = Crew.HirePrice(level),
        };

        [Test]
        public void ThePerGameRuleIsARemakeExtraAndOffAtStart()
        {
            Assert.AreEqual(SavedGameRules.Crew, SavedGameRules.RemakeContent & SavedGameRules.Crew);
            Session.GameRules = SavedGameRules.None;
            Assert.IsFalse(Settings.CrewRule, "the original's wingmen only");
            Settings.CrewRule = true;
            Assert.IsTrue(Crew.Enabled);
        }

        [Test]
        public void AtMostTheOriginalsThreeWithTheHiredGuns()
        {
            Assert.AreEqual(3, Crew.MaxSlots, "Level::createWingmen: the agent and 0-2 friends");
            Crew.Hire(db, Pilot(3));
            Assert.AreEqual(2, Crew.FreeSlots);
            Session.Wingmen = new System.Collections.Generic.List<string> { "Hired A", "Hired B" };
            Assert.AreEqual(0, Crew.FreeSlots);
        }

        [Test]
        public void TheWageFollowsLevelDifficultyAndLoyalty()
        {
            Assert.AreEqual(80, Crew.WagePerMinute(1));
            Assert.AreEqual(210, Crew.WagePerMinute(10));
            Assert.AreEqual(1110, Crew.WagePerMinute(20));
            Session.Difficulty = Session.DifficultyExtreme;
            Assert.AreEqual(340, Crew.WagePerMinute(10), "x1.6 on Extreme");
            Session.Difficulty = Session.DifficultyEasy;
            Assert.AreEqual(170, Crew.WagePerMinute(10), "x0.8 on Easy");
            Session.Difficulty = Session.DifficultyNormal;
            var m = new CrewMember { flownMs = 10f * 3600000f };
            Assert.AreEqual(0.2f, Crew.Loyalty(m), 1e-4f, "2 % an hour together");
            m.flownMs = 50f * 3600000f;
            Assert.AreEqual(0.25f, Crew.Loyalty(m), 1e-4f, "at most 25 %");
            Assert.AreEqual(Crew.BlockPrice(10, 60) * 2 * 0.9f, Crew.BlockPrice(10, 120), 50f, "120 minutes at 10 % off");
            Assert.AreEqual(Crew.BlockPrice(5, 15) + Crew.BlockPrice(5, 30), Crew.HirePrice(5), "signing fee + the first 30 minutes");
        }

        [Test]
        public void ABarPilotIsTheSameEachLookAndStartsAsAnUnknown()
        {
            var a = Pilot(8);
            var m1 = Crew.FromAgent(db, a);
            var m2 = Crew.FromAgent(db, a);
            Assert.AreEqual(m1.ship, m2.ship, "the bar shows what joins");
            Assert.AreEqual(m1.gunnery + m1.piloting + m1.nerve, m2.gunnery + m2.piloting + m2.nerve);
            Assert.AreEqual(8, m1.Level);
            Assert.AreEqual(3 + 2 + 8 / 4, m1.gunnery + m1.piloting + m1.nerve, "1 each + 2 + level / 4");
            Assert.That(new[] { m1.gunnery, m1.piloting, m1.nerve }.Max(), Is.LessThanOrEqualTo(Crew.SkillCap(8)));
            Assert.AreEqual(0, Crew.TitleIndex(m1), "Unknown");
            Assert.That(db.Ship(m1.ship).price, Is.LessThanOrEqualTo(60000), "a cheap hull");
            for (int n = 0; n < 40; n++) Assert.AreNotEqual("-", db.Ship(Crew.StartingShip(db, new System.Random(n))).name, "a hull the dealers sell");
            Assert.IsTrue(m1.equipment.Any(e => db.Item(e.item).TypeId == 0), "a gun");
            Assert.AreEqual(Crew.HireMinutes * 60000f, m1.paidMs);
        }

        [Test]
        public void OffersSitUpToThreeLevelsUnderThePlayer()
        {
            SetPlayerLevel(10);
            for (int r = 0; r < 4; r++) Assert.AreEqual(10 - r, Crew.OfferLevel(_ => r));
            SetPlayerLevel(1);
            Assert.AreEqual(1, Crew.OfferLevel(_ => 3), "at least 1");
        }

        [Test]
        public void ExperienceStopsAtThePlayersLevelAndLevelsGrowSkills()
        {
            SetPlayerLevel(10);
            var m = Crew.Hire(db, Pilot(4));
            int before = m.gunnery + m.piloting + m.nerve;
            m.gunneryUse = 5;
            int gunneryBefore = m.gunnery;
            Assert.IsTrue(Crew.AddXp(m, 10000f));
            Assert.AreEqual(10, m.Level, "never past the player");
            Assert.That(m.gunnery, Is.GreaterThan(gunneryBefore), "the skill used most grows");
            Assert.That(m.gunnery + m.piloting + m.nerve, Is.GreaterThan(before + 6), "about two points a level");
            Assert.That(new[] { m.gunnery, m.piloting, m.nerve }.Max(), Is.LessThanOrEqualTo(Crew.SkillCap(10)));
            Assert.IsFalse(Crew.OnAssist(m), "capped: no new level");
            Assert.IsFalse(Crew.OnKill(m));
            Assert.AreEqual(1, m.kills);
        }

        [Test]
        public void SkillsShapeTheirGunsAndHull()
        {
            Assert.AreEqual(0.5f, Crew.GunFactor(1), 1e-4f);
            Assert.AreEqual(0.8f, Crew.GunFactor(10), 1e-4f);
            Assert.AreEqual(1f, Crew.HullFactor(1), 1e-4f);
            Assert.AreEqual(1f / 0.75f, Crew.HullFactor(10), 1e-4f, "a quarter fewer hits");
            Assert.AreEqual(0f, Crew.RetreatShare(2), "low nerve fights to the end");
            Assert.AreEqual(0.45f, Crew.RetreatShare(10), 1e-4f);
            var m = Crew.FromAgent(db, Pilot(5));
            var (item, damage, _) = Crew.Primary(db, m);
            Assert.That(item, Is.GreaterThanOrEqualTo(0));
            Assert.That(damage, Is.LessThan(db.Item(item).Attr(9) * m.equipment.Count(e => db.Item(e.item).TypeId == 0) + 0.01f));
            Assert.That(Crew.Hull(db, m), Is.GreaterThanOrEqualTo(300));
        }

        [Test]
        public void FlightTimePaysThemAndTheUnpaidLeave()
        {
            var flying = Crew.Hire(db, Pilot(3, "Flies"));
            var waiting = Crew.Hire(db, Pilot(3, "Waits"));
            waiting.paidMs = 0f;
            Crew.Tick(60000f, new[] { flying });
            Assert.AreEqual(Crew.HireMinutes * 60000f - 60000f, flying.paidMs, 1f);
            Assert.AreEqual(60000f, flying.flownMs, 1f);
            Assert.AreEqual(Crew.GraceMs - 60000f, waiting.graceMs, 1f, "the unpaid wait counts down");
            var notes = Crew.DockingNotices(db);
            Assert.AreEqual(1, notes.Count, "out of paid time, said once");
            Assert.AreEqual(0, Crew.DockingNotices(db).Count);
            waiting.graceMs = 0f;
            long credits = Session.Credits;
            notes = Crew.DockingNotices(db);
            Assert.AreEqual(1, notes.Count);
            Assert.IsFalse(Session.CrewMembers.Contains(waiting), "left");
            Assert.That(Session.Credits, Is.GreaterThan(credits), "without the Kaamo Club: ship and gear sold for the player");
            Assert.IsTrue(Crew.Extend(flying, 60) || Session.Credits < Crew.BlockPrice(3, 60, flying));
        }

        [Test]
        public void ADeadPilotIsGoneForGood()
        {
            var m = Crew.Hire(db, Pilot(3));
            Crew.Died(m);
            Assert.AreEqual(0, Session.CrewMembers.Count);
            Assert.AreEqual(1, Session.CrewLost);
        }

        [Test]
        public void EditingTheirShipKeepsThePlayersHoldAndShip()
        {
            Session.ShipIndex = 6;
            var m = Crew.Hire(db, Pilot(3));
            int ownLoad = Shop.MaxLoad(db);   // (theirs included: a paid pilot's hold adds to it)
            Crew.BeginEdit(db, m);
            Assert.AreEqual(m.ship, Session.ShipIndex);
            Assert.AreEqual(ownLoad, Shop.MaxLoad(db), "the hold stays the player's");
            Session.Equipment.Add(new ItemStack(55, 1) { slot = 1 });
            Crew.EndEdit();
            Assert.AreEqual(6, Session.ShipIndex);
            Assert.IsTrue(m.equipment.Exists(e => e.item == 55), "their gear kept the change");
        }

        [Test]
        public void TheCrewIsSavedAndASaveWhileEditingKeepsThePlayersShip()
        {
            Session.ShipIndex = 6;
            var m = Crew.Hire(db, Pilot(6));
            m.xp += 3f;
            m.flownMs = 1234f;
            int crewShip = m.ship, gear = m.equipment.Count;
            Crew.BeginEdit(db, m);
            Assert.IsTrue(SaveGame.Save(1));
            Crew.EndEdit();
            Session.CrewMembers.Clear();
            Session.ShipIndex = 0;
            Assert.IsTrue(SaveGame.Load(1));
            Assert.AreEqual(6, Session.ShipIndex, "the player's own ship, not the crew's being edited");
            Assert.AreEqual(1, Session.CrewMembers.Count);
            var back = Session.CrewMembers[0];
            Assert.AreEqual(crewShip, back.ship);
            Assert.AreEqual(gear, back.equipment.Count);
            Assert.AreEqual(m.xp, back.xp, 1e-3f);
            Assert.AreEqual(1234f, back.flownMs, 1e-3f);
            Assert.AreEqual("Ada Quell", back.name);
            Assert.IsNull(Crew.Editing);
        }

        [Test]
        public void EachShipKeepsItsOwnHoldMovedInTheHangarAndLostWithThePilot()
        {
            Session.ShipIndex = 6;
            Session.Equipment.Clear();
            Session.Cargo.Clear();
            int own = Shop.MaxLoad(db);
            var m = Crew.Hire(db, Pilot(4));
            int theirs = Crew.HoldOf(db, m);
            Assert.That(theirs, Is.GreaterThan(0));
            Assert.AreEqual(own, Shop.MaxLoad(db), "their hold isn't the player's");
            Assert.AreEqual(theirs - 1, Crew.AddToHold(db, m, 98, theirs - 1));
            Assert.AreEqual(1, Crew.AddToHold(db, m, 98, 5), "as far as it has room");
            Assert.AreEqual(0, Crew.HoldFree(db, m));
            // the hangar's crew hold mode: TAKE into the player's hold, STORE back into theirs within its room
            var stock = new StationStock { station = 3, items = m.cargo };
            var h = new Hangar(db, stock) { TransferTo = m };
            Assert.IsTrue(h.Storage);
            Assert.AreEqual(Hangar.Result.Ok, h.Buy(98, out int need));
            Assert.AreEqual(0, need, "free: it is a transfer");
            Assert.AreEqual(1, Shop.CargoOf(98));
            Session.Cargo.Add(new ItemStack(101, 2));
            Assert.AreEqual(Hangar.Result.Ok, h.Sell(101));
            Assert.AreEqual(Hangar.Result.HoldFull, h.Sell(101), "their hold is full again");
            Assert.AreEqual(theirs, Crew.HoldLoad(m));
            Settings.CrewCargoDrop = Settings.CrewCargoNone;
            Assert.AreEqual(theirs, Crew.Died(m), "their hold goes with them");
        }

        [Test]
        public void TogglesAreEachPilotsOwnAndFlipTogether()
        {
            var a = Crew.Hire(db, Pilot(4, "One"));
            var b = Crew.Hire(db, Pilot(4, "Two"));
            Crew.Toggle(new[] { a }, Crew.OrderHoldFire);
            Assert.IsTrue(a.holdFire);
            Assert.IsFalse(b.holdFire, "only the addressed pilot");
            Crew.Toggle(new[] { a, b }, Crew.OrderHoldFire);
            Assert.IsTrue(a.holdFire && b.holdFire, "not all held: all hold");
            Crew.Toggle(new[] { a, b }, Crew.OrderHoldFire);
            Assert.IsFalse(a.holdFire || b.holdFire, "all held: all released");
            Crew.Toggle(new[] { b }, Crew.OrderMissiles);
            Crew.Toggle(new[] { b }, Crew.OrderGear);
            Assert.IsTrue(Crew.Held(b, Crew.OrderMissiles) && Crew.Held(b, Crew.OrderGear));
            Assert.IsTrue(Crew.IsToggle(Crew.OrderGear) && !Crew.IsToggle(Crew.OrderCover));
        }

        [Test]
        public void HaulingSellsTheirCommoditiesForThePlayerAndKeepsTheirMissiles()
        {
            var m = Crew.Hire(db, Pilot(4, "Hauler"));
            Shop.EnterStation(db, 3);
            int missile = db.Items.Find(i => i.TypeId == 1 && i.index > 0).index;
            m.cargo = new System.Collections.Generic.List<ItemStack> { new ItemStack(98, 4), new ItemStack(missile, 6) };
            long before = Session.Credits;
            var (units, credits, stored) = Crew.SellHold(db, m, 3);
            Assert.AreEqual(4, units);
            Assert.IsFalse(stored);
            Assert.That(credits, Is.GreaterThan(0));
            Assert.AreEqual(before + credits, Session.Credits, "the player's credits");
            Assert.AreEqual(0, Crew.HoldCount(m, 98));
            Assert.AreEqual(6, Crew.HoldCount(m, missile), "their missiles stay");
            Assert.AreEqual(4, Crew.TakeFromHold(m, missile, 4));
            Assert.AreEqual(2, Crew.HoldCount(m, missile));
            Assert.IsNull(Crew.Mounted(db, m, 43), "no shield injector fitted");
        }

        [Test]
        public void ACrewShipTakesAStoredKaamoHullAndLeavesItsOwnInTheRow()
        {
            var m = Crew.Hire(db, Pilot(4, "Stored"));
            int theirs = m.ship;
            int stored = theirs == 20 ? 21 : 20;
            Session.KaamoShips.Clear();
            Session.KaamoShips.Add(new StoredShip(stored, 0, null, new System.Collections.Generic.List<ItemStack> { new ItemStack(7, 1) { slot = 1 } }));
            Session.Passengers = 1;   // the player's passengers don't stop a crew ship's change
            Crew.BeginEdit(db, m);
            var h = new Hangar(db, new StationStock { station = 108, items = new System.Collections.Generic.List<ItemStack>() });
            Assert.AreEqual(Hangar.Result.Ok, h.CanUseStored(0));
            Assert.IsTrue(h.UseStored(0));
            Crew.EndEdit();
            Session.Passengers = 0;
            Assert.AreEqual(stored, m.ship, "the stored hull is theirs");
            Assert.AreEqual(theirs, Session.KaamoShips[0].ship, "their old hull takes the row");
            Assert.AreNotEqual(stored, Session.ShipIndex, "the player's ship untouched");
            // a second hull of a stored type isn't parked: one hull per type
            Session.KaamoShips.Add(new StoredShip(m.ship == 22 ? 23 : 22, 0, null));
            Session.KaamoShips[0] = new StoredShip(m.ship, 0, null);
            Crew.BeginEdit(db, m);
            Assert.AreEqual(Hangar.Result.SameShip, h.CanUseStored(0));
            Assert.AreEqual(Hangar.Result.AlreadyStored, h.CanUseStored(1));
        }

        [Test]
        public void ThePlayerAndAPilotSwapShipsEachWithItsGear()
        {
            var m = Crew.Hire(db, Pilot(4, "Swapper"));
            int mine = m.ship == 6 ? 5 : 6;
            Session.ShipIndex = mine;
            Session.Equipment = new System.Collections.Generic.List<ItemStack> { new ItemStack(7, 1) { slot = 1 } };
            Session.Cargo.Clear();
            int theirs = m.ship;
            var theirGear = m.equipment.ConvertAll(e => e.item);
            var h = new Hangar(db, new StationStock { station = 3, items = new System.Collections.Generic.List<ItemStack>() });
            Assert.AreEqual(Hangar.Result.Ok, h.CanSwapWithCrew(m, out _));
            Assert.IsTrue(h.SwapWithCrew(m));
            Assert.AreEqual(theirs, Session.ShipIndex);
            Assert.AreEqual(mine, m.ship);
            Assert.IsTrue(m.equipment.Exists(e => e.item == 7), "your gear goes with your ship");
            foreach (int item in theirGear) Assert.IsTrue(Session.Equipment.Exists(e => e.item == item) || Shop.CargoOf(item) > 0, "theirs is yours");
            Assert.AreEqual(Hangar.Result.SameShip, h.CanSwapWithCrew(new CrewMember { ship = theirs }, out _));
            Session.Cargo.Add(new ItemStack(98, 999));
            Assert.AreEqual(Hangar.Result.HoldFull, h.CanSwapWithCrew(m, out bool overTheirs));
            Assert.IsFalse(overTheirs, "your cargo doesn't fit theirs");
        }

        [Test]
        public void PaidTimeIsCappedAndTheUnusedPartRefundedOnDismissal()
        {
            Session.Credits = 100000000;
            var m = Crew.Hire(db, Pilot(4, "Paid"));
            long hireValue = Crew.Refund(m);
            Assert.That(hireValue, Is.GreaterThan(0), "the first half hour's worth");
            int guard = 0;
            while (Crew.Extend(m, 60) && guard++ < 20) { }
            Assert.AreEqual(Crew.MaxPaidMinutes * 60000f, m.paidMs, 1f, "capped, the last extension cut to what fits");
            Assert.AreEqual(0, Crew.ExtendableMinutes(m, 60));
            Assert.IsFalse(Crew.Extend(m, 60), "fully paid");
            long full = Crew.Refund(m);
            // half of it flown: half of its worth left
            Crew.Tick(m.paidMs / 2f, new[] { m });
            Assert.AreEqual(full / 2.0, Crew.Refund(m), full * 0.01 + 1);
            long credits = Session.Credits, refund = Crew.Refund(m);
            string text = Crew.Leave(db, m);
            Assert.That(Session.Credits, Is.GreaterThanOrEqualTo(credits + refund), "refunded (and the ship sold)");
            StringAssert.Contains(GameNames.Credits(refund), text);
            // a death gives nothing back
            var d = Crew.Hire(db, Pilot(4, "Dies"));
            credits = Session.Credits;
            Crew.Died(d);
            Assert.AreEqual(credits, Session.Credits);
        }

        [Test]
        public void ADeadPilotsHoldDropsAsTheOptionSays()
        {
            var m = Crew.Hire(db, Pilot(4, "Dropper"));
            m.cargo = new System.Collections.Generic.List<ItemStack> { new ItemStack(98, 5), new ItemStack(100, 1) };
            Assert.AreEqual(new[] { 5, 1 }, Crew.Dropped(m, Settings.CrewCargoAll).ConvertAll(s => s.amount).ToArray());
            Assert.AreEqual(new[] { 3, 1 }, Crew.Dropped(m, Settings.CrewCargoHalf).ConvertAll(s => s.amount).ToArray(), "half, rounded up");
            Assert.IsEmpty(Crew.Dropped(m, Settings.CrewCargoNone));
            Settings.CrewCargoDrop = Settings.CrewCargoHalf;
            Assert.AreEqual(2, Crew.Died(m, out var dropped), "the other half lost");
            Assert.AreEqual(4, dropped.Sum(s => s.amount));
        }

        [Test]
        public void GoodsMoveFromOnePilotsHoldToAnothersAndThePlayersHoldComesBack()
        {
            Session.ShipIndex = 6;
            Session.Cargo.Clear();
            Session.Cargo.Add(new ItemStack(100, 3));   // the player's own
            var a = Crew.Hire(db, Pilot(4, "First"));
            var b = Crew.Hire(db, Pilot(4, "Second"));
            Crew.AddToHold(db, a, 98, 5);
            var h = new Hangar(db, new StationStock { station = 3, items = a.cargo }) { TransferTo = a };
            Crew.SwapCargoWith(b);   // "With: Second"
            Assert.AreEqual(Crew.HoldOf(db, b), Shop.MaxLoad(db), "the other pilot's hold stands in");
            Assert.AreEqual(Hangar.Result.Ok, h.Buy(98, out _));
            Assert.AreEqual(1, b.cargo.Find(s => s.item == 98).amount, "from the first pilot's hold to the second's");
            Assert.AreEqual(4, a.cargo.Find(s => s.item == 98).amount);
            Assert.IsTrue(SaveGame.Save(1), "a save meanwhile writes the player's own hold");
            Crew.EndCargoSwap();
            Assert.AreEqual(3, Shop.CargoOf(100), "the player's hold back");
            Assert.IsFalse(Session.Cargo.Exists(s => s.item == 98));
            Assert.IsTrue(SaveGame.Load(1));
            Assert.AreEqual(3, Shop.CargoOf(100));
            Assert.AreEqual(1, Session.CrewMembers.Find(c => c.name == "Second").cargo.Find(s => s.item == 98).amount);
        }

        [Test]
        public void TheirMissilesReloadFromTheirHold()
        {
            var m = Crew.FromAgent(db, Pilot(5));
            var launcher = new ItemStack(31, 0) { slot = 1 };
            m.equipment.Add(launcher);
            Assert.IsFalse(Crew.ReloadSecondary(m, launcher), "none mounted, none in the hold");
            m.cargo.Add(new ItemStack(31, 6));
            Assert.IsTrue(Crew.ReloadSecondary(m, launcher));
            Assert.AreEqual(6, launcher.amount);
            Assert.IsFalse(m.cargo.Exists(s => s.item == 31), "taken from the hold");
        }

        [Test]
        public void MiningNeedsTheirOwnDrillAndPaysUnderThePlayers()
        {
            var m = Crew.FromAgent(db, Pilot(5));
            m.equipment.RemoveAll(e => db.Item(e.item).categoryId == 19);
            Assert.IsNull(Crew.Drill(db, m), "no drill: the Mine order is refused");
            m.equipment.Add(new ItemStack(87, 1) { slot = 1 });   // IMT Extract 2.7
            Assert.AreEqual(87, Crew.Drill(db, m).index);
            Assert.AreEqual(4000f - 250f * db.Item(87).techLevel, Crew.MineTickMs(db.Item(87)), 0.01f);
            Assert.AreEqual(1500f, Crew.MineTickMs(new ItemData { techLevel = 20 }), "at least 1.5 s a tonne");
            Assert.AreEqual(6, Crew.RockTonnes(4), "class D");
            Assert.AreEqual(15, Crew.RockTonnes(7), "class A without a drill bonus");
            var best = db.Items.Where(it => it.categoryId == 19).OrderByDescending(it => it.Attr(33)).First();
            Assert.Greater(Crew.RockTonnes(7, best), Crew.RockTonnes(7));
            Assert.Greater(Crew.RockTonnes(7, best), Crew.RockTonnes(4, best));
        }

        [Test]
        public void TheirWeaponModAndTurretsWorkAsThePlayers()
        {
            var m = Crew.FromAgent(db, Pilot(5));
            m.equipment.RemoveAll(e => db.Item(e.item).categoryId == 28 || db.Item(e.item).categoryId == 8);
            var (item, damage, reload) = Crew.Primary(db, m);
            Assert.That(item, Is.GreaterThanOrEqualTo(0));
            var mod = db.Item(186);   // Nirai Overdrive
            m.equipment.Add(new ItemStack(186, 1) { slot = 3 });
            var (_, modDamage, modReload) = Crew.Primary(db, m);
            Assert.AreEqual(UnityEngine.Mathf.Max(50f, reload * (1f - mod.Attr(39) / 100f)), modReload, 0.01f, "WeaponSystem's fire rate factor");
            Assert.AreEqual(damage * (1f + mod.Attr(40) / 100f), modDamage, 0.01f, "and its damage factor");
            Assert.IsEmpty(Crew.Turrets(db, m));
            m.equipment.Add(new ItemStack(47, 1) { slot = 2 });    // Hammerhead D1
            m.equipment.Add(new ItemStack(180, 1) { slot = 2 });   // Berger AGT 20mm
            CollectionAssert.AreEqual(new[] { 47, 180 }, Crew.Turrets(db, m), "on their turret mounts, in mount order");
        }

        [Test]
        public void EveryRadioKindHasLines()
        {
            var m = Crew.FromAgent(db, Pilot(2));
            foreach (var kind in new[] { Crew.Kill, Crew.Help, Crew.Thanks, Crew.Warn, Crew.LevelUp, Crew.Mourn, Crew.Death, Crew.Static })
                for (int i = 0; i < 10; i++) Assert.IsFalse(string.IsNullOrEmpty(Crew.Line(m, kind, n => i % n)), kind);
            Assert.That(Crew.LineCount(Crew.Death), Is.GreaterThanOrEqualTo(8), "a bunch of last words");
        }

        sealed class CrewRoll : System.Random
        {
            readonly bool offer;
            public int Calls;
            public CrewRoll(bool offer) { this.offer = offer; }
            public override int Next(int maxValue) { Calls++; return offer ? 0 : maxValue - 1; }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void CachedPreCrewLoungeGetsOneRecruitmentRollThatSurvivesSaveLoad(bool offer)
        {
            // A pre-update save already has its bar visitors. Keep its real offers and add the missing roll only once.
            var mission = new Agent { station = 3, offer = AgentOffer.Mission, name = "Existing mission" };
            var stock = new StationStock { station = 3 };
            stock.agents.Add(mission);
            stock.agents.Add(new Agent { station = 3, offer = AgentOffer.SmallTalk });
            Session.RecentStations.Clear();
            Session.RecentStations.Add(stock);
            var rng = new CrewRoll(offer);
            AgentGenerator.Rng = rng;
            Shop.EnterStation(db, 3);
            Assert.AreSame(mission, stock.agents[0], "never reroll the old mission or seller");
            Assert.AreEqual(offer ? 1 : 0, stock.agents.Count(a => a.offer == AgentOffer.Crew));
            int calls = rng.Calls;
            Session.RecentStations[0] = UnityEngine.JsonUtility.FromJson<StationStock>(UnityEngine.JsonUtility.ToJson(stock));
            Shop.EnterStation(db, 3);
            Assert.AreEqual(calls, rng.Calls, "neither docking again nor saving/loading rolls again");
            var restored = Session.RecentStations[0].agents;
            Assert.AreEqual(offer ? 1 : 0, restored.Count(a => a.offer == AgentOffer.Crew));
            Assert.AreEqual(AgentOffer.Mission, restored[0].offer);
            Assert.AreEqual("Existing mission", restored[0].name);
        }

        [Test]
        public void CachedLoungeStillGetsItsCrewRollWhenTheRuleIsEnabledLater()
        {
            Settings.CrewRule = false;
            var stock = new StationStock { station = 3 };
            stock.agents.Add(new Agent { station = 3, offer = AgentOffer.SmallTalk });
            Session.RecentStations.Clear();
            Session.RecentStations.Add(stock);
            AgentGenerator.Rng = new CrewRoll(true);
            Shop.EnterStation(db, 3);
            Assert.IsFalse(stock.agents.Any(a => a.offer == AgentOffer.Crew));
            Settings.CrewRule = true;
            Shop.EnterStation(db, 3);
            Assert.AreEqual(1, stock.agents.Count(a => a.offer == AgentOffer.Crew));
        }

    }
}
