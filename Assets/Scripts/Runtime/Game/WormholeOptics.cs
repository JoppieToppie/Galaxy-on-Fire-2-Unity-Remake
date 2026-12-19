// WormholeOptics.cs
// Remake (the user's request, 2026-12-18; Options > Cosmetics "Wormhole", Settings.SeamlessWormhole): how light bends through the
// spherical wormhole (World.WormholeView draws it, Resources/GoF2PostFx/Wormhole.shader). The space is the wormhole of the film
// Interstellar (the user, 2026-12-18: that one's dark ball with light round its rim, not a window in a ring of swirls): the
// three-parameter "Dneg" metric of James, von Tunzelmann, Franklin and Thorne, "Visualizing Interstellar's Wormhole", Am. J. Phys.
// 83, 486 (2015), arXiv:1502.03809, eq. 5. A sphere of radius 1 (all lengths here are in mouth radii) whose radius along the way
// through, l, is
//     r(l) = 1                                                             |l| <= a  (the throat, a cylinder 2 a long)
//     r(l) = 1 + M (x atan x - ln(1 + x^2) / 2),  x = 2 (|l| - a) / (pi M)  outside it
// M, a mass of sorts, sets how wide the ring of bent space round the mouth is: the paper's lensing width W = 1.42953 M (eq. 7).
// The film's values are 2 a = 0.01 and W = 0.05: a throat too short to wind the other side up into rings, and a ring of bent
// space so narrow that the ball has a sharp edge. Seen from outside it is then what the paper shows: all of the other side's sky
// in the ball as in a mirrored one (its middle is what lies straight on, its rim what lies behind the far mouth), and this side's
// stars pushed aside round its edge.
// A ray keeps b = r sin(theta); it gets through when it heads in and b < 1, else it turns where r = b and comes back out. The
// space is the same all round, so a ray stays in one plane and all a picture needs is one number per angle: how far round the
// centre the ray has gone by the time it is far away ('end': the direction it leaves in, as a place on the sphere). That is one
// small table for where the camera is (Fill), read by the shader, with no marching on the GPU.
// The integral is phi = int b dl / (r sqrt(r^2 - b^2)), s = |l| - a outside the throat, with the root taken out where it comes
// near nothing (the edge of the mouth, where the light winds round):
//     through  c = sqrt(1 - b^2),  s = c / sqrt(k) sinh w   (next to the mouth r = 1 + k s^2 / 2, k = 4 / (pi^2 M))
//     turned   at s_t, where r = b (Newton's steps),  s = s_t cosh w
// both by Gauss's two-point rule, which asks for no value at the turning point itself.

using System.Runtime.CompilerServices;
using UnityEngine;

namespace GoF2Remake.Data
{
    public static class WormholeOptics
    {
        /// <summary>The table: the first half the rays that get through (the centre of the mouth .. its edge), the second those
        /// that come back (the edge .. straight away from it), both packed toward the edge by the cube (Angle).</summary>
        public const int Half = 128, Width = 2 * Half;
        /// <summary>The film's lensing width (mouth radii) and the metric's M for it.</summary>
        public const double LensingWidth = 0.05, Mass = LensingWidth / 1.42953;
        const double RootK = 3.40401729316678,   // sqrt(4 / (pi^2 Mass))
                     Far = 1e4,        // radii out: the rest of the bend is b / Far
                     Least = 1e-5,     // c at the very edge (an endless winding otherwise), and b - 1 = Least^2 beyond it
                     Node = 0.28867513459481287;   // Gauss's two points: 1 / (2 sqrt 3) either side of a panel's middle
        const int Panels = 16;
        const float Steepest = 60000f;   // (what a half float holds)

        /// <summary>How much wider than the mouth the sphere is 's' radii out of it: r - 1.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Swell(double s)
        {
            if (s <= 0.0) return 0.0;
            double x = 2.0 * s / (System.Math.PI * Mass);
            if (x < 0.05)
            {
                double x2 = x * x;   // (the two terms nearly cancel there)
                return Mass * x2 * (0.5 - x2 * (1.0 / 12.0 - x2 * (1.0 / 30.0 - x2 / 56.0)));
            }
            return Mass * (x * System.Math.Atan(x) - 0.5 * System.Math.Log(1.0 + x * x));
        }

        /// <summary>dr / dl there: 0 at the mouth, 1 far out (flat space).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Slope(double s) => s <= 0.0 ? 0.0 : 2.0 / System.Math.PI * System.Math.Atan(2.0 * s / (System.Math.PI * Mass));

        /// <summary>The sphere's radius at 'l' (in mouth radii, the throat 2 'a' long).</summary>
        public static float Radius(float l, float a) => 1f + (float)Swell(Mathf.Abs(l) - a);

        /// <summary>How wide the mouth looks from 'l': the angle (radians) from its centre to its edge; a right angle in the throat.</summary>
        public static float MouthAngle(float l, float a) => Mathf.Asin(Mathf.Clamp01(1f / Radius(l, a)));

        /// <summary>The angle from the mouth's centre (radians) table entry 'i' stands for.</summary>
        public static double Angle(int i, double mouth)
        {
            bool through = i < Half;
            double s = (through ? i : i - Half) / (double)(Half - 1);
            if (through) { double d = 1.0 - s; return mouth * (1.0 - System.Math.Max(d * d * d, 2e-7)); }
            return mouth + (System.Math.PI - mouth) * System.Math.Max(s * s * s, 2e-7);
        }

