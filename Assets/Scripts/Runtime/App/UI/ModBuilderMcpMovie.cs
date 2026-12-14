// ModBuilderMcpMovie.cs
// The MCP server's Movie mode tools (part of ModBuilderMcp), asked for 2026-12-02: "add full mcp support to it as well so
// user can make movies using llms or llms can make full movies". While Movie mode is open (MovieMode.Live) the server
// runs as it does for the Mod Builder and offers these instead of the builder's tools (Tool.where; the log, the
// screenshot, the guide and the content search are in both):
//   movie_status     the movie in short, the orbit, what is in the scene now and where, the camera, the clips' settings
//   movie_get        the movie as JSON in the tools' form (UI.MovieJson: [x, y, z], [pitch, yaw, roll], the look by name)
//   movie_put / movie_patch   the whole movie, or small edits by path (Modding.EntryPatch): an undo step in the editor
//   movie_view       the playhead at a time and the camera keys' view or a free camera anywhere, with a picture
//   movie_play / movie_stop   a take (recorded as a clip or not), with pictures at chosen times of it
//   movie_save / movie_open / movie_new / movie_undo / movie_settings
// The format for an assistant: Modding/ai/gof2-modding/movies.md (read_guide). docs/notes/mod-builder-mcp.md "Movie mode".

