// The spherical wormhole (World.WormholeView, Data.WormholeOptics; Remake, the user's requests 2026-12-18: a three-dimensional
// "ball" of a wormhole made of effects only, in place of the original's two spinning planes; then: the wormhole of the film
// Interstellar, as its makers' paper has it, arXiv:1502.03809; then, with two stills of the film: the ball is dark, with
// stars and clouds bent in it and nothing over there plain to see; then, of the passages tried (the same light
// in a long throat; a tube of cloud; a tube with a wall like a mirror of water, in colours of its own, a light at its end):
// "what I want is the inside to be the same as that starry sky seen from outside, this is no different from flying inside
// plastic film"; no point of white light to come out of but "a gentle fading out at the end"; "the tunnel doesn't change
// colour, it slowly becomes the other starry sky's colour"; going in and coming out "a dimension unfolding", not the
// mouth of a pipe; then, of a ball that still showed the other end's sky, at rest: it "takes the current region's
// background directly, not the other side's", and its view "has to be moving as well", so that going in joins on with no
// seam; then, of a straight tube that opened out into the sky ahead, the arrival fading into that: "there shouldn't be
// ripples on water", "the station comes fading in, of all things: that is still less acceptable", and "the tunnel needs
// some feel of folds and waves, for a passage can't be a straight line").
// Drawn on the inside of a sphere round the mouth, so the camera can be in it. Every pixel's ray is looked up in the light's table
// (_Table: how far round the centre it goes and how fast that changes across the picture, WormholeOptics):
//   through    the passage as it is before a ride, seen through the ball: a tube whose walls are this region's own sky
//              (_Here: its sky and no more), running (Tubed); all of it in the ball, pressed together toward the rim, the
//              dark it is lost in ahead in the ball's middle. Nothing of the other end.
//   turned     this region, bent: the screen behind it where the bent ray is on the screen (so ships and planets bend too),
//              else its picture all round (_Local); toward the edge of the sphere drawn on it goes over to the plain screen
//   the rim    light that skims the mouth goes round it before it leaves: a faint thin line where the skies have light
// A sky in the ball and in the passage is shown dark, what is bright in it left (Deep), and its stars are put back as points (Stars):
// pressed together five or ten times a picture of a sky loses them.
//   the passage  on a ride a tube of sky and nothing painted (the user, 2026-12-18: the film's wormhole "does have that
//              kind of tube", only none "to go in by" and none "to come out of"): the ball's picture of it opens out
//              round the ship (_Tube.y) and is the tube, its walls the two skies bent round the way flown, running past
//              (Tubed), the sky left laid over little by little by the sky ahead. The tube is not straight: its middle
//              line sways and its wall is drawn in and let out (Meet). At the end the sky ahead as it is, drawn out
//              along the way as a wall of the tube, with all of the arrival in it, comes up the tube (Ahead); then it
//              is drawn out less and less, the tube's shape goes with that, and it is the arrival as it is
// The depth: what is nearer than the mouth stays in front (read from the depth texture), and the mouth writes its own, so glows
// and trails behind it don't show through.
Shader "Hidden/GoF2/Wormhole"
{
    Properties
    {
        [NoScaleOffset] _Remote ("The other end's sky", Cube) = "black" {}
        [NoScaleOffset] _Local ("This end", Cube) = "black" {}
        [NoScaleOffset] _Here ("This end's sky", Cube) = "black" {}
        [NoScaleOffset] _Around ("This end as a ride comes out into it", Cube) = "black" {}
        [NoScaleOffset] _Table ("Light", 2D) = "black" {}
    }
    SubShader
    {
        // After the sky, the planets and the solid things, before everything see-through
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-60" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Cull Front
        ZTest Always
        ZWrite On
        Blend Off

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            TEXTURECUBE(_Remote); // the other end's sky and no more: in the passage's walls on a ride, nowhere else
            TEXTURECUBE(_Local);  // this end with its sun and planets: what is bent round the ball
            TEXTURECUBE(_Here);   // this end's sky and no more: the walls of the passage, in the ball and on a ride
            TEXTURECUBE(_Around); // at the mouth a ride comes out of: this end with its sun and planets (what of the arrival lies off the screen)
            TEXTURE2D(_Table); SAMPLER(sampler_Table);
            SAMPLER(sampler_trilinear_clamp_aniso16);   // (long thin samples: the stretch of sky a pixel takes in)
            CBUFFER_START(UnityPerMaterial)
                float4 _Out;        // the camera's direction from the mouth's centre; w: its distance (m)
                float4 _Size;       // x mouth radius (m), y the bending's reach (m), z the mouth's angle, w nearer than this is never bent (m)
                float4 _Travel;     // the way flown; w: how much of the passage shows over the ball (0 outside .. 1)
                float4 _Passage;    // x the stars' trails on a ride, y how bright a sky is seen through the hole, z the most light of a further image, w the rim's strength
                float4 _Shown;      // x this end's sky is there (_Here), y its picture (_Local), z samples along a stretch at most, w 1 on a ride
                float4 _Look;       // x how much of a sky's faint light goes, y the rim's line, z the stars put back, w the limb's glow
                float4 _Fold;       // the passage: x how far down the tube the sky ahead as it is has yet to come (radii), y how many times that sky is drawn out along the way flown (1: as it is), z how far the walls have run past (radii; in the ball too), w how much of them is the sky ahead (0: the sky left)
                float4 _Clear;      // x the sky ahead in its own light (0: dark as in the ball), y how much of the tube's bends and folds is there, z of the dark it is lost in (in the ball: 1 both), w 1 at the mouth a ride comes out of
                float4 _Tube;       // x how far the walls run past while a shutter is open (radii; in the ball too), y how far the tube is seen folded toward the way flown on a ride (0: round the ship as it is), z how much of the sky ahead as it is is in the tube, w how far that comes up the tube while a shutter is open (radii)
                float4 _Flow;       // y 1: _Around is drawn; a picture shows no finer than z (_Remote) and w (_Here) while it is seen dark
                float4x4 _Other;    // a direction in this region -> the same in the other region, as the ride joins the two
                float4 _Frame;      // a direction across the way down the tube: its bends are laid by it (Meet; WormholeView.TubeFrame)
            CBUFFER_END

            static const float3 Grey = float3(0.2126, 0.7152, 0.0722);

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 ws : TEXCOORD0;
                float3 usual : TEXCOORD1;   // how bright the other end's sky is, this end's picture, and this end's sky alone
            };

            // A sky's light, all of it (its picture's smallest level, six ways).
            float3 Mean(TEXTURECUBE_PARAM(sky, at))
            {
                float3 sum = SAMPLE_TEXTURECUBE_LOD(sky, at, float3(1, 0, 0), 16).rgb + SAMPLE_TEXTURECUBE_LOD(sky, at, float3(-1, 0, 0), 16).rgb
                           + SAMPLE_TEXTURECUBE_LOD(sky, at, float3(0, 1, 0), 16).rgb + SAMPLE_TEXTURECUBE_LOD(sky, at, float3(0, -1, 0), 16).rgb
                           + SAMPLE_TEXTURECUBE_LOD(sky, at, float3(0, 0, 1), 16).rgb + SAMPLE_TEXTURECUBE_LOD(sky, at, float3(0, 0, -1), 16).rgb;
                return sum / 6.0;
            }

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.ws = TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.ws);
                // (the sphere's back is past the far plane at times: on it, not cut off)
                #if UNITY_REVERSED_Z
                    o.positionCS.z = max(o.positionCS.z, o.positionCS.w * 1e-6);
                #else
                    o.positionCS.z = min(o.positionCS.z, o.positionCS.w * (1.0 - 1e-6));
                #endif
                float3 there = Mean(TEXTURECUBE_ARGS(_Remote, sampler_trilinear_clamp_aniso16)), here = Mean(TEXTURECUBE_ARGS(_Local, sampler_trilinear_clamp_aniso16));
                float3 sky = Mean(TEXTURECUBE_ARGS(_Here, sampler_trilinear_clamp_aniso16));
                o.usual = float3(max(dot(there, Grey), 1e-4), max(dot(here, Grey), 1e-4), max(dot(sky, Grey), 1e-4));
                return o;
            }

            float2 Hash(float2 p)
            {
                float3 q = frac(p.xyx * float3(0.1031, 0.1030, 0.0973));
                q += dot(q, q.yzx + 33.33);
                return frac((q.xx + q.yz) * q.zy);
            }

            // A sky seen through the hole ('amount' of it: 1 in the ball), 'usual' how bright that sky is. The film's ball is
            // black with stars and the bright hearts of clouds in it: a sky's faint light goes (_Look.x times the usual is half
            // gone), and a bright sky is no brighter in it than a dim one (_Passage.y).
            float3 Deep(float3 c, float usual, float amount)
            {
                float lum = dot(c, Grey);
                float kept = lum / (lum + _Look.x * usual) * (_Passage.y / (usual + _Passage.y));
                return c * lerp(1.0, kept, amount);
            }

            // A further image of a sky ('wound' radians round the throat: past half a turn it is one): no brighter than
            // _Passage.z. (A sun that lies on the way flown is a ring in every one of them, as thin and as bright as a
            // drawn line: circle in circle of them.)
            float3 Further(float3 c, float wound)
            {
                float most = max(max(c.r, c.g), c.b);
                return c * lerp(1.0, min(1.0, _Passage.z / max(most, 1e-4)), smoothstep(0.8 * PI, 1.2 * PI, wound));
            }

            // This region's picture (_Local): 'span' radians of the great circle through 'n' and 'side', about 'end' on it, 'fine' radians wide (across: the
            // circle's axis); 'px' a pixel. In as few samples as cover it, each no more than Slim times as long as it is wide
            // (16 times, all a sampler takes, left gaps between them on the card it was tried on: a sun in the sky drawn as a
            // row of dashes).
            static const float Slim = 4.0;

            float3 Sky(float3 n, float3 side, float3 across, float end, float span, float fine, float px)
            {
                float taps = clamp(ceil(span / (Slim * max(fine, px))), 1.0, _Shown.z);
                float along = max(span / taps, px);
                float3 sum = 0;
                [loop] for (float k = 0.5; k < taps; k += 1.0)
                {
                    float s, c;
                    sincos(end + (k / taps - 0.5) * span, s, c);
                    float3 dir = n * c + side * s;
                    float3 gx = (side * c - n * s) * along;
                    float3 gy = across * max(max(abs(s) * fine, px * 0.5), along / Slim);
                    sum += _Local.SampleGrad(sampler_trilinear_clamp_aniso16, dir, gx, gy).rgb;
                }
                return sum / taps;
            }

            // The stars of a sky seen through the hole, as points: 'dir' the pixel's place in that sky, 'su' and 'sv' how much
            // of the sky the pixel takes in 'along' its great circle and 'across' it (radians). A star is in the pixels whose
            // piece of sky it lies in, so it stays a point however the picture is pressed together, and is drawn out where
            // the picture is (it has a little width of its own, 'least', as a star in a picture has: StarSize in the ball). The
            // sky is cut up as a cube's six sides are, each into Cells x Cells: a star in some, by chance, a few of them bright.
            static const float StarSize = 0.003;

            float3 Stars(float3 dir, float3 along, float3 across, float su, float sv, float least)
            {
                const float Cells = 40.0, Chance = 0.3;
                su = max(su, least);
                sv = max(sv, least);
                float3 a = abs(dir), p, t, b;
                float side;
                if (a.x >= a.y && a.x >= a.z)
                {
                    float s = dir.x < 0.0 ? -1.0 : 1.0;
                    p = float3(dir.y, dir.z, dir.x * s); t = float3(along.y, along.z, along.x * s); b = float3(across.y, across.z, across.x * s);
                    side = 1.0 + s;
                }
                else if (a.y >= a.z)
                {
                    float s = dir.y < 0.0 ? -1.0 : 1.0;
                    p = float3(dir.z, dir.x, dir.y * s); t = float3(along.z, along.x, along.y * s); b = float3(across.z, across.x, across.y * s);
                    side = 4.0 + s;
                }
                else
                {
                    float s = dir.z < 0.0 ? -1.0 : 1.0;
                    p = float3(dir.x, dir.y, dir.z * s); t = float3(along.x, along.y, along.z * s); b = float3(across.x, across.y, across.z * s);
                    side = 7.0 + s;
                }
                float2 first = floor((p.xy / p.z * 0.5 + 0.5) * Cells - 0.5);
                float3 sum = 0;
                for (int y = 0; y < 2; y++)
                for (int x = 0; x < 2; x++)
                {
                    float2 c = first + float2(x, y);
                    if (any(c < 0.0) || any(c >= Cells)) continue;
                    float2 h = Hash(c + side * 57.0), k = Hash(c * 1.31 + side * 23.0 + 11.0);
                    float2 q = (c + 0.2 + 0.6 * h) / Cells * 2.0 - 1.0;
                    float crowd = 1.0 + dot(q, q);   // (a side's corners are further off: its cells there hold less sky)
                    if (k.x * crowd * sqrt(crowd) > Chance) continue;
                    float3 d = normalize(float3(q, 1.0)) - p;
                    float u = dot(d, t) / su, v = dot(d, b) / sv;
                    float bright = k.y * k.y * k.y;
                    sum += lerp(float3(0.74, 0.85, 1.0), float3(1.0, 0.9, 0.76), h.x) * (exp(-(u * u + v * v)) * (0.02 + 1.4 * bright * bright));
                }
                return sum;
            }

            // ---- the passage ----------------------------------------------------------------------------------------------
            // Nothing in it is painted: it is the two regions' skies and no more (Data.WormholeTimeline has the user's words
            // of the looks before this one: walls of cloud, a wall like a mirror of water in colours of its own with a
            // light at its end, the two skies folded in and out again with doubles of the ship in them, the sky flown
            // into alone, opening out, with no tube at all, a tube that began behind a ball showing the other end's sky,
            // and a straight tube that opened out into the sky ahead, folded, in which the arrival then faded in).

            // The tube's shape (the user, 2026-12-18, of a straight one: "the tunnel needs some feel of folds and waves, for
            // a passage can't be a straight line"). Its middle line sways off the way flown (Line: how far aside it is 'w'
            // radii along the tube; Lean: how it leans there), and its wall is drawn in and let out along it, two and three
            // times round (Wide: its radius toward 'q' off the middle line). Both lie in the tube as its walls do and run
            // past with them, the camera on the middle line and looking along it: so the tube ahead sways as its bends
            // come, and its dark end is behind a bend at times. Long waves and no more than these, each standing where it
            // is round the tube: short ones are ripples on water, a wave that goes round is a tube that turns.
            static const float PerRun = TWO_PI / 600.0;   // (each wave a whole number of times in what the walls' run is counted in: WormholeView.FlowWrap)
            static const float4 LineWave = PerRun * float4(29.0, 47.0, 23.0, 41.0), LineAt = float4(0.0, 1.7, 0.9, 4.1);
            static const float2 LineOff = float2(0.5, 0.18);
            static const float4 WideWave = PerRun * float4(83.0, 67.0, 59.0, 101.0), WideAt = float4(0.4, 2.2, 1.1, 3.3);
            static const float4 WideBy = float4(0.16, 0.13, 0.06, 0.09);

            float2 Line(float w)
            {
                float4 s = sin(LineWave * w + LineAt);
                return float2(dot(LineOff, s.xy), dot(LineOff, s.zw));
            }

            float2 Lean(float w)
            {
                float4 c = cos(LineWave * w + LineAt) * LineWave;
                return float2(dot(LineOff, c.xy), dot(LineOff, c.zw));
            }

            float Wide(float w, float2 q, float bent)
            {
                float2 u = q / max(length(q), 1e-4);
                float4 s = sin(WideWave * w + WideAt);
                return 1.0 + bent * dot(WideBy * s, float4(u.x * u.x - u.y * u.y, 2.0 * u.x * u.y, 1.0, u.x * (u.x * u.x - 3.0 * u.y * u.y)));
            }

            // Where a ray meets the tube's wall: 'depth' radii down the tube (below 0: behind), 'round' the wall's place
            // round the middle line there, 'reach' radii off the camera, 'turn' how much more of the way round a pixel
            // takes in than on a straight tube's wall. 'cI', 'sI': the cosine and sine of the ray's angle off 'way', 'aside'
            // the way it leans from it; 'bent' how much of the shape is there (none: a straight tube, its depth the
            // angle's cotangent, found at the first step). Stepped to along the ray: each step the room left to the wall
            // over how fast the ray comes nearer to it there, and no further than Stride (a ray down the middle of the
            // tube comes no nearer until the tube bends); a bend the far tube is hidden behind is met where it hides it.
            // What the bends are laid by across the way is given (_Frame): made here from this region's own up, it was
            // another on each side of a ride's swap for a ship that had come in rolled, and the tube ahead lay to the
            // other side from one frame to the next (the user's play test, 2026-12-19: "the transition doesn't join").
            static const float Stride = 2.5;

            void Meet(float3 way, float3 aside, float cI, float sI, float bent, out float depth, out float3 round, out float reach, out float turn)
            {
                float3 across = _Frame.xyz - way * dot(_Frame.xyz, way);
                float span = dot(across, across);
                // (none given, or one along the way: this region's own level, as the ball had it)
                float3 e1 = span > 1e-6 ? across * rsqrt(span) : normalize(cross(abs(way.y) < 0.95 ? float3(0, 1, 0) : float3(1, 0, 0), way));
                float3 e2 = cross(way, e1);
                float2 a = float2(dot(aside, e1), dot(aside, e2));
                float w0 = _Fold.z;
                float2 c0 = Line(w0), l0 = Lean(w0);
                float most = Stride / max(saturate(bent * 4.0), 1e-4), least = 0.25 * sI + 0.05 * bent;
                float t = 0.0;
                for (int k = 0; k < 8; k++)
                {
                    float z = t * cI;
                    float2 q = a * (t * sI) - bent * (Line(w0 + z) - c0 - l0 * z);
                    float2 v = a * sI - (bent * cI) * (Lean(w0 + z) - l0);
                    float off = length(q);
                    float2 u = off > 1e-4 ? q / off : a;
                    t += clamp((Wide(w0 + z, q, bent) - off) / max(dot(u, v), max(least, 1e-6)), -most, most);
                }
                depth = t * cI;
                float2 at = a * (t * sI) - bent * (Line(w0 + depth) - c0 - l0 * depth);
                float far = max(length(at), 1e-3);
                round = (e1 * at.x + e2 * at.y) / far;
                reach = t;
                turn = t * sI / far;
            }

            // The tube: the skies bent round the way flown as a tube's wall is seen from inside it. A ray 'depth' radii down
            // the wall (Meet: the wall beside the camera at a right angle to the way, the far wall toward the way, where
            // it is lost in the dark, the wall behind as far the other way) shows a band of the sky round the way, BandFrom
            // to BandFrom + BandSpan off it, once every TubeLong radii, and the walls run past (_Fold.z). So what a sky has
            // beside the way is drawn out along the tube beside the camera and small down the tube, comes out of its far
            // end and goes by; nothing turns, for a place in the sky keeps its side of the tube.
            // The band is laid twice, half a length apart, the one fading where the other begins anew.
            static const float TubeLong = 6.0, BandFrom = 0.61, BandSpan = 1.92, DarkFrom = 2.0, DarkOver = 3.5, CloudTrail = 0.3;
            static const float StarWide = 1.5, StarFine = 0.7;

            float3 Wall(bool remote, float3 dir, float3 along, float3 across, float fa, float fb, float px, float usual, float dark, float trail, float grain,
                        float size)
            {
                if (remote)
                {
                    float3x3 m = (float3x3)_Other;
                    dir = mul(m, dir);
                    along = mul(m, along);
                    across = mul(m, across);
                }
                // (its clouds are drawn out less than its stars: all of a trail on them and the wall is a blur, not a sky)
                float ga = max(max(fa, CloudTrail * trail), grain * dark), gb = max(fb, grain * dark);
                float3 sky;
                if (remote) sky = _Remote.SampleGrad(sampler_trilinear_clamp_aniso16, dir, along * ga, across * gb).rgb;
                else sky = _Here.SampleGrad(sampler_trilinear_clamp_aniso16, dir, along * ga, across * gb).rgb;
                sky = Deep(sky, usual, dark);
                // its stars: 'size' pixels however the sky is pressed or drawn out, drawn out along the tube as the walls
                // run, fainter where much sky is pressed into little
                float su = max(size * fa, min(trail, 0.02)), sv = size * fb;
                // (down the tube they go out little by little: the dark in its middle has no edge)
                float points = (1.0 - smoothstep(0.015, 0.045, max(su, sv))) * sqrt(size * fa / su)
                               * min(1.0, pow(max(fa * fb / (px * px), 1e-4), -0.2)) * dark * _Look.z;
                if (points > 0.002) sky += Stars(dir, along, across, su, sv, 0.0) * points;
                return sky;
            }

            // The sky ahead as it is, with all that is in it (the user, 2026-12-18, of an arrival that came into sight in a
            // sky drawn before it: "the station comes fading in, of all things: that is still less acceptable"). Where its
            // place 'dir' is on the screen, what is solid there is the screen's (the level is drawn behind the passage:
            // its station, its rocks and ships, a planet that is a ball; not what is nearer than 'nearer', the ship
            // flown); the rest is the region's picture with its sun and planets (_Around; its sky alone until that is
            // drawn). 'fa', 'fb': radians of that sky a pixel takes in 'along' its great circle through the way flown and
            // 'across' it. Its sky is seen dark ('dark') as the walls are, its stars put back as points, 'trail' radians
            // long; none in front of what is solid or of a sun or planet. Those are in their own light from the first
            // (dark with the sky, a planet's dim side was a black blot in it that came to light where it stood: fading in
            // once more). 'placed': how much of the pixel is the screen itself.
            float3 Ahead(float3 dir, float3 along, float3 across, float fa, float fb, float px, float usual, float dark, float trail, float size,
                         float nearer, out float placed)
            {
                float ga = max(max(fa, CloudTrail * trail), _Flow.w * dark), gb = max(fb, _Flow.w * dark);
                float3 sky = _Here.SampleGrad(sampler_trilinear_clamp_aniso16, dir, along * ga, across * gb).rgb;
                float body = 0.0, own = 0.0;
                if (_Flow.y > 0.5)
                {
                    float3 all = _Around.SampleGrad(sampler_trilinear_clamp_aniso16, dir, along * ga, across * gb).rgb;
                    float3 d = abs(all - sky), top = max(all, sky);
                    float most = max(d.r, max(d.g, d.b));
                    body = smoothstep(0.3, 1.0, most / usual);
                    // (a sun or planet there: where the two pictures differ by a good part of what they hold, dim as it may be)
                    own = smoothstep(0.1, 0.35, most / (max(top.r, max(top.g, top.b)) + 0.05 * usual));
                    sky = all;
                }
                float3 seen = 0;
                float solid = 0.0;
                placed = 0.0;
                float4 p = mul(UNITY_MATRIX_VP, float4(dir, 0.0));
                if (p.w > 1e-4)
                {
                    float2 there = ComputeScreenPos(p).xy / p.w;
                    float2 border = min(there, 1.0 - there);
                    // (while that sky is drawn out the screen's picture ends inside the view: what is solid goes out toward its edge)
                    float edge = max(0.15 * saturate((_Fold.y - 1.0) * 2.0), 1e-4);
                    float on = smoothstep(0.0, edge, border.x) * smoothstep(0.0, edge, border.y);
                    if (on > 0.0)
                    {
                        // (the piece of the screen the pixel takes in, where it takes in more than a pixel of it: the
                        // screen has no smaller copies of itself)
                        float4 pa = mul(UNITY_MATRIX_VP, float4(dir + along * fa, 0.0)), pb = mul(UNITY_MATRIX_VP, float4(dir + across * fb, 0.0));
                        float spread = 0.25 * saturate(2.0 * max(fa, fb) / px - 2.0);
                        float2 da = (ComputeScreenPos(pa).xy / max(pa.w, 1e-4) - there) * spread, db = (ComputeScreenPos(pb).xy / max(pb.w, 1e-4) - there) * spread;
                        [unroll] for (int k = 0; k < 4; k++)
                        {
                            float2 at = saturate(there + da * (k & 1 ? 1.0 : -1.0) + db * (k & 2 ? 1.0 : -1.0));
                            float way = LinearEyeDepth(SampleSceneDepth(at), _ZBufferParams);
                            float take = step(nearer * 0.95, way) * step(way, 0.9 * _ProjectionParams.z) * on * 0.25;
                            seen += SAMPLE_TEXTURE2D_X_LOD(_CameraOpaqueTexture, sampler_CameraOpaqueTexture, UnityStereoTransformScreenSpaceTex(at), 0).rgb * take;
                            solid += take;
                        }
                        placed = on;
                    }
                }
                float3 colour = lerp(Deep(sky, usual, dark), sky, own) * (1.0 - solid) + seen;
                float su = max(size * fa, min(trail, 0.02)), sv = size * fb;
                float points = (1.0 - smoothstep(0.015, 0.045, max(su, sv))) * sqrt(size * fa / su)
                               * min(1.0, pow(max(fa * fb / (px * px), 1e-4), -0.2)) * dark * _Look.z * (1.0 - body) * (1.0 - solid);
                if (points > 0.002) colour += Stars(dir, along, across, su, sv, 0.0) * points;
                return colour;
            }

            // 'cI', 'sI': the cosine and sine of the ray's angle off 'way' as the tube is seen (on a ride the ray's own,
            // folded going in; in the ball where the light through it ends), 'fine' radians of that angle to a pixel, 'ring'
            // a pixel's width round the way over that angle's sine. 'here': how much of the walls is this region's sky
            // (_Here; the rest the other end's). 'size': how many pixels wide a star is (StarWide in the passage; finer
            // while the ball is small in the distance).
            // At the end of a ride the sky ahead as it is comes up the tube (the user, 2026-12-18, of a tube that opened
            // out into that sky by each ray's place in the band going over to its place in the sky: "there shouldn't be
            // ripples on water", rings of what is laid again and again along a tube going over into what lies once). It
            // is a wall of the tube as well, but all of that sky once along it, drawn out along the way flown _Fold.y
            // times: what lies at a right angle to the way beside the camera, what lies ahead ever smaller down the tube
            // (the cotangent of its angle off the way is 'depth' over that stretch). From _Fold.x radii down the tube it
            // comes to the camera, the walls of bands going over into it half a band's length behind where it begins.
            // Meanwhile the tube's bends and folds go (_Clear.y: a bent tube hides its far end, and with it what lies
            // straight ahead), then its dark draws back down it (_Clear.z), then the stretch goes: at none it is that
            // sky as it is, each ray its own place in it, and the screen behind the passage is the same picture
            // ('placed').
            float3 Tubed(float3 way, float3 aside, float cI, float sI, float fine, float ring, float here, float px, float3 usual, float dark, float size,
                         float nearer, out float placed)
            {
                placed = 0.0;
                float bent = _Clear.y, lost = _Clear.z, depth, reach, turn;
                float3 round;
                Meet(way, aside, cI, sI, bent, depth, round, reach, turn);
                float deep = fine * reach * reach, wide = ring * turn;   // (what a pixel takes in: radii down the tube, radians round it)
                float3 across = cross(way, round), sum = 0;
                float ahead = _Tube.z > 0.001 ? _Tube.z * (1.0 - smoothstep(0.0, 0.5 * TubeLong, _Fold.x - depth)) : 0.0;
                if (ahead < 0.996)
                {
                    float fa = deep * BandSpan / TubeLong, trail = _Tube.x * BandSpan / TubeLong;
                    for (int n = 0; n < 2; n++)
                    {
                        float f = frac((-depth - _Fold.z) / TubeLong + 0.5 * n);
                        float w = 1.0 - abs(2.0 * f - 1.0);
                        if (w < 0.004) continue;
                        float sT, cT;
                        sincos(BandFrom + BandSpan * f, sT, cT);
                        float3 dir = way * cT + round * sT, along = round * cT - way * sT;
                        float fb = wide * abs(sT);
                        float3 sky = 0;
                        if (here > 0.004) sky += Wall(false, dir, along, across, fa, fb, px, usual.z, dark, trail, _Flow.w, size) * here;
                        if (here < 0.996) sky += Wall(true, dir, along, across, fa, fb, px, usual.x, dark, trail, _Flow.z, size) * (1.0 - here);
                        sum += sky * w;
                    }
                }
                if (ahead > 0.004)
                {
                    float far = depth - _Fold.x, slant = sqrt(_Fold.y * _Fold.y + far * far);
                    float sT = _Fold.y / slant, cT = far / slant;
                    float3 dir = way * cT + round * sT, along = round * cT - way * sT;
                    float pressed = sT * sT / _Fold.y;   // (radians of that sky to a radius of the tube's length)
                    float3 sky = Ahead(dir, along, across, deep * pressed, wide * sT, px, usual.z, dark, _Tube.w * pressed, size, nearer, placed);
                    sum = lerp(sum, sky, ahead);
                    placed *= ahead * step(_Fold.y, 1.01) * step(bent, 0.01);
                }
                // either way down the tube the wall is lost in the dark: there is no end to see. (That dark draws back down
                // the tube before the sky ahead is drawn out less: what lies straight ahead is in it until then, small.
                // Over that sky it lies round the way flown, not round the bends: a blot with a torn edge otherwise.)
                // (The last of it, a spot in the middle of the view, goes out before it is a black bead on what lies there.)
                float down = lerp(abs(depth), abs(cI) / max(sI, 1e-4), ahead);
                float gone = exp(-max(down - DarkFrom / max(lost * lost, 1e-3), 0.0) / DarkOver);
                return sum * lerp(1.0, gone, smoothstep(0.1, 0.3, lost));
            }

            struct Pixel { float4 colour : SV_Target; float depth : SV_Depth; };

            Pixel frag(Varyings i)
            {
                float3 eye = GetCameraPositionWS();
                float3 ray = normalize(i.ws - eye);
                float3 n = _Out.xyz;
                float dist = _Out.w, inTunnel = _Travel.w;
                float2 uv = GetNormalizedScreenSpaceUV(i.positionCS);
                float px = max(length(ddx(ray)), length(ddy(ray)));

                float into = -dot(ray, n);
                float3 side = ray + n * into;
                float sine = length(side);
                side = sine > 1e-5 ? side / sine : normalize(cross(n, abs(n.y) < 0.9 ? float3(0, 1, 0) : float3(1, 0, 0)));
                float theta = atan2(sine, into);

                // What is in front of the mouth stays as it is.
                float3 ahead = -UNITY_MATRIX_V[2].xyz;
                float raw = SampleSceneDepth(uv);
                float solid = LinearEyeDepth(raw, _ZBufferParams) / max(dot(ray, ahead), 1e-3);
                float at = max(dist * into, min(_Size.w, max(dist, _Size.w * _Shown.w)));   // (on a ride the ship stays whole as the camera passes the middle)
                clip(solid - at);

                // How near the centre the straight line passes: the bending fades out by its reach.
                float closest = into > 0.0 ? dist * sine : dist;
                float bend = max(1.0 - smoothstep(0.5, 1.0, closest / _Size.y), inTunnel);
                clip(bend - 1e-4);

                float mouth = _Size.z;
                bool through = theta < mouth;
                float edge = through ? (mouth - theta) / mouth : (theta - mouth) / (PI - mouth);   // 0 at the edge of the mouth
                float packed = pow(max(edge, 2e-7), 1.0 / 3.0);
                float2 light = SAMPLE_TEXTURE2D_LOD(_Table, sampler_Table, float2((through ? (1.0 - packed) * 127.0 + 0.5 : packed * 127.0 + 128.5) / 256.0, 0.5), 0).rg;
                float end = through ? light.x : lerp(PI - theta, light.x, bend);
                float steep = through ? light.y : lerp(1.0, light.y, bend);

                // The piece of sky the pixel takes in: along its great circle what the bending presses into it, across it as
                // much as lies between it and the next pixel round the middle.
                float slant = sine / max(abs(into), 0.03);
                float span = min(steep * px, TWO_PI);
                float fine = px / max(sine, 0.02);
                float3 across = cross(n, side);
                float se, ce;
                sincos(end, se, ce);
                float3 dir = n * ce + side * se, along = side * ce - n * se;
                float wide = px * abs(se) / max(sine, 1e-4);
                // Its stars: points while the pixel takes in less sky than lies between two of them, drawn out a little along
                // the way on a ride (a camera's shutter), fainter where much sky is pressed into little.
                float su = max(0.6 * span, max(_Passage.x * slant * inTunnel, 1e-6)), sv = max(0.6 * wide, 1e-6);
                float points = (1.0 - smoothstep(0.012, 0.03, max(su, sv))) * pow(saturate(px * px / max(span * wide, 1e-12)), 0.2)
                               * sqrt(min(0.6 * span / su, 1.0)) * _Look.z;

                float3 colour = 0;
                // (the ball's stars: fine points while it is small in the distance, the passage's own as it fills the view)
                float starry = lerp(StarFine, StarWide, smoothstep(0.3, 1.2, mouth));
                if (through)
                {
                    // The passage as it is before a ride, seen through the ball: the tube down the way through it, its walls
                    // this region's own sky, running. Where the light through the ball ends is where a ray lies in the tube
                    // (past half a turn: the dark behind). (On a ride the passage below is this picture, opening out.)
                    if (inTunnel <= 0.001 && _Shown.x > 0.5)
                    {
                        float sb, cb;
                        sincos(min(end, PI), sb, cb);
                        float unused;
                        colour = Tubed(-n, side, cb, sb, span, fine, 1.0, px, i.usual, 1.0, starry, at, unused);
                    }
                }
                else
                {
                    colour = Further(Deep(Sky(n, side, across, end, span, fine, px), i.usual.y, inTunnel), (end - (PI - theta)) * inTunnel);
                    float4 p = mul(UNITY_MATRIX_VP, float4(dir, 0.0));   // where on the screen the bent ray's sky is
                    float4 sp = ComputeScreenPos(p);
                    float2 there = sp.xy / max(sp.w, 1e-5);
                    float2 border = min(there, 1.0 - there);
                    float on = p.w > 1e-4 ? smoothstep(0.0, 0.05, min(border.x, border.y)) : 0.0;
                    if (_Shown.y < 0.5 && p.w > 1e-4) on = 1.0;   // (its picture isn't taken yet)
                    float clear = 0.0;
                    float3 screen = 0;
                    if (on > 0.0)
                    {
                        there = saturate(there);
                        // (not the player's ship and what else is in front: it isn't behind the mouth to be bent; nor where much
                        // is pressed into a pixel: the screen has no smaller copies of itself, it would flicker. On a ride
                        // sooner still: the station at the way out isn't to stand small and plain in the middle of the
                        // passage, it comes into the picture as the ship comes to the mouth.)
                        float depth = LinearEyeDepth(SampleSceneDepth(there), _ZBufferParams);
                        float small = span / px;
                        clear = step(at * 0.95, depth) * on * (1.0 - lerp(smoothstep(3.0, 6.0, small), smoothstep(1.4, 2.4, small), inTunnel));
                        if (bend < 0.02) clear = 1.0;
                        screen = Deep(SampleSceneColor(there), i.usual.y, inTunnel);
                    }
                    // (on a ride this is the way out: the sky ahead with its stars, until the screen itself takes over)
                    float lit = points * inTunnel * (1.0 - clear);
                    if (lit > 0.002) colour += Stars(dir, along, across, su, sv, StarSize) * lit;
                    colour = lerp(colour * _Shown.y, screen, clear);
                }

                // The rim: the line of light that has gone round the mouth (a pixel or two, however near), as bright as what
                // is bright in this region where it went round (so it is no hoop: lit here, all but dark there), and a breath of it on
                // the ball's limb.
                float3 plain = colour;
                float off = (theta - mouth) / max(mouth, 1e-3);
                float shown = _Passage.w * bend * (1.0 - inTunnel);
                float thin = exp(-abs(theta - mouth) / (1.2 * px));
                if (thin * shown > 0.004)
                {
                    float3 round = (Deep(_Here.SampleLevel(sampler_trilinear_clamp_aniso16, side, 4.0).rgb, i.usual.z, 1.0)
                                    + Deep(_Here.SampleLevel(sampler_trilinear_clamp_aniso16, -side, 4.0).rgb, i.usual.z, 1.0)) * _Shown.x
                                   + (Deep(_Local.SampleLevel(sampler_trilinear_clamp_aniso16, side, 4.0).rgb, i.usual.y, 1.0)
                                    + Deep(_Local.SampleLevel(sampler_trilinear_clamp_aniso16, -side, 4.0).rgb, i.usual.y, 1.0)) * _Shown.y;
                    colour += (float3(0.80, 0.90, 1.0) * 0.05 + min(round * 4.0, 1.0)) * (thin * _Look.y * shown);
                }
                colour += float3(0.74, 0.86, 1.0) * (_Look.w * (through ? exp(off * 24.0) : 0.5 * exp(-off * 30.0)) * shown);

                float3 rim = colour - plain;

                // The passage, over all of the picture: it begins as the picture the ball has of the tube (the ball's rim is at
                // the picture's edge by then), which opens out round the ship, and at the end it is the sky ahead with the
                // arrival in it, come up the tube and drawn out no longer.
                float cover = 0.0, veil = 0.0;   // (how much of the picture it has, and how much of what lies behind it hides)
                if (inTunnel > 0.001)
                {
                    float3 way = _Travel.xyz;
                    float c = dot(ray, way);
                    float3 aside = ray - way * c;
                    float s = length(aside);
                    aside = s > 1e-5 ? aside / s : normalize(cross(way, abs(way.y) < 0.9 ? float3(0, 1, 0) : float3(1, 0, 0)));
                    bool leaving = _Clear.w > 0.5;   // (this region is the one flown to: its sky is the one ahead)
                    bool ball = through && inTunnel < 0.999 && _Shown.x > 0.5;   // (still the ball's own picture, on its way)
                    float dark = 1.0 - _Clear.x;
                    // (the tube as it is seen: folded toward the way flown going in, as the ball has it. A ray whose half
                    // angle off the way has the tangent t shows what lies e^fold * t off it, the picture a very fast ship
                    // has of what is round it: it keeps every shape and has no edge anywhere)
                    float ki = exp(_Tube.y), di = (1.0 + c) + ki * ki * (1.0 - c);
                    float cI = ((1.0 + c) - ki * ki * (1.0 - c)) / di, sI = 2.0 * ki * s / di, fineI = px * 2.0 * ki / di, ring = px / max(s, 1e-3);
                    float size = StarWide;
                    // As the ship is taken the ball's picture of the tube goes over into this one, and it is one picture
                    // all the while: a ray's place in the tube moves from where the ball has it to where the passage
                    // has it (two pictures laid over each other showed every star twice for a moment).
                    if (ball)
                    {
                        sincos(lerp(min(end, PI), atan2(sI, cI), inTunnel), sI, cI);
                        fineI = lerp(span, fineI, inTunnel);
                        ring = lerp(fine, ring, inTunnel);
                        size = lerp(starry, StarWide, inTunnel);
                    }
                    float placed;
                    float3 passage = Tubed(way, aside, cI, sI, fineI, ring, leaving ? _Fold.w : 1.0 - _Fold.w, px, i.usual, dark, size, at, placed);
                    // (the ball's own picture is this one already, with what light its rim has left on it)
                    cover = ball ? 1.0 : inTunnel;
                    colour = ball ? passage + rim : lerp(colour, passage, cover);
                    veil = cover * (1.0 - placed);
                }

                Pixel o;
                o.colour = float4(min(colour, 24.0), 1.0);
                // the mouth's own depth, and the passage's; where this region only bends, and where the passage is the screen
                // behind it again, what was there
                float4 cs = mul(UNITY_MATRIX_VP, float4(eye + ray * max(at, 0.5), 1.0));
                bool own = veil > 0.5 || (through && cover < 0.5);
                o.depth = own ? cs.z / cs.w : raw;
                #if !UNITY_REVERSED_Z
                    if (own) o.depth = o.depth * 0.5 + 0.5;
                #endif
                return o;
            }
            ENDHLSL
        }
    }
}