        /// <summary>A ray seen from 'l' (>= 0, this side) at 'theta' (radians) from the centre of the mouth: how far round the centre
        /// it has gone when it is far away ('end': in flat space pi - theta). True: it got through to the other side.</summary>
        public static bool Trace(double l, double a, double theta, out double end)
        {
            double s = System.Math.Max(0.0, l - a), r = 1.0 + Swell(s);
            double b = r * System.Math.Sin(theta);
            bool inward = System.Math.Cos(theta) > 0.0;
            if (b < 1.0)
            {
                double c = System.Math.Max(Least, System.Math.Sqrt(1.0 - b * b));
                double outside = Through(b, c, s), all = Through(b, c, Far) + b / Far;
                if (inward)
                {
                    end = outside + b / c * (l > a ? 2.0 * a : l + a) + all;   // (in the throat: the way left to its far end)
                    return true;
                }
                end = (l > a ? 0.0 : b / c * (a - l)) + all - outside;
                return false;
            }
            b = System.Math.Max(b, 1.0 + Least * Least);
            double turn = Turning(b);
            double near = Turned(b, turn, s), rest = Turned(b, turn, Far) + b / Far;
            end = inward ? near + rest : rest - near;
            return false;
        }

        static double Asinh(double v) => System.Math.Log(v + System.Math.Sqrt(v * v + 1.0));

        /// <summary>A ray on its way through, from the mouth to 'to' radii out of it.</summary>
        static double Through(double b, double c, double to)
        {
            if (b <= 0.0 || to <= 0.0) return 0.0;
            double q = c / RootK, h = Asinh(to / q) / Panels;
            double up = System.Math.Exp(h), e0 = System.Math.Exp(h * (0.5 - Node)), e1 = System.Math.Exp(h * (0.5 + Node)), sum = 0.0;
            for (int i = 0; i < Panels; i++)
            {
                sum += ThroughAt(b, c, q, e0) + ThroughAt(b, c, q, e1);
                e0 *= up;   // (e^w stepped by a product: no Sinh a point)
                e1 *= up;
            }
            return sum * h * 0.5;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static double ThroughAt(double b, double c, double q, double e)
        {
            double sinh = 0.5 * (e - 1.0 / e), cosh = 0.5 * (e + 1.0 / e);
            double swell = Swell(q * sinh), r = 1.0 + swell;
            return b * q * cosh / (r * System.Math.Sqrt(c * c + swell * (r + 1.0)));   // (r^2 - b^2 without the loss)
        }

        /// <summary>Where a ray that doesn't get through is nearest (radii out of the mouth): r = b.</summary>
        static double Turning(double b)
        {
            double over = b - 1.0, s = System.Math.Sqrt(2.0 * over) / RootK + over;   // (right of it: the sphere swells slower than either)
            for (int i = 0; i < 40; i++)
            {
                double next = s - (Swell(s) - over) / Slope(s);
                if (System.Math.Abs(next - s) < 1e-15 * System.Math.Max(1.0, s)) return next;
                s = next;
            }
            return s;
        }

        /// <summary>A ray that turns at 'turn', from there to 'to' radii out of the mouth.</summary>
        static double Turned(double b, double turn, double to)
        {
            if (to <= turn) return 0.0;
            double ratio = to / turn, h = System.Math.Log(ratio + System.Math.Sqrt(ratio * ratio - 1.0)) / Panels, least = Swell(turn);
            double up = System.Math.Exp(h), e0 = System.Math.Exp(h * (0.5 - Node)), e1 = System.Math.Exp(h * (0.5 + Node)), sum = 0.0;
            for (int i = 0; i < Panels; i++)
            {
                sum += TurnedAt(b, turn, least, e0) + TurnedAt(b, turn, least, e1);
                e0 *= up;
                e1 *= up;
            }
            return sum * h * 0.5;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static double TurnedAt(double b, double turn, double least, double e)
        {
            double sinh = 0.5 * (e - 1.0 / e), cosh = 0.5 * (e + 1.0 / e);
            double swell = Swell(turn * cosh), r = 1.0 + swell;
            return b * turn * sinh / (r * System.Math.Sqrt(System.Math.Max((swell - least) * (r + b), 1e-300)));
        }

        /// <summary>The table for a camera at 'l' with a throat of half-length 'a', as half floats (two a texel: an RGHalf texture
        /// Width wide): 'end' of each entry, and how fast it changes with the angle there (how much of the sky a pixel takes in:
        /// next to the mouth's edge a whole turn and more).</summary>
        public static void Fill(float l, float a, ushort[] table, double[] ends)
        {
            double mouth = MouthAngle(l, a);
            for (int i = 0; i < Width; i++) Trace(l, a, Angle(i, mouth), out ends[i]);
            for (int i = 0; i < Width; i++)
            {
                int first = i < Half ? 0 : Half, last = first + Half - 1;
                int lo = System.Math.Max(first, i - 1), hi = System.Math.Min(last, i + 1);
                double steep = System.Math.Abs((ends[hi] - ends[lo]) / (Angle(hi, mouth) - Angle(lo, mouth)));
                table[2 * i] = Mathf.FloatToHalf((float)System.Math.Min(ends[i], Steepest));
                table[2 * i + 1] = Mathf.FloatToHalf(steep < Steepest ? (float)steep : Steepest);   // (not a number: the steepest)
            }
        }
    }
}
