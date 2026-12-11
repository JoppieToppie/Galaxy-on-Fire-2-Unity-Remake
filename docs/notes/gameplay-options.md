# Gameplay options and ownership

Flight style, NPC flight and aiming, and presentation are supported built-in features. The ES2 and Chorus flight models stay available with their controls and key layouts. Station Scale remains an experimental built-in world preference while its compatibility is reviewed.

The Gameplay page presents the Original / Remake / Custom experience selector and gameplay rules. Flight style and Remake free look are under Controls. Stored Ships Keep Their Equipment is a profile convenience under Cosmetics. Story-step display, speedrun controls, save-folder selection, and debug access are under Tools. The main menu, pause menu, and station menu use the same catalog placement. Resetting an individual tab affects that tab’s settings. Gameplay presets preserve the selected flight model and free-look preference. The welcome screen’s combined experience choice applies its corresponding control defaults. Existing saved rules survive preference and preset resets.

## Built-in feature review

ES2 and Chorus remain supported built-in variants, including their input layouts, flight preferences, NPC settings, and host overrides. The settings cleanup moves their personal controls to the Controls page and keeps simulation rules discoverable in Gameplay.

Station Scale also remains built in. It changes the orbit's radial coordinate map, its inverse, structure sizes, collision volumes, docking distances, and gate radii. `OrbitScale.Chosen` forces the identity scale for multiplayer, and new orbits sample the solo preference. The declarative station and gate model overrides describe model sizes and gate radii; they do not configure this radial map. A declarative mod replacement would need a reviewed orbit-mapping hook covering those consumers and the existing multiplayer restriction. Extraction therefore needs a separate API and migration decision.

## Choosing the owner

| Owner | Store and resolve | Examples |
| --- | --- | --- |
| Campaign save | Use named `SavedGameRules` in `Session.GameRules`. Persist the resolved value in `SaveData.gameRules`. Loading a slot restores its rules. | Content, progression, economy, encounters, combat outcomes, mounted ammunition cargo, hull-based EMP resistance |
| Player profile | Use the existing settings keys and the relevant tab’s reset group. Keep keys stable when moving a row. | Controls, HUD and camera choices, accessibility, Stored Ships Keep Their Equipment |
| Hosted session | Read authoritative `SessionRules` through the existing game hooks. Initialize saved rules from a continued campaign through `NetRules.FromOptions`. Explicit host/server changes then apply to the running session. | Shared NPC behavior, combat rules, ammunition cargo, hull-based EMP resistance |

Station Scale, player flight style, and the ES2 NPC options retain their existing ownership and host overrides. The contributor rules guide future changes and reviews of existing rules. Trace a setting’s actual effect before migrating its storage. A target-lead indicator is feedback. Turret lead aiming changes weapon behavior. If a setting combines separate preferences and simulation rules, consider independently useful controls.

## New rules for ammunition and EMP

New games that enable all Remake extras include `mountedAmmoCargo` and `hullEmpResistance`. Each can be changed in New game > All rules and on the Gameplay page. Their resolved values are saved. Existing saves and legacy numeric masks retain their previous values. Resetting the Gameplay preferences preserves those saved choices.

Mounted ammunition reserves one tonne for every hundred mounted secondary rounds, rounded up across all mounted stacks. The reserve reduces available cargo capacity. Built-in ammunition is excluded. Existing equipment is retained if enabling the rule leaves a ship overloaded. Purchases stop while the hold is full, and using or unloading ammunition restores room.

With hull-based EMP resistance enabled, an NPC’s EMP pool is at least 30% of its maximum hull plus armor. A stronger EMP pool shortens the original recovery duration proportionally, with a floor of 10% of the original duration. Existing explicitly EMP-immune targets keep their immunity. A mod’s `empResistance` percentage raises the EMP threshold and shortens recovery. It is supported for ships and NPC ship types, with fields in both Mod Builder screens. The supported range is 0–95%. NPC ship types take precedence over their underlying hull’s authored value. NPC changes apply when the ship is built, normally in the next orbit.

For shared games, the host’s resolved rules govern every peer. A continued co-op campaign inherits the two rules from its save. Fresh hosted games and dedicated servers start with these rules off and can enable them through session settings or `-ammocargo` and `-hullemp`. Session overrides apply to the running session. The campaign save retains its campaign-owned rules through the existing host save policy.

## Contributor checklist

- Name the owner and explain the actual gameplay effect in the pull request.
- For a shared rule, describe precedence among a continued save, host choice, and dedicated-server setting.
- For a saved rule, define new-game defaults, the legacy-save fallback, and when changes take effect.
- Persist resolved saved values so a later preset update preserves existing playthroughs.
- Verify ownership by loading two slots with different rules, switching slots while retaining profile preferences, and checking host/client agreement as applicable.
- Keep ES2 and Chorus gameplay, their control bindings, and their option paths covered when changing shared systems.
