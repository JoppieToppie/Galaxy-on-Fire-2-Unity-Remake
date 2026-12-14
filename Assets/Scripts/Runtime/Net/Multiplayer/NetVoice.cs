// NetVoice.cs
// Remake multiplayer voice chat (the user's request 2026-11-30: proximity voice with radio effects, free, and none of it
// through Unity Relay; docs/notes/multiplayer-social.md "Voice chat"). The voices go through Unity's Vivox service
// (com.unity.services.vivox, its own voice servers; free up to its concurrent-user cap), signed in with the same
// anonymous Unity Authentication player the online sessions use (NetGame.SignInForOnline): no token server. A dedicated
// server never joins; a session without internet has no voice.
// Channels, named from the session's own random key (NetState.VoiceKey), so only its players find them:
//   gof2-<key>-s<station>  everyone at one station, in its orbit or docked there
//   gof2-<key>-q<squad>    the squad (a co-op campaign's whole crew is one squad, NetCoop.KeepCrewSquad)
// Vivox's own mix is silenced: every other pilot's voice comes out of a participant audio tap (an AudioSource in the
// game's own audio), run through NetVoiceSpeaker / VoiceRadio, which decide how it sounds from where both pilots are:
//   both docked at one station          in person: clear, with the room's reverb
//   both in its orbit                   ship to ship comms from their ship's direction, clear up to ClearUnits, then
//                                       weaker (static, a narrower band, crunch, drop-outs) out to RangeUnits, gone past it
//   one docked, one in the orbit        through the station's relay: a fair comms link
//   the squad channel                   the long-range radio: clearer in one orbit, worse in another system;
//                                       in person when both are docked in the same hangar
// and worse again with interference: one's own ship under EMP, either hull badly hit, the speaker cloaked.
// Talking (Settings.VoiceMode): push to talk held or toggled (GameControls.VoiceTalk / VoiceSquad, P / O; the chat's mic
// buttons on a touch screen, TouchHeld) or an open mic (the voice service's voice detection; the squad key still
// talks to the squad). The microphone stays muted otherwise. A key-up click and a release squelch play locally
// (Settings.VoiceKeySounds). Talkers lists who is heard now (and oneself) for the chat's talking names.
// The Vivox player's display name is "p<client id>": the session's NetPlayer of each voice.

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.World;
using Unity.Services.Vivox;
using UnityEngine;

