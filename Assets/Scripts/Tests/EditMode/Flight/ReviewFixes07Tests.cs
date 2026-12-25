using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class ReviewFixes07Tests : SandboxTest
    {
        const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Static;

        [Test]
        public void ExhaustedRotationOnlyOffersEligibleMissions()
        {
            var old = AgentGenerator.Rng;
            var active = NetSession.ActiveProvider;
            try
            {
                NetSession.ActiveProvider = () => false;
                AgentGenerator.Rng = new System.Random(42);
                Session.CampaignMission = 20;
                var pick = typeof(AgentGenerator).GetMethod("PickType", Hidden);
                for (int i = 0; i < 500; i++)
                {
                    Session.UsedMissionTypes = Enumerable.Repeat(true, 15).ToArray();
                    Session.UsedMissionTypes[8] = Session.UsedMissionTypes[10] = false;
                    int kind = (int)pick.Invoke(null, new object[] { 5 });
                    Assert.AreNotEqual(8, kind);
                    Assert.AreNotEqual(10, kind);
                }
            }
            finally { AgentGenerator.Rng = old; NetSession.ActiveProvider = active; }
        }

        [Test]
        public void GraphCarriesFractionalFrames()
        {
            var scene = Benchmark.Measure("minute", Enumerable.Repeat(1000f / 30f, 1800).ToArray());
            Assert.That(scene.fps.Length, Is.InRange(119, 121));
        }

        [Test]
        public void ShownFramesAreWeightedByRenderedFrames()
        {
            var a = Enumerable.Repeat(10f, 100).ToArray();
            var b = Enumerable.Repeat(20f, 50).ToArray();
            var scenes = new[] { Benchmark.Measure("a", a), Benchmark.Measure("b", b, shownPerFrame: 3f) };
            Assert.AreEqual(250f / 150f, Benchmark.Overall("all", scenes, a.Concat(b).ToArray(), 0, 0, 0, null).shownPerFrame, 1e-5f);
        }

        static void WithCareer(Action run)
        {
            var active = NetSession.ActiveProvider;
            var utc = NetSession.UtcProvider;
            var mates = GameHooks.WingmatesNearby;
            var state = Career.State;
            try
            {
                NetSession.ActiveProvider = () => true;
                NetSession.UtcProvider = () => 8640001;
                GameHooks.WingmatesNearby = () => 1;
                Career.Reset();
                Career.Refresh();
                Career.State.contracts.Clear();
                run();
            }
            finally
            {
                Career.State = state;
                GameHooks.WingmatesNearby = mates;
                NetSession.UtcProvider = utc;
                NetSession.ActiveProvider = active;
            }
        }

        [Test]
        public void PerkSwitchAndThrusterScalingAreAppliedOnce() => WithCareer(() =>
        {
            using var scope = new SettingsScope<bool>(() => Settings.CareerPerks, v => Settings.CareerPerks = v);
            while (Career.State.perks.Count < Career.PerkCount) Career.State.perks.Add(0);
            Career.State.perks[(int)Perk.Wingman] = 2;
            Career.State.perks[(int)Perk.Thrusters] = 1;
            Settings.CareerPerks = false;
            Assert.AreEqual(1.1f, Career.WingFactor(), 1e-4f);
            Settings.CareerPerks = true;
            var stats = new FlightStats { handling = 100, agility = 20 };
            Career.ApplyFlight(stats);
            var model = new FlightModel();
            model.Configure(stats);
            Assert.AreEqual(24f * 1.03f, model.Handling, 1e-3f);
        });

        [Test]
        public void StoredAndPartiallyRecoveredCostsStayWithTheirUnits() => WithCareer(() =>
        {
            var stored = new ItemStack(7, 2);
            Career.Bought(7, 1000);
            Career.Bought(7, 1000);
            Career.StoreCost(stored, 2);
            Career.Removed(7, 1);   // a mined unit delivered while the purchased goods are stored
            Career.RecoverCost(stored, 1);
            Career.Sold(7, 5000);
            Career.Sold(7, 5000);
            Assert.AreEqual(4000, Career.State.tradeProfit);
            Assert.AreEqual(1, stored.purchasedUnits);
            Career.RecoverCost(stored, 1);
            Career.Sold(7, 5000);
            Assert.AreEqual(8000, Career.State.tradeProfit);
        });

        [Test]
        public void DeliveryConsumesPurchaseCost() => WithCareer(() =>
        {
            Career.Bought(7, 1000);
            Career.Removed(7, 1);
            Career.Sold(7, 5000);
            Assert.AreEqual(0, Career.State.tradeProfit);
        });

        [Test]
        public void StationsAreDistinctWithinAContract() => WithCareer(() =>
        {
            var c = new CareerContract { kind = (int)ContractKind.Stations, target = 3 };
            Career.State.contracts.Add(c);
            Career.Docked(1, false);
            Career.Docked(2, false);
            Career.Docked(1, false);
            Assert.AreEqual(2, c.progress);
            Assert.IsFalse(c.done);
        });

        [Test]
        public void RankThresholdsExtendPastFourDigits()
        {
            Assert.AreEqual(10000, Career.RankOf(Career.RankStart(10000)));
            Assert.AreEqual(9999, Career.RankOf(Career.RankStart(10000) - 1));
        }

        [Test]
        public void RerollRejectsExpiredDaily() => WithCareer(() =>
        {
            var c = new CareerContract();
            Career.State.contracts.Add(c);
            int day = Career.State.rerollDay;
            NetSession.UtcProvider = () => 8640001 + 86400;
            Assert.IsFalse(Career.Reroll(c));
            Assert.AreEqual(day, Career.State.rerollDay);
        });

        [Test]
        public void AwardSurvivesMidnight() => WithCareer(() =>
        {
            int calls = 0;
            NetSession.UtcProvider = () => 8640001 + (calls++ == 0 ? 0 : 86400);
            var c = new CareerContract { kind = (int)ContractKind.Missions, target = 1 };
            Career.State.contracts.Add(c);
            Career.Note(Deed.Mission);
            Assert.IsTrue(c.done);
        });

        static Database Hull()
        {
            var db = new Database();
            Session.ShipIndex = 0;
            Session.Equipment.Clear();
            Session.Cargo.Clear();
            db.Ships.Add(new ShipData { index = 0, slots = new ShipSlots { primary = 1, secondary = 2 } });
            db.Items.Add(new ItemData { index = 0, type = "secondary" });
            db.Items.Add(new ItemData { index = 1, type = "secondary" });
            db.Items.Add(new ItemData { index = 2, type = "commodity", minPrice = 50, maxPrice = 100 });
            return db;
        }

        [Test]
        public void TakingAReplacementRestoresFactoryAmmo()
        {
            var db = Hull();
            db.IntegratedItems[0] = new List<ItemStack> { new ItemStack(0, 10) };
            Session.Equipment.Add(new ItemStack(1, 4) { integratedMount = 1, integratedAmmo = 7 });
            var applying = typeof(Database).GetField("applying", Hidden);
            var prior = applying.GetValue(null);
            try
            {
                applying.SetValue(null, db);
                Cheats.TakeItem(1, 0, true, out _);
                var restored = Session.Equipment.Single();
                Assert.IsTrue(restored.builtIn);
                Assert.AreEqual(0, restored.item);
                Assert.AreEqual(7, restored.amount);
            }
            finally { applying.SetValue(null, prior); }
        }

        [Test]
        public void ExpiredJobsRefillOnTheFirstRefresh()
        {
            Session.ContactBoards["x"] = new List<KeyValuePair<string, double>>
            {
                new("a", 0), new("b", 0), new("c", double.MaxValue)
            };
            var pool = new[] { "a", "b", "c", "d" }.Select(k => new KeyValuePair<string, int>(k, 0)).ToList();
            var result = Contacts.Board("x", pool, new System.Random(1));
            Assert.AreEqual(3, result.Distinct().Count());
            Assert.Contains("d", result);
        }

        static void Guest(Action run)
        {
            var active = GameHooks.CoopActive;
            var leader = GameHooks.CoopLeader;
            try
            {
                GameHooks.CoopActive = () => true;
                GameHooks.CoopLeader = () => false;
                CoopCampaign.Reset();
                run();
            }
            finally { CoopCampaign.Reset(); GameHooks.CoopActive = active; GameHooks.CoopLeader = leader; }
        }

        static void LeaderAt(int index, int serial = 0)
        {
            var state = new CoopCampaign.State { index = index, failSerial = serial, targets = new List<int> { -1, 45, 22 } };
            CoopCampaign.ApplyLeader(CoopCampaign.ToJson(state), new Database());
        }

        [Test]
        public void RestartInvalidatesAnOpenSuccess() => Guest(() =>
        {
            Session.CampaignMission = 52;
            LeaderAt(52);
            Story.Mission.won = true;
            CoopCampaign.SuccessOpened(52);
            LeaderAt(52, 1);
            Assert.AreEqual(CoopCampaign.SuccessResult.Invalidated, CoopCampaign.CloseSuccess(52));
            Assert.IsFalse(Story.Mission.won);
        });

        [Test]
        public void DelayedCatchUpAppliesLeaderTargets() => Guest(() =>
        {
            Session.CampaignMission = 58;
            CoopCampaign.SuccessOpened(58);
            LeaderAt(59);
            Assert.IsTrue(CoopCampaign.SuccessClosed(58));
            Session.CampaignMission = 59;
            Session.StoryTargets.Clear();
            CoopCampaign.OnAdvanced(58, 59, true);
            CollectionAssert.AreEqual(new[] { -1, 45, 22 }, Session.StoryTargets);
            Session.StoryTargets.Add(77);
            CoopCampaign.GuestTick(new Database());
            CollectionAssert.Contains(Session.StoryTargets, 77);
        });

        [Test]
        public void ValidSkippedStepWaitsAhead() => Guest(() =>
        {
            Session.CampaignMission = 52;
            LeaderAt(52);
            CoopCampaign.OnAdvanced(52, 54, true);
            Session.CampaignMission = 54;
            var timer = typeof(CoopCampaign).GetField("aheadSince", Hidden);
            timer.SetValue(null, Time.unscaledTime - 180f);
            CoopCampaign.GuestTick(new Database());
            Assert.AreEqual(-1f, timer.GetValue(null));
            Assert.AreEqual(54, Story.Index);
        });

        [Test]
        public void ImportedFreelanceGoalUsesCrewCount()
        {
            var save = new SaveData { campaignMission = 13, storyMission = new StoryMission { type = StoryType.FreelanceCount, value = 13 } };
            CoopCampaign.ConvertHostSlot(save);
            Assert.AreEqual(3, save.storyMission.value);
        }

        [Test]
        public void CrewDeliveriesUseActualClubStorage()
        {
            var db = Hull();
            Session.KaamoState = 3;
            Session.RecentStations.Clear();
            Session.RecentStations.Add(new StationStock { station = KaamoClub.Station });
            var member = new CrewMember { cargo = new List<ItemStack> { new ItemStack(2, 5) } };
            Crew.SellHold(db, member, KaamoClub.Station);
            Assert.AreEqual(5, Session.KaamoItems.Single(s => s.item == 2).amount);
        }

        [Test]
        public void FlightExperienceRetainsSubFloatGains()
        {
            Session.GameRules |= SavedGameRules.Crew;
            Session.XpBonus = Session.RankStartXp(Session.MaxRank);
            var member = new CrewMember { xp = 1197f };
            for (int i = 0; i < 7200; i++) Crew.AddXp(member, 8.333f * Crew.XpPerFlightMs);
            Assert.AreEqual(1197.25f, member.xp, 0.01f);
        }

        [Test]
        public void CrewEditingRestoresSecondarySelection()
        {
            var db = Hull();
            Session.SelectedSecondary = 42;
            try { Crew.BeginEdit(db, new CrewMember { ship = 0 }); }
            finally { Crew.EndEdit(); }
            Assert.AreEqual(42, Session.SelectedSecondary);
        }

        [Test]
        public void NearlyDownMountKeepsItsTilt()
        {
            var mount = new WeaponMount { turretUp = new[] { 0.01f, -1f, 0f } };
            Assert.Less(Vector3.Distance(mount.TurretTurn * Vector3.up, mount.TurretUpLocal), 0.0002f);
        }

        [Test]
        public void SharedResetEvictsMountTable()
        {
            var field = typeof(Database).GetField("gameMounts", Hidden);
            field.SetValue(null, new List<WeaponMountSet>());
            typeof(Database).GetMethod("ResetShared", Hidden).Invoke(null, null);
            Assert.IsNull(field.GetValue(null));
        }

        [Test]
        public void ExpiredBountyCannotPayBeforeNextUpdate()
        {
            var board = new FactionBounties();
            board.Active.Add(new FactionBounties.Bounty { target = "pilot", end = 100, credits = 50 });
            Assert.IsEmpty(board.Claim("pilot", "other", false, _ => 0, 100, out _));
        }

        static FlightModel Model(bool chorus = false, FlightRules rules = null)
        {
            var model = new FlightModel { FreeFlight = true, ChorusFlight = chorus, TravelBoostAllowed = true };
            model.Configure(new FlightStats
            {
                rules = rules ?? new FlightRules(), handling = 100f,
                free = new FlightTuning { boostSpeed = 100, boostDurationMs = 1000, boostRechargeMs = 2000,
                    bonus = new FlightBonus { lowSpeedResistance = 50f } }
            });
            return model;
        }

        static FlightModel.FrameResult Fly(FlightModel model, float ms, float thrust = 1f) =>
            model.StepFree(new FlightModel.FreeInput { thrust = thrust }, ms, Quaternion.identity, Vector3.up, Vector3.right);

        [Test]
        public void FastShipCannotClaimInstantLowSpeedResistance()
        {
            var model = Model(true, new FlightRules { lowSpeedDelayMs = 0f, lowSpeedSpeed = 0.01f });
            for (int i = 0; i < 100; i++) Fly(model, 10);
            Assert.Greater(model.FreeVelocity.magnitude, 0.01f);
            Assert.AreEqual(1f, model.DamageTakenFactor);
        }

        [Test]
        public void CancellingTravelDoesNotStartRegularBoost()
        {
            var model = Model(true);
            model.ToggleTravelBoost();
            Fly(model, 100);
            Assert.IsTrue(model.TravelBoosting);
            model.ToggleTravelBoost();
            Fly(model, 16);
            Assert.IsFalse(model.IsBoosting);
        }

        [Test]
        public void ChorusRespectsZeroCollisionRetention()
        {
            var model = Model(true, new FlightRules { collisionPushDecay = 0f });
            model.AddCollisionPush(2f);
            Assert.Greater(Fly(model, 16).sidePushUnits, 0f);
            Assert.AreEqual(0f, Fly(model, 16).sidePushUnits);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void LevelOutCorrectsPitchAndFinishesWithZeroLean(bool chorus)
        {
            var model = Model(chorus, new FlightRules { levelDoneLean = 0 });
            model.LevelPitch = true;
            model.LevelOutNow();
            var q = Quaternion.Euler(-20, 0, 0);
            for (int i = 0; i < 500 && model.IsLeveling; i++)
            {
                var step = model.StepFree(default, 16, q, q * Vector3.up, q * Vector3.right);
                q *= Quaternion.Euler(step.pitchDeg, step.yawDeg, step.rollDeg);
            }
            Assert.IsFalse(model.IsLeveling);
            Assert.Less(Mathf.Abs((q * Vector3.forward).y), 0.011f);
        }

        [Test]
        public void EqualSpeedAllowsStrafingWithZeroLegacyShare()
        {
            var model = Model(false, new FlightRules { equalDirectionalTopSpeed = true, freeStrafeShare = 0 });
            model.StepFree(new FlightModel.FreeInput { strafe = 1 }, 500, Quaternion.identity, Vector3.up, Vector3.right);
            Assert.Greater(model.FreeVelocity.x, 0);
        }

        [Test]
        public void CollisionTravelIsStableAcrossFrameRates()
        {
            float Travel(int count)
            {
                var model = Model();
                model.AddCollisionPush(5f);
                float sum = 0;
                for (int i = 0; i < count; i++) sum += Fly(model, 1000f / count).sidePushUnits;
                return sum;
            }
            float baseline = Travel(60);
            Assert.Greater(baseline, 0);
            Assert.AreEqual(baseline, Travel(120), baseline * 0.05f);
        }

        [Test]
        public void EnergyDisplayAndRestartLatchFollowThePool()
        {
            var model = Model(false, new FlightRules { freeBoostScale = 0 });
            model.BoostHeld = true;
            Fly(model, 500);
            Assert.AreEqual(0.5f, model.BoostLeftPercent, 0.01f);
            Assert.Greater(model.FreeVelocity.z, 0f);
            Fly(model, 500);
            for (int i = 0; i < 30; i++) Fly(model, 100);
            Assert.IsFalse(model.BoostReady);
            model.BoostHeld = false;
            Fly(model, 10);
            Assert.IsTrue(model.BoostReady);
        }

        [Test]
        public void FactoryClaimChangesInvalidateWatch()
        {
            var db = Hull();
            var watch = new Hangar.EquipmentWatch();
            var stack = new ItemStack(1, 1);
            Session.Equipment.Add(stack);
            Assert.IsTrue(watch.Changed(db, Session.Equipment));
            Assert.IsFalse(watch.Changed(db, Session.Equipment));
            stack.integratedMount = 1;
            Assert.IsTrue(watch.Changed(db, Session.Equipment));
        }

        [Test]
        public void SecondaryDistributionSkipsRestrictedMount()
        {
            var db = Hull();
            db.WeaponMounts.Add(new WeaponMountSet { ship = 0, mounts = new List<WeaponMount>
            {
                new WeaponMount { slotType = 1 }, new WeaponMount { slotType = 1, accepts = new[] { "1" } }
            } });
            var slots = (int[])typeof(Hangar).GetMethod("DistributionSlots", Hidden).Invoke(null, new object[] { db, 0 });
            CollectionAssert.AreEqual(new[] { 1 }, slots);
            db.IntegratedItems[0] = new List<ItemStack> { new ItemStack(0, 1) };
            Session.Equipment.Add(new ItemStack(1, 1) { integratedMount = 1 });
            Assert.IsFalse(Hangar.SlotAccepts(db, 0, Session.Equipment, 1, 0, 0));
        }

        [Test]
        public void SaleReportsItsQuotedPrice()
        {
            var db = Hull();
            Session.Cargo.Add(new ItemStack(2, 1));
            var hangar = new Hangar(db, new StationStock { station = 1 });
            var old = GameHooks.StockItemChanged;
            int received = 0;
            try
            {
                GameHooks.StockItemChanged = (station, item, delta, price) => received = price;
                int expected = hangar.SellPriceOf(2);
                Assert.Greater(expected, 0);
                hangar.Sell(2);
                Assert.AreEqual(expected, received);
            }
            finally { GameHooks.StockItemChanged = old; }
        }

        [Test]
        public void TimerKeepsElapsedDays()
        {
            Assert.AreEqual("25:00:00.00", LiveSplitLink.GameTime(90000000));
            Assert.AreEqual("1:00:00.00", LiveSplitLink.GameTime(3600000));
        }

        [Test]
        public void DisabledWantedTrackYieldsToSpecters()
        {
            Assert.AreEqual(MusicTracks.SpectersMany, MusicTracks.Category(5, false, MusicTracks.WantedCategory,
                false, false, true, false, track => track != MusicTracks.Wanted));
        }

        [Test]
        public void CarryOverKeepsUpgradesAndOnlyTransferableItems()
        {
            var save = new SaveData
            {
                ship = 5, shipMods = new List<int> { 1, 2 },
                kaamoShips = new List<StoredShip> { new StoredShip(5, 0, new List<int> { 0, 1 }) },
                kaamoItems = new List<ItemStack> { new ItemStack(10, int.MaxValue) },
                equipment = new List<ItemStack> { new ItemStack(5, 1) { builtIn = true }, new ItemStack(6, 1) },
                cargo = new List<ItemStack> { new ItemStack(10, 1) }
            };
            NewGamePlus.Apply(save);
            CollectionAssert.AreEquivalent(new[] { 0, 1, 2 }, Session.KaamoShips.Single().mods);
            Assert.IsFalse(Session.KaamoItems.Exists(s => s.item == 5));
            Assert.IsTrue(Session.KaamoItems.Exists(s => s.item == 6));
            Assert.AreEqual(int.MaxValue, Session.KaamoItems.Single(s => s.item == 10).amount);
        }

        [Test]
        public void NewSessionClearsNewsCooldown()
        {
            var last = typeof(NewsTicker).GetField("lastFlagTime", Hidden);
            last.SetValue(null, 36000f);
            Session.ResetNewGame();
            Assert.Less((float)last.GetValue(null), -600f);
        }

        [Test]
        public void NetworkBattleClockUsesSessionTime() => WithCareer(() =>
            Assert.AreEqual(8640001L, NpcFactionWar.StatusNow));

        [Test]
        public void InvalidChunkSizeStopsWavParsing()
        {
            byte[] bytes = System.Text.Encoding.ASCII.GetBytes("RIFF____WAVELIST____");
            BitConverter.GetBytes(-8).CopyTo(bytes, 16);
            Assert.Throws<FormatException>(() => OriginalAudio.Wav(bytes, "x"));
        }
    }
}
