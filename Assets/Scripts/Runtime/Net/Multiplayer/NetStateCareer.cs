// NetStateCareer.cs
// NetState: the multiplayer career (NetCareer), the world director's state (NetWorld), open squads (part of the partial
// NetState; its fields are in NetState.cs).

using GoF2Remake.Data;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace GoF2Remake.Multiplayer
{
    public partial class NetState
    {
        /// <summary>The server's UTC clock in seconds (NetSession.UtcSeconds), -1 before it arrived.</summary>
        public double UtcNow => utcBase.Value > 0 && NetworkManager != null && NetworkManager.IsListening ? utcBase.Value + NetworkManager.ServerTime.Time : -1;

        /// <summary>The world director's published state (JSON, NetWorldClient reads it).</summary>
        public string WorldJson
        {
            get
            {
                if (world.Count == 0) return "";
                if (world.Count == 1) return world[0].ToString();
                var text = new System.Text.StringBuilder();
                foreach (var part in world) text.Append(part.ToString());
                return text.ToString();
            }
        }

        internal bool SetWorld(string json)
        {
            if (!IsServer) return false;
            json ??= "";
            if (WorldJson == json) return true;
            world.Clear();
            foreach (var part in WorldParts(json)) world.Add(new FixedString4096Bytes(part));
            return true;
        }

        internal static System.Collections.Generic.IEnumerable<string> WorldParts(string json)
        {
            // Keep the usual one-message board. Large active encounters may span messages.
            if (System.Text.Encoding.UTF8.GetByteCount(json) <= 4000) { yield return json; yield break; }
            for (int at = 0; at < json.Length;)
            {
                int end = System.Math.Min(at + 1300, json.Length);
                if (end < json.Length && char.IsHighSurrogate(json[end - 1])) end--;
                yield return json.Substring(at, end - at);
                at = end;
            }
        }

        /// <summary>A game's batch of career deeds (NetCareer: kills, ore, trade profit, missions).</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void CareerDeedRpc(byte deed, long amount, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            ulong client = rpc.Receive.SenderClientId;
            if (!NetRateLimit.Allow(client, NetRateLimit.Kind.Career)) return;
            if (deed > (byte)Deed.Goal) { NetRateLimit.Reject(client, $"an unknown career deed {deed}"); return; }
            NetCareer.OnDeedReport(client, (Deed)deed, amount);
        }

        /// <summary>Server: a squadmate in the same orbit destroyed 'count' ships.</summary>
        internal void SquadKill(ulong client, int count, string from)
        {
            if (IsServer) SquadKillRpc(count, from ?? "", RpcTarget.Single(client, RpcTargetUse.Temp));
        }
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void SquadKillRpc(int count, string from, RpcParams rpc = default) => NetCareer.OnSquadKill(Mathf.Clamp(count, 0, 30), from);

        /// <summary>Server: the player helped destroy a ship another player finished.</summary>
        internal void Assist(ulong client)
        {
            if (IsServer) AssistRpc(RpcTarget.Single(client, RpcTargetUse.Temp));
        }
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void AssistRpc(RpcParams rpc = default) => NetCareer.OnAssist(1);

        /// <summary>Server: a deed the server saw (an arena win, a siege fought, a bounty collected).</summary>
        internal void GrantDeed(ulong client, Deed deed, int count = 1)
        {
            if (IsServer) DeedGrantedRpc((byte)deed, count, RpcTarget.Single(client, RpcTargetUse.Temp));
        }
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void DeedGrantedRpc(byte deed, int count, RpcParams rpc = default) => NetCareer.OnDeedGranted((Deed)deed, Mathf.Clamp(count, 0, 100));

        /// <summary>Server: a reward (the world director's, a siege's): credits, renown, merit tokens and the line telling why.</summary>
        internal void CareerReward(ulong client, long credits, int renown, int tokens, string text)
        {
            if (IsServer) CareerRewardRpc(credits, renown, tokens, text ?? "", RpcTarget.Single(client, RpcTargetUse.Temp));
        }
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void CareerRewardRpc(long credits, int renown, int tokens, string text, RpcParams rpc = default) => NetCareer.OnReward(credits, renown, tokens, text);

        /// <summary>Joins the squad of 'target', who is looking for wingmen (NetPlayer.LookingForWing): no invitation, from
        /// anywhere (the station's pilot list and the Pilots tab's Join).</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void JoinOpenSquadRpc(ulong target, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            ulong client = rpc.Receive.SenderClientId;
            if (!NetRateLimit.Allow(client, NetRateLimit.Kind.Squad)) return;
            var joiner = NetSquad.Find(client);
            var leader = NetSquad.Find(target);
            if (joiner == null || leader == null || joiner == leader || joiner.Observer) return;
            if (NetGame.CoopSession) { Notify(client, Localization.Extra("mpOpenSquadCoop", "The co-op crew is one squad.")); return; }
            if (!leader.LookingForWing) { Notify(client, Localization.Extra("mpOpenSquadClosed", "That squad isn't looking for wingmen any more.")); return; }
            if (leader.SquadId != 0 && leader.SquadId == joiner.SquadId) return;
            int members = 0;
            if (leader.SquadId != 0) foreach (var p in NetPlayer.All) if (p != null && p.IsSpawned && p.SquadId == leader.SquadId) members++;
            if (members >= OpenSquadSize) { Notify(client, Localization.Extra("mpOpenSquadFull", "That squad is full.")); return; }
            if (joiner.SquadId != 0) LeaveSquad(joiner);
            if (joiner.SquadId != 0 || !JoinSquad(leader, joiner)) return;
            NetProfiles.SquadJoined(leader.OwnerClientId, client);
        }

        /// <summary>The most pilots an open squad takes by Join (an invitation still adds more).</summary>
        public const int OpenSquadSize = 6;
    }
}
