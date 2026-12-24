using System;
using System.Collections.Generic;
using System.IO;
using GoF2Remake.Data;
using UnityEngine;

namespace GoF2Remake.Multiplayer
{
    public static partial class NetPlayerStations
    {
        [Serializable]
        sealed class StationCargoTarget
        {
            public string account;
            public int item;
            public int amount;
        }

        [Serializable]
        sealed class StationCreditTarget
        {
            public string account;
            public long amount;
        }

        [Serializable]
        sealed class StationFactionBankTarget
        {
            public string factionId;
            public long amount;
        }

        [Serializable]
        sealed class StationShipTarget
        {
            public string account;
            public List<StoredShip> ships = new List<StoredShip>();
        }

        [Serializable]
        sealed class StationRecoveryTarget
        {
            public string account;
            public List<DeathRecovery> recoveries = new List<DeathRecovery>();
        }

        [Serializable]
        sealed class StationTransactionJournal
        {
            // Legacy single-profile field: retained so an interrupted journal from the first version can recover.
            public string account;
            public string registryJson;
            public string advancedEconomyJson;
            // Durable completion marker; old journals deserialize as unfinished.
            public bool completed;
            public List<StationCargoTarget> cargo = new List<StationCargoTarget>();
            public List<StationCreditTarget> credits = new List<StationCreditTarget>();
            public List<StationFactionBankTarget> factionBanks = new List<StationFactionBankTarget>();
            public List<StationShipTarget> storedShips = new List<StationShipTarget>();
            public List<StationRecoveryTarget> deathRecoveries = new List<StationRecoveryTarget>();
            /// <summary>The player market after this commit (NetWorld, world.json); commits 0: it doesn't touch it.</summary>
            public MarketTarget market = new MarketTarget();

            /// <summary>What the journal says of one profile.</summary>
            public void Of(string id, out Dictionary<int, int> cargoOf, out long? creditsOf, out List<StoredShip> shipsOf, out List<DeathRecovery> recoveriesOf)
            {
                cargoOf = new Dictionary<int, int>(); creditsOf = null; shipsOf = null; recoveriesOf = null;
                foreach (var target in cargo) if (target.account == id) cargoOf[target.item] = target.amount;
                foreach (var target in credits) if (target.account == id) creditsOf = target.amount;
                foreach (var target in storedShips) if (target.account == id) shipsOf = target.ships;
                foreach (var target in deathRecoveries) if (target.account == id) recoveriesOf = target.recoveries;
            }
        }

        /// <summary>The pending journal was committed in this session, so the hosting player's running game moved with it: a
        /// retry must not set it back to those amounts (it was played on since).</summary>
        static bool hostGameMoved;

        static string TransactionPath => path == null ? null : path + ".transaction";

        // Fail closed while absolute journal targets may still be replayed. Profile uploads
        // cannot safely replace a durable target until recovery has completed.
        internal static bool ProfileWritesBlocked => NetGame.IsServer &&
            !string.IsNullOrEmpty(TransactionPath) && File.Exists(TransactionPath) && !CompletedTransactionJournal();

        static bool CompletedTransactionJournal()
        {
            try
            {
                return File.Exists(TransactionPath) && JsonUtility.FromJson<StationTransactionJournal>(File.ReadAllText(TransactionPath))?.completed == true;
            }
            catch { return false; }
        }

        /// <summary>Apply a committed profile-credit delta to its online controller's live game.</summary>
        internal static void NotifyProfileCreditChange(string account, long delta, string reason)
        {
            if (string.IsNullOrEmpty(account) || delta == 0) return;
            foreach (ulong client in NetProfiles.ClientsOf(account))
            {
                if (!NetProfiles.Controls(client)) continue;
                // The host profile was updated directly by NetProfiles.SetCreditsAmount.
                if (NetGame.PersistentHost && client == NetGame.LocalId) break;
                NetState.Instance?.SendStationCreditDelta(client, delta, reason ?? "Station transaction");
                break;
            }
        }

