// VoiceRadio.cs
// Remake multiplayer voice chat (NetVoice, docs/notes/multiplayer-social.md "Voice chat"): what another pilot's voice
// goes through before the listener hears it, as plain DSP on the audio thread (NetVoiceSpeaker.OnAudioFilterRead), so it
// sounds like the ship's comms and not like a call app. Three ways a voice reaches you:
//   InPerson  both docked at the same station: the voice as it is (NetVoiceSpeaker adds the room's reverb)
//   Comms     ship to ship in one orbit, or between a docked pilot and one outside through the station's relay: a
//             band-limited comms link whose signal (quality, 1 clear .. 0 at the edge of range, lower with EMP or a
//             wrecked hull) sets the static, the band, the distortion, the digital crunch and the drop-outs; a click
//             and a burst of static when the speaker keys the mic, a squelch tail when they let go
//   Radio     the squad channel: the narrower, harder-driven long-range band with the same squelch and more static
// The main thread sets mode / quality / gain (volatile), reads 'Open' and 'Speaking'; nothing allocates.

using System;
using System.Runtime.CompilerServices;

namespace GoF2Remake.Multiplayer
{
    public sealed class VoiceRadio
    {
        public enum Mode { InPerson = 0, Comms = 1, Radio = 2 }

        public volatile int mode = (int)Mode.Comms;
        /// <summary>Signal 0..1: 1 a clear link, 0 barely holding.</summary>
        public volatile float quality = 1f;
        /// <summary>The listener's voice volume times the range fade (0 = out of range or muted).</summary>
        public volatile float gain = 1f;

        /// <summary>The link carries something (the speaker keyed the mic), held a moment past the last sound.</summary>
        public bool Open => open;
        /// <summary>The voice is above speech level right now (the talking label).</summary>
        public bool Speaking => speaking;

        // The gate: anything above OpenLevel keys the link (the tap gives silence when nothing arrives), HangSeconds after
        // the last sound it closes with the squelch tail.
        const float OpenLevel = 0.0005f, SpeechLevel = 0.012f, HangSeconds = 0.5f;
        const float ClickSeconds = 0.07f, TailSeconds = 0.18f;

