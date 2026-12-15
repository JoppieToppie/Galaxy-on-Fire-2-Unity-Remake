// NetGameAddresses.cs
// NetGame: Ports (CanHost, free ports) and addresses: parsing what a player types, this device's adapters and LAN address (part of the partial NetGame; its fields are in NetGame.cs).

using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading.Tasks;
using GoF2Remake.Data;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GoF2Remake.Multiplayer
{
    public static partial class NetGame
    {
        /// <summary>The host port is free (the menu asks before its fade); else Status says so and SuggestedPort is the next
        /// free one.</summary>
        public static bool CanHost() => CanHost(HostPort);
        static bool CanHost(ushort port)
        {
            SuggestedPort = 0;
            if (port < ushort.MaxValue && PortFree(port) && PortFree(port + 1)) return true;
            int free = FreePortFrom(port + 1);
            Status = free > 0
                ? string.Format(Localization.Extra("mpPortInUse", "Port {0} is in use (another program, or the game hosting already). Try port {1}."), port, free)
                : string.Format(Localization.Extra("mpPortInUseNone", "Port {0} is in use (another program, or the game hosting already)."), port);
            SuggestedPort = free;
            return false;
        }
        /// <summary>No other program holds 'port' (UDP, what Unity Transport uses).</summary>
        public static bool PortFree(int port)
        {
            try { using (new UdpClient(port)) return true; }
            catch (Exception) { return false; }
        }
        /// <summary>The first free port from 'port' on (20 tried), 0 = none.</summary>
        public static int FreePortFrom(int port)
        {
            for (int p = port; p < port + 20 && p < 65535; p++) if (PortFree(p) && PortFree(p + 1)) return p;
            return 0;
        }
        /// <summary>"host", "host:port" (a name is looked up; an IPv6 address has no port part here) -> the IPv4 address and
        /// port to connect to (DefaultPort without one).</summary>
        public static bool ParseAddress(string text, out string ip, out ushort port)
        {
            ip = null;
            port = DefaultPort;
            text = (text ?? "").Trim();
            if (text.Length == 0) return false;
            int colon = text.LastIndexOf(':');
            if (colon > 0 && text.IndexOf(':') == colon)
            {
                if (!ushort.TryParse(text.Substring(colon + 1), out port) || port == 0) return false;
                text = text.Substring(0, colon).Trim();
            }
            if (IPAddress.TryParse(text, out var parsed))
            {
                if (parsed.IsIPv4MappedToIPv6) parsed = parsed.MapToIPv4();
                if (parsed.AddressFamily != AddressFamily.InterNetwork)
                { Status = Localization.Extra("mpIpv6Unsupported", "IPv6 is not supported."); return false; }
                ip = parsed.ToString();
                return true;
            }
            try
            {
                foreach (var a in Dns.GetHostAddresses(text))
                    if (a.AddressFamily == AddressFamily.InterNetwork) { ip = a.ToString(); return true; }
            }
            catch (Exception) { }
            return false;
        }
        /// <summary>Every address of this device the others could join on, named by its adapter: the network cards (Ethernet,
        /// Wi-Fi, a hotspot this device runs, USB tethering) first, then VPNs meant for playing together (Hamachi, ZeroTier,
        /// Radmin, Tailscale...). Left out: adapters that are down, loopback, link-local (169.254), the virtual ones of
        /// virtual machines (Hyper-V, WSL, VirtualBox, VMware) and a phone's mobile data (the carrier's shared addresses
        /// can't be reached). Android names its adapters the Linux way (wlan0, swlan0 / ap0, rndis0, tun0, rmnet*): named
        /// here like the desktop ones. Empty = no network (never 127.0.0.1: nobody else could join on it).</summary>
        public static List<(string name, string address)> LocalAddresses()
        {
            var cards = new List<(string, string)>();
            var vpns = new List<(string, string)>();
            try
            {
                foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    // Android often reports Unknown for a working adapter: only the ones known to be down are left out.
                    var status = nic.OperationalStatus;
                    if (status == OperationalStatus.Down || status == OperationalStatus.NotPresent || status == OperationalStatus.LowerLayerDown
                        || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    string desc = (nic.Description ?? "") + " " + (nic.Name ?? "");
                    string vpn = VpnName(desc);
                    string name = vpn ?? AdapterName(nic);
                    if (name == null || (vpn == null && IsVirtual(desc))) continue;
                    foreach (var a in nic.GetIPProperties().UnicastAddresses)
                    {
                        var ip = a.Address;
                        if (ip.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(ip)) continue;
                        var b = ip.GetAddressBytes();
                        if (b[0] == 169 && b[1] == 254) continue;   // no network behind it
                        (vpn != null || name == "VPN" ? vpns : cards).Add((name, ip.ToString()));
                    }
                }
            }
            catch (Exception) { }
            cards.AddRange(vpns);
            return cards;
        }
        static string VpnName(string desc)
        {
            foreach (var n in new[] { "Hamachi", "ZeroTier", "Radmin", "Tailscale", "WireGuard", "OpenVPN", "NordLynx" })
                if (desc.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0) return n;
            return null;
        }
        static bool IsVirtual(string desc)
        {
            // (Windows' own mobile hotspot runs on a "Wi-Fi Direct Virtual Adapter": that one is named Hotspot, not left out.)
            if (desc.IndexOf("Wi-Fi Direct", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            foreach (var n in new[] { "Hyper-V", "vEthernet", "WSL", "VirtualBox", "VMware", "Virtual Adapter", "Loopback", "Bluetooth", "Npcap", "TAP-Windows" })
                if (desc.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }
        /// <summary>An adapter's name for the list; null = one nobody can join on (mobile data, Android's internal ones).</summary>
        static string AdapterName(NetworkInterface nic)
        {
            string n = (nic.Name ?? "").ToLowerInvariant();
            string d = nic.Description ?? "";
            var platform = Application.platform;
            if (platform == RuntimePlatform.Android || platform == RuntimePlatform.LinuxPlayer || platform == RuntimePlatform.LinuxEditor)
            {
                // Android / Linux names.
                if (n == "lo") return null;
                foreach (var skip in new[] { "rmnet", "ccmni", "clat", "v4-", "pdp", "seth", "wwan", "dummy", "p2p", "ifb", "sit", "ip6" })
                    if (n.StartsWith(skip)) return null;
                if (n.StartsWith("swlan") || n.StartsWith("ap") || n.StartsWith("softap") || n == "wlan1") return "Hotspot";
                if (n.StartsWith("wlan")) return "Wi-Fi";
                if (n.StartsWith("rndis") || n.StartsWith("usb") || n.StartsWith("ncm")) return "USB";
                if (n.StartsWith("tun") || n.StartsWith("ppp") || n.StartsWith("ipsec")) return "VPN";
                if (n.StartsWith("eth") || n.StartsWith("en")) return "Ethernet";
            }
            if (platform == RuntimePlatform.IPhonePlayer)
            {
                // iOS / iPadOS names: en0 Wi-Fi, bridge100 the Personal Hotspot, en1+ an Ethernet / USB adapter (iPad);
                // mobile data (pdp_ip), AirDrop's and the low-latency WLAN's (awdl, llw), the system's tunnels nobody can
                // join on.
                if (n.StartsWith("lo")) return null;
                foreach (var skip in new[] { "pdp_ip", "awdl", "llw", "anpi", "ipsec", "gif", "stf", "xhc", "ap" })
                    if (n.StartsWith(skip)) return null;
                if (n == "en0") return "Wi-Fi";
                if (n.StartsWith("bridge")) return "Hotspot";
                if (n.StartsWith("utun")) return "VPN";
                if (n.StartsWith("en")) return "Ethernet";
            }
            // Windows / macOS.
            if (d.IndexOf("Wi-Fi Direct", StringComparison.OrdinalIgnoreCase) >= 0) return "Hotspot";
            if (nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) return "Wi-Fi";
            if (nic.NetworkInterfaceType == NetworkInterfaceType.Ethernet || nic.NetworkInterfaceType == NetworkInterfaceType.GigabitEthernet) return "Ethernet";
            return string.IsNullOrEmpty(nic.Name) ? "Network" : nic.Name;
        }
        /// <summary>This device's LAN address, for the host to tell the others.</summary>
        public static string LocalAddress()
        {
            try
            {
                foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (var a in nic.GetIPProperties().UnicastAddresses)
                        if (a.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a.Address)) return a.Address.ToString();
                }
            }
            catch (Exception) { }
            try
            {
                foreach (var a in Dns.GetHostEntry(Dns.GetHostName()).AddressList)
                    if (a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a)) return a.ToString();
            }
            catch (Exception) { }
            return "127.0.0.1";
        }
    }
}
