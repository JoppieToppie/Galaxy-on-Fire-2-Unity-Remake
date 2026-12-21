# Issue 429 implementation report

## Changed

- Kept `Random events` as the master rule and added three child switches:
  - Pirate outposts and bosses
  - Pirate activity board
  - Large random events
- Save rules use opt-outs (`noPirateOutposts`, `noPirateActivityBoard`, `noLargeEvents`). Missing tags mean enabled, so old saves retain all content.
- Multiplayer uses matching opt-out session rules (`nopirateoutposts`, `nopirateactivityboard`, `nolargeevents`), including dedicated-server flags and host settings. The host's values are sent to all players.
- Added indented, master-disabled child rows to new-game settings, save editing, and multiplayer host settings. Added translated labels/help to all 13 `extra_*.json` tables.
- Updated the random-events and options notes.

## Mission and bar investigation

- Event missions can intentionally fail when the entire team leaves the event's orbit for the configured empty-orbit grace period; the runner records lasting mission state at checkpoints and restores it from saves. I found no target-despawn, save/load state-loss, or unexplained timer path that could be safely changed without altering mission definitions.
- Bar crowding is bounded by design: the normal generator creates 3–5 agents, the crew offer can add or replace at most one, and built-in lounges have seven visitor slots. Event-mission visitors only occupy remaining physical slots. No accumulation bug or Random events coupling was found, so no gameplay change was made.

## Verification

- Required EditMode run: 6,582 total; 6,534 passed, 45 failed, 2 inconclusive, 1 skipped.
- The 45 failures are exactly the baseline failure set (`out/base-main-results.xml`); there are no new failures.
- Unity project checker: 0 errors, existing warnings only.
- Added coverage for old saves, each child opt-out, master-off behavior, and opt-out serialization.

No human decision is pending.