namespace GoF2Remake.Multiplayer
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class NetVoice : MonoBehaviour
    {
        public enum Talk { None, Nearby, Squad }

        /// <summary>Game units: a clear link up to here, weaker beyond, nothing past RangeUnits (radar-like distances).</summary>
        public const float ClearUnits = 12000f, RangeUnits = 60000f;
        const float ReconcileSeconds = 1f, TalkerSeconds = 3f;
        const string DefaultDevice = "Default System Device", NoDevice = "No Device";   // Vivox's virtual input devices

        public sealed class Talker
        {
            public ulong client;
            public string name;
            public bool squad, self;
            public float lastHeard;   // Time.unscaledTime
        }

        /// <summary>Who was heard lately (oneself too), newest last: the chat's talking names fade from lastHeard.</summary>
        public static readonly List<Talker> Talkers = new List<Talker>();
        /// <summary>What one's own microphone sends to now.</summary>
        public static Talk Transmitting { get; private set; }
        /// <summary>Set by the chat's touch mic buttons while one is held.</summary>
        public static Talk TouchHeld;
        /// <summary>Signed in to the voice service in this session.</summary>
        public static bool Ready => instance != null && instance.loggedIn;
        /// <summary>The squad channel is joined (the squad mic button shows).</summary>
        public static bool SquadReady => instance != null && instance.squadChannel != null && instance.ready.Contains(instance.squadChannel);
        /// <summary>The microphones the voice service sees (Options > Sound), names; empty before the first sign-in.</summary>
        public static readonly List<string> Microphones = new List<string>();

        static NetVoice instance;
        static readonly HashSet<ulong> muted = new HashSet<ulong>();

        sealed class Speaker
        {
            public VivoxParticipant participant;
            public NetVoiceSpeaker fx;
            public ulong client;
            public bool squad;
        }

        readonly Dictionary<VivoxParticipant, Speaker> speakers = new Dictionary<VivoxParticipant, Speaker>();
        readonly List<VivoxParticipant> selves = new List<VivoxParticipant>();
        readonly HashSet<string> joined = new HashSet<string>(), ready = new HashSet<string>();
        readonly List<string> scratch = new List<string>();
        string key, stationChannel, squadChannel, appliedTx, wantedTx, appliedMic;
        bool started, loggedIn, subscribed, txBusy, wasNear, wasSquad, settingsDirty = true;
        Talk toggled, shownTx;
        float nextReconcile, retryAt;
        int failures;
        int appliedMicLevel = int.MinValue, appliedSensitivity = -1;
        AudioSource keySource;
        AudioClip keyUp, keyDown;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            instance = null;
            Talkers.Clear();
            Transmitting = Talk.None;
            TouchHeld = Talk.None;
            muted.Clear();
            Microphones.Clear();
        }

        /// <summary>Muted for oneself (pilot card): their voice isn't heard for the rest of the session.</summary>
        public static bool IsMuted(ulong client) => muted.Contains(client);

        public static void SetMuted(ulong client, bool on)
        {
            if (on) muted.Add(client); else muted.Remove(client);
            if (instance == null) return;
            foreach (var s in instance.speakers.Values)
                if (s.client == client)
                    try { if (on) s.participant.MutePlayerLocally(); else s.participant.UnmutePlayerLocally(); } catch (Exception) { }
        }

        void Awake()
        {
            instance = this;
            muted.Clear();
            Talkers.Clear();
            keySource = gameObject.AddComponent<AudioSource>();
            keySource.playOnAwake = false;
            keySource.ignoreListenerPause = true;
            keySource.spatialBlend = 0f;
            keyUp = KeyClip("VoiceKeyUp", true);
            keyDown = KeyClip("VoiceKeyDown", false);
            Settings.Changed += OnSettingsChanged;
        }

        void OnSettingsChanged() => settingsDirty = true;

        void OnDestroy()
        {
            Settings.Changed -= OnSettingsChanged;
            if (instance == this) instance = null;
            Transmitting = Talk.None;
            Talkers.Clear();
            _ = Stop();
        }

        void Update()
        {
            if (DedicatedServer.Enabled || Application.isBatchMode) { enabled = false; return; }
            var me = NetPlayer.Local;
            if (!Settings.VoiceChat)
            {
                if (started) { _ = Stop(); }
                return;
            }
            if (!started)
            {
                key = NetState.VoiceKey;
                if (me == null || string.IsNullOrEmpty(key) || Time.unscaledTime < retryAt) return;
                started = true;
                _ = Begin(me.OwnerClientId);
                return;
            }
            if (!loggedIn) return;
            if (VivoxService.Instance == null || !VivoxService.Instance.IsLoggedIn)
            {
                retryAt = Time.unscaledTime + 5f;
                _ = Stop();
                return;
            }
            if (Time.unscaledTime >= nextReconcile) { nextReconcile = Time.unscaledTime + ReconcileSeconds; Reconcile(me); }
            if (settingsDirty) ApplySettings();
            UpdateTalking();
            UpdateSpeakers(me);
            UpdateTalkers();
        }

        // ---- signing in and out

        async Task Begin(ulong client)
        {
            try
            {
                await NetGame.SignInForOnline();
                var vivox = VivoxService.Instance;
                if (vivox.InitializationState == VivoxInitializationState.Uninitialized)
                    await vivox.InitializeAsync(new VivoxConfigurationOptions { DisableAudioDucking = true, EnableDtx = true });
                while (vivox.InitializationState == VivoxInitializationState.Initializing) await Task.Yield();
                if (this == null || !started) return;
                Subscribe();
                if (vivox.IsLoggedIn) await vivox.LogoutAsync();   // a previous session's
                await vivox.LoginAsync(new LoginOptions { DisplayName = "p" + client, ParticipantUpdateFrequency = ParticipantPropertyUpdateFrequency.StateChange });
                if (this == null || !started) { await vivox.LogoutAsync(); return; }
                vivox.MuteInputDevice();
                appliedTx = null;
                loggedIn = true;
                failures = 0;
                settingsDirty = true;
                nextReconcile = 0f;
            }
            catch (Exception e)
            {
                // Tried again by Update after 5, 10, 20, 40, then every 60 s; logged on the first failure only.
                if (failures == 0) Debug.LogWarning("NetVoice: voice chat unavailable, retrying (" + e.Message + ")");
                retryAt = Time.unscaledTime + Mathf.Min(60f, 5f * (1 << Mathf.Min(failures, 4)));
                failures++;
                started = false;
            }
        }

        async Task Stop()
        {
            bool was = loggedIn;
            started = loggedIn = false;
            Transmitting = Talk.None;
            foreach (var s in speakers.Values) DropTap(s);
            speakers.Clear();
            selves.Clear();
            joined.Clear();
            ready.Clear();
            stationChannel = squadChannel = wantedTx = appliedTx = null;
            Unsubscribe();
            if (!was) return;
            try
            {
                var vivox = VivoxService.Instance;
                if (vivox == null || !vivox.IsLoggedIn) return;
                vivox.MuteInputDevice();
                await vivox.LeaveAllChannelsAsync();
                await vivox.LogoutAsync();
            }
            catch (Exception) { }   // quitting, or the service gone with the connection
        }

        void Subscribe()
        {
            if (subscribed) return;
            subscribed = true;
            var vivox = VivoxService.Instance;
            vivox.ChannelJoined += OnChannelJoined;
            vivox.ChannelLeft += OnChannelLeft;
            vivox.ParticipantAddedToChannel += OnParticipantAdded;
            vivox.ParticipantRemovedFromChannel += OnParticipantRemoved;
            vivox.AvailableInputDevicesChanged += OnDevicesPlugged;
        }

        void Unsubscribe()
        {
            if (!subscribed) return;
            subscribed = false;
            var vivox = VivoxService.Instance;
            if (vivox == null) return;
            vivox.ChannelJoined -= OnChannelJoined;
            vivox.ChannelLeft -= OnChannelLeft;
            vivox.ParticipantAddedToChannel -= OnParticipantAdded;
            vivox.ParticipantRemovedFromChannel -= OnParticipantRemoved;
            vivox.AvailableInputDevicesChanged -= OnDevicesPlugged;
        }

        // ---- channels

        string StationChannel(int station) => $"gof2-{key}-s{station}";
        string SquadChannel(int squad) => $"gof2-{key}-q{squad}";

        /// <summary>Joins this station's and this squad's channels, leaves the others (a jump, a docking elsewhere, a new squad).</summary>
        void Reconcile(NetPlayer me)
        {
            stationChannel = me != null && (me.InSpace || me.InHangar) && me.Station >= 0 ? StationChannel(me.Station) : null;
            squadChannel = me != null && me.SquadId != 0 ? SquadChannel(me.SquadId) : null;
            scratch.Clear();
            foreach (var c in joined) if (c != stationChannel && c != squadChannel) scratch.Add(c);
            foreach (var c in scratch) _ = Leave(c);
            if (stationChannel != null && !joined.Contains(stationChannel)) _ = Join(stationChannel);
            if (squadChannel != null && !joined.Contains(squadChannel)) _ = Join(squadChannel);
        }

        async Task Join(string channel)
        {
            joined.Add(channel);
            try { await VivoxService.Instance.JoinGroupChannelAsync(channel, ChatCapability.AudioOnly); }
            catch (Exception e) { joined.Remove(channel); Debug.LogWarning($"NetVoice: couldn't join {channel} ({e.Message})"); }
        }

        async Task Leave(string channel)
        {
            joined.Remove(channel);
            ready.Remove(channel);
            DropChannel(channel);
            if (appliedTx == channel) appliedTx = null;
            try { await VivoxService.Instance.LeaveChannelAsync(channel); } catch (Exception) { }
        }

        void OnChannelJoined(string channel)
        {
            if (!joined.Contains(channel)) { _ = Leave(channel); return; }   // left again before the join completed
            ready.Add(channel);
        }

        void OnChannelLeft(string channel)
        {
            ready.Remove(channel);
            DropChannel(channel);
            if (appliedTx == channel) appliedTx = null;
        }

        void DropChannel(string channel)
        {
            var gone = new List<VivoxParticipant>();
            foreach (var kv in speakers) if (ChannelOf(kv.Key) == channel) gone.Add(kv.Key);
            foreach (var p in gone) { DropTap(speakers[p]); speakers.Remove(p); }
            selves.RemoveAll(p => ChannelOf(p) == channel);
        }

        static string ChannelOf(VivoxParticipant p)
        {
            try { return p.ChannelName; } catch (Exception) { return null; }   // its channel session already gone
        }

        void OnParticipantAdded(VivoxParticipant p)
        {
            if (p.IsSelf) { selves.Add(p); return; }
            if (speakers.ContainsKey(p) || !ulong.TryParse(p.DisplayName?.TrimStart('p'), out ulong client)) return;
            // At once: a participant without a tap would be heard raw through Vivox's own mix.
            var go = p.CreateVivoxParticipantTap("Voice " + p.DisplayName, true);
            if (go == null) return;
            DontDestroyOnLoad(go);
            var fx = go.AddComponent<NetVoiceSpeaker>();
            fx.AddRoom();
            fx.Radio.gain = 0f;   // UpdateSpeakers sets it this frame
            speakers[p] = new Speaker { participant = p, fx = fx, client = client, squad = p.ChannelName == squadChannel };
            if (muted.Contains(client)) try { p.MutePlayerLocally(); } catch (Exception) { }
        }

        void OnParticipantRemoved(VivoxParticipant p)
        {
            if (p.IsSelf) { selves.Remove(p); return; }
            if (!speakers.TryGetValue(p, out var s)) return;
            DropTap(s);
            speakers.Remove(p);
        }

        static void DropTap(Speaker s)
        {
            try { s.participant.DestroyVivoxParticipantTap(); } catch (Exception) { }
            s.fx = null;
        }

        // ---- talking

        void UpdateTalking()
        {
            bool typing = NetChat.Typing;
            bool near = !typing && (GameControls.HeldNow(GameControls.VoiceTalk) || TouchHeld == Talk.Nearby);
            bool squad = !typing && (GameControls.HeldNow(GameControls.VoiceSquad) || TouchHeld == Talk.Squad);
            int mode = Settings.VoiceMode;
            Talk want;
            if (mode == Settings.VoiceToggle)
            {
                if (near && !wasNear) toggled = toggled == Talk.Nearby ? Talk.None : Talk.Nearby;
                if (squad && !wasSquad) toggled = toggled == Talk.Squad ? Talk.None : Talk.Squad;
                want = toggled;
            }
            else want = squad ? Talk.Squad : near ? Talk.Nearby : mode == Settings.VoiceOpenMic ? Talk.Nearby : Talk.None;
            wasNear = near;
            wasSquad = squad;

            string channel = want == Talk.Squad ? squadChannel : want == Talk.Nearby ? stationChannel : null;
            if (channel != null && !ready.Contains(channel)) channel = null;
            if (channel == null && mode == Settings.VoiceToggle) toggled = Talk.None;   // the squad or the station left
            Transmitting = channel == null ? Talk.None : want;
#if UNITY_ANDROID && !UNITY_EDITOR
            if (Transmitting != Talk.None && !UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Microphone))
            {
                UnityEngine.Android.Permission.RequestUserPermission(UnityEngine.Android.Permission.Microphone);
                Transmitting = Talk.None;
                channel = null;
            }