        // Positive amount deposits into the faction, negative amount withdraws.
        internal static bool CommitFactionBankTransfer(string account, string factionId, long amount)
        {
            if (amount == 0 || amount == long.MinValue || ProfileWritesBlocked) return false;
            return CommitProfileTransaction(null,
                new List<(string account, long delta)> { (account, -amount) },
                new List<(string factionId, long delta)> { (factionId, amount) });
        }

        internal static bool CommitCargoTransaction(string account, params (int item, int delta)[] changes)
        {
            var cargo = new List<(string account, int item, int delta)>();
            if (changes != null)
                foreach (var change in changes) cargo.Add((account, change.item, change.delta));
            return CommitProfileTransaction(cargo, null, null);
        }

        /// <summary>
        /// Atomically removes construction cargo, pays the contributor, debits the owning faction treasury,
        /// and commits the updated station ledger through the same write-ahead journal.
        /// </summary>
        internal static bool CommitConstructionContribution(string account, string factionId, int item, int amount, long payout)
        {
            if (string.IsNullOrEmpty(factionId) || payout <= 0) return false;
            return CommitProfileTransaction(
                new List<(string account, int item, int delta)> { (account, item, -amount) },
                new List<(string account, long delta)> { (account, payout) },
                new List<(string factionId, long delta)> { (factionId, -payout) });
        }

        /// <summary>One durable settlement for a marketplace buyer's cargo/credits and the seller's credits.</summary>
        internal static bool CommitMarketplaceTransaction(string buyer, string seller, int item, int amount, long total)
        {
            return CommitProfileTransaction(
                new List<(string account, int item, int delta)> { (buyer, item, amount) },
                new List<(string account, long delta)> { (buyer, -total), (seller, total) }, null);
        }

        internal static bool CommitMarketplaceFactionTransaction(string buyer, string factionId, int item, int amount, long total)
        {
            return CommitProfileTransaction(
                new List<(string account, int item, int delta)> { (buyer, item, amount) },
                new List<(string account, long delta)> { (buyer, -total) },
                new List<(string factionId, long delta)> { (factionId, total) });
        }

        /// <summary>Goods and credits the server moves between profiles itself (a trade between two pilots, a market order):
        /// all of it from the saved games as one journalled commit, or nothing (false: someone's saved game hasn't it).</summary>
        /// <param name="market">The player market as it is after a market order's transfer, in the same commit.</param>
        internal static bool CommitTransfer(List<(string account, int item, int delta)> cargo, List<(string account, long delta)> credits,
            MarketTarget market = null) =>
            CommitProfileTransaction(cargo, credits, null, registryUnchanged: true, market: market);

        /// <summary>
        /// Commits station state and absolute profile targets through a write-ahead journal. Replaying targets is
        /// idempotent: a crash between any profile write and the registry write cannot apply a transfer twice.
        /// </summary>
        internal static bool CommitStoredShipTransaction(string account, List<StoredShip> targetShips)
        {
            if (string.IsNullOrEmpty(account) || targetShips == null || targetShips.Count > 100 ||
                targetShips.Exists(x => x == null || x.ship < 0)) return false;
            return CommitProfileTransaction(null, null, null,
                new List<(string account, List<StoredShip> ships)> { (account, new List<StoredShip>(targetShips)) });
        }

        internal static bool CommitEconomyTrade(string account, int item, int delta, long credits,
            string faction, long tax, string economyJson, bool registryUnchanged = false)
        {
            if (string.IsNullOrEmpty(economyJson)) return false;
            return CommitProfileTransaction(new List<(string account, int item, int delta)> { (account, item, delta) },
                credits == 0 ? null : new List<(string account, long delta)> { (account, credits) },
                tax == 0 ? null : new List<(string factionId, long delta)> { (faction, tax) },
                economyJson: economyJson, registryUnchanged: registryUnchanged);
        }