        volatile bool open, speaking;
        float env;
        int hangLeft, clickLeft, tailLeft, clickLength = 1, tailLength = 1;
        Biquad hp1, hp2, lp1, lp2;
        int holdCount;
        float held, hiss, crackle, dropGain = 1f;
        int dropLeft;
        uint rng = 0x9E3779B9u;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]   // audio thread: kept out of the mod patch weaver
        public void Process(float[] data, int channels, int sampleRate)
        {
            if (data == null || channels <= 0 || sampleRate <= 0) return;
            int frames = data.Length / channels;
            var m = (Mode)mode;
            float q = Clamp01(quality), g = Math.Max(0f, gain);
            float atk = 1f - (float)Math.Exp(-1.0 / (0.004 * sampleRate)), rel = 1f - (float)Math.Exp(-1.0 / (0.03 * sampleRate));
            int hang = (int)(HangSeconds * sampleRate);
            clickLength = Math.Max(1, (int)(ClickSeconds * sampleRate));
            tailLength = Math.Max(1, (int)(TailSeconds * sampleRate));

            // The band and the damage the link does, from the signal.
            float lowHz, highHz, drive, noise;
            if (m == Mode.Radio) { lowHz = 450f; highHz = Lerp(2000f, 3000f, q); drive = Lerp(5f, 3f, q); noise = Lerp(0.07f, 0.014f, q); }
            else { lowHz = 280f; highHz = Lerp(2300f, 4200f, q); drive = Lerp(4.5f, 1.6f, q); noise = Lerp(0.06f, 0.004f, q); }
            if (m != Mode.InPerson)
            {
                hp1.HighPass(lowHz, sampleRate); hp2.HighPass(lowHz, sampleRate);
                lp1.LowPass(highHz, sampleRate); lp2.LowPass(highHz, sampleRate);
            }
            int hold = 1 + (int)(Math.Max(0f, 0.5f - q) * 14f);              // sample-and-hold: the weak link's crunch
            float dropPerSample = Math.Max(0f, 0.5f - q) * 8f / sampleRate;  // drop-outs a second, weak links only
            float crackleChance = (1f - q) * (1f - q) * 0.002f;

            for (int f = 0; f < frames; f++)
            {
                int i = f * channels;
                float x = 0f;
                for (int c = 0; c < channels; c++) x += data[i + c];
                x /= channels;

                float a = Math.Abs(x);
                env += (a > env ? atk : rel) * (a - env);
                if (env > OpenLevel)
                {
                    hangLeft = hang;
                    if (!open) { open = true; clickLeft = clickLength; tailLeft = 0; }
                }
                else if (open && --hangLeft <= 0) { open = false; tailLeft = tailLength; }

                float y = x;
                if (m != Mode.InPerson)
                {
                    y = lp2.Run(lp1.Run(hp2.Run(hp1.Run(y))));
                    y = (float)Math.Tanh(y * drive) / drive * 1.6f;
                    if (holdCount++ % hold == 0) held = y;
                    y = held;

                    if (dropLeft > 0) dropLeft--;
                    else if (open && Rand() < dropPerSample) dropLeft = (int)(sampleRate * (0.03f + 0.09f * Rand()));
                    dropGain += ((dropLeft > 0 ? 0f : 1f) - dropGain) * 0.01f;
                    y *= dropGain;

                    float white = Rand() * 2f - 1f;
                    float n = 0f;
                    if (open || tailLeft > 0 || clickLeft > 0)
                    {
                        hiss += (white - hiss) * 0.35f;
                        if (open) n += hiss * (noise + (1f - dropGain) * noise * 3f);
                        if (Rand() < crackleChance) crackle = (Rand() * 2f - 1f) * 0.3f * (1f - q);
                        n += crackle;
                        crackle *= 0.9f;
                    }
                    if (clickLeft > 0)
                    {
                        float t = 1f - (float)clickLeft / clickLength;
                        n += (t < 0.06f ? (1f - t / 0.06f) * 0.3f : 0f) + hiss * 0.1f * (1f - t);
                        clickLeft--;
                    }
                    else if (tailLeft > 0)
                    {
                        float t = 1f - (float)tailLeft / tailLength;
                        n += hiss * 0.22f * (1f - t) * (1f - t);
                        tailLeft--;
                    }
                    y += n * (m == Mode.Radio ? 1.2f : 1f);
                }
                y *= g;
                for (int c = 0; c < channels; c++) data[i + c] = y;
            }
            speaking = env > SpeechLevel;   // the level the block ends on
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        float Rand()
        {
            rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
            return (rng & 0xFFFFFF) / 16777216f;
        }

        static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
        static float Lerp(float a, float b, float t) => a + (b - a) * t;

        /// <summary>A second-order section (RBJ cookbook, Q 0.707).</summary>
        struct Biquad
        {
            float b0, b1, b2, a1, a2, z1, z2;

            public void LowPass(float hz, int rate) => Set(hz, rate, false);
            public void HighPass(float hz, int rate) => Set(hz, rate, true);

            void Set(float hz, int rate, bool high)
            {
                double w = 2.0 * Math.PI * Math.Min(hz, rate * 0.45) / rate, cos = Math.Cos(w), alpha = Math.Sin(w) / (2.0 * 0.7071);
                double a0 = 1.0 + alpha;
                double k = high ? (1.0 + cos) / 2.0 : (1.0 - cos) / 2.0;
                b0 = (float)(k / a0);
                b1 = (float)((high ? -(1.0 + cos) : 1.0 - cos) / a0);
                b2 = b0;
                a1 = (float)(-2.0 * cos / a0);
                a2 = (float)((1.0 - alpha) / a0);
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public float Run(float x)
            {
                float y = b0 * x + z1;
                z1 = b1 * x - a1 * y + z2;
                z2 = b2 * x - a2 * y;
                return y;
            }
        }
    }
}
