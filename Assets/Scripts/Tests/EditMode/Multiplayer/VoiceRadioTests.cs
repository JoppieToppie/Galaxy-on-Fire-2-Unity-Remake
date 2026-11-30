// VoiceRadioTests.cs
// The voice chat's comms sound (VoiceRadio, docs/notes/multiplayer-social.md "Voice chat"): silence stays silent, a
// voice keys the link and the release leaves a squelch tail, in person passes the voice through, a weak link is
// noisier than a clear one, and no gain is no sound.

using System;
using GoF2Remake.Multiplayer;
using NUnit.Framework;

namespace GoF2Remake.Tests
{
    public class VoiceRadioTests
    {
        const int Rate = 48000;

        static float[] Tone(float seconds, float amplitude, int channels = 2)
        {
            int frames = (int)(seconds * Rate);
            var data = new float[frames * channels];
            for (int f = 0; f < frames; f++)
            {
                float v = amplitude * (float)Math.Sin(2.0 * Math.PI * 1000.0 * f / Rate);
                for (int c = 0; c < channels; c++) data[f * channels + c] = v;
            }
            return data;
        }

        static float Energy(float[] data)
        {
            double sum = 0;
            foreach (var v in data) sum += v * v;
            return (float)(sum / data.Length);
        }

        [Test]
        public void SilenceStaysSilent()
        {
            var radio = new VoiceRadio();
            var data = new float[Rate];
            radio.Process(data, 2, Rate);
            Assert.AreEqual(0f, Energy(data));
            Assert.IsFalse(radio.Open);
            Assert.IsFalse(radio.Speaking);
        }

        [Test]
        public void VoiceKeysTheLinkAndTheReleaseSquelches()
        {
            var radio = new VoiceRadio();
            radio.Process(Tone(0.5f, 0.3f), 2, Rate);
            Assert.IsTrue(radio.Open);
            Assert.IsTrue(radio.Speaking);

            var after = new float[(int)(0.9f * Rate) * 2];   // past the 0.5 s hang: the link closes, the tail plays
            radio.Process(after, 2, Rate);
            Assert.IsFalse(radio.Open);
            Assert.IsFalse(radio.Speaking);
            Assert.Greater(Energy(after), 0f, "the squelch tail");

            var quiet = new float[Rate];
            radio.Process(quiet, 2, Rate);
            Assert.AreEqual(0f, Energy(quiet), "nothing once the tail is over");
        }

        [Test]
        public void InPersonPassesTheVoiceThrough()
        {
            var radio = new VoiceRadio { mode = (int)VoiceRadio.Mode.InPerson, gain = 0.5f };
            var input = Tone(0.2f, 0.3f);
            var data = (float[])input.Clone();
            radio.Process(data, 2, Rate);
            for (int i = 0; i < data.Length; i++) Assert.AreEqual(input[i] * 0.5f, data[i], 1e-6f);
        }

        [Test]
        public void AWeakLinkIsNoisierThanAClearOne()
        {
            float Distortion(float quality)
            {
                var radio = new VoiceRadio { quality = quality };
                var clean = Tone(1f, 0.2f);
                var data = (float[])clean.Clone();
                radio.Process(data, 2, Rate);
                // How far the result is from the band-limited tone: compare against the same link at full quality.
                var reference = new VoiceRadio { quality = 1f };
                var refData = (float[])clean.Clone();
                reference.Process(refData, 2, Rate);
                double diff = 0;
                for (int i = 0; i < data.Length; i++) diff += (data[i] - refData[i]) * (data[i] - refData[i]);
                return (float)diff;
            }
            Assert.Greater(Distortion(0.1f), Distortion(0.9f));
        }

        [Test]
        public void NoGainIsNoSound()
        {
            var radio = new VoiceRadio { gain = 0f, quality = 0.2f };
            var data = Tone(0.5f, 0.3f);
            radio.Process(data, 1, Rate);
            Assert.AreEqual(0f, Energy(data));
            Assert.IsTrue(radio.Open, "the link still keys: only the listener doesn't hear it");
        }
    }
}