        internal static bool CommitFreightRescueReward(string account, long reward, string economyJson)
        {
            if (string.IsNullOrEmpty(account) || reward <= 0 || string.IsNullOrEmpty(economyJson) || ProfileWritesBlocked) return false;
            return CommitProfileTransaction(null, new List<(string account, long delta)> { (account, reward) }, null, economyJson: economyJson);
        }

        static bool CommitProfileTransaction(
            List<(string account, int item, int delta)> cargoChanges,
            List<(string account, long delta)> creditChanges,
            List<(string factionId, long delta)> factionBankChanges,
            List<(string account, List<StoredShip> ships)> shipChanges = null,
            StationRecoveryTarget recoveryTarget = null, bool registryOnly = false, string economyJson = null,
            bool registryUnchanged = false, MarketTarget market = null)
        {
            if (!NetGame.IsServer || persistenceFaulted || registry == null || string.IsNullOrEmpty(path)) return false;
            if (ProfileWritesBlocked)
            {
                if (!RecoverPendingTransaction())
                {
                    persistenceFaulted = true;
                    registry = null;
                    Debug.LogError("NetPlayerStations: station persistence has been disabled because a pending transaction failed recovery.");
                }
                return false; // The caller's mutation predates recovery; retry against the recovered registry.
            }

            var cargoTargets = new Dictionary<(string account, int item), int>();
            foreach (var change in cargoChanges ?? new List<(string, int, int)>())
            {
                if (string.IsNullOrEmpty(change.account) || change.item < 0 || change.delta == 0) return false;
                var key = (change.account, change.item);
                int current = cargoTargets.TryGetValue(key, out int staged)
                    ? staged : NetProfiles.CargoAmount(change.account, change.item);
                if (current < 0) return false;
                long next = (long)current + change.delta;
                if (next < 0 || next > int.MaxValue) return false;
                cargoTargets[key] = (int)next;
            }

            var creditTargets = new Dictionary<string, long>(StringComparer.Ordinal);
            foreach (var change in creditChanges ?? new List<(string, long)>())
            {
                if (string.IsNullOrEmpty(change.account) || change.delta == 0) return false;
                long current = creditTargets.TryGetValue(change.account, out long staged)
                    ? staged : NetProfiles.CreditAmount(change.account);
                if (current < 0) return false;
                if (change.delta > 0 && current > long.MaxValue - change.delta) return false;
                long next = current + change.delta;
                if (next < 0) return false;
                creditTargets[change.account] = next;
            }


            var factionBankTargets = new Dictionary<string, long>(StringComparer.Ordinal);
            foreach (var change in factionBankChanges ?? new List<(string, long)>())
            {
                if (string.IsNullOrEmpty(change.factionId) || change.delta == 0) return false;
                long current = factionBankTargets.TryGetValue(change.factionId, out long staged)
                    ? staged : NetFactions.BankAmount(change.factionId);
                if (current < 0) return false;
                if (change.delta > 0 && current > long.MaxValue - change.delta) return false;
                long next = current + change.delta;
                if (next < 0) return false;
                factionBankTargets[change.factionId] = next;
            }

            var shipTargets = new Dictionary<string, List<StoredShip>>(StringComparer.Ordinal);
            foreach (var change in shipChanges ?? new List<(string, List<StoredShip>)>())
            {
                if (string.IsNullOrEmpty(change.account) || change.ships == null || change.ships.Count > 100 ||
                    change.ships.Exists(x => x == null || x.ship < 0)) return false;
                shipTargets[change.account] = new List<StoredShip>(change.ships);
            }
            if (recoveryTarget != null && (string.IsNullOrEmpty(recoveryTarget.account) || recoveryTarget.recoveries == null)) return false;
            if (!registryOnly && cargoTargets.Count == 0 && creditTargets.Count == 0 && factionBankTargets.Count == 0 && shipTargets.Count == 0 && recoveryTarget == null) return false;
            // An NPC commodity purchase changes the economy ledger and profile, not station records.
            // Keep the complete registry in the journal for backward-compatible crash recovery,
            // but avoid building the public snapshot when no registry update is being published.
            if (!registryUnchanged && !CanPublishStationSnapshot(Snapshot)) return false;
            var journal = new StationTransactionJournal { registryJson = JsonUtility.ToJson(registry, !registryUnchanged), advancedEconomyJson = economyJson };
            foreach (var target in cargoTargets)
                journal.cargo.Add(new StationCargoTarget { account = target.Key.account, item = target.Key.item, amount = target.Value });
            foreach (var target in creditTargets)
                journal.credits.Add(new StationCreditTarget { account = target.Key, amount = target.Value });
            foreach (var target in factionBankTargets)
                journal.factionBanks.Add(new StationFactionBankTarget { factionId = target.Key, amount = target.Value });
            foreach (var target in shipTargets)
                journal.storedShips.Add(new StationShipTarget { account = target.Key, ships = target.Value });

            if (recoveryTarget != null) journal.deathRecoveries.Add(recoveryTarget);
            if (market != null) journal.market = market;
            if (!NetProfiles.Write(TransactionPath, JsonUtility.ToJson(journal, true))) return false;
            var affectedAccounts = new HashSet<string>(StringComparer.Ordinal);
            foreach (var target in journal.cargo) affectedAccounts.Add(target.account);
            foreach (var target in journal.credits) affectedAccounts.Add(target.account);
            foreach (var target in journal.storedShips) affectedAccounts.Add(target.account);
            foreach (var target in journal.deathRecoveries) affectedAccounts.Add(target.account);
            foreach (string account in affectedAccounts) NetProfiles.InvalidateEconomyUploads(account);
            hostGameMoved = true;
            try
            {
                // The host's running game moves with the commit, not with the files: a file that can't be written yet mustn't
                // leave it playing on with goods it no longer has.
                foreach (string account in affectedAccounts)
                {
                    journal.Of(account, out var cargo, out var credits, out var ships, out var recoveries);
                    NetProfiles.MoveHostGame(account, cargo, credits, ships, recoveries);
                }
                if (!FinishTransaction(journal, preserveLiveRegistry: true, registryUnchanged: registryUnchanged))
                    Debug.LogWarning("NetPlayerStations: station transaction is journalled and will be retried during recovery.");
            }
            catch (Exception e)
            {
                // The journal is already durable. An exception must not trigger a caller's rollback/refund.
                Debug.LogError($"NetPlayerStations: committed station transaction requires recovery ({e.Message}).");
            }
            return true; // A durable journal commits the intent; callers must not compensate it.
        }