#endif
            // The key's click and the release squelch: push to talk only (an open mic is always "keyed").
            bool openIdle = mode == Settings.VoiceOpenMic && !near && !squad;
            if (Transmitting != shownTx)
            {
                bool keyed = Transmitting != Talk.None && !openIdle, wasKeyed = shownTx != Talk.None && !keySilent;
                if (Settings.VoiceKeySounds && keyed != wasKeyed) keySource.PlayOneShot(keyed ? keyUp : keyDown, 0.5f * Settings.VoiceChatVolume);
                shownTx = Transmitting;
                keySilent = openIdle;
            }
            if (Transmitting != Talk.None && (!openIdle || SelfSpeaking())) Heard(NetPlayer.Local, Transmitting == Talk.Squad, true);
            if (channel != wantedTx)
            {
                wantedTx = channel;
                if (channel == null || txBusy)
                {
                    try { VivoxService.Instance.MuteInputDevice(); } catch (Exception) { }
                    appliedTx = null;
                }
            }
            if (channel != appliedTx && !txBusy) _ = ApplyTx(channel);
        }

        bool keySilent;

        bool SelfSpeaking()
        {
            foreach (var p in selves) if (p.ChannelName == stationChannel && p.SpeechDetected) return true;
            return false;
        }

        async Task ApplyTx(string channel)
        {
            txBusy = true;
            try
            {
                var vivox = VivoxService.Instance;
                if (channel == null) vivox.MuteInputDevice();
                else
                {
                    await vivox.SetChannelTransmissionModeAsync(TransmissionMode.Single, channel);
                    if (!loggedIn || wantedTx != channel || !ready.Contains(channel))
                    {
                        vivox.MuteInputDevice();
                        appliedTx = null;
                        return;
                    }
                    vivox.UnmuteInputDevice();
                }
                appliedTx = channel;
            }
            catch (Exception e)
            {
                Debug.LogWarning("NetVoice: " + e.Message);
                try { VivoxService.Instance.MuteInputDevice(); } catch (Exception) { }
                appliedTx = null;
            }
            finally { txBusy = false; }
        }

        // ---- how each voice sounds

        void UpdateSpeakers(NetPlayer me)
        {
            int fxMode = Settings.VoiceEffects;
            float volume = Settings.VoiceChatVolume;
            foreach (var s in speakers.Values)
            {
                if (s.fx == null) continue;
                var p = NetSquad.Find(s.client);
                var radio = s.fx.Radio;
                var mode = VoiceRadio.Mode.Comms;
                float quality = 1f, gain = volume;
                bool located = false;
                if (p == null || me == null || muted.Contains(s.client)) gain = 0f;
                else if (s.squad && me.InHangar && p.InHangar && me.Station == p.Station) mode = VoiceRadio.Mode.InPerson;   // side by side in the hangar
                else if (s.squad)
                {
                    mode = VoiceRadio.Mode.Radio;
                    int a = SystemOf(me.Station), b = SystemOf(p.Station);
                    quality = me.Station == p.Station && me.Station >= 0 ? 0.95f : a >= 0 && a == b ? 0.8f : 0.6f;
                }
                else if (me.InHangar && p.InHangar) mode = VoiceRadio.Mode.InPerson;
                else if (me.InSpace && p.InSpace)
                {
                    float d = Vector3.Distance(OrbitScale.ToGame(me.Position), OrbitScale.ToGame(p.Position));
                    quality = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(ClearUnits, RangeUnits, d));
                    gain *= 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(RangeUnits * 0.85f, RangeUnits, d));
                    located = true;
                    s.fx.transform.position = p.Position;
                }
                else quality = 0.75f;   // the station's relay between the hangar and the orbit
                if (mode != VoiceRadio.Mode.InPerson) quality *= Interference(me, true) * Interference(p, false);
                if (fxMode == Settings.VoiceFxOff) { mode = VoiceRadio.Mode.InPerson; located = false; }
                else if (fxMode == Settings.VoiceFxLight && mode != VoiceRadio.Mode.InPerson) quality = 1f;
                radio.mode = (int)mode;
                radio.quality = quality;
                radio.gain = gain;
                s.fx.Source.spatialBlend = located ? 0.55f : 0f;   // the voice from their ship's side, still the cockpit's speaker
                if (s.fx.Room != null) s.fx.Room.enabled = mode == VoiceRadio.Mode.InPerson && me != null && me.InHangar && fxMode != Settings.VoiceFxOff;
                if (radio.Speaking && gain > 0.01f) Heard(p, s.squad, false);
            }
        }

        /// <summary>1 = a clean link; less with one's own ship under EMP, a badly hit hull (either side), a cloaked speaker.</summary>
        static float Interference(NetPlayer p, bool own)
        {
            if (p == null || !p.InSpace) return 1f;
            float f = Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(p.Hull / 0.3f));
            if (own && p.LocalTarget != null && p.LocalTarget.hitpoints != null && p.LocalTarget.hitpoints.empDisabled) f *= 0.25f;
            if (!own) f *= Mathf.Lerp(1f, 0.6f, Mathf.Clamp01(p.CloakPercent / 100f));
            return f;
        }

        static int SystemOf(int station)
        {
            if (station < 0) return -1;
            var st = Database.Shared.Stations.Find(x => x.index == station);
            return st != null ? st.system : -1;
        }

        // ---- who is talking

        static void Heard(NetPlayer p, bool squad, bool self)
        {
            if (p == null) return;
            float now = Time.unscaledTime;
            foreach (var t in Talkers)
                if (t.client == p.OwnerClientId && t.squad == squad) { t.lastHeard = now; t.name = p.DisplayName; return; }
            Talkers.Add(new Talker { client = p.OwnerClientId, name = p.DisplayName, squad = squad, self = self, lastHeard = now });
        }

        static void UpdateTalkers()
        {
            float now = Time.unscaledTime;
            Talkers.RemoveAll(t => now - t.lastHeard > TalkerSeconds);
        }

        // ---- settings and devices

        void ApplySettings()
        {
            settingsDirty = false;
            var vivox = VivoxService.Instance;
            try
            {
                int level = Mathf.RoundToInt((Settings.VoiceMicVolume - 0.5f) * 100f);
                if (level != appliedMicLevel) { vivox.SetInputDeviceVolume(level); appliedMicLevel = level; }
                int sensitivity = Mathf.RoundToInt(Settings.VoiceSensitivity * 100f);
                if (sensitivity != appliedSensitivity) { appliedSensitivity = sensitivity; _ = vivox.SetVoiceActivityDetectionPropertiesAsync(sensitivity: sensitivity); }
                OnDevicesChanged();
                string mic = Settings.VoiceMic;
                if (mic != appliedMic)
                {
                    appliedMic = mic;
                    // "" (or a device that's gone): Vivox's own "Default System Device", which follows the system's choice.
                    string want = string.IsNullOrEmpty(mic) || !Microphones.Contains(mic) ? DefaultDevice : mic;
                    foreach (var d in vivox.AvailableInputDevices)
                        if (d.DeviceName == want) { _ = vivox.SetActiveInputDeviceAsync(d); break; }
                }
            }
            catch (Exception e) { Debug.LogWarning("NetVoice: " + e.Message); }
        }

        /// <summary>A microphone plugged in or out: the list again, and the chosen one again (it may be back).</summary>
        void OnDevicesPlugged() { appliedMic = null; settingsDirty = true; }

        void OnDevicesChanged()
        {
            Microphones.Clear();
            // Vivox's virtual entries left out: the default is the option's first choice; for no microphone, voice chat off.
            try
            {
                foreach (var d in VivoxService.Instance.AvailableInputDevices)
                    if (d.DeviceName != DefaultDevice && d.DeviceName != NoDevice) Microphones.Add(d.DeviceName);
            }
            catch (Exception) { }
        }

        /// <summary>The key-up click with a breath of static, or the release's squelch tail (made once, no asset).</summary>
        static AudioClip KeyClip(string name, bool up)
        {
            int rate = 44100, length = (int)(rate * (up ? 0.09f : 0.2f));
            var data = new float[length];
            var radio = new System.Random(up ? 7 : 11);
            float hiss = 0f;
            for (int i = 0; i < length; i++)
            {
                float t = (float)i / length;
                hiss += ((float)radio.NextDouble() * 2f - 1f - hiss) * 0.35f;
                data[i] = up ? (t < 0.05f ? (1f - t / 0.05f) * 0.6f : 0f) + hiss * 0.25f * (1f - t)
                             : hiss * 0.35f * (1f - t) * (1f - t);
            }
            var clip = AudioClip.Create(name, length, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
