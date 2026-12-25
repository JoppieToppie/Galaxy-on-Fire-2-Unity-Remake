// NetStateSocial.cs
// NetState: the message of the day, chat, commands, squads, trades, profiles, factions, the station window, arena matches (part of the partial NetState; its fields are in NetState.cs).

using System.Collections.Generic;
using GoF2Remake.Data;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using GoF2Remake.Events;

namespace GoF2Remake.Multiplayer
{
    public partial class NetState
    {
        [System.Serializable]
        public sealed class FriendRow
        {
            public string id, name, location, client;
            public bool request, online;
            public int orbit = -1;
        }

        [System.Serializable]
        sealed class FriendBatch { public List<FriendRow> rows = new List<FriendRow>(); }

        readonly List<FriendRow> friendStaging = new List<FriendRow>();
        public IReadOnlyList<FriendRow> FriendList { get; private set; } = new List<FriendRow>();
        public int FriendRevision { get; private set; }
        public bool FriendsLoaded { get; private set; }
        public bool FriendsAvailable { get; private set; }
        string friendSnapshotKey;

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void FriendListRequestRpc(RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            ulong client = rpc.Receive.SenderClientId;
            if (NetRateLimit.Allow(client, NetRateLimit.Kind.Request)) SendFriends(client);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void FriendActionRpc(byte action, ulong target, string id, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            ulong client = rpc.Receive.SenderClientId;
            if (!NetRateLimit.Allow(client, NetRateLimit.Kind.Invite) || (id != null && id.Length > 64)) return;
            string message = NetProfiles.ChangeFriend(client, action, target, id, out string changed);
            Notify(client, message);
            SendFriends(client);
            if (changed == null) return;
            foreach (ulong peer in NetProfiles.ClientsOf(changed))
                if (NetProfiles.Controls(peer))
                {
                    if (action == 0) Notify(peer, (NetSquad.Find(client)?.DisplayName ?? "A pilot") + " sent you a friend request.");
                    SendFriends(peer);
                }
        }

        void SendFriends(ulong client)
        {
            if (!IsServer) return;
            var rows = NetProfiles.FriendRows(client);
            bool available = NetProfiles.Controls(client);
            // Keep messages below transport limits even with long multibyte pilot names.
            var batch = new FriendBatch();
            bool first = true;
            foreach (var row in rows)
            {
                batch.rows.Add(row);
                if (JsonUtility.ToJson(batch).Length > 1000 && batch.rows.Count > 1)
                {
                    batch.rows.RemoveAt(batch.rows.Count - 1);
                    FriendSnapshotRpc(JsonUtility.ToJson(batch), first, false, available, RpcTarget.Single(client, RpcTargetUse.Temp));
                    first = false;
                    batch.rows.Clear();
                    batch.rows.Add(row);
                }
            }
            FriendSnapshotRpc(JsonUtility.ToJson(batch), first, true, available, RpcTarget.Single(client, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void FriendSnapshotRpc(string json, bool first, bool last, bool available, RpcParams rpc = default)
        {
            if (first) friendStaging.Clear();
            var batch = JsonUtility.FromJson<FriendBatch>(json);
            if (batch?.rows != null) friendStaging.AddRange(batch.rows);
            if (!last) return;
            string key = JsonUtility.ToJson(new FriendBatch { rows = friendStaging }) + available;
            if (!FriendsLoaded || key != friendSnapshotKey)
            {
                FriendList = new List<FriendRow>(friendStaging);
                friendSnapshotKey = key;
                FriendsAvailable = available;
                FriendsLoaded = true;
                FriendRevision++;
            }
            friendStaging.Clear();
        }

        // ---- the message of the day (NetMotd) -----------------------------------------------------------------
        /// <summary>A player entered the world: the server's MOTD to them.</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void MotdRequestRpc(RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            ulong client = rpc.Receive.SenderClientId;
            if (NetRateLimit.Allow(client, NetRateLimit.Kind.Request)) NetMotd.Send(client, false);
        }
        internal void SendMotd(ulong client, string title, string text, string hash, bool force)
        {
            if (IsServer) MotdRpc(title ?? "", text ?? "", hash ?? "", force, RpcTarget.Single(client, RpcTargetUse.Temp));
        }
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void MotdRpc(string title, string text, string hash, bool force, RpcParams rpc = default) => NetMotd.Received(title, text, hash, force);
        // ---- mod scripts' messages (Modding.ModScripts: game.send -> every player's game.onMessage) -----------

        /// <summary>A script's message from a player: checked (length, the chat's rate limit) and handed to everyone with
        /// the sender's id. What it means is the scripts' own business: a script must not trust another player's values.</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void ScriptMessageRpc(string name, string payload, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            ulong client = rpc.Receive.SenderClientId;
            if (!NetRateLimit.Allow(client, NetRateLimit.Kind.Chat)) return;
            if (name == null || payload == null || name.Length == 0 || name.Length > 64 || payload.Length > Modding.ModScripts.MaxMessageLength)
            {
                NetRateLimit.Reject(client, "an overlong script message");
                return;
            }
            ScriptMessageEveryoneRpc(client, name, payload);
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        void ScriptMessageEveryoneRpc(ulong sender, string name, string payload) => Modding.ModScripts.Receive(sender, name, payload);

        // ---- chat (NetChat) ---------------------------------------------------------------------------------
        /// <summary>A player's chat line: the host adds who and where, then everyone gets it (NetChat keeps what is theirs).</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void SendChatRpc(string text, bool global, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            ulong client = rpc.Receive.SenderClientId;
            if (!NetRateLimit.Allow(client, NetRateLimit.Kind.Chat)) return;
            if (text == null || text.Length > NetChat.MaxLength * 4) { NetRateLimit.Reject(client, "an overlong chat line"); return; }
            // Station announcements and broadcasts have a longer body than an ordinary chat line.
            string commandText = text.TrimStart();
            bool stationNews = commandText.StartsWith("/station announce ", System.StringComparison.OrdinalIgnoreCase) ||
                commandText.StartsWith("/station broadcast ", System.StringComparison.OrdinalIgnoreCase);
            text = NetChat.Clean(text, stationNews ? NetChat.MaxCommandLength : NetChat.MaxLength);
            if (text.Length == 0 || NetProfiles.IdentityPending(client)) return;
            var sender = NetSquad.Find(client);
            if (sender == null) return;
            // A command (the station window's buttons send them as chat lines, NetPanel.Command): run like a typed one
            // (NetCommands), answered to the sender only, never shown to the others.
            if (text[0] == '/')
            {
                string body = text.Substring(1).Trim();
                int space = body.IndexOf(' ');
                string name = space < 0 ? body : body.Substring(0, space);
                string reply = NetCommands.RunOnServer(name, space < 0 ? "" : body.Substring(space + 1), sender)
                               ?? string.Format(Localization.Extra("mpCmdUnknown", "Unknown command /{0}. Type /help for the commands you can use."), name);
                if (reply.Length > 0) NoticeTo(sender, reply);
                return;
            }
            Chat(sender, text, global);
        }
        /// <summary>Server: a chat line from 'sender' (null = the server itself, always global), stamped with its name and
        /// location (/g, /l and the console's say: NetCommands).</summary>
        internal void Chat(NetPlayer sender, string text, bool global)
        {
            text = NetChat.Clean(text);
            if (!IsServer || text.Length == 0) return;
            if (sender != null && NetAdmin.IsMuted(sender.OwnerClientId, out string mutedText)) { NoticeTo(sender, mutedText); return; }   // /mute
            if (sender == null) ServerChat(NetCommands.IssuerName(null), text);
            else if (!global)
            {
                foreach (var p in NetPlayer.All)
                    if (p != null && p.IsSpawned && p.Station == sender.Station &&
                        NetKaamoInstances.SameHangar(sender, p, NetKaamoInstances.Physical(sender.Station)) &&
                        ((p.InSpace && sender.InSpace) || (p.InHangar && sender.InHangar)))
                        KaamoChatRpc(sender.OwnerClientId, sender.TaggedName, text, sender.Station, sender.InSpace, sender.InHangar,
                            RpcTarget.Single(p.OwnerClientId, RpcTargetUse.Temp));
            }
            else ChatRpc(sender.OwnerClientId, sender.TaggedName, text, global, sender.Station, sender.InSpace, sender.InHangar);
        }
        /// <summary>Server: a global chat line from the server itself (the dedicated server's say command).</summary>
        public void ServerChat(string from, string text)
        {
            text = NetChat.Clean(text);
            if (IsServer && text.Length > 0) ChatRpc(NetworkManager.ServerClientId, from, text, true, -1, false, false);
        }
        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        void ChatRpc(ulong sender, string from, string text, bool global, int station, bool inSpace, bool inHangar)
            => NetChat.Receive(sender, from, text, global, station, inSpace, inHangar);
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void KaamoChatRpc(ulong sender, string from, string text, int station, bool inSpace, bool inHangar, RpcParams rpc = default)
        {
            if (NetKaamoInstances.SameHangar(NetSquad.Find(sender), NetPlayer.Local, NetKaamoInstances.Physical(station)))
                NetChat.Receive(sender, from, text, false, station, inSpace, inHangar);
        }
        /// <summary>Server: /w, a private message passed on to that player only, and a copy back to the sender (null = the
        /// server's console, which logs it).</summary>
        internal void Whisper(NetPlayer from, NetPlayer to, string text)
        {
            text = NetChat.Clean(text);
            if (!IsServer || to == null || text.Length == 0) return;
            if (from != null && NetAdmin.IsMuted(from.OwnerClientId, out string mutedText)) { NoticeTo(from, mutedText); return; }   // /mute
            WhisperedRpc(NetCommands.IssuerName(from), text, false, RpcTarget.Single(to.OwnerClientId, RpcTargetUse.Temp));
            if (from != null) WhisperedRpc(to.DisplayName, text, true, RpcTarget.Single(from.OwnerClientId, RpcTargetUse.Temp));
            else Debug.Log($"Server: [To {to.DisplayName}] {text}");
        }
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void WhisperedRpc(string other, string text, bool own, RpcParams rpc = default) => NetChat.ReceiveWhisper(other, text, own);
        /// <summary>Server: /s, a line to the sender's squad (the chat's Squad channel), wherever its members are; the
        /// sender's own copy marked.</summary>
        internal void SquadChat(NetPlayer from, string text)
        {
            text = NetChat.Clean(text);
            if (!IsServer || from == null || from.SquadId == 0 || text.Length == 0) return;
            if (NetAdmin.IsMuted(from.OwnerClientId, out string mutedText)) { NoticeTo(from, mutedText); return; }   // /mute
            foreach (var p in NetPlayer.All)
                if (p != null && p.IsSpawned && p.SquadId == from.SquadId)
                    SquadLineRpc(from.TaggedName, text, p == from, RpcTarget.Single(p.OwnerClientId, RpcTargetUse.Temp));
            Debug.Log($"[Squad {from.SquadId}] {from.TaggedName}: {text}");
        }
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void SquadLineRpc(string from, string text, bool own, RpcParams rpc = default) => NetChat.ReceiveSquad(from, text, own);
        // ---- server commands (NetCommands) -----------------------------------------------------------------
        /// <summary>A server command typed in the chat (/kick, /tp, /tphere, /admin, /unadmin): run on the server by the same
        /// code as the dedicated server's console (NetCommands.RunOnServer), which checks the sender's rights; the answer goes
        /// back to the sender.</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void ServerCommandRpc(string name, string args, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            ulong client = rpc.Receive.SenderClientId;
            if (!NetRateLimit.Allow(client, NetRateLimit.Kind.Command)) return;
            if (name == null || name.Length > NetGuard.MaxCommandName || (args != null && args.Length > NetGuard.MaxCommandArgs))
            {
                NetRateLimit.Reject(client, "an overlong command");
                return;
            }
            var from = NetSquad.Find(client);
            if (from == null || NetProfiles.IdentityPending(client)) return;
            string reply = NetCommands.RunOnServer(name, args, from);
            if (!string.IsNullOrEmpty(reply)) NoticeToRpc(reply, RpcTarget.Single(from.OwnerClientId, RpcTargetUse.Temp));
        }
        /// <summary>Server: a notice in everyone's chat.</summary>
        internal void NoticeAll(string text) => NoticeRpc(text);
        /// <summary>Server: a notice in one player's chat.</summary>
        internal void NoticeTo(NetPlayer p, string text)
        {
            if (p != null && !string.IsNullOrEmpty(text)) NoticeToRpc(text, RpcTarget.Single(p.OwnerClientId, RpcTargetUse.Temp));
        }
        /// <summary>Server: an admin's order for player 'who''s game (NetAdmin: /kill, /heal, /give, /credits, /spawn, /ship...).</summary>
        internal void SendAdmin(ulong who, NetAdmin.Order order, int a, int b, int c, string text, string by) =>
            AdminRpc((byte)order, a, b, c, text ?? "", by, RpcTarget.Single(who, RpcTargetUse.Temp));
        // The marketplace hull was checked against the buyer's saved fleet before the transaction.
        // Apply only the newly purchased/returned hull and its price; do not reload the scene.
        internal void SendStationHullDelta(ulong client, StoredShip hull, long credits)
        {
            if (IsServer && hull != null) StationHullDeltaRpc(JsonUtility.ToJson(hull), credits, RpcTarget.Single(client, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void StationHullDeltaRpc(string json, long credits, RpcParams rpc = default)
        {
            var hull = JsonUtility.FromJson<StoredShip>(json);
            if (hull == null || NetGame.Db?.Ship(hull.ship) == null) return;
            Session.KaamoShips ??= new List<StoredShip>();
            Session.KaamoShips.Add(hull);
            Session.Credits = System.Math.Max(0L, Session.SaturatingAdd(Session.Credits, credits));
            GoF2Remake.UI.UiHooks.StationCargoChanged?.Invoke();
            if (credits != 0) GoF2Remake.UI.UiHooks.RefreshStationCredits?.Invoke();
        }

        // One reliable 64-bit settlement message instead of splitting into Int32-sized admin orders.
        internal void SendStationCreditDelta(ulong client, long delta, string reason)
        {
            if (IsServer && delta != 0) StationCreditDeltaRpc(delta, reason ?? "Station transaction", RpcTarget.Single(client, RpcTargetUse.Temp));
        }

        // A durable goods settlement is one receipt, not separate admin messages for credits and cargo.
        internal void SendStationGoodsDelta(ulong client, int item, int amount, long credits)
        {
            if (IsServer && amount != 0) StationGoodsDeltaRpc(item, amount, credits, RpcTarget.Single(client, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void StationGoodsDeltaRpc(int item, int amount, long credits, RpcParams rpc = default)
        {
            if (!NetGuard.Item(item) || amount == 0) return;
            if (amount > 0) Shop.AddToCargo(item, amount); else Shop.RemoveFromCargo(item, -amount);
            Session.Credits = System.Math.Max(0L, Session.SaturatingAdd(Session.Credits, credits));
            GoF2Remake.UI.UiHooks.StationCargoChanged?.Invoke();
            if (credits != 0) GoF2Remake.UI.UiHooks.RefreshStationCredits?.Invoke();
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void StationCreditDeltaRpc(long delta, string reason, RpcParams rpc = default)
        {
            Session.Credits = System.Math.Max(0L, Session.SaturatingAdd(Session.Credits, delta));
            NetChat.Notice($"{reason}: {delta:+#,0;-#,0;0} credits.");
            GoF2Remake.UI.UiHooks.RefreshStationCredits?.Invoke();
        }

        /// <summary>Only the server sends these (checked there: the admin's rights, the arguments).</summary>
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void AdminRpc(byte order, int a, int b, int c, string text, string by, RpcParams rpc = default)
            => NetAdmin.Apply((NetAdmin.Order)order, a, b, c, text, by);
        /// <summary>Server: player 'who' goes to 'd' (their game moves its own ship, NetTeleport.Go). 'by' = the admin.</summary>
        internal void SendTeleport(ulong who, NetTeleport.Destination d, string by) =>
            TeleportToRpc((byte)d.kind, d.player, d.station, d.hasPos, d.pos, by, RpcTarget.Single(who, RpcTargetUse.Temp));
        /// <summary>Only the server teleports (an admin's /tp, checked there): before, any client could move any player.</summary>
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void TeleportToRpc(byte kind, ulong player, int station, bool hasPos, Vector3 pos, string by, RpcParams rpc = default)
            => NetTeleport.Go(new NetTeleport.Destination { kind = (NetTeleport.Kind)kind, player = player, station = station, hasPos = hasPos, pos = pos }, by);
        /// <summary>Server: a player's admin rights (the host's /admin, the dedicated server's admin command).</summary>
        public void SetAdmin(NetPlayer p, bool on)
        {
            if (!IsServer || p == null) return;
            p.SetAdmin(on);
            Debug.Log($"Server: {p.DisplayName} ({p.OwnerClientId}) is {(on ? "now an admin" : "no longer an admin")}.");
        }
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void InviteRpc(ulong target, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            ulong client = rpc.Receive.SenderClientId;
            if (!NetRateLimit.Allow(client, NetRateLimit.Kind.Invite)) return;
            Invite(NetSquad.Find(client), NetSquad.Find(target));
        }
        /// <summary>Server: 'from' invites 'to' into their squad (the pilot list's Invite, /invite): only while both are docked
        /// at the same station, like the pilot list shows them.</summary>
        internal void Invite(NetPlayer from, NetPlayer to)
        {
            if (!IsServer || from == null || to == null || NetSquad.Same(from, to)) return;
            if (!from.InHangar || !to.InHangar || from.Station != to.Station || !NetKaamoInstances.SameHangar(from, to, from.Station)) return;
            if (NetSquad.IsFull(from)) { NoticeTo(from, "Your squad is full (6/6)."); return; }
            invites[(from.OwnerClientId, to.OwnerClientId)] = Time.unscaledTime;
            InvitedRpc(from.OwnerClientId, from.DisplayName, RpcTarget.Single(to.OwnerClientId, RpcTargetUse.Temp));
        }
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void InvitedRpc(ulong from, string name, RpcParams rpc = default) => NetSquad.OnInvited(from, name);
        /// <summary>The invited player said yes: into the inviter's squad (a new one if the inviter had none).</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void AcceptInviteRpc(ulong inviter, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            ulong client = rpc.Receive.SenderClientId;
            if (!NetRateLimit.Allow(client, NetRateLimit.Kind.Squad)) return;
            var leader = NetSquad.Find(inviter);
            var joiner = NetSquad.Find(client);
            if (leader == null || joiner == null || leader == joiner || NetSquad.Same(leader, joiner)) return;   // squadmates already
            // Only an invitation this player got (and not an old one).
            if (!invites.TryGetValue((inviter, client), out float sent) || Time.unscaledTime - sent > NetSquad.InviteSeconds + InviteGraceSeconds)
            {
                NetRateLimit.Reject(client, $"joining {leader.DisplayName}'s squad without an invitation");
                return;
            }
            // Squads form only in a hangar: both docked at the same station.
            if (!leader.InHangar || !joiner.InHangar || leader.Station != joiner.Station || !NetKaamoInstances.SameHangar(leader, joiner, leader.Station))
            {
                NoticeToRpc(Localization.Extra("mpSquadHangarOnly", "Squads can only be formed while docked in the same hangar."),
                            RpcTarget.Single(joiner.OwnerClientId, RpcTargetUse.Temp));
                return;
            }
            invites.Remove((inviter, client));
            if (!JoinSquad(leader, joiner)) return;
            NetProfiles.SquadJoined(leader.OwnerClientId, joiner.OwnerClientId);   // both profiles remember it
        }
        /// <summary>'joiner' into 'leader''s squad (a new one if the leader has none).</summary>
        bool JoinSquad(NetPlayer leader, NetPlayer joiner)
        {
            if (NetSquad.IsFull(leader)) { NoticeTo(joiner, "The squad is full (6/6)."); return false; }
            if (leader.SquadId == 0) leader.SetSquad(nextSquad++);
            joiner.SetSquad(leader.SquadId);
            DissolveSingles();
            // The joiner's own mission goes; the squad's active one (the inviter's first) comes to them.
            JoinedSquadRpc(RpcTarget.Single(joiner.OwnerClientId, RpcTargetUse.Temp));
            NetPlayer holder = leader.MissionHeld != 0 ? leader : null;
            if (holder == null)
                foreach (var p in NetPlayer.All)
                    if (p != null && p != joiner && p.IsSpawned && p.SquadId == leader.SquadId && p.MissionHeld != 0) { holder = p; break; }
            if (holder != null) SendMissionToRpc(joiner.OwnerClientId, RpcTarget.Single(holder.OwnerClientId, RpcTargetUse.Temp));
            SquadNoticeRpc(leader.SquadId, string.Format(Localization.Extra("mpSquadJoined", "{0} joined the squad."), joiner.DisplayName));
            return true;
        }
        /// <summary>NetProfiles: a player signing in goes back into the squad their profile remembers ('mate' is online and
        /// in it). Unlike an invitation this works anywhere, docked or not.</summary>
        internal void RestoreSquad(NetPlayer mate, NetPlayer joiner)
        {
            if (!IsServer || mate == null || joiner == null || mate == joiner || NetSquad.Same(mate, joiner)) return;
            JoinSquad(mate, joiner);
        }
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void LeaveSquadRpc(RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            ulong client = rpc.Receive.SenderClientId;
            if (NetRateLimit.Allow(client, NetRateLimit.Kind.Squad)) LeaveSquad(NetSquad.Find(client));
        }
        /// <summary>Server: 'p' leaves their squad (the squad window's Leave, /leave).</summary>
        internal void LeaveSquad(NetPlayer p)
        {
            if (!IsServer || p == null || p.SquadId == 0) return;
            if (Coop) { NoticeToRpc(Localization.Extra("coopNoLeave", "The crew of a co-op campaign stays one squad."), RpcTarget.Single(p.OwnerClientId, RpcTargetUse.Temp)); return; }
            if (p.GunnerOf != NetGunner.None && !p.InHangar) return;   // aboard a squadmate's ship (NetGunner): stays until docked
            int id = p.SquadId;
            p.SetSquad(0);
            NetProfiles.SquadLeft(p.OwnerClientId);
            LeftSquadRpc(RpcTarget.Single(p.OwnerClientId, RpcTargetUse.Temp));   // the squad's mission leaves with them
            SquadNoticeRpc(id, string.Format(Localization.Extra("mpSquadLeft", "{0} left the squad."), p.DisplayName));
            DissolveSingles();
        }
        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        void SquadNoticeRpc(int squad, string text)
        {
            if (NetSquad.LocalSquad == squad || (NetPlayer.Local != null && text.Contains(NetPlayer.Local.DisplayName))) NetChat.Notice(text);
        }
        /// <summary>A squad of one is no squad (the others left or disconnected).</summary>
        void DissolveSingles()
        {
            var count = new Dictionary<int, int>();
            foreach (var p in NetPlayer.All)
                if (p != null && p.IsSpawned && p.SquadId != 0) count[p.SquadId] = count.TryGetValue(p.SquadId, out int c) ? c + 1 : 1;
            foreach (var p in NetPlayer.All)
                if (p != null && p.IsSpawned && p.SquadId != 0 && count[p.SquadId] < 2) p.SetSquad(0);
        }
        // ---- trades between players (NetTrade on the server, NetTradeClient on each game) ---------------------------
        /// <summary>A player asks another docked at the same station to trade (the pilot list's Trade, /trade).</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void TradeRequestRpc(ulong target, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            ulong client = rpc.Receive.SenderClientId;
            if (!NetRateLimit.Allow(client, NetRateLimit.Kind.Invite)) return;
            Notify(client, NetTrade.Request(NetSquad.Find(client), NetSquad.Find(target)));
        }
        internal void TradeRequested(ulong to, ulong from, string name)
        {
            if (IsServer) TradeRequestedRpc(from, name, RpcTarget.Single(to, RpcTargetUse.Temp));
        }
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void TradeRequestedRpc(ulong from, string name, RpcParams rpc = default) => NetTradeClient.OnRequested(from, name);
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void TradeAcceptRpc(ulong from, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            ulong client = rpc.Receive.SenderClientId;
            if (NetRateLimit.Allow(client, NetRateLimit.Kind.PlayerTrade)) NetTrade.Accept(client, from);
        }
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void TradeDeclineRpc(ulong from, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            ulong client = rpc.Receive.SenderClientId;
            if (NetRateLimit.Allow(client, NetRateLimit.Kind.PlayerTrade)) NetTrade.Decline(client, from);
        }
        /// <summary>A side's whole offer: credits, then item / amount pairs (NetTrade checks it).</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void TradeOfferRpc(int id, int[] offer, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            ulong client = rpc.Receive.SenderClientId;
            if (NetRateLimit.Allow(client, NetRateLimit.Kind.PlayerTrade)) NetTrade.SetOffer(client, id, offer);
        }
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void TradeConfirmRpc(int id, int version, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            ulong client = rpc.Receive.SenderClientId;
            if (NetRateLimit.Allow(client, NetRateLimit.Kind.PlayerTrade)) NetTrade.Confirm(client, id, version);
        }
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void TradeCancelRpc(int id, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            ulong client = rpc.Receive.SenderClientId;
            if (NetRateLimit.Allow(client, NetRateLimit.Kind.PlayerTrade)) NetTrade.Cancel(client, id);
        }
        /// <summary>The game paid its offer (or couldn't).</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void TradePaidRpc(int id, bool ok, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            ulong client = rpc.Receive.SenderClientId;
            if (NetRateLimit.Allow(client, NetRateLimit.Kind.PlayerTrade)) NetTrade.Paid(client, id, ok);
        }
        internal void TradeState(ulong to, int id, ulong partner, string partnerName, int station, int version, int[] mine, int[] theirs,
                                 bool myAccepted, bool theirAccepted, byte phase)
        {
            if (IsServer && NetSquad.Find(to) != null) TradeStateRpc(id, partner, partnerName, station, version, mine, theirs, myAccepted, theirAccepted, phase, RpcTarget.Single(to, RpcTargetUse.Temp));
        }
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void TradeStateRpc(int id, ulong partner, string partnerName, int station, int version, int[] mine, int[] theirs,
                           bool myAccepted, bool theirAccepted, byte phase, RpcParams rpc = default) =>
            NetTradeClient.OnState(id, partner, partnerName, station, version, mine, theirs, myAccepted, theirAccepted, phase);
        internal void TradePay(ulong to, int id, int[] offer)
        {
            if (IsServer && NetSquad.Find(to) != null) TradePayRpc(id, offer, RpcTarget.Single(to, RpcTargetUse.Temp));
        }
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void TradePayRpc(int id, int[] offer, RpcParams rpc = default) => NetTradeClient.OnPay(id, offer);
        internal void TradeDeliver(ulong to, int id, int[] offer, bool refund, string partnerName)
        {
            if (IsServer && NetSquad.Find(to) != null) TradeDeliverRpc(id, offer, refund, partnerName ?? "", RpcTarget.Single(to, RpcTargetUse.Temp));
        }
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void TradeDeliverRpc(int id, int[] offer, bool refund, string partnerName, RpcParams rpc = default) =>
            NetTradeClient.OnDeliver(id, offer, refund, partnerName);
        internal void TradeEnded(ulong to, int id, string reason)
        {
            if (IsServer && NetSquad.Find(to) != null) TradeEndedRpc(id, reason ?? "", RpcTarget.Single(to, RpcTargetUse.Temp));
        }
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void TradeEndedRpc(int id, string reason, RpcParams rpc = default) => NetTradeClient.OnEnded(id, reason);
        /// <summary>A player's ship was destroyed by another player: everyone hears of it (only of a player who hit them a
        /// moment ago: no notices blaming anyone at will).</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void DestroyedByRpc(ulong killer, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            ulong client = rpc.Receive.SenderClientId;
            if (!NetRateLimit.Allow(client, NetRateLimit.Kind.Kill)) return;
            var victim = NetSquad.Find(client);
            var by = NetSquad.Find(killer);
            if (victim == null || by == null || !HitRecently(victim.NetworkObjectId, killer, 30f)) return;
            if (announcedDeaths.Contains(victim.NetworkObjectId) || pendingKills.ContainsKey(victim.NetworkObjectId)) return;
            int arena = NetArena.KillMatch(client, killer);
            if (arena < 0) return;
            // The hit RPC can arrive before the fatal pose. Allow a short window for the two to meet.
            if (!victim.HasRecordedDeath && (!victim.InSpace || victim.Hull != 0f))
            {
                pendingKills[victim.NetworkObjectId] = (by, victim.Station, Time.unscaledTime + 5f, arena);
                return;
            }
            ConfirmKill(victim, by, arena);
        }

        readonly Dictionary<ulong, (NetPlayer killer, int station, float deadline, int arena)> pendingKills = new();
        readonly HashSet<ulong> announcedDeaths = new();

        internal bool PendingArenaKill(int id)
        {
            foreach (var report in pendingKills.Values) if (report.arena == id && report.deadline >= Time.unscaledTime) return true;
            return false;
        }

        void ConfirmKill(NetPlayer victim, NetPlayer by, int arena)
        {
            pendingKills.Remove(victim.NetworkObjectId);
            if (!announcedDeaths.Add(victim.NetworkObjectId)) return;
            ulong client = victim.OwnerClientId, killer = by.OwnerClientId;
            if (arena != 0)
            {
                NetArena.OnKill(client, killer, arena);
                return;
            }
            if (ConsumeBountyCombat(victim, by, out bool initiated) && !NetArena.InMatch(client) && !NetArena.InMatch(killer))
            {
                pendingPiracyDeaths[victim.NetworkObjectId] = (by, victim.Station, initiated, Time.unscaledTime + 5f);
                ProcessPiracyDeath(victim);
            }
            NetFactions.OnPilotKilled(victim, by);                     // a siege fight: the killer repaired
            NetWorld.NotePvpDeath(victim.OwnerClientId);               // no nemesis from a player's kill
            NetWorld.OnPilotKilled(victim, by);                        // a faction bounty on them paid
            NoticeRpc(string.Format(Localization.Extra("mpDestroyedBy", "{0} was destroyed by {1}."), victim.DisplayName, by.DisplayName));
            EventRunner.OnPlayerKilled(by, victim);   // an event's "on pvpkill"
        }
        readonly Dictionary<ulong, (NetPlayer killer, int station, bool initiated, float deadline)> pendingPiracyDeaths =
            new Dictionary<ulong, (NetPlayer, int, bool, float)>();
        readonly Dictionary<ulong, (float deadline, string account)> uncreditedBountyDeaths = new Dictionary<ulong, (float, string)>();
        readonly HashSet<ulong> registeredPiracyDeaths = new HashSet<ulong>();
        readonly HashSet<ulong> attemptedBountyDrops = new HashSet<ulong>();
        readonly HashSet<ulong> witnessedLiveFlight = new HashSet<ulong>();

        void TickReportedKills()
        {
            if (pendingKills.Count == 0 && announcedDeaths.Count == 0) return;
            foreach (var pilot in NetPlayer.All)
            {
                if (pilot == null || !pilot.IsSpawned) continue;
                ulong id = pilot.NetworkObjectId;
                if (!pilot.HasRecordedDeath && pilot.InSpace && pilot.Hull > 0f) announcedDeaths.Remove(id);
                if (!pendingKills.TryGetValue(id, out var pending)) continue;
                if (pending.killer == null || !pending.killer.IsSpawned || pending.station != pilot.Station || pending.deadline < Time.unscaledTime)
                    pendingKills.Remove(id);
                else if (pilot.HasRecordedDeath || (pilot.InSpace && pilot.Hull == 0f)) ConfirmKill(pilot, pending.killer, pending.arena);
            }
            announcedDeaths.RemoveWhere(id => !NetworkManager.SpawnManager.SpawnedObjects.ContainsKey(id));
            if (pendingKills.Count > 0)
                foreach (ulong id in new List<ulong>(pendingKills.Keys))
                    if (!NetworkManager.SpawnManager.SpawnedObjects.ContainsKey(id)) pendingKills.Remove(id);
        }

        void TickPiracyDeaths()
        {
            if (!Modding.ModPvpPiracy.Enabled || !NetProfiles.Enabled) return;
            foreach (var pilot in NetPlayer.All)
                if (pilot != null && pilot.IsSpawned) ProcessPiracyDeath(pilot);
            if (pendingPiracyDeaths.Count > 0)
            {
                var expired = new List<ulong>();
                foreach (var death in pendingPiracyDeaths)
                    if (death.Value.deadline < Time.unscaledTime) expired.Add(death.Key);
                foreach (ulong id in expired) pendingPiracyDeaths.Remove(id);
            }
            foreach (var entry in new List<KeyValuePair<ulong, (float deadline, string account)>>(uncreditedBountyDeaths))
            {
                if (entry.Value.deadline > Time.unscaledTime) continue;
                uncreditedBountyDeaths.Remove(entry.Key);
                if (registeredPiracyDeaths.Contains(entry.Key)) continue;
                if (registeredPiracyDeaths.Add(entry.Key))
                    NetFactions.ReduceWantedOnNonPlayerDeath(entry.Value.account);
            }
            registeredPiracyDeaths.RemoveWhere(id => !NetworkManager.SpawnManager.SpawnedObjects.ContainsKey(id));
            attemptedBountyDrops.RemoveWhere(id => !NetworkManager.SpawnManager.SpawnedObjects.ContainsKey(id));
            witnessedLiveFlight.RemoveWhere(id => !NetworkManager.SpawnManager.SpawnedObjects.ContainsKey(id));
        }

        internal bool HasWitnessedFlight(NetPlayer victim) => victim != null && witnessedLiveFlight.Contains(victim.NetworkObjectId);

        internal void FinishRecordedDeath(NetPlayer victim)
        {
            if (!IsServer || victim == null) return;
            ulong id = victim.NetworkObjectId;
            attemptedBountyDrops.Remove(id);
            if (uncreditedBountyDeaths.TryGetValue(id, out var uncredited) && !registeredPiracyDeaths.Contains(id))
                NetFactions.ReduceWantedOnNonPlayerDeath(uncredited.account);
            uncreditedBountyDeaths.Remove(id);
            registeredPiracyDeaths.Remove(id);
            pendingPiracyDeaths.Remove(id);
            witnessedLiveFlight.Remove(id);
        }

        internal void ObserveFatalHull(NetPlayer victim)
        {
            if (!IsServer || victim == null || !victim.InSpace || victim.Hull != 0f || !ProfilesOn ||
                NetArena.InMatch(victim.OwnerClientId)) return;
            // Record immediately, not on the next periodic scan: a reconnect or another
            // owner pose must never erase a death the server already received.
            victim.RecordDeathRespawn(victim.PhysicalStation);
            if (Modding.ModPvpPiracy.Enabled && NetProfiles.Enabled) ProcessPiracyDeath(victim);
        }

        void ProcessPiracyDeath(NetPlayer victim)
        {
            if (victim == null || !victim.IsSpawned) return;
            ulong id = victim.NetworkObjectId;
            if (victim.Hull > 0f)
            {
                if (victim.HasRecordedDeath) { EnsureDeathPenalty(victim); return; }
                if (victim.InSpace && victim.HasCurrentWreckClaimPose) witnessedLiveFlight.Add(id);
                else if (!victim.InSpace) witnessedLiveFlight.Remove(id);
                registeredPiracyDeaths.Remove(id);
                attemptedBountyDrops.Remove(id);
                return;
            }
            if (victim.Hull != 0f || !victim.InSpace || NetArena.InMatch(victim.OwnerClientId) ||
                (!witnessedLiveFlight.Contains(id) && !victim.HasCurrentWreckClaimPose)) return;
            if (victim.HasCurrentWreckClaimPose && pendingPiracyDeaths.TryGetValue(id, out var death))
            {
                pendingPiracyDeaths.Remove(id);
                if (death.killer != null && death.killer.IsSpawned && death.station == victim.Station &&
                    death.deadline >= Time.unscaledTime && registeredPiracyDeaths.Add(id))
                {
                    uncreditedBountyDeaths.Remove(id);
                    bool secure = NetFactions.SecureForBounties(death.station, victim.OwnerClientId);
                    NetFactions.RecordPirateRecoveryPvpKill(victim, death.killer);
                    if (death.initiated || secure) NetFactions.RecordBountyPvpKill(victim, death.killer, secure);
                    if (victim.IsWanted || victim.IsPirate) NetFactions.ClaimBounties(victim, death.killer);
                }
            }
            if (!registeredPiracyDeaths.Contains(id) && !uncreditedBountyDeaths.ContainsKey(id))
                uncreditedBountyDeaths.Add(id, (Time.unscaledTime + 5f, NetFactions.WantedDeathAccount(victim)));
            victim.RecordDeathRespawn(victim.PhysicalStation);
            EnsureDeathPenalty(victim);
        }

        internal bool EnsureDeathPenalty(NetPlayer victim, bool refresh = true)
        {
            if (!IsServer || victim == null || (!victim.HasRecordedDeath && victim.Hull != 0f)) return false;
            if (NetArena.InMatch(victim.OwnerClientId)) return true;
            if (!victim.HasRecordedDeath) victim.RecordDeathRespawn(victim.PhysicalStation);
            if (!victim.HasRecordedDeath) return false;
            if (!victim.RecordedDeathRequiresPenalty) return true;
            ulong id = victim.NetworkObjectId;
            if (attemptedBountyDrops.Contains(id)) return true;
            // A recorded death already passed the witnessed-flight check. It stays valid
            // after the pose expires, the pilot disconnects or the client reports repaired hull.
            // Mark in-flight to prevent re-entry when a successful profile refresh loads the station.
            attemptedBountyDrops.Add(id);
            if (BeginDeathRecovery(victim, refresh)) return true;
            attemptedBountyDrops.Remove(id);
            return false;
        }

        bool BeginDeathRecovery(NetPlayer victim, bool refresh)
        {
            int orbit = victim.Station;
            bool pose = victim.CurrentPose(out var position, out var rotation, out _, out _);
            if (!NetProfiles.BeginDeathRecovery(victim, refresh && cratePrefab != null && pose, out var items, refresh)) return false;
            foreach (int item in items)
            {
                var go = Instantiate(cratePrefab);
                go.GetComponent<NetCrate>().InitBountyDrop(orbit, item, position, rotation);
                var obj = go.GetComponent<NetworkObject>();
                obj.CheckObjectVisibility = client => NetInterest.Sees(client, obj.OwnerClientId, orbit);
                obj.Spawn(false);
            }
            if (items.Count > 0) Notify(victim.OwnerClientId, $"{items.Count} equipped item(s) were lost and can be salvaged from your wreck.");
            return true;
        }

        internal void SendDeathRecoveryItem(ulong client, bool kaamo, int item, int amount) =>
            DeathRecoveryItemRpc(kaamo, item, amount, RpcTarget.Single(client, RpcTargetUse.Temp));

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void DeathRecoveryItemRpc(bool kaamo, int item, int amount, RpcParams rpc = default)
        {
            if (kaamo) KaamoClub.AddToStorage(new[] { new ItemStack(item, amount) });
            else Shop.AddToCargo(item, amount);
            GoF2Remake.UI.UiHooks.StationCargoChanged?.Invoke();
        }

        [System.Serializable]
        sealed class RecoveredFleet { public List<StoredShip> ships; }

        internal void SendRecoveredFleet(ulong client, List<StoredShip> ships) =>
            RecoveredFleetRpc(JsonUtility.ToJson(new RecoveredFleet { ships = ships }), RpcTarget.Single(client, RpcTargetUse.Temp));

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void RecoveredFleetRpc(string json, RpcParams rpc = default)
        {
            var fleet = JsonUtility.FromJson<RecoveredFleet>(json);
            if (fleet?.ships == null) return;
            Session.KaamoShips = fleet.ships;
            GoF2Remake.UI.UiHooks.StationCargoChanged?.Invoke();
        }

        internal void SendDeathRecoveryHull(ulong client, StoredShip hull) =>
            DeathRecoveryHullRpc(JsonUtility.ToJson(hull), RpcTarget.Single(client, RpcTargetUse.Temp));

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void DeathRecoveryHullRpc(string json, RpcParams rpc = default)
        {
            var hull = JsonUtility.FromJson<StoredShip>(json);
            if (hull != null) Session.KaamoShips.Add(hull);
        }

        internal void SendDeathRecoveryCompleted(ulong client, string id, string notice) =>
            DeathRecoveryCompletedRpc(id, notice, RpcTarget.Single(client, RpcTargetUse.Temp));

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void DeathRecoveryCompletedRpc(string id, string notice, RpcParams rpc = default)
        {
            Session.DeathRecoveries.RemoveAll(x => x != null && x.id == id);
            NetChat.Notice(notice);
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        void NoticeRpc(string text) => NetChat.Notice(text);
        /// <summary>A player's answer to an event's question (EventScreen): checked and run by the server (EventRunner.OnAnswer).</summary>
        internal void SendAnswer(int ask, int choice) => AnswerRpc(ask, choice);
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        void AnswerRpc(int ask, int choice, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            ulong client = rpc.Receive.SenderClientId;
            // -1 acknowledges first display. The run checks membership and accepts it once per pilot.
            if (choice < -1 || choice > 4 || !NetRateLimit.Allow(client, choice == -1 ? NetRateLimit.Kind.QuestionShown : NetRateLimit.Kind.Command)) return;
            EventRunner.OnAnswer(client, ask, choice);
        }
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void NoticeToRpc(string text, RpcParams rpc = default) => NetChat.Notice(text);
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void FactionLineRpc(string from, string text, bool own, RpcParams rpc = default) => NetChat.ReceiveFaction(from, text, own);
        /// <summary>Server: a faction member's chat line to one player (the chat's Faction channel).</summary>
        internal void TellFactionLine(ulong client, string from, string text, bool own)
        {
            if (IsServer && !string.IsNullOrEmpty(text)) FactionLineRpc(from, text, own, RpcTarget.Single(client, RpcTargetUse.Temp));
        }
        /// <summary>Server: a private in-flight radio popup, never a chat message.</summary>
        internal void SendFreightDistress(ulong client, string title, string text, int race)
        {
            if (IsServer && !string.IsNullOrEmpty(text)) FreightDistressRpc(title, text, race, RpcTarget.Single(client, RpcTargetUse.Temp));
        }
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void FreightDistressRpc(string title, string text, int race, RpcParams rpc = default)
        {
            NetOrbit.Current?.FreightDistressRadio(title, text, race);
        }

        internal void Notify(ulong client, string text)
        {
            if (IsServer && !string.IsNullOrEmpty(text)) NoticeToRpc(text, RpcTarget.Single(client, RpcTargetUse.Temp));
        }
        /// <summary>A joining game on a server with profiles: its token for this server ("" = none) and device label.</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void LoginRpc(string token, string device, string name, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            if (NetRateLimit.Allow(rpc.Receive.SenderClientId, NetRateLimit.Kind.Request)) NetProfiles.OnLogin(rpc.Receive.SenderClientId, token, device, name);
        }
        /// <summary>Server: a profile to one player: the header (its new token, if any; its role), then the gzipped chunks
        /// (none = a fresh start). Reliable RPCs to one client arrive in order.</summary>
        internal void SendProfile(ulong client, string token, bool controller, bool guest, string json, int home, bool identityRequired, string savedRace, string savedPortrait)
        {
            if (!IsServer) return;
            var parts = NetProfiles.Pack(json);
            if (parts == null)
            {
                NetGame.Kick(client, "Your saved profile is too large to transfer. Contact the server administrator.");
                return;
            }
            int seq = ++profileSeq;
            ProfileHeaderRpc(seq, parts.Count, token ?? "", controller, guest, home, identityRequired, savedRace ?? "", savedPortrait ?? "", RpcTarget.Single(client, RpcTargetUse.Temp));
            for (int i = 0; i < parts.Count; i++) ProfileChunkRpc(seq, i, parts[i], RpcTarget.Single(client, RpcTargetUse.Temp));
        }
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void ProfileHeaderRpc(int seq, int count, string token, bool controller, bool guest, int home, bool identityRequired, string savedRace, string savedPortrait, RpcParams rpc = default)
            => NetProfileClient.OnProfileHeader(seq, count, token, controller, guest, home, identityRequired, savedRace, savedPortrait);

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        internal void ChoosePlayerIdentityRpc(string race, string portrait, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            ulong client = rpc.Receive.SenderClientId;
            if (!IsServer || !NetRateLimit.Allow(client, NetRateLimit.Kind.Request)) return;
            IdentityResultRpc(NetProfiles.CompleteIdentity(client, race, portrait), RpcTarget.Single(client, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        internal void LinkIdentityRpc(string code, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            ulong client = rpc.Receive.SenderClientId;
            if (!IsServer || !NetRateLimit.Allow(client, NetRateLimit.Kind.Request)) return;
            IdentityResultRpc(NetProfiles.LinkDuringIdentity(client, code), RpcTarget.Single(client, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void IdentityResultRpc(string result, RpcParams rpc = default) => NetProfileClient.OnIdentityResult(result);
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void ProfileChunkRpc(int seq, int part, byte[] data, RpcParams rpc = default) => NetProfileClient.OnProfileChunk(seq, part, data);
        /// <summary>A player's profile, a chunk at a time (NetProfileClient.Upload).</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void UploadChunkRpc(int seq, int part, int count, long economyRevision, byte[] data, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            NetProfiles.OnUploadChunk(rpc.Receive.SenderClientId, seq, part, count, economyRevision, data);
        }

        internal void SendEconomyRevision(ulong client, long revision) =>
            EconomyRevisionRpc(revision, RpcTarget.Single(client, RpcTargetUse.Temp));

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void EconomyRevisionRpc(long revision, RpcParams rpc = default) => NetProfileClient.OnEconomyRevision(revision);
        // The request follows its profile snapshot on this same reliable network object.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestModJumpRpc(int origin, int destination, int drive, int sequence, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            if (!IsServer) return;
            ulong client = rpc.Receive.SenderClientId;
            GameHooks.ModJumpResult? result = null;
            if (NetRateLimit.Allow(client, NetRateLimit.Kind.Claim) && !NetArena.InMatch(client))
                result = NetProfiles.CommitModJump(client, origin, destination, drive, sequence);
            var outcome = result.GetValueOrDefault();
            ModJumpResultRpc(sequence, result.HasValue, outcome.Station, outcome.Cells, outcome.LostItem,
                outcome.HullLimit, outcome.Misjump, RpcTarget.Single(client, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void ModJumpResultRpc(int sequence, bool accepted, int station, int cells, int lostItem, int hullLimit,
            bool misjump, RpcParams rpc = default)
        {
            NetProfileClient.ReceiveModJump(sequence, accepted
                ? new GameHooks.ModJumpResult(station, cells, lostItem, hullLimit, misjump)
                : (GameHooks.ModJumpResult?)null);
        }

        internal void SendReputationPenalty(ulong client, string snapshot, string revision, bool penalty = true)
        {
            if (IsServer) ReputationPenaltyRpc(snapshot, revision, penalty, RpcTarget.Single(client, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void ReputationPenaltyRpc(string snapshot, string revision, bool penalty, RpcParams rpc = default)
        {
            if (!Flight.Standing.Independent) return;
            foreach (var entry in snapshot.Split(';'))
            {
                int eq = entry.LastIndexOf('=');
                if (eq > 0 && int.TryParse(entry.Substring(eq + 1), out int value))
                    Modding.ModRaces.SetStandingKey(entry.Substring(0, eq), value);
            }
            Session.ReputationRevision = revision;
            if (penalty) NetChat.Notice("Reputation reduced with all NPC factions.");
        }

        // This owner-simulated event can only reduce the sender's own reputation.
        // It cannot grant standing or change another profile.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void ReportReputationDelictRpc(int race, int amount, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            ulong client = rpc.Receive.SenderClientId;
            if (amount <= 0 || amount > 100 || !NetRateLimit.Allow(client, NetRateLimit.Kind.Kill) ||
                !NetProfiles.Controls(client)) return;
            var pilot = NetSquad.Find(client);
            if (pilot == null || !pilot.InSpace || NetProfiles.IsHostClient(client)) return;
            NetFactions.RecordReputationMove(client, race,
                -amount * NetProfiles.ReputationDifficultyMultiplier(NetProfiles.AccountOf(client)));
        }

        float npcDiplomacyReplyDeadline;

        public bool RequestNpcDiplomacy(int station, int race, int price)
        {
            if (!IsSpawned || !NetProfileClient.Controller || Time.realtimeSinceStartup < npcDiplomacyReplyDeadline) return false;
            int uploadSequence = IsHost && NetGame.PersistentHost ? 0 : NetProfileClient.UploadForStationStorage();
            if (uploadSequence == 0 && !(IsHost && NetGame.PersistentHost)) return false;
            npcDiplomacyReplyDeadline = Time.realtimeSinceStartup + 8f;
            RequestNpcDiplomacyRpc(station, race, price, uploadSequence);
            return true;
        }

        // The purchase follows its profile upload on the same reliable network object.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        void RequestNpcDiplomacyRpc(int station, int race, int quote, int uploadSequence, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            ulong client = rpc.Receive.SenderClientId;
            if (!NetRateLimit.Allow(client, NetRateLimit.Kind.Command)) return;
            bool accepted = NetFactions.TryCompleteNpcDiplomacy(NetSquad.Find(client), station, race, quote, uploadSequence,
                out int price, out int forgiven, out string refusal, out string reputationRevision);
            NpcDiplomacyResultRpc(accepted, race, price, forgiven, refusal ?? "", reputationRevision ?? "", RpcTarget.Single(client, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void NpcDiplomacyResultRpc(bool accepted, int race, int price, int forgiven, string refusal, string reputationRevision, RpcParams rpc = default)
        {
            npcDiplomacyReplyDeadline = 0f;
            if (!accepted) { NetChat.Notice(refusal); return; }
            if (!Flight.Standing.Independent || Session.ReputationRevision != reputationRevision)
                Session.Credits = System.Math.Max(0L, Session.Credits - price);
            if (Flight.Standing.Independent || Flight.Standing.RawToward(race) <= -71) Flight.Standing.Rehabilitate(race);
            if (Flight.Standing.Independent) Session.ReputationRevision = reputationRevision;
            GoF2Remake.UI.UiHooks.RefreshStationCredits?.Invoke();
            NetChat.Notice(forgiven > 0
                ? $"Diplomacy deal completed. {forgiven} NPC kills forgiven."
                : "Diplomacy deal completed.");
        }

        // Keep this request on the same reliable network object as UploadChunkRpc.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestWreckSalvageRpc(int orbit, int room, bool jumpgate, int uploadSequence, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            if (!IsServer) return;
            ulong client = rpc.Receive.SenderClientId;
            if (NetRateLimit.Allow(client, NetRateLimit.Kind.Claim) &&
                NetProfiles.ConsumeActionUpload(client, uploadSequence))
            {
                var pilot = NetPlayer.All.Find(value => value != null && value.IsSpawned && value.OwnerClientId == client);
                NetPlayerStations.CollectWreckSalvage(pilot, orbit, room, jumpgate);
            }
            AcknowledgeWreckSalvageRpc(uploadSequence, RpcTarget.Single(client, RpcTargetUse.Temp));
        }

        // Send on the same reliable network object as UploadChunkRpc so the upload
        // reaches the server before the station transaction that consumes it.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        internal void RequestStationStorageRpc(int sequence, string args, int uploadSequence, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            if (!IsServer) return;
            ulong client = rpc.Receive.SenderClientId;
            var pilot = NetPlayer.All.Find(player => player != null && player.IsSpawned && player.OwnerClientId == client);
            pilot?.ReceiveStationStorageCommand(sequence, args, uploadSequence);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        internal void RequestStationCargoRpc(int sequence, int station, int item, int amount, bool deposit,
            long revision, int ship, long balance, int cargo, int room, bool saleable, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            if (!IsServer) return;
            var pilot = NetSquad.Find(rpc.Receive.SenderClientId);
            pilot?.ReceiveStationCargoCommand(sequence, station, item, amount, deposit, revision, ship, balance, cargo, room, saleable);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        internal void RequestStationHullPurchaseRpc(int sequence, int station, int listing, bool cancel,
            long revision, int ship, long balance, string digest, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            if (!IsServer || digest == null || digest.Length != 64) return;
            NetSquad.Find(rpc.Receive.SenderClientId)?.ReceiveStationHullPurchase(sequence, station, listing, cancel, revision, ship, balance, digest);
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void AcknowledgeWreckSalvageRpc(int sequence, RpcParams rpc = default) =>
            NetProfileClient.AcknowledgeWreckSalvage(sequence);

        /// <summary>Server: this player's device controls its profile now, or watches.</summary>
        internal void SendRole(ulong client, bool controller)
        {
            if (IsServer) RoleRpc(controller, RpcTarget.Single(client, RpcTargetUse.Temp));
        }
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void RoleRpc(bool controller, RpcParams rpc = default) => NetProfileClient.OnRole(controller);
        /// <summary>Server: the old controller sends its profile once more before another device takes over (/control).</summary>
        internal void RequestUpload(ulong client)
        {
            if (IsServer) RequestUploadRpc(RpcTarget.Single(client, RpcTargetUse.Temp));
        }
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void RequestUploadRpc(RpcParams rpc = default) => NetProfileClient.Upload(true);
        // ---- factions (NetFactions / NetFactionsClient) -------------------------------------------------------------
        /// <summary>Server: the player's game is asked to pay a faction deposit ('token' answers it).</summary>
        internal void Charge(ulong client, int token, long amount)
        {
            if (IsServer) ChargeRpc(token, amount, RpcTarget.Single(client, RpcTargetUse.Temp));
        }
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void ChargeRpc(int token, long amount, RpcParams rpc = default) => NetFactionsClient.OnCharge(token, amount);
        /// <summary>The player's game paid the deposit 'token' (or had too few credits). Its own bucket (Mission), not the
        /// panel's Request one: the window's snapshots share that, and a dropped answer lost credits the game had already
        /// taken. Only a token the server made does anything.</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void ChargedRpc(int token, bool paid, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            if (!NetRateLimit.Allow(rpc.Receive.SenderClientId, NetRateLimit.Kind.Mission))
            {
                if (token >= NetWorld.TokenBase && paid) WorldPaymentResult(rpc.Receive.SenderClientId, token, false);
                return;
            }
            if (token >= NetWorld.TokenBase) NetWorld.OnCharged(rpc.Receive.SenderClientId, token, paid);   // a war chest donation
            else NetFactions.OnCharged(rpc.Receive.SenderClientId, token, paid);
        }
        internal void WorldPaymentResult(ulong client, int token, bool accepted) =>
            WorldPaymentResultRpc(token, accepted, RpcTarget.Single(client, RpcTargetUse.Temp));

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void WorldPaymentResultRpc(int token, bool accepted, RpcParams rpc = default) =>
            NetFactionsClient.OnWorldPayment(token, accepted);

        public NetFactions.PlayerWantedSnapshot PlayerWanted { get; private set; } = new NetFactions.PlayerWantedSnapshot();
        public int PlayerWantedRevision { get; private set; }
        string playerWantedJson;

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void PlayerWantedRequestRpc(RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            ulong client = rpc.Receive.SenderClientId;
            var pilot = NetSquad.Find(client);
            if (!IsServer || !ProfilesOn || pilot == null || !NetGuard.DockedAt(client, pilot.Station) ||
                !NetRateLimit.Allow(client, NetRateLimit.Kind.Request)) return;
            string json = JsonUtility.ToJson(NetFactions.PlayerWantedBoard(pilot.Station, NetProfiles.AccountOf(client)));
            PlayerWantedReplyRpc(json, RpcTarget.Single(client, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void AcceptPlayerBountyRpc(string issuer, string pilotName, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            ulong client = rpc.Receive.SenderClientId;
            if (!IsServer || !ProfilesOn || !NetRateLimit.Allow(client, NetRateLimit.Kind.Request) ||
                string.IsNullOrEmpty(issuer) || issuer.Length > 256 || string.IsNullOrEmpty(pilotName) || pilotName.Length > 128) return;
            var pilot = NetSquad.Find(client);
            if (pilot == null || !NetGuard.DockedAt(client, pilot.Station)) return;
            Notify(client, NetFactions.AcceptFactionBountyContract(client, issuer, pilotName));
            PlayerWantedReplyRpc(JsonUtility.ToJson(NetFactions.PlayerWantedBoard(pilot.Station, NetProfiles.AccountOf(client))),
                RpcTarget.Single(client, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void PlayerWantedReplyRpc(string json, RpcParams rpc = default)
        {
            if (json == playerWantedJson) return;
            PlayerWanted = JsonUtility.FromJson<NetFactions.PlayerWantedSnapshot>(json) ?? new NetFactions.PlayerWantedSnapshot();
            playerWantedJson = json;
            PlayerWantedRevision++;
        }

        // ---- the station's Faction / Arena / Profile window (NetPanel) ----------------------------------------
        /// <summary>The window asks for its snapshot.</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void PanelRequestRpc(RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            if (NetRateLimit.Allow(rpc.Receive.SenderClientId, NetRateLimit.Kind.Request)) NetPanel.Send(rpc.Receive.SenderClientId);
        }
        /// <summary>Server: a chunk of the snapshot to one player.</summary>
        internal void PanelChunk(ulong client, int seq, int part, int count, byte[] data)
        {
            if (IsServer) PanelChunkRpc(seq, part, count, data, RpcTarget.Single(client, RpcTargetUse.Temp));
        }
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void PanelChunkRpc(int seq, int part, int count, byte[] data, RpcParams rpc = default) => NetPanel.OnChunk(seq, part, count, data);
        // ---- arena matches (NetArena / NetArenaClient) -----------------------------------------------------
        /// <summary>Server: the player goes into match 'id' (their game loads the arena).</summary>
        internal void ArenaStart(ulong client, int id, byte kind, int orbitId, int template, bool voids, int slot, int killLimit, float seconds)
        {
            if (IsServer) ArenaStartRpc(id, kind, orbitId, template, voids, slot, killLimit, seconds, RpcTarget.Single(client, RpcTargetUse.Temp));
        }
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void ArenaStartRpc(int id, byte kind, int orbitId, int template, bool voids, int slot, int killLimit, float seconds, RpcParams rpc = default)
            => NetArenaClient.OnStart(id, kind, orbitId, template, voids, slot, killLimit, seconds);
        /// <summary>A player's game has the arena loaded.</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void ArenaReadyRpc(int id, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            if (NetRateLimit.Allow(rpc.Receive.SenderClientId, NetRateLimit.Kind.Request)) NetArena.OnReady(rpc.Receive.SenderClientId, id);
        }
        /// <summary>Server: the match's phase, seconds left, scores and a kill-feed line ("" = none) to one player.</summary>
        internal void ArenaState(ulong client, int id, byte phase, float left, ulong[] players, int[] kills, string feed)
        {
            if (IsServer) ArenaStateRpc(id, phase, left, players, kills, feed, RpcTarget.Single(client, RpcTargetUse.Temp));
        }
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void ArenaStateRpc(int id, byte phase, float left, ulong[] players, int[] kills, string feed, RpcParams rpc = default)
            => NetArenaClient.OnState(id, phase, left, players, kills, feed);
        /// <summary>Server: the match is over (the result's text); the player's game goes home after showing it.</summary>
        internal void ArenaEnd(ulong client, int id, string text)
        {
            if (IsServer) ArenaEndRpc(id, text, RpcTarget.Single(client, RpcTargetUse.Temp));
        }
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void ArenaEndRpc(int id, string text, RpcParams rpc = default) => NetArenaClient.OnEnd(id, text);
        /// <summary>Server: the player left their match (/leave): home at once.</summary>
        internal void ArenaLeave(ulong client)
        {
            if (IsServer) ArenaLeaveRpc(RpcTarget.Single(client, RpcTargetUse.Temp));
        }
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void ArenaLeaveRpc(RpcParams rpc = default) => NetArenaClient.OnLeave();
    }
}