        static bool RecoverPendingTransaction()
        {
            string journalPath = TransactionPath;
            if (string.IsNullOrEmpty(journalPath) || !File.Exists(journalPath)) return true;
            try
            {
                var journal = JsonUtility.FromJson<StationTransactionJournal>(File.ReadAllText(journalPath));
                if (journal == null || string.IsNullOrEmpty(journal.registryJson))
                    throw new InvalidDataException("journal is incomplete");
                journal.cargo ??= new List<StationCargoTarget>();
                journal.credits ??= new List<StationCreditTarget>();
                journal.factionBanks ??= new List<StationFactionBankTarget>();
                journal.storedShips ??= new List<StationShipTarget>();
                journal.deathRecoveries ??= new List<StationRecoveryTarget>();
                journal.market ??= new MarketTarget();
                // Upgrade a pending journal from the original one-account cargo format in place.
                foreach (var target in journal.cargo)
                    if (target != null && string.IsNullOrEmpty(target.account)) target.account = journal.account;
                if (journal.cargo.Exists(x => x == null || string.IsNullOrEmpty(x.account)))
                    throw new InvalidDataException("journal contains a cargo target without an account");
                if (journal.completed)
                {
                    CleanupCompletedJournal();
                    return true;
                }
                if (!FinishTransaction(journal)) return false;
                Debug.Log("NetPlayerStations: recovered an interrupted station/profile transaction.");
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError($"NetPlayerStations: transaction journal could not be recovered ({e.Message}); it has been retained for manual recovery.");
                return false;
            }
        }

