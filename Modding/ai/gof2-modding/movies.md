# Galaxy on Fire 2 Remake: Movie mode for AI assistants

Movie mode is the game's film editor: a timeline of camera keys, ships on paths, commands at set times ("cues"), slow
motion and picture effects, played as a "take" and recorded as a video clip. While it is open in the game, the game's MCP
server offers the `movie_*` tools, and you write the movie as JSON. This file is the format and how to work with it.

The player opens it: main menu > Extras > Movie mode (pick a system and a station: a film of the camera and its own
ships, no ship of the player's), or the pause menu in flight (their game as it is, their ship as "player"). Then
Movie > AI tools switches the server on. You can't open Movie mode or change the orbit yourself.

## How to work

1. `movie_status`: the orbit, the scene (every ship and landmark with its position), the camera, the saved movies.
2. `movie_view` with `position` and `lookAt`: look around with the free camera until you know the place (the station is
   at 0 0 0; each answer is a picture and the camera's pose).
3. Write the movie: `movie_put` (all of it) or `movie_patch` (small edits). Each is one undo step in the editor, and the
   answer names a cue the game can't run and any key it didn't know.
4. Check stills with `movie_view` at several times (`camera` "keys": through the movie's camera). The world stands
   still there: ships on object tracks are where their paths have them, but cues haven't happened.
5. `movie_play` with `shots` (clip times) runs a take and returns pictures of it: the only way to see what the cues did
   (spawns, fights, fades, titles). Fix and repeat.
6. `movie_play` with `record: true` for the final clip (the answer gives the file), and `movie_save`.

Find ship and weapon numbers with `search_content` (kind `ship` / `item`), the game's music and sounds with kind
`music` / `sound`. `screenshot` shows the screen as it is (the editor too); `get_log` the game's log.

## Coordinates

- Positions are **orbit game coordinates** `[x, y, z]`: the station at `0 0 0`, **1 unit = 0.05 m** (20 units a metre).
  A fighter is about 300 to 500 units long. A close shot of a fighter is 800 to 1500 units away, a wide shot of a
  fight 3000 to 8000. Ships that should meet start 5000 to 20000 units apart.
- Keep everything outside the station, which is big (20,000 units and more across, and up to six times that with the
  player's Station scale option): from 60,000 units away it fills a third of the picture. Look with `movie_view` before
  placing ships; 40,000 units and more from `0 0 0` is free space in most orbits.
- Rotations are `[pitch, yaw, roll]` in degrees: yaw 0 looks along -z, yaw 90 along +x, a positive pitch looks down.
  You rarely need them: give a key `"lookAt": [x, y, z]` (a point to look at; the game makes the rotation) or
  `"look": "<ship name>"` (the camera keeps that ship in the middle of the picture, wherever it flies).
- Times are seconds from the take's start; they are put on the nearest frame of the clips' frame rate.

## The movie

```json
{
  "name": "ambush",
  "length": 14.0, "endSet": false,
  "keys": [ camera keys ],
  "speeds": [ world speed keys ],
  "effects": [ effect keys ],
  "tracks": [ object tracks ],
  "cues": [ { "time": 2.0, "command": "npc @a Raider attack ship Trader" } ]
}
```

- `name`: the file's name when saved (letters, digits, `-`, `_`).
- `length` / `endSet`: the take ends at `length`. With `endSet` false it follows the last marker (2 s after it); set
  `endSet` true to give your own end.
- `hasStart`, `startPosition`, `startRotation`: where the player's ship is put before each take (only with a player ship).
- `station`, `version`, `cameraOpen` and a track's `open` are the editor's: leave them as `movie_get` gives them.
- Every list is sorted by time when written: read it again (`movie_get`) before patching by index.

### Camera keys (`keys`)

The take flies the camera on a smooth path through the keys, by their times.

| key | meaning |
| --- | --- |
| `time` | seconds |
| `position` | `[x, y, z]`, orbit game coordinates (attached: see `attach`) |
| `rotation` | `[pitch, yaw, roll]`; or write `lookAt` |
| `lookAt` | written only: `[x, y, z]` to look at from `position`; stored as the rotation |
| `look` | a ship's name (`"player"`, a spawn's name, `"missile"`, `"missile of <ship>"`): the camera looks at it all the way to the next key, instead of along `rotation` |
| `attach` | a ship's name: the key moves with that ship. Then `position` is in **metres in the ship's own frame** (`[right, up, forward]`: `[0, 4, -14]` is 14 m behind and 4 m above it) and `rotation` is relative to the ship. Use `look` to aim it (`lookAt` is refused) |
| `fov` | vertical field of view in degrees, 10 to 110 (60 normal, 25 a long lens, 90 wide) |
| `cut` | true: a hard cut to this key at its time (the camera holds the key before until then). Start each new shot with a cut key |
| `ease` | true: the camera comes to a stop at this key |
| `hasFocus`, `focus` | with the depth of field on Manual: the focus distance at this key, 0 to 1 |

A shot is usually two keys: a `cut` key where it starts and a key where it ends (a slow move between them), both with
the same `look`. One key alone holds still. With no camera keys at all the take is filmed by the chase camera (with a
player ship) or by hand.

### Object tracks (`tracks`)

A track moves one object along a path through its keys, and can make its own ship.

```json
{ "target": "Raider", "spawn": "24 enemy", "leaves": true,
  "keys": [ { "time": 0, "position": [36000, 3600, 45000], "lookAt": [26000, 3000, 52000] },
            { "time": 6, "position": [28000, 3200, 50500], "lookAt": [26000, 3000, 52000] } ],
  "speeds": [], "turns": [] }
```

- `target`: `"player"`, or the ship's name. With `spawn` the track makes that ship at its first key: `spawn` is what
  follows the ship in a spawn command: `"<ship number> [enemy | friendly | neutral]"` (`search_content` kind `ship`
  gives the numbers; also `turrets <item,item>`, `hull <x>`, `guns <x>`).
- `keys`: pose keys as the camera's (`time`, `position`, `rotation` or `lookAt`, `cut`, `ease`, `attach`): the ship is
  put on the path through them and faces along each key's rotation. From the first key to the last the track holds the
  ship; before and after it flies itself (its orders: cues). One key: it is put there at that time.
- `leaves`: true takes a spawned ship away after its last key; false lets it fly on.
- `speeds`: its pace along the path, `{ "time", "speed", "ramp", "tween" }` (1 as keyed, 0 it stands still).
- `turns`: a turn on top of the path's, `{ "time", "turn": [pitch, yaw, roll], "tween" }` (roll 0 to 360 between two
  keys is a barrel roll).
- A ship on a track doesn't dodge or steer: for a dogfight give it one key to place it and let cues give its orders.

### Cues (`cues`)

`{ "time": seconds, "command": "..." }`: any of the game's event commands at a time (the chat commands of `events.md`,
without the `/`). Write `@a` after the command word (the players it is for). Cues at the same time run in list order.

| command | does |
| --- | --- |
| `spawn @a <ship number> [enemy / friendly / neutral] [count] named <Name> at x y z` | makes a ship (or use a track with `spawn`). Give every ship a one-word name |
| `npc @a <Name> goto x y z [speed n] [then hold / vanish / jump]` | flies there |
| `npc @a <Name> attack ship <Other>` / `attack player` | attacks it, whatever its side |
| `npc @a <Name> follow ship <Other>` / `escort ...` / `flee` / `hold` / `resume` / `dock` / `jump` | the other standing orders |
| `npc @a <Name> fire [<item>] [at ship <Other> / at x y z] [for <seconds>]` | fires its guns now (an item number: with that gun's look and sound) |
| `npc @a <Name> missile [<item>] [at ship <Other>]` | launches a rocket or missile (item: which one) |
| `npc @a <Name> cloak on / off`, `npc @a <Name> boost` | cloak, boost |
| `kill @a ...`, `heal @a` | see `events.md` |
| `camera @a <place> [to <place>] [over s] [look <place>] [follow] [fov deg] [shake 0-1]` / `camera @a chase` | a scripted camera shot over the keys' camera while it runs; places: `x y z`, `player`, `station`, `ship <Name>` |
| `fade @a out 1` / `fade @a in 1` | fades to black over a second, and back |
| `letterbox @a on / off` | cinema bars |
| `title @a <TEXT> \| <subtitle> for <seconds>` | a big title |
| `radio @a <speaker> : <text>`, `dialog @a <speaker> : <text>` | a radio call, a conversation |
| `music @a <track>` / `music @a stop`, `sound @a <sound>` | music (battle, boss, void, a track's name), a sound (alarm, explosion...) |

Use "player" as the ship name only when `movie_status` says there is a player ship.

### World speed keys (`speeds`): slow motion

`{ "time": 6.0, "speed": 0.25, "ramp": 0.5, "tween": 0 }`: the world's speed from then on (0.05 to 4, 1 normal),
reached over `ramp` seconds. The timeline's clock is the clip's: cues and keys stay at their times. Add a key with
speed 1 to end it. `tween`: 0 smooth, 1 linear, 2 ease in, 3 ease out.

### Effect keys (`effects`): the look of the picture

```json
{ "time": 0, "blend": true, "tween": 0, "look": "TealOrange", "exposure": 0.3, "vignette": 0.25, "shake": 0 }
```

Before the first key and after the last the look is that key's; between two keys the numbers blend (`blend` false:
the look before holds, then switches at the key). A number you leave out is the look as it is now (`movie_status`'s
`lookNow` shows every name with its value).

| name | range |
| --- | --- |
| `exposure` | EV, about -3 to 3 (0 normal) |
| `contrast` | -50 to 50 |
| `saturation` | -100 to 100 (-100 black and white) |
| `vignette` | 0 to 0.6 |
| `grain` | 0 to 1 |
| `temperature`, `tint` | -100 to 100 (warmer / magenta +) |
| `fade` | 0 to 1, the blacks lifted |
| `shadows`, `highlights` | -100 to 100 |
| `hue` | -180 to 180 |
| `aberration` | 0 to 1 |
| `distortion` | -1 to 1 |
| `blur` | 0 to 3, the depth of field's strength |
| `bloom` | the glow's strength (1 normal), with `bloomMode` Custom |
| `shake` | 0 to 1, camera shake (an explosion: 0 before, 0.8 at the blast, 0 a second later) |
| `look` | None, TealOrange, Noir, Sepia, Vintage, Cold, Warm, BleachBypass, CrossProcess |
| `depthOfField` | Game, Off, Ship, Manual |
| `bloomMode` | Game, Off, Custom |
| `flare` | Game, Off, On |

## An example

Two ships made by tracks, a raider attacking a trader, three shots, a title and a fade out (made and recorded through
these tools in Eanya's Dekato orbit). Change the ship numbers to ones `search_content` gives, and the positions to free
space in your orbit.

```json
{
  "name": "ambush",
  "tracks": [
    { "target": "Trader", "spawn": "8 neutral", "leaves": false,
      "keys": [ { "time": 0, "position": [26000, 3000, 52000], "lookAt": [40000, 3000, 52000] } ] },
    { "target": "Raider", "spawn": "24 enemy", "leaves": false,
      "keys": [ { "time": 0, "position": [36000, 3600, 45000], "lookAt": [26000, 3000, 52000] } ] }
  ],
  "cues": [
    { "time": 0, "command": "letterbox @a on" },
    { "time": 0, "command": "fade @a in 1" },
    { "time": 0, "command": "npc @a Trader goto 42000 3000 52000 speed 2" },
    { "time": 0.5, "command": "title @a AMBUSH | a short film for 3" },
    { "time": 3, "command": "npc @a Raider attack ship Trader" },
    { "time": 3, "command": "music @a battle" },
    { "time": 7, "command": "npc @a Raider missile at ship Trader" },
    { "time": 12, "command": "fade @a out 1.5" }
  ],
  "keys": [
    { "time": 0, "cut": true, "position": [25000, 3400, 53000], "look": "Trader", "fov": 50 },
    { "time": 4, "position": [25600, 3300, 52700], "look": "Trader", "fov": 50 },
    { "time": 4, "cut": true, "attach": "Raider", "position": [3, 3, -16], "look": "Trader", "fov": 70 },
    { "time": 8, "attach": "Raider", "position": [-3, 2, -12], "look": "Trader", "fov": 70 },
    { "time": 8, "cut": true, "position": [30000, 5500, 55000], "look": "Trader", "fov": 35 },
    { "time": 13.5, "position": [31000, 5000, 54000], "look": "Trader", "fov": 30 }
  ],
  "speeds": [ { "time": 7, "speed": 0.3, "ramp": 0.3 }, { "time": 9, "speed": 1, "ramp": 0.5 } ],
  "effects": [ { "time": 0, "look": "TealOrange", "vignette": 0.25, "shake": 0 } ]
}
```

## Rules of thumb

- Name every ship and use those names everywhere (`look`, `attach`, `npc @a <Name> ...`). Names are one word.
- Look before you write: a camera inside the station or facing empty space is the usual first mistake. `movie_view`
  it, then `movie_play` with `shots` and look at the pictures before recording.
- A ship made by a cue or a track exists only from that time on in a take: a camera key that looks at it earlier looks
  along its own rotation until the ship is there.
- Two camera keys at the same time: the second must be a `cut` (the end of one shot, the start of the next).
- Keep takes short while you work (10 to 30 s); `movie_play` waits at most 110 s, a longer take goes on after the answer.
- Ask before `record: true` on a long movie, and before changing the clips' settings: they are the player's.
