// Opt-in multiplayer piracy and faction bounties, from a mod's piracy.json.
using System.Collections.Generic;
using GoF2Remake.Data;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace GoF2Remake.Modding
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class ModPvpPiracy
    {
        public const string File = "piracy.json";
        public static bool Enabled { get; private set; }
        public static bool IndependentReputation { get; private set; }
        public static int SecureKillStandingPenalty { get; private set; } = 5;

        public static int PlayerKillsForBounty { get; private set; }
        public static int NpcKillsForBounty { get; private set; } = 5;
        public static int MaximumNpcBounty { get; private set; } = 300000;
        public static int NpcBountyIncrement { get; private set; } = 10000;
        public static int ShipRecoverySeconds { get; private set; } = 1800;

        public static bool ProtectEquippedWeapons { get; private set; } = true;
        public static int EquipmentLossCount { get; private set; } = 1;
        public static int EquipmentLossChancePercent { get; private set; } = 100;
        public static int EquipmentRecoverySeconds { get; private set; } = 0;
        public static int CargoRecoverySeconds { get; private set; } = 1800;
        public static bool RecoverCargoOnDeath { get; private set; } = true;
        public static bool SecureZoneDeathPenalty { get; private set; } = false;
        public static bool PirateSecureZoneDeathPenalty { get; private set; } = true;
        public static bool RentalEquipmentOccupiesSlots { get; private set; } = true;
        public static bool RentalDeathEquipmentLoss { get; private set; } = false;

        public static bool AutoMountRecoveredEquipment { get; private set; } = true;
        public static bool RentalFillEmptySlotsOnly { get; private set; } = true;

        static readonly Dictionary<int, List<int>> rentalLoadouts = new Dictionary<int, List<int>>();

        public static List<int> RentalLoadout(int ship)
        {
            if (rentalLoadouts.TryGetValue(ship, out var items)) return items;
            return new List<int> { 0, 50, 81, 68 };
        }

        // Pirate crews are quicker to retaliate than ordinary factions.
        public static float PirateHullTolerance(bool extreme) => extreme ? 0.05f : 0.10f;
        public static float PirateEmpTolerance(bool extreme) => extreme ? 0.10f : 0.15f;

        public const int DefaultEmergencyShip = 10;
        public static string EmergencyShipReference { get; private set; } = "10";
        static string warnedEmergencyShip;

        // Resolve only after the database and active mod ship numbering have been loaded.
        public static int EmergencyShip(Database db)
        {
            bool Valid(int index) => index >= 0 && index != 13 && index != 14 && index != 15 &&
                db?.Ship(index) != null && !ModContent.IsMissingShip(index);
            int ship;
            bool resolved = int.TryParse(EmergencyShipReference, out ship) ||
                (ship = ModContent.ShipIndexOf(EmergencyShipReference)) >= 0;
            if (resolved && Valid(ship)) return ship;
            if (warnedEmergencyShip != EmergencyShipReference)
            {
                warnedEmergencyShip = EmergencyShipReference;
                Debug.LogWarning($"{File}: emergencyShip '{EmergencyShipReference}' is unavailable or not player-ownable; using the default Phantom.");
            }
            return Valid(DefaultEmergencyShip) ? DefaultEmergencyShip : -1;
        }

        // Shared with the builder: reject malformed settings before replacing the file.
        public static void Validate(JObject options)
        {
            var flag = ModJson.Get(options, "enabled");
            if (flag != null && flag.Type != JTokenType.Boolean)
                throw new ModJsonException($"{File}: enabled must be true or false.");
            if (ModJson.Get(options, "independentReputation") is JToken reputation && reputation.Type != JTokenType.Boolean)
                throw new ModJsonException($"{File}: independentReputation must be true or false.");
            foreach (var key in new[] { "secureKillStandingPenalty", "playerKillsForBounty", "npcKillsForBounty", "maximumNpcBounty", "npcBountyIncrement", "shipRecoverySeconds" })
                if (ModJson.Get(options, key) is JToken value && value.Type != JTokenType.Integer)
                    throw new ModJsonException($"{File}: {key} must be an integer.");
            ModJson.Int(options, "playerKillsForBounty", 5, File);
            ModJson.Int(options, "npcKillsForBounty", 5, File);
            ModJson.Int(options, "shipRecoverySeconds", 1800, File);
            if (ModJson.Get(options, "protectEquippedWeapons") is JToken protectEquippedWeapons && protectEquippedWeapons.Type != JTokenType.Boolean)
                throw new ModJsonException($"{File}: protectEquippedWeapons must be a boolean.");
            if (ModJson.Get(options, "equipmentLossCount") is JToken equipmentLossCount && equipmentLossCount.Type != JTokenType.Integer)
                throw new ModJsonException($"{File}: equipmentLossCount must be an integer.");
            if (ModJson.Get(options, "equipmentLossChancePercent") is JToken equipmentLossChancePercent && equipmentLossChancePercent.Type != JTokenType.Integer)
                throw new ModJsonException($"{File}: equipmentLossChancePercent must be an integer.");
            if (ModJson.Get(options, "equipmentRecoverySeconds") is JToken equipmentRecoverySeconds && equipmentRecoverySeconds.Type != JTokenType.Integer)
                throw new ModJsonException($"{File}: equipmentRecoverySeconds must be an integer.");
            if (ModJson.Get(options, "cargoRecoverySeconds") is JToken cargoRecoverySeconds && cargoRecoverySeconds.Type != JTokenType.Integer)
                throw new ModJsonException($"{File}: cargoRecoverySeconds must be an integer.");
            if (ModJson.Get(options, "secureZoneDeathPenalty") is JToken secureZoneDeathPenalty && secureZoneDeathPenalty.Type != JTokenType.Boolean)
                throw new ModJsonException($"{File}: secureZoneDeathPenalty must be a boolean.");
            if (ModJson.Get(options, "pirateSecureZoneDeathPenalty") is JToken pirateSecureZoneDeathPenalty && pirateSecureZoneDeathPenalty.Type != JTokenType.Boolean)
                throw new ModJsonException($"{File}: pirateSecureZoneDeathPenalty must be a boolean.");
            if (ModJson.Get(options, "rentalEquipmentOccupiesSlots") is JToken rentalEquipmentOccupiesSlots && rentalEquipmentOccupiesSlots.Type != JTokenType.Boolean)
                throw new ModJsonException($"{File}: rentalEquipmentOccupiesSlots must be a boolean.");
            if (ModJson.Get(options, "rentalDeathEquipmentLoss") is JToken rentalDeathEquipmentLoss && rentalDeathEquipmentLoss.Type != JTokenType.Boolean)
                throw new ModJsonException($"{File}: rentalDeathEquipmentLoss must be a boolean.");
            foreach (var key in new[] { "autoMountRecoveredEquipment", "rentalFillEmptySlotsOnly", "recoverCargoOnDeath" })
                if (ModJson.Get(options, key) is JToken setting && setting.Type != JTokenType.Boolean)
                    throw new ModJsonException($"{File}: {key} must be a boolean.");
            if (ModJson.Get(options, "rentalLoadouts") is JToken loadouts)
            {
                if (!(loadouts is JObject map)) throw new ModJsonException($"{File}: rentalLoadouts must be an object.");
                foreach (var row in map.Properties())
                {
                    if (!(row.Value is JArray items) || (int.TryParse(row.Name, out int hull) ? hull < 0 : !row.Name.Contains(":")))
                        throw new ModJsonException($"{File}: rentalLoadouts requires ship references and arrays of item indices.");
                    foreach (var item in items)
                        if (item.Type != JTokenType.Integer || (long)item < 0 || (long)item > int.MaxValue)
                            throw new ModJsonException($"{File}: rental loadout items must be non-negative item indices.");
                }
            }
            var emergency = ModJson.Get(options, "emergencyShip");
            if (emergency != null)
            {
                if (emergency.Type != JTokenType.Integer && emergency.Type != JTokenType.String)
                    throw new ModJsonException($"{File}: emergencyShip must be a ship index or mod:id reference.");
                string reference = emergency.ToString().Trim();
                if (string.IsNullOrEmpty(reference) || (int.TryParse(reference, out int index) ? index < 0 : !reference.Contains(":")))
                    throw new ModJsonException($"{File}: emergencyShip must be a non-negative ship index or mod:id reference.");
            }
        }

        internal static void Apply()
        {
            Enabled = false;
            IndependentReputation = false;
            SecureKillStandingPenalty = 5;
            PlayerKillsForBounty = 5;
            NpcKillsForBounty = 5;
            MaximumNpcBounty = 300000;
            NpcBountyIncrement = 10000;
            ShipRecoverySeconds = 1800;
            EmergencyShipReference = "10";
            ProtectEquippedWeapons = true;
            EquipmentLossCount = 1;
            EquipmentLossChancePercent = 100;
            EquipmentRecoverySeconds = 0;
            CargoRecoverySeconds = 1800;
            RecoverCargoOnDeath = true;
            SecureZoneDeathPenalty = false;
            PirateSecureZoneDeathPenalty = true;
            RentalEquipmentOccupiesSlots = true;
            RentalDeathEquipmentLoss = false;
            AutoMountRecoveredEquipment = true;
            RentalFillEmptySlotsOnly = true;
            rentalLoadouts.Clear();
            bool cargoExplicit = false;
            warnedEmergencyShip = null;
            foreach (var mod in ModManager.Active)
            {
                try
                {
                    var config = ModJson.Read(mod.Source, File);
                    if (config == null) continue;
                    if (!(config is JObject options)) throw new ModJsonException($"{File} must contain an object.");
                    Validate(options);
                    var flag = ModJson.Get(options, "enabled");
                    if (flag != null && flag.Type != JTokenType.Boolean)
                        throw new ModJsonException($"{File}: enabled must be true or false.");
                    int players = Mathf.Clamp(ModJson.Int(options, "playerKillsForBounty", PlayerKillsForBounty, File), 1, 1000);
                    int npcs = Mathf.Clamp(ModJson.Int(options, "npcKillsForBounty", NpcKillsForBounty, File), 1, 10000);
                    int recovery = Mathf.Clamp(ModJson.Int(options, "shipRecoverySeconds", ShipRecoverySeconds, File), 1, 604800);
                    var emergency = ModJson.Get(options, "emergencyShip");
                    string reference = EmergencyShipReference;
                    if (emergency != null)
                    {
                        if (emergency.Type != JTokenType.Integer && emergency.Type != JTokenType.String)
                            throw new ModJsonException($"{File}: emergencyShip must be a ship index or mod:id reference.");
                        reference = emergency.ToString().Trim();
                        if (string.IsNullOrEmpty(reference) || (int.TryParse(reference, out int index) ? index < 0 : !reference.Contains(":")))
                            throw new ModJsonException($"{File}: emergencyShip must be a non-negative ship index or mod:id reference.");
                    }
                    EmergencyShipReference = reference;
                    Enabled |= flag != null && (bool)flag;
                    IndependentReputation |= ModJson.Bool(options, "independentReputation", false, File);
                    SecureKillStandingPenalty = Mathf.Clamp(ModJson.Int(options, "secureKillStandingPenalty", SecureKillStandingPenalty, File), 1, 100);
                    PlayerKillsForBounty = players;
                    NpcKillsForBounty = npcs;
                    MaximumNpcBounty = Mathf.Max(1, ModJson.Int(options, "maximumNpcBounty", MaximumNpcBounty, File));
                    NpcBountyIncrement = Mathf.Max(1, ModJson.Int(options, "npcBountyIncrement", NpcBountyIncrement, File));
                    ShipRecoverySeconds = recovery;
                    ProtectEquippedWeapons = ModJson.Bool(options, "protectEquippedWeapons", ProtectEquippedWeapons, File);
                    EquipmentLossCount = Mathf.Clamp(ModJson.Int(options, "equipmentLossCount", EquipmentLossCount, File), 0, 100);
                    EquipmentLossChancePercent = Mathf.Clamp(ModJson.Int(options, "equipmentLossChancePercent", EquipmentLossChancePercent, File), 0, 100);
                    EquipmentRecoverySeconds = Mathf.Clamp(ModJson.Int(options, "equipmentRecoverySeconds", EquipmentRecoverySeconds, File), 0, 604800);
                    CargoRecoverySeconds = Mathf.Clamp(ModJson.Int(options, "cargoRecoverySeconds", cargoExplicit ? CargoRecoverySeconds : recovery, File), 0, 604800);
                    cargoExplicit |= ModJson.Has(options, "cargoRecoverySeconds");
                    RecoverCargoOnDeath = ModJson.Bool(options, "recoverCargoOnDeath", RecoverCargoOnDeath, File);
                    SecureZoneDeathPenalty = ModJson.Bool(options, "secureZoneDeathPenalty", SecureZoneDeathPenalty, File);
                    PirateSecureZoneDeathPenalty = ModJson.Bool(options, "pirateSecureZoneDeathPenalty", PirateSecureZoneDeathPenalty, File);
                    RentalEquipmentOccupiesSlots = ModJson.Bool(options, "rentalEquipmentOccupiesSlots", RentalEquipmentOccupiesSlots, File);
                    RentalDeathEquipmentLoss = ModJson.Bool(options, "rentalDeathEquipmentLoss", RentalDeathEquipmentLoss, File);
                    AutoMountRecoveredEquipment = ModJson.Bool(options, "autoMountRecoveredEquipment", AutoMountRecoveredEquipment, File);
                    RentalFillEmptySlotsOnly = ModJson.Bool(options, "rentalFillEmptySlotsOnly", RentalFillEmptySlotsOnly, File);
                    if (ModJson.Get(options, "rentalLoadouts") is JObject loadouts)
                        foreach (var row in loadouts.Properties())
                        {
                            var items = new List<int>();
                            foreach (var item in (JArray)row.Value) items.Add((int)item);
                            int index = int.TryParse(row.Name, out int number) ? number : ModContent.ShipIndexOf(row.Name);
                            if (index >= 0) rentalLoadouts[index] = items;
                        }
                }
                catch (ModJsonException e) { Debug.LogWarning($"[{mod.Id}] {e.Message}"); }
            }
        }
    }
}