        static bool FinishTransaction(StationTransactionJournal journal, bool preserveLiveRegistry = false, bool registryUnchanged = false)
        {
            if (journal.completed) { CleanupCompletedJournal(); return true; }
            // Validate the economy snapshot and registry before changing any participant's durable balance.
            Func<bool, bool> persistEconomy = null;
            if (!string.IsNullOrEmpty(journal.advancedEconomyJson) &&
                !AdvancedEconomyLedger.TryPrepareJournalSnapshot(journal.advancedEconomyJson, out persistEconomy)) return false;
            // Only the synchronous caller can assert the registry is unchanged. Recovery always
            // validates and restores the complete journal target as before.
            bool skipRegistry = preserveLiveRegistry && registryUnchanged;
            var recovered = skipRegistry ? registry : JsonUtility.FromJson<Registry>(journal.registryJson);
            if (recovered == null || recovered.stations == null || recovered.jumpgates == null) return false;
            var bankTargets = new Dictionary<string, long>(StringComparer.Ordinal);
            foreach (var target in journal.factionBanks)
            {
                if (target == null || string.IsNullOrEmpty(target.factionId) || target.amount < 0 ||
                    NetFactions.BankAmount(target.factionId) < 0 || bankTargets.ContainsKey(target.factionId)) return false;
                bankTargets.Add(target.factionId, target.amount);
            }
            var accounts = new HashSet<string>(StringComparer.Ordinal);
            foreach (var target in journal.cargo)
            {
                if (target == null || string.IsNullOrEmpty(target.account)) return false;
                accounts.Add(target.account);
            }
            foreach (var target in journal.credits)
            {
                if (target == null || string.IsNullOrEmpty(target.account)) return false;
                accounts.Add(target.account);
            }
            foreach (var target in journal.storedShips)
            {
                if (target == null || string.IsNullOrEmpty(target.account) || target.ships == null) return false;
                accounts.Add(target.account);
            }
            foreach (var target in journal.deathRecoveries)
            {
                if (target == null || string.IsNullOrEmpty(target.account) || target.recoveries == null) return false;
                accounts.Add(target.account);
            }
            foreach (var account in accounts)
            {
                journal.Of(account, out var cargo, out var credits, out var ships, out var recoveries);
                if (!NetProfiles.ApplyStationProfileTargets(account, cargo, credits, ships, recoveries, moveHost: !hostGameMoved)) return false;
            }
            if (!NetFactions.SetBankAmounts(bankTargets)) return false;

            if (persistEconomy != null && !persistEconomy(!preserveLiveRegistry)) return false;
            if (!skipRegistry)
            {
                if (!NetProfiles.Write(path, journal.registryJson)) return false;
                // A synchronous commit already has exactly this state in memory. Keep object identity.
                if (!preserveLiveRegistry) registry = recovered;
                MarkConstructionScheduleDirty();
            }
            if (journal.market.commits > 0 && !NetWorld.ApplyMarket(journal.market)) return false;
            // Record completion before attempting deletion. A cleanup failure must never
            // cause already committed absolute targets to be applied a second time.
            journal.completed = true;
            if (!NetProfiles.Write(TransactionPath, JsonUtility.ToJson(journal, true))) return false;
            if (!skipRegistry) NetState.Instance?.PublishPlayerStations(Snapshot);
            CleanupCompletedJournal();
            if (!preserveLiveRegistry)
                foreach (var target in journal.storedShips)
                    foreach (ulong client in NetProfiles.ClientsOf(target.account))
                        if (!NetProfiles.IsHostClient(client)) NetState.Instance?.SendRecoveredFleet(client, target.ships);
            return true;
        }

        static bool CleanupCompletedJournal()
        {
            try
            {
                if (File.Exists(TransactionPath)) File.Delete(TransactionPath);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"NetPlayerStations: committed transaction journal cleanup deferred ({e.Message}).");
                return false;
            }
        }
    }
}
