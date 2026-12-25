// SteamDeckRelaunch.cs
// Remake (#232: 0 FPS on a Steam Deck when started from Steam): Steam sets SteamDeck=1 for every launch on the Deck, and
// Unity's Linux player (7000.0.0a12) then picks a Steam Deck presentation path that wedges its render loop (GPU idle, the
// main thread waiting on a swap that never completes). The engine reads the variable before any game code runs, so it
// can't just be unset here: the Linux player instead restarts itself once without it, as early as managed code runs
// (SubsystemRegistration): marks the environment GOF2_STEAMDECK=1 (the Deck detection, UiLayout and InputDeviceLog, still
// sees a Deck), unsets SteamDeck and execv's /proc/self/exe with the original command line. Same process id, so Steam
// keeps tracking the game. The marker is also the loop guard: a process that has it never restarts again. Any failure
// just carries on as before. Not in the Editor, a dedicated server (UNITY_SERVER, batch mode, -server) or other
// platforms. GOF2_KEEP_STEAMDECK=1 turns the restart off (to test whether a newer Unity has fixed the player).
// Without the restart, the player-side workaround is the Steam launch option  env -u SteamDeck %command%
// The same restart also drops SteamVirtualGamepadInfo (#427: the Deck's controller ignored when started through Steam).
// Steam points it at a file that names slot 0 the real Deck controller (28de:1205); the engine's SDL then reports
// Steam's virtual pad as that controller, and Steam's own SDL_GAMECONTROLLER_IGNORE_DEVICES drops it, so the Input
// System never gets a gamepad. Without it the virtual pad stays an Xbox 360 pad and works. It is read before game code
// runs too, so it goes in the restart: on a launch with SteamDeck set, and on one without it (Desktop Mode) whose file
// lists the Deck controller. Workaround without the restart:  env -u SteamVirtualGamepadInfo %command%

#if UNITY_STANDALONE_LINUX && !UNITY_EDITOR && !UNITY_SERVER
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
#endif
using UnityEngine;

namespace GoF2Remake
{
    public static class SteamDeckRelaunch
    {
        /// <summary>Set in the restarted process's environment: it was started by Steam on a Steam Deck.</summary>
        public const string Marker = "GOF2_STEAMDECK";
        /// <summary>Steam's virtual gamepad slot list (#427), dropped in the restart.</summary>
        public const string PadInfo = "SteamVirtualGamepadInfo";

#if UNITY_STANDALONE_LINUX && !UNITY_EDITOR && !UNITY_SERVER
        [DllImport("libc", SetLastError = true)]
        static extern int setenv(string name, string value, int overwrite);

        [DllImport("libc", SetLastError = true)]
        static extern int unsetenv(string name);

        [DllImport("libc", SetLastError = true)]
        static extern int execv(string path, IntPtr[] argv);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Relaunch()
        {
            try
            {
                string deck = Environment.GetEnvironmentVariable("SteamDeck");
                bool deckSet = !string.IsNullOrEmpty(deck) && deck != "0";
                string pads = Environment.GetEnvironmentVariable(PadInfo);
                bool dropPads = !string.IsNullOrEmpty(pads) && (deckSet || ListsDeckController(pads));
                if (!deckSet && !dropPads) return;
                if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable(Marker))) return;   // already restarted once
                if (Environment.GetEnvironmentVariable("GOF2_KEEP_STEAMDECK") == "1") return;
                if (Application.isBatchMode || Multiplayer.DedicatedServer.Enabled) return;

                byte[][] args = CommandLine();
                if (args == null || args.Length == 0) return;
                var argv = new IntPtr[args.Length + 1];   // null-terminated array of NUL-terminated byte strings
                try
                {
                    for (int i = 0; i < args.Length; i++)
                    {
                        argv[i] = Marshal.AllocHGlobal(args[i].Length + 1);
                        Marshal.Copy(args[i], 0, argv[i], args[i].Length);
                        Marshal.WriteByte(argv[i], args[i].Length, 0);
                    }
                    if (setenv(Marker, "1", 1) != 0) return;
                    try
                    {
                        if (deckSet && unsetenv("SteamDeck") != 0) return;
                        if (dropPads && unsetenv(PadInfo) != 0) return;
                        Debug.Log($"SteamDeckRelaunch: restarting without{(deckSet ? " SteamDeck (#232)" : "")}{(dropPads ? " " + PadInfo + " (#427)" : "")}");
                        execv("/proc/self/exe", argv);
                        Debug.LogWarning($"SteamDeckRelaunch: execv failed (errno {Marshal.GetLastWin32Error()})");
                    }
                    finally
                    {
                        if (deckSet) setenv("SteamDeck", deck, 1);
                        if (dropPads) setenv(PadInfo, pads, 1);
                        unsetenv(Marker);
                    }
                }
                finally
                {
                    foreach (IntPtr arg in argv) if (arg != IntPtr.Zero) Marshal.FreeHGlobal(arg);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"SteamDeckRelaunch: {e.GetType().Name}: {e.Message}");
            }
        }

        /// <summary>The original argv, argv[0] included: /proc/self/cmdline (exact, NUL-separated), else the runtime's copy.</summary>
        static byte[][] CommandLine()
        {
            try
            {
                byte[] raw = File.ReadAllBytes("/proc/self/cmdline");
                var list = new List<byte[]>();
                int start = 0;
                for (int i = 0; i <= raw.Length; i++)
                {
                    if (i < raw.Length ? raw[i] != 0 : start == i) continue;
                    var arg = new byte[i - start];
                    Array.Copy(raw, start, arg, 0, arg.Length);
                    list.Add(arg);
                    start = i + 1;
                }
                if (list.Count > 0) return list.ToArray();
            }
            catch (Exception) { }
            return Array.ConvertAll(Environment.GetCommandLineArgs(), arg => Encoding.UTF8.GetBytes(arg));
        }
#endif

        /// <summary>#427: whether the file SteamVirtualGamepadInfo names lists the Deck's own controller (Valve 28de:1205),
        /// which makes the engine's SDL report Steam's virtual pad as it. False when the file can't be read.</summary>
        internal static bool ListsDeckController(string path)
        {
            try { return System.IO.File.Exists(path) && DeckControllerIn(System.IO.File.ReadAllText(path)); }
            catch (System.Exception) { return false; }
        }

        /// <summary>A virtualgamepadinfo.txt's text: a slot line with VID=0x28de and PID=0x1205 (any case, any order).</summary>
        internal static bool DeckControllerIn(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            foreach (var line in text.Split('\n'))
            {
                string l = line.Replace(" ", "").ToLowerInvariant();
                if (l.Contains("vid=0x28de") && l.Contains("pid=0x1205")) return true;
            }
            return false;
        }
    }
}
