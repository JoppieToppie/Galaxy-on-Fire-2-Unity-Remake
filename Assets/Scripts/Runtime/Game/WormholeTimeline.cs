// WormholeTimeline.cs
// Remake (the user's request, 2026-12-18; Options > Cosmetics "Wormhole"): the clock of the flight through the spherical wormhole
// (World.WormholeRide). The way is measured from the mouth inward (metres): below 0 outside it, then on to the middle, where the
// next orbit takes over (SpaceLevel.SwapScene) and the same way runs back out of the other mouth.
//   in    EnterMs   from where the camera is as the ship is taken, at the speed it closes in with, to the middle at full speed
//   out   ExitMs    from the middle at that speed out of the far mouth, slowing to the ship's own speed at the arrival point
// What is seen meanwhile is no place on that way: the passage is the two regions' skies bent into a tube round the way flown
// (Passage: how it looks at each moment of the ride, WormholeView draws it).

using UnityEngine;

namespace GoF2Remake.Data
{
    public static class WormholeTimeline
    {
        public const float EnterMs = 3000f, ExitMs = 4000f;
        /// <summary>The throat's half-length in mouth radii: seen from outside the film's (Interstellar, arXiv:1502.03809: 2 a =
        /// 0.01, one clear picture of the far side, "for greater lengths the multiple images would be confusing"). The ride
        /// counts its way as if the throat were ThroatRide long either side of its middle (how fast the ship comes out of the
        /// far mouth, and when); nothing of that length is drawn.</summary>
        public const float ThroatRide = 4f, ThroatSeen = 0.005f;
        /// <summary>The speed in the middle of the throat (metres a ms).</summary>
        public const float MiddleSpeed = 0.9f;

        /// <summary>The way in at 'ms' (metres past the mouth) from 'from' at 'speed' (metres a ms) to the middle 'half' in.</summary>
        public static float In(float ms, float from, float speed, float half) => Hermite(ms, EnterMs, from, speed, half, MiddleSpeed);

        /// <summary>The way left to the mouth at 'ms' after the middle (below 0: out of it), ending 'outside' metres out at 'speed'.</summary>
        public static float Out(float ms, float half, float outside, float speed) => Hermite(ms, ExitMs, half, -MiddleSpeed, -outside, -speed);

        static float Hermite(float ms, float length, float p0, float v0, float p1, float v1)
        {
            float t = Mathf.Clamp01(ms / length), t2 = t * t, t3 = t2 * t;
            return (2f * t3 - 3f * t2 + 1f) * p0 + (t3 - 2f * t2 + t) * length * v0 + (-2f * t3 + 3f * t2) * p1 + (t3 - t2) * length * v1;
        }

