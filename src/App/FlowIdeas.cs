using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text;

namespace AC
{
    /// <summary>
    /// Ready-made circuits: whole working macros with their checks, counters and ways out. Each one asks for the few things
    /// it needs (spots, pictures, a key, a price) and writes the steps in the words of Edit as text. No windows here, so they
    /// can be checked.
    /// </summary>
    class FlowIdea : Guide
    {
        /// <summary>The steps as text, from what was picked.</summary>
        public Func<List<Got>, string> Make;
        /// <summary>What's worth changing after: a note on the graph.</summary>
        public string Tip;

        static string P(Point p) { return p.X.ToString(CultureInfo.InvariantCulture) + "," + p.Y.ToString(CultureInfo.InvariantCulture); }
        static string Q(string s) { return "\"" + (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""; }
        static string Click(Got g, string wait) { return "click left at " + P(g.At) + "\nwait " + wait; }
        static string Clicks(Got g, string wait) { return string.Join("\n", g.Many.Select(p => "click left at " + P(p) + "\nwait " + wait)); }
        static string Hex(int c) { return "#" + (c & 0xFFFFFF).ToString("X6", CultureInfo.InvariantCulture); }

        public static readonly FlowIdea[] All =
        {
            new FlowIdea
            {
                Name = "Farm, sell when full", Glyph = "map",
                What = "Collects at your spots round after round. When your bag shows it's full, it sells and counts the sale.",
                Asks = new[] { new Ask(Want.Spots, "Click every spot to collect from"), new Ask(Want.Picture, "Drag a box around the sign that your bag is full", "Make your bag full in the game now, so the sign shows.\n\nThen press OK here and drag a box around the sign.") { Name = "Bag full" }, new Ask(Want.Spot, "Click the Sell button") },
                Tip = "\"sold\" counts your sales. Put more steps in the Sell action if selling takes more clicks.",
                Make = g => "group \"Collect\"\n" + Clicks(g[0], "250-450ms") + "\nend\nif image " + Q(g[1].Pic) + "\ncall Sell\nend\naction Sell\n" + Click(g[2], "800ms") + "\nset sold++\nend"
            },
            new FlowIdea
            {
                Name = "Boss hunter", Glyph = "target",
                What = "Waits until the boss is on your screen, attacks with your clicks and the keys 1, 2 and 3 until it's gone, and counts it.",
                Asks = new[] { new Ask(Want.Picture, "Drag a box around the boss's name or health bar", "Go to where the boss is now, so its name shows.\n\nThen press OK here and drag a box around the name.") { Name = "Boss" }, new Ask(Want.Spot, "Click where to attack") },
                Tip = "Change the keys 1, 2 and 3 to your own skills. \"bosses\" counts how many are gone.",
                Make = g => "waituntil image " + Q(g[0].Pic) + "\nend\nwhile image " + Q(g[0].Pic) + " limit 10m\npress 1\n" + Click(g[1], "200ms") + "\npress 2\n" + Click(g[1], "200ms") + "\npress 3\n" + Click(g[1], "200ms") + "\nend\nset bosses++\nwait 2000ms"
            },
            new FlowIdea
            {
                Name = "Fight and heal", Glyph = "check",
                What = "Keeps clicking your target. The moment your health bar drops below the spot you picked, it presses your heal key.",
                Asks = new[] { new Ask(Want.Spot, "Click the target to attack"), new Ask(Want.Color, "Click your health bar at the height where it should heal, while it's still full there"), new Ask(Want.Key, "Which key heals you?") { Name = "H" } },
                Tip = "It heals when the bar's color is gone at your spot. The wait after the heal key is its cooldown.",
                Make = g => Click(g[0], "150-250ms") + "\nwhenever not color " + P(g[1].At) + " " + Hex(g[1].Color) + " every 250ms\npress " + g[2].Text + "\nset heals++\nwait 1500ms\nend"
            },
            new FlowIdea
            {
                Name = "Fishing", Glyph = "clock",
                What = "Casts, waits for the bite to show, pulls in and counts the fish. No bite in 40 seconds? It casts again.",
                Asks = new[] { new Ask(Want.Spot, "Click the water, where you cast"), new Ask(Want.Picture, "Drag a box around what shows when a fish bites", "Cast now and wait for a bite, so you can see what shows.\n\nThen press OK here and drag a box around it.") { Name = "Bite" } },
                Tip = "\"fish\" and \"missed\" count how it goes. After a run, the chart on the timeline shows them.",
                Make = g => Click(g[0], "1500ms") + "\nwaituntil image " + Q(g[1].Pic) + " limit 40s\n" + Click(g[0], "2500ms") + "\nset fish++\ntimedout\nset missed++\nend"
            },
            new FlowIdea
            {
                Name = "Buy when you can pay", Glyph = "chart",
                What = "Reads your money from the screen and presses Buy each time you have enough. Until then it does your earning clicks.",
                Asks = new[] { new Ask(Want.Box, "Drag a box around your money (only the number)"), new Ask(Want.Number, "How much does it cost?") { Name = "1000" }, new Ask(Want.Spot, "Click the Buy button"), new Ask(Want.Spot, "Click where you earn money") },
                Tip = "The price sits in the first block. It reads \"money\" once a round.",
                Make = g => "read money from " + P(g[0].Box.Location) + " to " + P(new Point(g[0].Box.Right, g[0].Box.Bottom)) + "\nif money >= " + g[1].Text + "\n" + Click(g[2], "700ms") + "\nset bought++\nelse\nloop 20\n" + Click(g[3], "100ms") + "\nend\nend"
            },
            new FlowIdea
            {
                Name = "Open until you're lucky", Glyph = "star",
                What = "Opens one after the other until the rare one shows. Then it saves a screenshot and stops, so you don't miss it.",
                Asks = new[] { new Ask(Want.Spot, "Click the Open button"), new Ask(Want.Picture, "Drag a box around the word or color that only the rare one has") { Name = "Rare" } },
                Tip = "The wait is how long opening takes. \"opened\" counts them.",
                Make = g => Click(g[0], "3000ms") + "\nset opened++\nif image " + Q(g[1].Pic) + "\nscreenshot \"Rare after {opened}\"\nstop\nend"
            },
            new FlowIdea
            {
                Name = "Never give up", Glyph = "loop",
                What = "Opens something and presses its confirm button. When the button doesn't come, it tries again, up to 3 times.",
                Asks = new[] { new Ask(Want.Spot, "Click the button that opens it"), new Ask(Want.Picture, "Drag a box around the confirm button", "Open it in your game now, so the confirm button shows.\n\nThen press OK here and drag a box around it.") { Name = "Confirm" } },
                Tip = "\"done\" and \"failed\" count how often it worked.",
                Make = g => "loop 3\ntry\n" + Click(g[0], "500ms") + "\nwaitimage " + Q(g[1].Pic) + " appears+click limit 5000ms\nset done++\nbreak\niffails\nset failed++\nwait 1000ms\nend\nend\nwait 1000ms"
            },
            new FlowIdea
            {
                Name = "Come back after a kick", Glyph = "undo",
                What = "Plays your spots. If the game throws you out, it presses Reconnect, waits until you're back and starts over.",
                Asks = new[] { new Ask(Want.Spots, "Click every spot it should click, in order"), new Ask(Want.Picture, "Drag a box around the Reconnect button", "You need the Reconnect button on your screen for this one (a picture of it is fine too).\n\nThen press OK here and drag a box around it.") { Name = "Reconnect" } },
                Tip = "The 20 second wait is for the game to load. \"kicks\" counts how often it happened.",
                Make = g => Clicks(g[0], "500-900ms") + "\nwhenever image " + Q(g[1].Pic) + " every 3000ms\nset kicks++\nwaitimage " + Q(g[1].Pic) + " appears+click limit 5000ms\nwait 20000ms\nrestart\nend"
            },
        };

        /// <summary>A key as you'd type it ("h", "F5", "space"), in the words the steps use. Null: there's no such key.</summary>
        public static string KeyWord(string typed)
        {
            int vk = MacroScript.KeyCode((typed ?? "").Trim());
            return vk > 0 ? MacroScript.KeyWordOf(vk) : null;
        }
    }
}
