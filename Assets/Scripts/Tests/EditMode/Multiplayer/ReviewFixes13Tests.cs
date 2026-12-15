using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using GoF2Remake.Data;
using GoF2Remake.Modding;
using GoF2Remake.Multiplayer;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace GoF2Remake.Tests
{
    public class ReviewFixes13Tests : SandboxTest
    {
        const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Static;

        [Test]
        public void BadImportDistanceFallsBackToBackup()
        {
            string file = Path.Combine(Sandbox, "advanced-economy-stock.json");
            const string row = "{\"version\":1,\"rows\":[{\"station\":\"1\",\"item\":\"2\",\"amount\":5,\"resale\":0,\"importHops\":\"bad\"}]}";
            File.WriteAllText(file, row);
            File.WriteAllText(file + ".bak", row.Replace("\"bad\"", "1"));
            AdvancedEconomyLedger.Reset();
            try
            {
                LogAssert.Expect(UnityEngine.LogType.Error, new Regex("^Advanced economy: cannot read "));
                LogAssert.Expect(UnityEngine.LogType.Warning, "Advanced economy: recovered the backup snapshot.");
                var ledger = typeof(AdvancedEconomyLedger);
                ledger.GetMethod("LoadSnapshots", Hidden).Invoke(null, new object[] { Sandbox });
                Assert.AreEqual(1, ((IDictionary)ledger.GetField("balances", Hidden).GetValue(null)).Count);
            }
            finally { AdvancedEconomyLedger.Reset(); }
        }

        [Test]
        public void QuotedNameLeavesInvalidCoordinatesForValidation()
        {
            object[] args = { "12 named \"Patrol\" at north 0 0", null };
            Assert.AreEqual(true, typeof(NetAdmin).GetMethod("TakeName", Hidden).Invoke(null, args));
            Assert.AreEqual("Patrol", args[1]);
            object[] quoted = { "12 named \"Scout at the old station\"", null };
            Assert.AreEqual(true, typeof(NetAdmin).GetMethod("TakeName", Hidden).Invoke(null, quoted));
            Assert.AreEqual("Scout at the old station", quoted[1]);
            Assert.AreEqual("12", quoted[0]);
            Assert.AreEqual(false, typeof(NetAdmin).GetMethod("TakeAt", Hidden).Invoke(null, args));
        }

        [Test]
        public void NumericItemAndQuantityStaySeparate()
        {
            var db = typeof(NetGame).GetField("db", Hidden);
            var revision = typeof(NetGame).GetField("dbMods", Hidden);
            object old = db.GetValue(null), previous = revision.GetValue(null);
            try
            {
                var table = new Database();
                table.Items.Add(new ItemData { index = 48 });
                typeof(Database).GetProperty("Economy").SetValue(table, Session.Economy);
                db.SetValue(null, table);
                revision.SetValue(null, ModManager.Revision);
                object[] args = { "48 2", 0, null, null };
                Assert.AreEqual(true, typeof(NetAdmin).GetMethod("ParseReward", Hidden).Invoke(null, args));
                Assert.AreEqual(0, args[1]);
                Assert.AreEqual("48:2", args[2]);
            }
            finally { db.SetValue(null, old); revision.SetValue(null, previous); }
        }

        [Test]
        public void HugeCreditRewardSaturates()
        {
            object[] args = { "1 + 9223372036854775807", 0, null, null };
            Assert.AreEqual(true, typeof(NetAdmin).GetMethod("ParseReward", Hidden).Invoke(null, args));
            Assert.AreEqual(999999999, args[1]);
        }

        [Test]
        public void TimerClampsBeforeNarrowing()
        {
            Assert.IsTrue(NetAdmin.TryTimerSeconds("71582789:00", out int seconds));
            Assert.AreEqual(86400, seconds);
            Assert.IsFalse(NetAdmin.TryTimerSeconds("1:60", out _));
        }

        [Test]
        public void NobodyWinsWhenBothPilotsTimeOut()
        {
            var matches = (IList)typeof(NetArena).GetField("matches", Hidden).GetValue(null);
            Assert.IsEmpty(matches);
            var type = typeof(NetArena).GetNestedType("Match", BindingFlags.NonPublic);
            object match = Activator.CreateInstance(type, true);
            type.GetField("phase").SetValue(match, NetArena.Phase.Loading);
            type.GetField("phaseUntil").SetValue(match, -1f);
            var players = (List<ulong>)type.GetField("players").GetValue(match);
            players.Add(11);
            players.Add(12);
            matches.Add(match);
            try
            {
                NetArena.Tick();
                Assert.IsEmpty(players);
                Assert.IsEmpty(matches);
            }
            finally { matches.Remove(match); }
        }

        [Test]
        public void CrateReservesUtf8BytesForCompleteModelKey()
        {
            var stacks = new List<ItemStack>();
            for (int i = 0; i < 60; i++) stacks.Add(new ItemStack(i + 1000, 1000));
            string key = "mod|" + new string('界', 36);
            string data = NetCrate.BuildData("1|0|0|12345.0|", stacks, key);
            Assert.LessOrEqual(Encoding.UTF8.GetByteCount(data), 509);
            Assert.AreEqual(key, NetCrate.SplitData(data)[5]);
            string header = "1|0|0|12345.0|";
            var full = NetCrate.SplitData(NetCrate.BuildData(header, stacks, new string('x', 509 - header.Length - 1)));
            StringAssert.StartsWith("1000:1000", full[4]);
            Assert.IsEmpty(full[5]);
            Assert.AreEqual("mod|path.glb", NetCrate.SplitData("1|0|0|0|1:1|mod|path.glb")[5]);
        }

        [Test]
        public void DirectAddressesRequireIpv4()
        {
            string status = NetGame.Status;
            try
            {
                Assert.IsFalse(NetGame.ParseAddress("::1", out _, out _));
                Assert.IsTrue(NetGame.ParseAddress("::ffff:127.0.0.1", out string ip, out _));
                Assert.AreEqual("127.0.0.1", ip);
            }
            finally { NetGame.Status = status; }
        }

        [Test]
        public void FailedRememberKeepsUnnamedExistingPlayer()
        {
            string file = Path.Combine(Sandbox, "known.json"), id = new string('A', 64);
            File.WriteAllText(file, "{\"players\":[{\"id\":\"" + id + "\"}]}");
            var known = new NetKnownPlayers(file);
            var before = known.Find(id);
            Assert.IsNotNull(before);
            Directory.CreateDirectory(file + ".tmp");
            Assert.IsFalse(known.Remember(id, "x", true));
            Assert.AreSame(before, known.Find(id));
            Assert.IsFalse(before.blocked);
        }

        [Test]
        public void LobbyNeverPublishesAPartialSignature()
        {
            var entries = new List<string>();
            for (int i = 0; i < 32; i++) entries.Add("mod" + i + "@1#" + new string('a', 64));
            string list = string.Join(";", entries);
            Assert.Greater(list.Length, 2000);
            Assert.AreEqual("", NetMods.LobbyList(list));
            Assert.IsEmpty(NetMods.Missing(NetMods.LobbyList(list), list));
            Assert.AreEqual(entries[0], NetMods.LobbyList(entries[0]));
        }
    }
}
