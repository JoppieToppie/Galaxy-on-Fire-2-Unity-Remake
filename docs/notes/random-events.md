# Random events

Rare, unscripted, large-scale events in free flight (players' feedback 2026-12-01: "players really liked the large
scale capital ship battle, can we add more rare large scale unscripted events?"). One per orbit at most, in single
player and multiplayer, under the save / session rule **Random events** (was "Pirate outposts and bosses").

## Handoff: debugging on the PC (read first)

**Status: WORK IN PROGRESS, written on homelappie without Unity.** Nothing in this area has been compiled or run;
every file was only syntax-checked. Expect compile errors and tuning issues on the first Unity load. This section is
for the Claude session on JoppieDesktop: fix, test in the editor, then delete this section and keep the rest as the
area's notes.

What the user asked for (Joppie, 2026-12-01), as decisions:
- All the brainstormed events (capital-scale, big non-capital, lore-based) plus any extra good ideas, in single
  player **and** multiplayer, with multiplayer extras (shared payouts, squad bonus, scaling by pilots present).
- Under the existing pirate-events rule, renamed **"Random events"**; the id renamed too (`randomEvents` save rule,
  `randomevents` session rule, `-norandomevents` server flag). Default unchanged (as the pirate rule had).
- About **1 in 50 orbit entries** rolls a random event (the pirate outposts / bosses keep their own odds).
- **Opt-in**: an event sits away from the station (110-150 km out, like a fleet battle), is announced by radio and
  marked on the star map; nothing in it targets the player until the player joins (flies into its zone or shoots one
  of its ships). Fun and a bit challenging, never required.
- Multiplayer: both the orbit roll (run by the orbit's authority like any traffic) and announced server world events
  (`Resources/GoF2World/builtin.json`, scheduled like the other skirmishes).
- Shipped straight to `main`; the user tests in Unity himself.

First checks on the PC:
1. Open the project, let it compile; fix errors (the likely spots are listed under "Code map" as they land).
2. Run the EditMode tests (`Assets/Scripts/Tests/EditMode`), at least `Npc`, `Interface/SettingsTests`,
   `Multiplayer/NetRulesTests` and the new `RandomEventsTests`.
3. Force each event (see "Forcing an event") in a free-play save and in a local multiplayer session (host + client).
4. Check an old save made with "Pirate outposts and bosses" on: the rule must load as "Random events" on.

## Event catalogue

(Filled in as the events land: name, key, where / when, who fights whom, the player's way in, win / loss, payout,
the multiplayer extras.)

## Code map

(Filled in as the code lands.)

## Forcing an event

(Filled in as the code lands.)
