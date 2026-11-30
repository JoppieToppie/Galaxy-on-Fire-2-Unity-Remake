// NetVoiceSpeaker.cs
// Remake multiplayer voice chat (NetVoice): one other pilot's voice in one channel. Added to the GameObject Vivox makes
// for that participant's audio tap (VivoxParticipant.CreateVivoxParticipantTap), after the tap, so its
// OnAudioFilterRead gets the voice the tap just wrote and runs it through the comms link (VoiceRadio). The room's reverb
// after it is on only while both pilots are docked at the same station (VoiceRadio.Mode.InPerson).

using System.Runtime.CompilerServices;
using UnityEngine;

namespace GoF2Remake.Multiplayer
{
    [RequireComponent(typeof(AudioSource))]
    public class NetVoiceSpeaker : MonoBehaviour
    {
        public readonly VoiceRadio Radio = new VoiceRadio();
        public AudioSource Source { get; private set; }
        public AudioReverbFilter Room { get; private set; }
        int sampleRate;

        void Awake()
        {
            sampleRate = AudioSettings.outputSampleRate;
            Source = GetComponent<AudioSource>();
            Source.ignoreListenerPause = true;   // the pause menu doesn't stop the session
            Source.dopplerLevel = 0f;
            Source.rolloffMode = AudioRolloffMode.Linear;   // the range fade is VoiceRadio.gain's: the 3D part only pans
            Source.minDistance = 1e6f;
            Source.maxDistance = 1e6f + 1f;
            Source.spatialBlend = 0f;
        }

        /// <summary>Added after this component (Awake runs at AddComponent): the filters run in component order.</summary>
        public void AddRoom()
        {
            Room = gameObject.AddComponent<AudioReverbFilter>();
            Room.reverbPreset = AudioReverbPreset.Room;
            Room.enabled = false;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]   // the audio thread: kept out of the mod patch weaver
        void OnAudioFilterRead(float[] data, int channels) => Radio.Process(data, channels, sampleRate);
    }
}
