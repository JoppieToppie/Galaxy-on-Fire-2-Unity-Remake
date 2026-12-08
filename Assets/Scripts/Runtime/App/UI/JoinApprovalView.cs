using System;
using GoF2Remake.Data;
using GoF2Remake.Multiplayer;
using UnityEngine;
using UnityEngine.UIElements;

namespace GoF2Remake.UI
{
    // Embedded in existing safe-area, scaled, navigable menu containers. Incoming requests never steal focus.
    public static class JoinApprovalView
    {
        static string X(string key, string fallback) => Localization.Extra(key, fallback);
        static Label Text(string value) => new Label(value) { enableRichText = false, style = { whiteSpace = WhiteSpace.Normal, fontSize = 18, flexShrink = 1 } };
        static Button Button(string text, Action click, string kind = null)
        {
            var button = new Button(click) { text = text };
            button.AddToClassList("join-approval-button");
            if (kind != null) button.AddToClassList(kind);
            return button;
        }

        public static void Build(VisualElement parent, bool showKnown)
        {
            if (!NetGame.IsServer) return;
            var panel = new VisualElement();
            var styles = Resources.Load<StyleSheet>("GoF2Net/Squad");
            if (styles != null) panel.styleSheets.Add(styles);
            parent.Add(panel);

            var heading = Text(X("mpJoinRequests", "Join requests"));
            heading.AddToClassList("join-approval-heading");
            heading.style.fontSize = 26;
            panel.Add(heading);
            var message = Text("");
            var requests = NetAdmission.Requests;
            if (requests.Count == 0) panel.Add(Text(X("mpNoJoinRequests", "No players are waiting for approval.")));
            // Pilots already scrolls. In the co-op dialog, give the request list a
            // viewport that can fit a complete row even when the dialog is small.
            VisualElement pending = showKnown
                ? new VisualElement()
                : new ScrollView { style = { height = Math.Min(320, 200 * requests.Count), flexShrink = 0 } };
            foreach (var request in requests)
            {
                var card = new VisualElement();
                card.AddToClassList("join-approval-card");
                var name = Text(request.name);
                name.AddToClassList("join-approval-name");
                name.style.fontSize = 26;
                card.Add(name);
                var identity = Text(request.id.Substring(0, 16));
                identity.AddToClassList("join-approval-identity");
                identity.style.fontSize = 22;
                card.Add(identity);
                card.tooltip = request.id;
                var actions = new VisualElement();
                actions.AddToClassList("join-approval-actions");
                void Decide(bool allow, bool block)
                {
                    if (!NetAdmission.Decide(request.id, allow, block)) message.text = X("mpApprovalFailed", "The request expired, or the host could not save the decision.");
                }
                actions.Add(Button(X("mpJoinAllow", "Allow"), () => Decide(true, false), "join-approval-allow"));
                actions.Add(Button(X("mpJoinDeny", "Deny"), () => Decide(false, false), "join-approval-deny"));
                actions.Add(Button(X("mpJoinBlock", "Block"), () => Decide(false, true), "join-approval-block"));
                card.Add(actions); pending.Add(card);
            }
            if (requests.Count > 0) panel.Add(pending);
            panel.Add(message);
            if (!showKnown) return;
            panel.Add(Text(X("mpKnownPlayers", "Remembered players")));
            var list = new VisualElement(); panel.Add(list);
            int page = 0;
            void Refresh()
            {
                list.Clear();
                var players = NetAdmission.Known;
                int pages = Math.Max(1, (players.Count + 9) / 10); page = Math.Min(page, pages - 1);
                for (int i = page * 10; i < Math.Min(players.Count, (page + 1) * 10); i++)
                {
                    var player = players[i];
                    var row = new VisualElement { style = { flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap, marginBottom = 8 } };
                    var label = Text(player.name + " · " + player.id.Substring(0, 16) + (player.blocked ? " · " + X("mpJoinBlocked", "Blocked") : ""));
                    label.tooltip = player.id; row.Add(label);
                    if (!player.blocked)
                        row.Add(Button(X("mpJoinBlock", "Block"), () => { if (!NetAdmission.BlockKnown(player.id)) message.text = X("mpApprovalFailed", "Could not save the decision."); Refresh(); }));
                    row.Add(Button(X("mpForgetPlayer", "Forget"), () => { if (!NetAdmission.ForgetKnown(player.id)) message.text = X("mpApprovalFailed", "Could not save the decision."); Refresh(); }));
                    list.Add(row);
                }
                if (pages > 1)
                {
                    var nav = new VisualElement { style = { flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap } };
                    var previous = Button(X("mpPrevious", "Previous"), () => { page--; Refresh(); }); previous.SetEnabled(page > 0);
                    var next = Button(X("mpNext", "Next"), () => { page++; Refresh(); }); next.SetEnabled(page + 1 < pages);
                    nav.Add(previous); nav.Add(Text((page + 1) + " / " + pages)); nav.Add(next); list.Add(nav);
                }
            }
            Refresh();
        }
    }
}