        // ---- the passage ------------------------------------------------------------------------------------------------
        // A tube of sky. Its walls are the skies themselves, bent round the way flown and running past, dark with their
        // stars as points; the sky left at first, laid over little by little by the sky ahead; the tube sways and its
        // wall has folds; no mouth to go in by and none to come out of: the ball shows that tube already, its walls
        // this region's sky, running (seen through the ball, pressed together), so going in is that picture opening out
        // round the ship and nothing else; and at the end the sky ahead as it is, drawn out along the way as a wall of
        // the tube is, with all of the arrival in it, comes up the tube and takes the walls' place, and then is drawn
        // out less and less until it is as it is.
        // How it came to that (the user, 2026-12-18, of each look in turn). Of a tube with a wall like a mirror of water,
        // in colours of its own, a light at its end: "what I want is the inside to be the same as that starry sky seen
        // from outside"; "the tunnel doesn't change colour, it slowly becomes the other starry sky's colour"; its end "a
        // gentle fading out", "a dimension unfolding, not a pipe's way out", and going in the same. Of the two skies
        // folded in to the middle of the ride and out again, the one laid over the other, the ship drawn out and twelve
        // doubles of it round it (the user's own account of a passage): "drop the step with the doubles; and the effect
        // still feels a bit odd", "what I am satisfied with now is only the hole's outer look and the effect of entering
        // it", and to go by the theory of the film's wormhole. Of the trip as that paper has it (arXiv:1502.03809, VI:
        // the picture in the ball "appears to scale up from its center, growing in size until it fills the frame", then
        // "only the new galaxy can be seen"; no tunnel in a wormhole as short as the film's), with a still of it, the
        // sky ahead plain all round: "the thing is, Interstellar's wormhole does have that kind of tube. I simply didn't
        // want a tube to go in by and a tube to come out of, which doesn't mean it isn't to look like a tube; coming out
        // is a slow withdrawal from the distortion into normal space. And the wormhole doesn't show the other region's
        // colours directly, or there could be no background of sky boxes changing gradually." And of that tube, the ball
        // before it still a picture of the other end's sky, at rest (with a still of it): "this wormhole, before one goes
        // in, takes the current region's background directly, not the other side's", and its view "has to be moving as
        // well, then once in the wormhole the player will feel it joins on with no seam". And of that passage's end, the
        // tube opening out into the sky ahead, folded, in which the arrival then came into sight (with stills): the
        // arrival "isn't good-looking, although it's right": "there shouldn't be ripples on water" (rings, where a band
        // of sky laid again and again along the tube went over into a sky that lies once), "the station comes fading
        // in, of all things: that is still less acceptable", and "the tunnel needs some feel of folds and waves, for a
        // passage can't be a straight line".
        // (The film's own shots of the inside are not the paper's optics either: its renderer's pictures under "layers
        // of interpretive effects animation". Its tube is dark, with stars and the bright hearts of clouds drawn out
        // along it; the paper's own long throat is ring within ring of the far sky, which was tried first and read as a
        // space that turns.)

        /// <summary>The tube is seen folded this much as the ship is taken: the ball's picture of it, seen from where the ride
        /// begins (a fold f: what lies at the half angle whose tangent is e^f t shows at t). It opens out round the ship
        /// within SeenMs, on as it did while the ball grew and at rest at the end.</summary>
        public const float FoldSeen = 0.6f, SeenMs = 2000f;
        /// <summary>The passage shows over the ball within ShownMs (the same picture, drawn round the way flown).</summary>
        public const float ShownMs = 300f;
        /// <summary>The walls run past RunRadii tube radii over the ride, RunEven of that at an even pace and the rest
        /// gathering toward the middle of the ride.</summary>
        public const float RunRadii = 9.7f, RunEven = 0.35f;
        /// <summary>How fast the walls run in the ball before a ride (tube radii a second): as fast as a ride begins with.</summary>
        public const float RestRate = RunRadii * RunEven * 1000f / (EnterMs + ExitMs);
        /// <summary>The walls go over from the sky left to the sky ahead from MixFromMs within MixMs: slowly, round the
        /// middle of the ride.</summary>
        public const float MixFromMs = 1300f, MixMs = 2700f;
        /// <summary>The sky ahead as it is, with the arrival in it, comes up the tube: from AheadFar tube radii down it
        /// (lost in the dark there) from AheadFromMs (after the swap: the screen has the region ahead by then) within
        /// AheadMs, ever slower; it is in the tube at all within AheadInMs. As it comes it is drawn out along the way
        /// flown Stretch times (what a tube's wall shows of a sky: its sides long beside the ship, what lies ahead
        /// small down the tube).</summary>
        public const float AheadFromMs = 3300f, AheadMs = 2500f, AheadInMs = 300f, AheadFar = 10f, Stretch = 3.1f;
        /// <summary>Before the ride's end: from when the tube's bends and folds go, the dark it is lost in draws back down
        /// it (what lies straight ahead is in that dark until then, small), the sky ahead is drawn out less (EaseFromMs:
        /// once it is all but round the ship), it goes from dark to its own light, and what of the level is see-through
        /// comes back (its fog, its motes, the sun's glare); and how long each takes. The bends first, all of them: a
        /// bent tube hides its own far end, and what lies straight ahead showed round that hidden end, a station drawn
        /// in to a point and a planet with corners.</summary>
        public const float BentFromMs = 3600f, BentMs = 1500f, LostFromMs = 2400f, LostMs = 1000f, EaseFromMs = 2000f, EaseMs = 1800f;
        public const float PlainFromMs = 1900f, PlainMs = 1700f, ArrivalFromMs = 400f, ArrivalMs = 350f;
        /// <summary>The light on the hulls goes over to the next region's from LightFromMs within LightMs (all of it before the
        /// swap); what they show of the sky left is gone by UnlitMs, and the next sky's is on them LitMs after the swap.</summary>
        public const float LightFromMs = 600f, LightMs = 2200f, UnlitMs = 1500f, LitMs = 2200f;

