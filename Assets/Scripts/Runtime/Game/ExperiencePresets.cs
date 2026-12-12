// Complete named policies for the two experience scopes. UI placement must not leave hidden inherited values.
using System;
using System.Collections.Generic;

namespace GoF2Remake.Data
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class ExperiencePresets
    {
        public sealed class Value
        {
            public readonly string Key;
            public readonly float Original, Remake;
            public Value(string key, float original, float remake) { Key = key; Original = original; Remake = remake; }
            public float ForChoice(int choice) => choice == 0 ? Original : Remake;
        }

        public static IReadOnlyList<Value> Cosmetics { get; } = Array.AsReadOnly(new[]
        {
            new Value("launchCamera", 1f, 1f),
            new Value("hangarFlights", 0f, 1f),
            new Value("animatedDialogue", 0f, 1f),
            new Value("autoAdvanceDialogue", 1f, 1f),
            new Value("originalUi", 0f, 0f), // legacy UI is a manual Custom choice
            new Value("inputHints", 0f, 0f),
            new Value("hintScale", 100f, 100f),
            new Value("shopByCategory", 0f, 1f),
            new Value("kaamoSpecialUiFeatures", 0f, 1f),
            new Value("hudMode", Settings.HudFull, Settings.HudFull),
            new Value("hudScale", 100f, 100f),
            new Value("hudOpacity", 100f, 100f),
            new Value("dyingCargoMarkers", 1f, 1f),
            new Value("farShipMarkers", Settings.FarMarkerOriginal, Settings.FarMarkerOriginal),
            new Value("markerDistance", 0f, 1f),
            new Value("interstellarDistance", 1f, 1f),
            new Value("showPlayerLevel", 0f, 1f),   // the station's level / XP line and level-up notices: the original showed the level in Status only
            new Value("chatOnRadio", 1f, 1f),       // multiplayer: the other players' lines on the flight radio (the original has no multiplayer)
            // Preserve the presentation policies introduced on main after the original PR.
            new Value("rebuiltPlanets", 0f, 1f),
            new Value("cameraShake", 1f, 0.3f),
            new Value("remasteredEffects", 0f, 1f),
        });

        public static IReadOnlyList<Value> Gameplay { get; } = Array.AsReadOnly(new[]
        {
            new Value("stationScale", 1f, 1f),
            new Value("seamlessPlanetJump", 0f, 0f),   // experimental: off in both until it has been flown more
            new Value("seamlessJumpVoice", 0f, 0f),   // (off unless switched on, the user, 2026-12-13)
            new Value("kaamoKeepsEquipment", 0f, 1f),
            new Value("cloakLosesPursuers", 0f, 1f),
            new Value("empBreaksCloak", 0f, 1f),
            new Value("bombArming", 0f, 1f),
            new Value("ownBlastDamage", 0f, 0f),
            new Value("spreadSecondaries", 0f, 0f),
            new Value("targetLead", 0f, 0f),
            new Value("smarterNpcTargeting", 0f, 1f),
            new Value("npcMissiles", 0f, 0f),
            new Value("npcShields", 0f, 0f),
            new Value("systemScaling", 0f, 0f),
            new Value("npcDogfight", SessionRules.DogfightOriginalMode, SessionRules.DefaultDogfight),
            new Value("es2Aiming", 0f, 0f),
            new Value("es2NpcFlight", 0f, 0f),
            new Value("turretLeadAim", 0f, 1f),
            new Value("remakeFreeLook", 0f, 1f),
            new Value("shipCollision", SessionRules.CollisionOriginal, SessionRules.CollisionMixed),
            new Value("originalTargetLock", 1f, 0f),
            new Value("keepEnemyLock", 0f, 0f),
            new Value("collisionDamage", 0f, 0f),
            new Value("flightStyle", FlightStyles.Original, FlightStyles.Original),
            new Value("fastForwardCruise", 0f, 0f),
            new Value("hostileAutopilotFastForward", 0f, 0f),
            new Value("informerOriginalRule", 1f, 0f),
            new Value("playOnInConversations", 0f, 0f),
            new Value("modShipTraffic", 0f, 2f),
            new Value("randomEncounters", 0f, 2f),   // the original has no random encounters
            new Value("wantedRework", 0f, 1f),
            new Value("crewCargoDrop", Settings.CrewCargoNone, Settings.CrewCargoHalf),   // (Data.Crew: a remake rule only)
        });

        public static IReadOnlyList<Value> ForScope(bool cosmetics) => cosmetics ? Cosmetics : Gameplay;
        public static bool Contains(bool cosmetics, string key)
        {
            foreach (var value in ForScope(cosmetics)) if (value.Key == key) return true;
            return false;
        }
    }
}