using System;
using System.Collections.Generic;
using System.Linq;
using GoF2Remake.Data;
using GoF2Remake.Events;
using GoF2Remake.Flight;
using GoF2Remake.Modding;
using GoF2Remake.World;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace GoF2Remake.UI
{
    public static partial class ModBuilderMcp
    {
        /// <summary>The longest movie_play waits for the take's end before it answers (clients give up on a call after a while).</summary>
        const float PlayWaitMax = 110f;
        const int SceneMax = 80, PlayShotsMax = 8;

        const string MovieInstructions =
            "Movie mode of the Galaxy on Fire 2 Remake: a timeline editor for films of the game, open in the game now. You build " +
            "the movie as JSON. Read the format first: read_guide file movies.md (the movie's fields, coordinates, every cue " +
            "command with examples, a worked example). Then: movie_status (the orbit, what is in the scene and where, the " +
            "camera now, the look's numbers), movie_get (the movie), movie_put (the whole movie) or movie_patch (small edits by " +
            "path); search_content kind ship / item gives the numbers of ships and weapons. Look at your work: movie_view puts " +
            "the playhead at a time and returns a picture (through the camera keys, or a free camera at any position looking at " +
            "any point: scout the orbit with it); cues only happen in a take, so movie_play runs one and returns pictures at the " +
            "times you ask for ('shots'), and with 'record' saves it as a video clip. movie_save keeps the movie; movie_undo " +
            "takes the last change back. Positions are orbit game coordinates [x, y, z] (the station at 0 0 0; 1 unit = 0.05 m, " +
            "a fighter is about 400 units long, a good camera distance 1500 to 4000); aim a key with \"lookAt\": [x, y, z] or " +
            "\"look\": \"<ship name>\" instead of working out angles. ";

        /// <summary>The open Movie mode, else why not ('idle': also not during a take).</summary>
        static MovieMode Film(out string why, bool idle = false)
        {
            why = null;
            var m = MovieMode.Live;
            if (m == null) why = "Movie mode isn't open (the game's main menu > Extras > Movie mode, or the pause menu in flight).";
            else if (idle && m.Playing) why = "A take is running: movie_stop first, or wait for its end (movie_status).";
            return why == null ? m : null;
        }

        static JObject NumberList() => new JObject { ["type"] = "array", ["items"] = new JObject { ["type"] = "number" } };

        static List<Tool> MovieTools() => new List<Tool>
        {
            new Tool
            {
                name = "movie_status", title = "Movie mode status", readOnly = true, where = InMovie,
                description = "Movie mode now: the movie in short (name, length, how many cues / keys / tracks, unsaved changes), the playhead, whether a take runs, the orbit (station, system), " +
                              "the scene (every ship and object with its name and position in orbit game coordinates, the landmarks: station, jumpgate, planets), the camera's pose, " +
                              "the look of the picture by name (an effect key's numbers), the saved movies, the clips' settings and folder.",
                input = Input(), run = (a, c) => { var m = Film(out string why); if (m == null) c.Fail(why); else c.Json(MovieStatus(m), "movie status"); },
            },
            new Tool
            {
                name = "movie_get", title = "Read the movie", readOnly = true, where = InMovie,
                description = "The movie in the editor as JSON (the format: read_guide movies.md). With 'path' only that part (\"cues\", \"keys/2\", \"tracks/0/keys\"): what movie_patch's paths point at.",
                input = Input(("path", "string", "only this part of it", false)), run = MovieGet,
            },
            new Tool
            {
                name = "movie_put", title = "Write the whole movie", where = InMovie,
                description = "Replaces the movie in the editor with this one (the format: read_guide movies.md; fields left out take their defaults, the orbit stays). An undo step. " +
                              "The answer names a cue the game can't run and any key it doesn't know. Not saved to a file until movie_save.",
                input = Input(("movie", new JObject { ["type"] = "object" }, "the movie's JSON", true)),
                run = MoviePut, ask = a => "replace the movie in the editor with a new one", details = MoviePutDetails,
            },
            new Tool
            {
                name = "movie_patch", title = "Edit part of the movie", where = InMovie,
                description = "Small edits of the movie in place, the rest left as it is: prefer it to movie_put for a change. 'ops' in order, all or none applied: " +
                              "{\"op\": \"set\", \"path\": \"cues/0/command\", \"value\": ...} (replace, or add a key; \"-\" appends to a list), {\"op\": \"insert\", \"path\": \"keys/-\", \"value\": {key}}, " +
                              "{\"op\": \"remove\", \"path\": ...}, {\"op\": \"move\", \"from\": ..., \"path\": ...}, {\"op\": \"test\", \"path\": ..., \"value\": ...} (fails the patch unless equal). " +
                              "Paths are slash-separated keys and list indices into movie_get's JSON; the lists are sorted by time afterwards, so read them again before the next patch by index. One undo step.",
                input = Input(("ops", new JObject { ["type"] = "array", ["items"] = new JObject { ["type"] = "object" } }, "the operations", true)),
                run = MoviePatch, ask = a => $"edit the movie ({((a["ops"] as JArray)?.Count(o => (string)o["op"] != "test") ?? 0)} change(s))", details = MoviePatchDetails,
            },
            new Tool
            {
                name = "movie_view", title = "Look at the movie at a time", where = InMovie, noAsk = true,
                description = "Puts the playhead at 'time' (kept when left out) and returns a picture of what the screen shows there, with the camera's pose as JSON. camera \"keys\": through the movie's camera keys; " +
                              "\"free\": the free camera, placed with 'position' and aimed with 'lookAt' (or 'rotation') when given: scout the orbit and frame a shot with it, then write the pose it returns as a camera key. " +
                              "The world stands still here: the object tracks' ships are where their paths have them at that time, but cues (spawn, orders, fades, titles) only happen in a take (movie_play).",
                input = Input(("time", "number", "the playhead, seconds", false), ("camera", Enum("keys", "free"), "the view (default: keys when the movie has camera keys and no pose is given)", false),
                              ("position", NumberList(), "free camera: where, orbit game coordinates [x, y, z]", false), ("lookAt", NumberList(), "free camera: the point it looks at [x, y, z]", false),
                              ("rotation", NumberList(), "free camera: or its [pitch, yaw, roll] in degrees", false), ("fov", "number", "free camera: the vertical field of view, 10..110", false),
                              ("clean", "boolean", "without the editor's panels (default true)", false), ("maxWidth", "integer", "the picture at most this wide (default 1280)", false)),
                run = MovieView, timeoutSeconds = 20f,
            },
            new Tool
            {
                name = "movie_play", title = "Play a take", where = InMovie,
                description = "Runs the movie as a take from the start (the cues happen, the ships fly, the camera follows its keys) and waits for its end, up to 'wait' seconds; " +
                              "'shots': clip times at which to take a picture of the take (at most 8), returned with the answer: how you see what the cues did. 'record': the take is saved as a video clip " +
                              "(the answer gives its path). A take longer than the wait goes on after the answer: movie_status says when it ended, screenshot shows it now, movie_stop ends it.",
                input = Input(("record", "boolean", "save the take as a clip (default false)", false), ("shots", NumberList(), "clip times in seconds to take pictures at", false),
                              ("wait", "number", "seconds to wait for the end before answering (default 45, at most 110)", false), ("maxWidth", "integer", "the pictures at most this wide (default 640)", false)),
                run = MoviePlay, timeoutSeconds = PlayWaitMax + 20f, ask = a => Flag(a, "record", false) ? "play a take of the movie and record it as a clip" : "play a take of the movie",
            },
            new Tool
            {
                name = "movie_stop", title = "Stop the take", where = InMovie, noAsk = true,
                description = "Ends the running take (a recorded one is kept as a clip up to here); the editor is back.",
                input = Input(), run = (a, c) =>
                {
                    var m = Film(out string why);
                    if (m == null) { c.Fail(why); return; }
                    if (!m.Playing) { c.Text("No take is running."); return; }
                    float at = m.ExternalClock;
                    m.ExternalStop();
                    c.Text(FormattableString.Invariant($"Stopped at {at:0.0} s."));
                },
            },
            new Tool
            {
                name = "movie_save", title = "Save the movie", where = InMovie,
                description = "Saves the movie to the game's Movies folder as <name>.gof2movie (its \"name\"; a saved movie of that name is replaced).",
                input = Input(), ask = a => "save the movie to its file", run = (a, c) =>
                {
                    var m = Film(out string why);
                    if (m == null) { c.Fail(why); return; }
                    string path = m.ExternalSave(out string error);
                    if (path == null) c.Fail(error); else c.Text("Saved: " + path.Replace('\\', '/'));
                },
            },
            new Tool
            {
                name = "movie_open", title = "Open a saved movie", where = InMovie, permitsItself = true,
                description = "Opens a saved movie (movie_status lists them) in the editor. Unsaved changes to the one there are lost: the player is asked first then.",
                input = Input(("name", "string", "the saved movie's name", true)), run = (a, c) => MovieOpen(a, c, false),
            },
            new Tool
            {
                name = "movie_new", title = "Start a new movie", where = InMovie, permitsItself = true,
                description = "An empty movie in the editor, in this orbit. Unsaved changes to the one there are lost: the player is asked first then.",
                input = Input(("name", "string", "its name (default: movie)", false)), run = (a, c) => MovieOpen(a, c, true),
            },
            new Tool
            {
                name = "movie_undo", title = "Undo / redo", where = InMovie,
                description = "Takes the editor's last change to the movie back (yours or the player's); 'redo': brings back what undo took.",
                input = Input(("redo", "boolean", "redo instead", false)), ask = a => Flag(a, "redo", false) ? "redo the change undo took back" : "undo the last change to the movie",
                run = (a, c) =>
                {
                    var m = Film(out string why, true);
                    if (m == null) { c.Fail(why); return; }
                    bool redo = Flag(a, "redo", false);
                    if (!m.ExternalUndo(redo)) c.Fail(redo ? "Nothing to redo." : "Nothing to undo."); else c.Text(redo ? "Redone." : "Undone.");
                },
            },
            new Tool
            {
                name = "movie_settings", title = "The clips' settings", where = InMovie,
                description = "The recorded clips' settings (the player's own: change them when asked to): 'frameRate' (the timeline's frame too: the markers move onto its frames), " +
                              "'resolution' (the clip's height in lines, 0 = the screen's) and 'aspect' (\"\" = the screen's shape). Without arguments: what they are and the choices.",
                input = Input(("frameRate", "integer", "frames a second", false), ("resolution", "integer", "the clip's height in lines (0: the screen's)", false),
                              ("aspect", "string", "the clip's shape, e.g. 21:9 (empty: the screen's)", false)),
                run = MovieSettings, ask = a => a.Count == 0 ? null : "change the recorded clips' settings",
            },
        };

        // ---- reading ------------------------------------------------------------------------------------------------

        /// <summary>The time, the view and the camera's pose now (a picture's caption).</summary>
        static JObject MovieNow()
        {
            var m = MovieMode.Live;
            var o = new JObject();
            if (m == null) return o;
            o["time"] = Math.Round(m.Playing ? m.ExternalClock : m.ExternalPlayhead, 3);
            o["view"] = m.Playing ? "take" : m.ExternalKeysView ? "keys" : "free";
            var cam = m.ExternalCamera;
            if (cam != null)
                o["camera"] = new JObject { ["position"] = MovieJson.Vec(OrbitScale.ToGame(cam.transform.position)), ["rotation"] = MovieJson.Euler(cam.transform.rotation), ["fov"] = Math.Round(cam.fieldOfView, 1) };
            return o;
        }

        static JObject MovieStatus(MovieMode m)
        {
            var movie = m.ExternalMovie;
            var o = MovieNow();
            o["takeRunning"] = m.Playing;
            o["movie"] = new JObject
            {
                ["name"] = movie.name, ["length"] = Math.Round(movie.length, 3), ["endSet"] = movie.endSet, ["unsavedChanges"] = m.ExternalDirty, ["cues"] = movie.cues.Count,
                ["cameraKeys"] = movie.keys.Count, ["speedKeys"] = movie.speeds.Count, ["effectKeys"] = movie.effects.Count, ["tracks"] = new JArray(movie.tracks.Select(t => t.target)),
            };
            var station = Database.Shared.Stations.Find(s => s.index == Session.StationIndex);
            o["orbit"] = new JObject { ["station"] = Session.StationIndex, ["name"] = station?.name, ["system"] = station?.systemName, ["movieMadeAtStation"] = movie.station };
            o["playerShip"] = m.ExternalNoShip ? "none (a movie of the camera and its own ships: \"player\" names nothing)" : "\"player\" is the player's own ship";
            o["scene"] = MovieScene(m);
            o["lookNow"] = MovieJson.LookNow();
            o["savedMovies"] = new JArray(MovieTimeline.List());
            o["moviesFolder"] = MovieTimeline.Folder.Replace('\\', '/');
            o["clips"] = MovieClipSettings(m);
            o["permission"] = Permission.ToString();
            return o;
        }

        static JObject MovieClipSettings(MovieMode m) => new JObject
        {
            ["canRecord"] = ScreenRecorder.Supported, ["folder"] = ClipLibrary.Folder.Replace('\\', '/'),
            ["frameRate"] = Settings.RecordFrameRates[Settings.RecordFrameRate], ["frameRates"] = new JArray(Settings.RecordFrameRates),
            ["resolution"] = Settings.RecordHeights[Settings.RecordResolution], ["resolutions"] = new JArray(Settings.RecordHeights),
            ["aspect"] = Settings.RecordAspectNames[Settings.RecordAspect], ["aspects"] = new JArray(Settings.RecordAspectNames),
        };

        /// <summary>What is in the orbit now: the landmarks, then every named ship and object, in orbit game coordinates.</summary>
        static JArray MovieScene(MovieMode m)
        {
            var list = new JArray();
            var level = m.ExternalLevel;
            if (level == null) return list;
            if (!m.ExternalNoShip && level.Player != null)
                list.Add(new JObject { ["name"] = "player", ["kind"] = "ship", ["position"] = MovieJson.Vec(OrbitScale.ToGame(level.Player.transform.position)) });
            if (level.Navigation != null)
                foreach (var t in level.Navigation.Targets)
                {
                    if (t == null || t.hidden || string.IsNullOrEmpty(t.name)) continue;
                    if (t.kind != Navigation.Kind.Station && t.kind != Navigation.Kind.Jumpgate && t.kind != Navigation.Kind.Planet && t.kind != Navigation.Kind.AsteroidField) continue;
                    list.Add(new JObject { ["name"] = t.name, ["kind"] = t.kind.ToString(), ["position"] = MovieJson.Vec(OrbitScale.ToGame(t.transform != null ? t.transform.position : t.fixedPosition)) });
                }
            foreach (var t in UnityEngine.Object.FindObjectsByType<Target>())
            {
                if (t == null || t.isPlayer || t.isAsteroid || !t.Alive || !t.gameObject.activeInHierarchy || string.IsNullOrEmpty(t.displayName)) continue;
                if (list.Count >= SceneMax) { list.Add(new JObject { ["more"] = "the list is cut here" }); break; }
                var o = new JObject { ["name"] = t.displayName, ["kind"] = t.isShip ? "ship" : "object", ["position"] = MovieJson.Vec(OrbitScale.ToGame(t.transform.position)) };
                if (t.shipType >= 0) o["shipType"] = t.shipType;
                if (t.hostileToPlayer) o["hostile"] = true;
                list.Add(o);
            }
            return list;
        }

        static void MovieGet(JObject a, Call c)
        {
            var m = Film(out string why);
            if (m == null) { c.Fail(why); return; }
            JToken movie = MovieJson.Friendly(m.ExternalMovie);
            string path = Str(a, "path");
            if (!string.IsNullOrEmpty(path))
            {
                movie = EntryPatch.Get(movie, path, out string error);
                if (movie == null) { c.Fail(error); return; }
            }
            c.Json(movie, "movie" + (string.IsNullOrEmpty(path) ? "" : " " + path));
        }

        // ---- writing ------------------------------------------------------------------------------------------------

        static void MovieWrite(Call c, MovieMode m, JObject friendly, string what)
        {
            var ignored = new List<string>();
            var movie = MovieJson.Read(friendly, out string error, ignored);
            if (movie == null) { c.Fail(error); return; }
            string no = m.ExternalEdit(movie, what);
            if (no != null) { c.Fail(no); return; }
            var now = m.ExternalMovie;
            var o = new JObject { ["done"] = what, ["length"] = Math.Round(now.length, 3), ["cues"] = now.cues.Count, ["cameraKeys"] = now.keys.Count, ["tracks"] = now.tracks.Count };
            string problem = EventRunner.Check(now.Script());
            if (problem != null) o["problem"] = "A take can't start as the cues are: " + problem;
            if (ignored.Count > 0) o["ignored"] = "Not part of the format, so left out (a misspelt key?): " + string.Join(", ", ignored.Take(20));
            c.Json(o, what);
        }

        static void MoviePut(JObject a, Call c)
        {
            var m = Film(out string why, true);
            if (m == null) { c.Fail(why); return; }
            if (!(a["movie"] is JObject movie)) throw new ArgumentException("movie: the movie's JSON object.");
            MovieWrite(c, m, movie, "the movie replaced");
        }

        static void MoviePatch(JObject a, Call c)
        {
            var m = Film(out string why, true);
            if (m == null) { c.Fail(why); return; }
            if (!(a["ops"] is JArray ops) || ops.Count == 0) throw new ArgumentException("ops: a list of operations.");
            var edited = EntryPatch.Apply(MovieJson.Friendly(m.ExternalMovie), ops, out string error) as JObject;
            if (edited == null) { c.Fail(error ?? "The patch left no movie."); return; }
            MovieWrite(c, m, edited, $"the movie edited ({ops.Count} change(s))");
        }

        static void MovieOpen(JObject a, Call c, bool fresh)
        {
            var m = Film(out string why, true);
            if (m == null) { c.Fail(why); return; }
            string name = Str(a, "name");
            MovieTimeline movie;
            if (fresh) movie = new MovieTimeline { station = Session.StationIndex, name = MovieTimeline.SafeName(name) };
            else
            {
                if (string.IsNullOrEmpty(name)) throw new ArgumentException("name: a saved movie's name (movie_status lists them).");
                movie = MovieTimeline.Load(name);
                if (movie == null) { c.Fail($"No saved movie \"{name}\" (or it can't be read): {string.Join(", ", MovieTimeline.List())}."); return; }
            }
            bool dirty = m.ExternalDirty;
            string what = (fresh ? "start a new movie" : $"open the movie \"{name}\"") + (dirty ? " (the unsaved changes to the one in the editor are lost)" : "");
            Permit(c, what, dirty, () =>
            {
                var live = MovieMode.Live;
                if (live == null) { c.Fail("Movie mode was closed."); return; }
                live.ExternalOpen(movie);
                string note = !fresh && movie.station >= 0 && movie.station != Session.StationIndex ? " It was made in another orbit (station " + movie.station + "): its positions are that orbit's." : "";
                c.Text((fresh ? "A new movie: " : "Opened: ") + movie.name + "." + note);
            });
        }

        static void MovieSettings(JObject a, Call c)
        {
            var m = Film(out string why, a.Count > 0);
            if (m == null) { c.Fail(why); return; }
            int rate = -1, height = -1, aspect = -1;
            if (a["frameRate"] != null)
            {
                int i = Array.IndexOf(Settings.RecordFrameRates, Int(a, "frameRate", -1));
                if (i < 0) throw new ArgumentException("frameRate: one of " + string.Join(", ", Settings.RecordFrameRates));
                rate = i;
            }
            if (a["resolution"] != null)
            {
                int i = Array.IndexOf(Settings.RecordHeights, Int(a, "resolution", -1));
                if (i < 0) throw new ArgumentException("resolution: one of " + string.Join(", ", Settings.RecordHeights));
                height = i;
            }
            if (a["aspect"] != null)
            {
                int i = Array.IndexOf(Settings.RecordAspectNames, Str(a, "aspect") ?? "");
                if (i < 0) throw new ArgumentException("aspect: one of " + string.Join(", ", Settings.RecordAspectNames.Select(n => "\"" + n + "\"")));
                aspect = i;
            }
            if (rate >= 0) m.ExternalFrameRate(rate);
            if (height >= 0) Settings.RecordResolution = height;
            if (aspect >= 0) Settings.RecordAspect = aspect;
            c.Json(MovieClipSettings(m), "clip settings");
        }

        // ---- what a change is, for the question ------------------------------------------------------------------------
        // (asked for 2026-12-02: "can we show what it want to edit? now its very unclear")

        const int AskLines = 12;
        static readonly Dictionary<string, string> MovieLists = new Dictionary<string, string>
        {
            { "keys", "camera key" }, { "cues", "cue" }, { "speeds", "speed key" }, { "effects", "effect key" }, { "tracks", "ship track" }, { "turns", "turn key" },
        };

        static string Brief(JToken v)
        {
            if (v == null) return "nothing";
            if (v is JObject o && o["command"] != null) return $"at {Secs(o)} s: \"{o["command"]}\"";
            string s = v.ToString(Newtonsoft.Json.Formatting.None);
            return s.Length > 90 ? s.Substring(0, 87) + "…" : s;
        }

        /// <summary>A marker's time with a point, whatever the player's language ("9,5 s" read as two numbers).</summary>
        static string Secs(JObject item) =>
            item["time"] is JValue t && (t.Type == JTokenType.Float || t.Type == JTokenType.Integer) ? ((float)t).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) : "0";

        /// <summary>A path into the movie in words: "keys/2/fov" as "camera key at 4 s: fov", "tracks/0/keys/-" as
        /// "ship track "Raider", a new path key".</summary>
        internal static string MovieWhere(JToken movie, string path)
        {
            var parts = (path ?? "").Split('/');
            var sb = new System.Text.StringBuilder();
            JToken at = movie;
            for (int i = 0; i < parts.Length; i++)
            {
                if (at is JObject o && o[parts[i]] is JArray list && MovieLists.TryGetValue(parts[i], out string kind) && i + 1 < parts.Length)
                {
                    if (kind == "camera key" && sb.Length > 0) kind = "path key";   // (a track's keys are its path)
                    if (kind == "speed key" && sb.Length > 0) kind = "pace key";
                    var item = int.TryParse(parts[i + 1], out int n) && n >= 0 && n < list.Count ? list[n] as JObject : null;
                    if (sb.Length > 0) sb.Append(", ");
                    sb.Append(item == null ? "a new " + kind : kind == "ship track" ? $"ship track \"{item["target"]}\""
                              : kind == "cue" ? $"cue at {Secs(item)} s (\"{item["command"]}\")" : $"{kind} at {Secs(item)} s");
                    at = item;
                    i++;
                    continue;
                }
                if (sb.Length > 0) sb.Append(": ");
                sb.Append(string.Join("/", parts.Skip(i)));
                break;
            }
            return sb.ToString();
        }

        /// <summary>movie_patch's operations in words, each read against the movie as the ones before it left it.</summary>
        internal static string PatchLines(JToken movie, JArray ops)
        {
            var lines = new List<string>();
            var work = movie.DeepClone();
            foreach (var op in ops.OfType<JObject>())
            {
                string kind = (string)op["op"], path = (string)op["path"];
                if (kind == "set")
                {
                    var old = EntryPatch.Get(work, path, out _);
                    lines.Add(old is JValue || old is JArray ? $"{MovieWhere(work, path)}: {Brief(old)} → {Brief(op["value"])}" : $"{MovieWhere(work, path)}: {Brief(op["value"])}");
                }
                else if (kind == "insert")
                {
                    int slash = (path ?? "").LastIndexOf('/');
                    lines.Add($"{MovieWhere(work, slash >= 0 ? path.Substring(0, slash) + "/-" : path)}: {Brief(op["value"])}");
                }
                else if (kind == "remove") lines.Add("remove " + MovieWhere(work, path));
                else if (kind == "move") lines.Add($"move {MovieWhere(work, (string)op["from"])} to {path}");
                var next = EntryPatch.Apply(work, new JArray(op.DeepClone()), out string error);
                if (next == null) { lines.Add("(the patch stops here: " + error + ")"); break; }
                work = next;
            }
            if (lines.Count > AskLines) { int more = lines.Count - AskLines; lines.RemoveRange(AskLines, more); lines.Add($"… and {more} more"); }
            return string.Join("\n", lines);
        }

        static string MoviePatchDetails(JObject a)
        {
            var m = MovieMode.Live;
            return m != null && a["ops"] is JArray ops ? PatchLines(MovieJson.Friendly(m.ExternalMovie), ops) : null;
        }

        /// <summary>movie_put: the movie now and the new one in short, its ships and its first cues.</summary>
        static string MoviePutDetails(JObject a)
        {
            var m = MovieMode.Live;
            if (m == null || !(a["movie"] is JObject n)) return null;
            var old = m.ExternalMovie;
            int Count(string k) => (n[k] as JArray)?.Count ?? 0;
            var lines = new List<string>
            {
                $"now: \"{old.name}\", {old.cues.Count} cue(s), {old.keys.Count} camera key(s), {old.tracks.Count} ship track(s), {old.effects.Count} effect key(s)",
                $"new: \"{n["name"] ?? "movie"}\", {Count("cues")} cue(s), {Count("keys")} camera key(s), {Count("tracks")} ship track(s), {Count("effects")} effect key(s)",
            };
            if (n["tracks"] is JArray tracks && tracks.Count > 0)
                lines.Add("ships: " + string.Join(", ", tracks.OfType<JObject>().Take(10).Select(t => $"{t["target"]}{(t["spawn"] != null && t["spawn"].ToString().Length > 0 ? " (" + t["spawn"] + ")" : "")}")));
            if (n["cues"] is JArray cues)
            {
                foreach (var c in cues.OfType<JObject>().Take(AskLines - lines.Count - 1)) lines.Add("cue " + Brief(c));
                if (cues.Count > AskLines - 4) lines.Add($"… {cues.Count} cues in all");
            }
            return string.Join("\n", lines);
        }

        // ---- looking ------------------------------------------------------------------------------------------------

        /// <summary>A picture of the screen ('clean': the editor's panels off it for the moment) with a caption made once it is taken.</summary>
        static void MovieShot(Call c, bool clean, int width, Func<string> caption)
        {
            var pump = ModBuilderMcpPump.Instance;
            if (pump == null) { c.Fail("Not ready."); return; }
            clean = clean && MovieMode.Live != null && !MovieMode.Live.Playing;   // (nothing of the editor shows during a take)
            if (clean) MovieMode.Live.ExternalHideUi(true);
            int frame = Time.frameCount;
            float t = Time.realtimeSinceStartup;
            // A few frames for the camera, a track's ship just made and the panels' fade.
            c.Wait(() => Time.frameCount > frame + 3 && (!clean || Time.realtimeSinceStartup - t > 0.45f),
                   () => pump.Capture(width, (png, w, h) =>
                   {
                       if (clean) MovieMode.Live?.ExternalHideUi(false);
                       c.Image(png, caption());
                   }),
                   0f, () => { if (clean) MovieMode.Live?.ExternalHideUi(false); });
        }

        static void MovieView(JObject a, Call c)
        {
            var m = Film(out string why, true);
            if (m == null) { c.Fail(why); return; }
            float? time = a["time"] != null ? Mathf.Clamp(Num(a, "time", 0f), 0f, MovieTimeline.MaxLength) : (float?)null;
            bool posed = a["position"] != null || a["lookAt"] != null || a["rotation"] != null;
            string camera = Str(a, "camera") ?? (posed || m.ExternalMovie.keys.Count == 0 ? "free" : "keys");
            if (camera != "keys" && camera != "free") throw new ArgumentException("camera: keys or free.");
            if (camera == "keys" && m.ExternalMovie.keys.Count == 0) { c.Fail("The movie has no camera keys yet: camera \"free\" with a position and lookAt, then add that pose to \"keys\"."); return; }
            Vector3? position = null;
            Quaternion? rotation = null;
            if (camera == "free")
            {
                var from = OrbitScale.ToGame(m.ExternalCamera.transform.position);
                if (a["position"] != null)
                {
                    if (!MovieJson.Vector(a["position"], out from)) throw new ArgumentException("position: [x, y, z].");
                    position = OrbitScale.ToUnity(from);
                }
                if (a["lookAt"] != null)
                {
                    if (!MovieJson.Vector(a["lookAt"], out var at) || !MovieJson.LookRotation(from, at, out var q)) throw new ArgumentException("lookAt: [x, y, z], another point than the camera's own.");
                    rotation = q;
                }
                else if (a["rotation"] != null)
                {
                    if (!MovieJson.Vector(a["rotation"], out var e)) throw new ArgumentException("rotation: [pitch, yaw, roll] in degrees.");
                    rotation = Quaternion.Euler(e);
                }
            }
            m.ExternalView(time, camera == "keys", position, rotation, a["fov"] != null ? Num(a, "fov", 60f) : (float?)null);
            MovieShot(c, Flag(a, "clean", true), Mathf.Clamp(Int(a, "maxWidth", 1280), 320, 3840), () => MovieNow().ToString(Newtonsoft.Json.Formatting.None));
        }

        static void MoviePlay(JObject a, Call c)
        {
            var m = Film(out string why, true);
            if (m == null) { c.Fail(why); return; }
            var pump = ModBuilderMcpPump.Instance;
            if (pump == null) { c.Fail("Not ready."); return; }
            bool record = Flag(a, "record", false);
            if (record && !ScreenRecorder.Supported) { c.Fail("This game can't record clips here: play without 'record'."); return; }
            float length = m.ExternalMovie.length;
            var shots = (a["shots"] as JArray ?? new JArray()).Where(t => t.Type == JTokenType.Float || t.Type == JTokenType.Integer)
                        .Select(t => Mathf.Clamp((float)t, 0f, length)).OrderBy(t => t).Take(PlayShotsMax).ToList();
            int width = Mathf.Clamp(Int(a, "maxWidth", 640), 320, 1920);
            string error = m.ExternalPlay(record);
            if (error != null) { c.Fail("The take didn't start: " + error); return; }
            string clip = m.ExternalTakeRecorded ? ScreenRecorder.CurrentPath : null;
            float limit = Time.realtimeSinceStartup + Mathf.Clamp(Num(a, "wait", 45f), 1f, PlayWaitMax);
            var frames = new List<(byte[] png, string caption)>();
            int next = 0;
            float lastClock = 0f;
            bool Over()
            {
                var l = MovieMode.Live;
                if (l != null) lastClock = l.ExternalClock;
                return l == null || !l.Playing || Time.realtimeSinceStartup > limit;
            }
            void Finish()
            {
                var l = MovieMode.Live;
                bool running = l != null && l.Playing;
                string text = running ? FormattableString.Invariant($"The take is still running ({l.ExternalClock:0.0} of {length:0.0} s): movie_status says when it ended, screenshot shows it now, movie_stop ends it.")
                                      : l == null || lastClock < length - 0.001f ? FormattableString.Invariant($"The take stopped at {lastClock:0.0} of {length:0.0} s.")
                                      : FormattableString.Invariant($"The take ran to its end ({length:0.0} s).") + (next < shots.Count ? $" {shots.Count - next} of the shots weren't reached." : "");
                if (record) text += clip != null ? $" Recorded: {clip.Replace('\\', '/')} (the game finishes writing it a moment after the take)." : " The recording didn't start.";
                if (frames.Count > 0) c.Images(frames, text); else c.Text(text);
            }
            void Next()
            {
                c.Wait(() => Over() || (next < shots.Count && MovieMode.Live.ExternalClock >= shots[next]), () =>
                {
                    if (Over() || next >= shots.Count) { Finish(); return; }
                    float at = MovieMode.Live.ExternalClock;
                    pump.Capture(width, (png, w, h) => { frames.Add((png, FormattableString.Invariant($"{at:0.00} s"))); next++; Next(); });
                }, PlayWaitMax + 15f);
            }
            Next();
        }
    }
}