        /// <summary>How the passage looks at a moment of the ride.</summary>
        public struct Look
        {
            /// <summary>How much of it shows over the ball flown into (0 .. 1).</summary>
            public float shown;
            /// <summary>How far the tube is seen folded toward the way flown, as the ball has it (0: round the ship as it is).</summary>
            public float seen;
            /// <summary>How much of the tube's bends and folds is there (1; 0: a straight tube), of the dark it is lost in (0:
            /// none), and of what draws the sky ahead out along the way flown ('stretch'; 0: space as it is).</summary>
            public float bent, lost, tube;
            /// <summary>How far the walls have run past (tube radii), and how fast (a second): the stars' trails.</summary>
            public float run, runRate;
            /// <summary>How much of the walls is the sky ahead (0: the sky left).</summary>
            public float mix;
            /// <summary>The sky ahead as it is, with the arrival in it: how much of it is in the tube at all (0 .. 1), how
            /// far down the tube it has yet to come (tube radii; 0: round the ship), how fast it comes (a second), and
            /// how many times it is drawn out along the way flown (1: as it is).</summary>
            public float ahead, near, nearRate, stretch;
            /// <summary>The sky ahead in its own light, not dark as in the ball (0 .. 1), and what of the level is
            /// see-through back in it.</summary>
            public float plain, arrival;
            /// <summary>How far the light on the hulls has gone over from the region left to the region ahead (0 .. 1).</summary>
            public float light;
            /// <summary>How much the hulls show of the sky of the region they are in (its reflection, its ambient light): all of
            /// it outside the passage, none at the swap, where that region changes.</summary>
            public float lit;
        }

        static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

        /// <summary>The passage 'ms' after the ride began (the way in, then EnterMs and the way out).</summary>
        public static Look Passage(float ms)
        {
            float whole = EnterMs + ExitMs, x = Mathf.Clamp01(ms / whole);
            Look p;
            p.shown = Smooth(ms / ShownMs);
            // the ball's picture of the tube, opening on as it did while the ball grew, at rest once it is round the ship
            float left = 1f - Mathf.Clamp01(ms / SeenMs);
            p.seen = FoldSeen * left * left;
            p.run = RunRadii * (RunEven * x + (1f - RunEven) * Smooth(x));
            p.runRate = RunRadii * (RunEven + (1f - RunEven) * 6f * x * (1f - x)) * 1000f / whole;
            p.mix = Smooth((ms - MixFromMs) / MixMs);
            // the sky ahead as it is: up the tube, braking evenly, and then no longer drawn out
            float a = Mathf.Clamp01((ms - AheadFromMs) / AheadMs);
            p.ahead = Smooth((ms - AheadFromMs) / AheadInMs);
            p.near = AheadFar * (1f - a) * (1f - a);
            p.nearRate = ms >= AheadFromMs ? 2f * AheadFar * (1f - a) * 1000f / AheadMs : 0f;
            p.bent = 1f - Smooth((ms - (whole - BentFromMs)) / BentMs);
            p.lost = 1f - Smooth((ms - (whole - LostFromMs)) / LostMs);
            p.tube = 1f - Smooth((ms - (whole - EaseFromMs)) / EaseMs);
            p.stretch = Mathf.Pow(Stretch, p.tube);
            p.plain = Smooth((ms - (whole - PlainFromMs)) / PlainMs);
            p.arrival = Smooth((ms - (whole - ArrivalFromMs)) / ArrivalMs);
            p.light = Smooth((ms - LightFromMs) / LightMs);
            p.lit = ms <= EnterMs ? 1f - Smooth(ms / UnlitMs) : Smooth((ms - EnterMs) / LitMs);
            return p;
        }
    }
}
