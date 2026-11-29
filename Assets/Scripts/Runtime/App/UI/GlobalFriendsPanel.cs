using System;
using GoF2Remake.Multiplayer;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace GoF2Remake.UI
{
    internal sealed class GlobalFriendsPanel : VisualElement
    {
        readonly Label status = new Label();
        readonly TextField endpoint = new TextField("Social service");
        readonly TextField target = new TextField("Friend code");
        readonly VisualElement rows = new VisualElement();
        readonly Button request, block, privacy, refresh, save;
        readonly Toggle invisible = new Toggle("Appear offline");
        readonly Toggle share = new Toggle("Share current server with friends");
        readonly Action<string> join;
        int revision = -1;
        bool privacyDirty;
        public GlobalFriendsPanel(Action<string> joinServer = null)
        {
            join = joinServer;
            Add(new Label("Global friends"));
            Add(status);
            Add(endpoint);
            save = Button("Connect", () => GlobalFriends.Instance?.SetEndpoint(endpoint.value)); Add(save);
            Add(Button("Copy my friend code", () => { if (GlobalFriends.Instance?.Id is string id) GUIUtility.systemCopyBuffer = id; }));
            Add(target);
            request = Button("Send friend request", () => Send("request", target.value)); Add(request);
            block = Button("Block friend code", () => Send("block", target.value)); Add(block);
            Add(invisible); Add(share);
            invisible.RegisterValueChangedCallback(_ => privacyDirty = true);
            share.RegisterValueChangedCallback(_ => privacyDirty = true);
            privacy = Button("Save privacy", () => { privacyDirty = false; GlobalFriends.Instance?.Send("privacy", "", invisible.value, share.value); }); Add(privacy);
            refresh = Button("Refresh", () => Send("sync", "")); Add(refresh);
            Add(rows);
            endpoint.value = GlobalFriends.Instance?.Endpoint ?? "";
            schedule.Execute(Tick).Every(250);
            Tick();
        }
        static Button Button(string name, Action action) => new Button(action) { text = name };
        static void Send(string op, string id) => GlobalFriends.Instance?.Send(op, id);
        void Tick()
        {
            var client = GlobalFriends.Instance;
            if (client == null) { status.text = "Global identity unavailable."; return; }
            bool ready = !client.Busy && client.Snapshot != null;
            request.SetEnabled(ready); block.SetEnabled(ready); privacy.SetEnabled(ready);
            save.SetEnabled(!client.Busy); refresh.SetEnabled(!client.Busy && !string.IsNullOrEmpty(client.Endpoint));
            rows.SetEnabled(ready);
            status.text = client.Busy ? "Contacting social service..." : client.Status;
            if (revision == client.Revision) return;
            revision = client.Revision;
            rows.Clear();
            var snapshot = client.Snapshot;
            if (snapshot == null) return;
            if (!privacyDirty)
            {
                invisible.SetValueWithoutNotify((bool?)snapshot["invisible"] ?? false);
                share.SetValueWithoutNotify((bool?)snapshot["share"] ?? false);
            }
            foreach (var f in (JArray)snapshot["friends"])
            {
                string id = (string)f["id"], name = (string)f["name"], state = (string)f["state"];
                bool online = (bool?)f["online"] ?? false;
                string server = (string)f["server"] ?? "";
                var row = new VisualElement();
                var label = new Label(name + " (" + (state == "friend" ? online ? "Online" : "Offline" : state) + ")");
                label.enableRichText = false;
                row.Add(label);
                if (state == "incoming") row.Add(Button("Accept", () => Send("accept", id)));
                if (state == "blocked") row.Add(Button("Unblock", () => Send("unblock", id)));
                else
                {
                    row.Add(Button(state == "friend" ? "Remove friend" : "Cancel / decline", () => Send("remove", id)));
                    row.Add(Button("Block", () => Send("block", id)));
                }
                if (state == "friend" && online && NetGame.IsJoinCode(server) && join != null)
                    row.Add(Button("Join friend's server", () => join(server)));
                else if (state == "friend" && online && NetGame.IsJoinCode(server))
                    row.Add(new Label("In a joinable server. Return to multiplayer menu to join."));
                rows.Add(row);
            }
        }
    }
}
