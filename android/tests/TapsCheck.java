package com.mundobadipt.autoclicker;

import java.util.ArrayList;
import java.util.HashSet;
import java.util.List;
import java.util.Random;
import java.util.Set;

/**
 * Checks where and when Click and Sequence mode tap (Taps.java), without a phone.
 * Run it from the android folder: javac -d /tmp/taps app/src/main/java/com/mundobadipt/autoclicker/Taps.java app/src/main/java/com/mundobadipt/autoclicker/Beat.java tests/TapsCheck.java
 * and then: java -cp /tmp/taps com.mundobadipt.autoclicker.TapsCheck
 */
final class TapsCheck {
    static int checks, failed;

    static void check(boolean ok, String what) {
        checks++;
        if (!ok) { failed++; System.out.println("FAIL " + what); }
    }

    /** All taps of a run, with the time each one starts. */
    static List<long[]> play(Taps.Source s, int max) {
        List<long[]> out = new ArrayList<>();
        Taps.Tap[] ahead = new Taps.Tap[1];
        long at = 0;
        while (out.size() < max) {
            Taps.Pack p = Taps.pack(s, ahead, Long.MAX_VALUE);
            if (p == null) break;
            check(p.taps.size() <= Taps.PACK_MAX, "a pack isn't too big");
            check(p.taps.size() == 1 || p.length <= Taps.PACK_MS, "a pack isn't too long: " + p.length);
            for (int i = 0; i < p.taps.size(); i++) {
                Taps.Tap t = p.taps.get(i);
                if (i > 0) check(p.at.get(i) >= p.at.get(i - 1) + p.taps.get(i - 1).length() + Taps.LIFT_MS, "the finger goes up between two taps");
                out.add(new long[] { at + p.at.get(i), t.x, t.y, t.press });
            }
            check(p.next >= p.length + Taps.LIFT_MS, "the next pack waits for this one");
            check(p.doneAfter(-1) == 0 && p.doneAfter(p.length) == p.taps.size(), "counts the taps that are over");
            at += p.next;
        }
        return out;
    }

    static Taps.Click click(int interval, int press) {
        Taps.Click c = new Taps.Click();
        c.x = 100; c.y = 200; c.interval = interval; c.press = press; c.rnd = new Random(7);
        return c;
    }

    static Taps.Spot spot(int nr, int wait) {
        Taps.Spot s = new Taps.Spot();
        s.x = nr * 10; s.y = nr; s.wait = wait; s.press = 20; s.nr = nr;
        return s;
    }

    static String order(Taps.Sequence q, int max) {
        StringBuilder b = new StringBuilder();
        for (long[] t : play(q, max)) b.append(t[2]);
        return b.toString();
    }

    public static void main(String[] a) {
        // the speed: exactly the asked time from tap to tap, or as fast as the press time allows
        for (int interval : new int[] { 10, 25, 30, 33, 50, 79, 80, 81, 100, 119, 120, 500, 5000 })
            for (int press : new int[] { 1, 10, 20, 60, 200, 700 }) {
                List<long[]> t = play(click(interval, press), 100);
                int want = Math.max(interval, press + Taps.LIFT_MS);
                boolean ok = true;
                for (int i = 1; i < t.size(); i++) ok &= t.get(i)[0] - t.get(i - 1)[0] == want;
                check(ok, interval + " ms with a press of " + press + " ms");
            }
        // stops after exactly this many taps
        for (int n : new int[] { 1, 2, 7, 10, 11, 100 }) { Taps.Click c = click(20, 5); c.limit = n; check(play(c, 1000).size() == n, "stops after " + n); }
        // a time limit: no tap of a pack starts after it
        for (long left : new long[] { 1, 30, 95, 200 }) {
            Taps.Pack p = Taps.pack(click(20, 5), new Taps.Tap[1], left);
            check(p.at.get(p.at.size() - 1) < left, "nothing starts after the time is up: " + left);
        }
        // breaks
        Taps.Click br = click(40, 10); br.burst = 5; br.rest = 1000;
        List<long[]> t = play(br, 20);
        for (int i = 1; i < t.size(); i++) check(t.get(i)[0] - t.get(i - 1)[0] == (i % 5 == 0 ? 1040 : 40), "breaks after every 5 taps");
        // random extra wait and spread stay in their limits
        Taps.Click ex = click(40, 10); ex.extra = 30; ex.spread = 6;
        t = play(ex, 300);
        for (int i = 1; i < t.size(); i++) {
            long d = t.get(i)[0] - t.get(i - 1)[0];
            check(d >= 40 && d <= 70 && Math.abs(t.get(i)[1] - 100) <= 6 && Math.abs(t.get(i)[2] - 200) <= 6, "random wait and spread");
        }
        // areas
        for (int path = 0; path <= 2; path++)
            for (int[] box : new int[][] { { 0, 0, 1, 1 }, { 5, 9, 300, 200 }, { 50, 60, 1000, 30 }, { 0, 0, 61, 61 } }) {
                Taps.Click c = click(20, 5);
                c.area = true; c.ax = box[0]; c.ay = box[1]; c.aw = box[2]; c.ah = box[3]; c.path = path; c.gap = 60;
                int n = Taps.across(box[2], 60) * Taps.across(box[3], 60);
                Set<String> seen = new HashSet<>();
                t = play(c, n);
                for (int i = 0; i < n; i++) {
                    long[] p = t.get(i);
                    check(p[1] >= box[0] && p[2] >= box[1] && p[1] < box[0] + box[2] && p[2] < box[1] + box[3], "inside the area");
                    seen.add(p[1] + "," + p[2]);
                }
                if (path != Taps.RANDOM) check(seen.size() == n, "every place once: " + seen.size() + " of " + n);
                if (path == Taps.ZIGZAG) for (int i = 1; i < n; i++)
                    check(Math.abs(t.get(i)[1] - t.get(i - 1)[1]) + Math.abs(t.get(i)[2] - t.get(i - 1)[2]) == 60, "zigzag moves one place at a time");
            }
        // never on the floating panel; ends when the panel covers everything
        for (int path = 0; path <= 2; path++) {
            Taps.Click c = click(20, 5);
            c.area = true; c.aw = 400; c.ah = 400; c.path = path; c.gap = 50;
            c.blocked = (x, y) -> x < 250 && y < 250;
            t = play(c, 500);
            check(t.size() == 500, "goes on around the panel");
            for (long[] p : t) check(p[1] >= 250 || p[2] >= 250, "not on the panel");
            c.blocked = (x, y) -> true;
            check(play(c, 10).isEmpty(), "ends when there is no free place");
        }
        // stays on the screen
        Taps.Click edge = click(20, 5); edge.x = 3; edge.y = 798; edge.spread = 20; edge.maxX = 400; edge.maxY = 800;
        for (long[] p : play(edge, 200)) check(p[1] >= 0 && p[2] < 800, "stays on the screen");

        // sequences
        Taps.Sequence q = new Taps.Sequence();
        q.rnd = new Random(3); q.rounds = 4;
        q.spots.add(spot(1, 30)); q.spots.add(spot(2, 200)); q.spots.add(spot(3, 30));
        q.spots.get(1).times = 2;
        check(order(q, 1000).equals("1223".repeat(4)), "in order, 4 rounds");
        q = again(q); q.order = Taps.THERE_AND_BACK;
        check(order(q, 1000).equals("1223322112233221"), "there and back");
        q = again(q); q.order = Taps.IN_ORDER; q.spots.get(1).times = 1; q.spots.get(1).every = 3; q.rounds = 5;
        check(order(q, 1000).equals("123131312313"), "every 3 rounds: " + q.round);
        q = again(q); q.order = Taps.SHUFFLE; q.spots.get(1).every = 1; q.rounds = 50;
        String s = order(q, 1000);
        Set<String> orders = new HashSet<>();
        for (int i = 0; i < 150; i += 3) {
            String r = s.substring(i, i + 3);
            check(r.contains("1") && r.contains("2") && r.contains("3"), "shuffle taps every spot once a round");
            orders.add(r);
        }
        check(s.length() == 150 && orders.size() == 6, "shuffle uses all orders");
        q = again(q); q.order = Taps.IN_ORDER; q.gap = 500; q.rounds = 2;
        t = play(q, 1000);
        check(t.size() == 6 && t.get(3)[0] - t.get(2)[0] == 530 && t.get(1)[0] - t.get(0)[0] == 30 && t.get(2)[0] - t.get(1)[0] == 200, "waits and the pause between rounds");
        q = again(q); q.rounds = 0; q.gap = 0;
        for (Taps.Spot p : q.spots) p.every = 1000;
        check(order(q, 30).startsWith("123".repeat(10)), "rounds without a turn are skipped");
        q = again(q); q.spots.get(0).press = 700;
        check(play(q, 1).get(0)[3] == 700, "a spot's own press time");
        parts();
        grid();
        System.out.println(failed == 0 ? "All " + checks + " tap checks passed" : failed + " of " + checks + " tap checks failed");
        if (failed > 0) System.exit(1);
    }

    static Taps.Sequence seq(int rounds, Taps.Spot... spots) {
        Taps.Sequence q = new Taps.Sequence();
        q.rnd = new Random(5); q.rounds = rounds;
        for (Taps.Spot s : spots) q.spots.add(s);
        return q;
    }

    /** "time:spots" of each tap. Pictures show up from "seen" ms on, and a look takes 50 ms (like Engine does it). */
    static String story(Taps.Sequence q, int max, long seen, int lookFor) {
        StringBuilder b = new StringBuilder();
        Taps.Tap[] ahead = new Taps.Tap[1];
        long real = 0;
        java.util.Map<Taps.Tap, Long> since = new java.util.HashMap<>();
        for (int n = 0; n < max; ) {
            if (ahead[0] == null) q.sync(real);
            Taps.Pack p = Taps.pack(q, ahead, Long.MAX_VALUE);
            if (p == null) break;
            Taps.Tap t = p.taps.get(0);
            if (t.looks()) {
                Long began = since.get(t);
                if (began == null) since.put(t, began = real);
                boolean there = real >= seen;
                real += 50;
                if (there != (t.spot.look != Taps.IF_NOT_SEEN)) {
                    if (real - began < lookFor) q.later(t, real, 310); else { q.skip(t, real); since.remove(t); b.append("miss "); n++; }
                    real = Math.max(real, q.nextAt());
                    continue;
                }
                since.remove(t);
                q.place(t, real);
                p.next = Math.max(t.wait, t.length() + Taps.LIFT_MS);
            }
            for (int i = 0; i < p.taps.size(); i++, n++) {
                Taps.Tap x = p.taps.get(i);
                b.append(real + p.at.get(i)).append(':').append(x.spot.nr);
                if (x.with != null) for (Taps.Tap w : x.with) b.append('+').append(w.spot.nr);
                b.append(' ');
            }
            real += p.next;
        }
        return b.toString().trim();
    }

    static void same(String got, String want, String what) { check(got.equals(want), what + ": " + got + "  instead of  " + want); }

    /** Every finger as "when:spot/how long", with fingers that come later in the same gesture at their own time. */
    static String beats(Taps.Sequence q, int max) {
        List<long[]> l = new ArrayList<>();
        Taps.Tap[] ahead = new Taps.Tap[1];
        while (l.size() < max) {
            Taps.Pack p = Taps.pack(q, ahead, Long.MAX_VALUE);
            if (p == null) break;
            int n = 0;
            for (int i = 0; i < p.taps.size(); i++) {
                Taps.Tap x = p.taps.get(i);
                check(x.start - p.taps.get(0).start == p.at.get(i), "a pack keeps every tap's time: " + p.at.get(i));
                List<Taps.Tap> all = new ArrayList<>();
                all.add(x);
                if (x.with != null) all.addAll(x.with);
                n += all.size();
                for (Taps.Tap w : all) l.add(new long[] { x.start + w.after, w.spot.nr, w.press });
            }
            check(n <= Taps.PACK_MAX, "ten fingers at most in a gesture: " + n);
            check(ahead[0] == null || ahead[0].start >= p.taps.get(0).start + p.length + Taps.LIFT_MS, "a gesture is over before the next one");
        }
        for (int i = 0; i < l.size(); i++) for (int j = 0; j < i; j++)
            if (l.get(i)[1] == l.get(j)[1]) check(Math.abs(l.get(i)[0] - l.get(j)[0]) >= Math.min(l.get(i)[0] < l.get(j)[0] ? l.get(i)[2] : l.get(j)[2], 100000) + Taps.LIFT_MS, "one spot, one finger");
        StringBuilder b = new StringBuilder();
        for (long[] h : l) b.append(h[0]).append(':').append(h[1]).append('/').append(h[2]).append(' ');
        return b.toString().trim();
    }

    static Taps.Sequence onBeat(int rounds, int ms, String song, String... lines) {
        Taps.Spot[] sp = new Taps.Spot[lines.length];
        for (int i = 0; i < lines.length; i++) { sp[i] = spot(i + 1, 9999); sp[i].beat = lines[i]; }
        Taps.Sequence q = seq(rounds, sp);
        q.order = Taps.ON_BEAT; q.beatMs = ms; q.beatSong = song; q.beatSteps = 8;
        return q;
    }

    /** The beat grid. */
    static void grid() {
        same(Beat.tidy("x..--x-../"), "x....x-", "a tidy line");
        same(Beat.put("x---..x", 0, 16, 2, 3), "x-x--.x", "a tap cuts the one it lands in");
        same(Beat.put("", 2, 8, 7, 5), "//.......x", "a tap ends with its pattern");
        same(Beat.erase("x---..x/x", 0, 3), "......x/x", "erase takes the whole tap");
        same(Beat.spread("", 0, 16, 5, 0), "x..x..x..x..x", "5 in 16");
        same(Beat.shift("x-.....x", 0, 8, 1), "xx-", "one step later");
        same(Beat.copy("x.x", 0, 3), "x.x///x.x", "copy a pattern");
        check(Beat.length("x---", 0, 3, 0) == 3 && Beat.length("x---", 0, 8, 1) == 0 && Beat.startOf("x---", 0, 3) == 0, "how long a tap is");
        same(Beat.tidySong("abAxC" + "D".repeat(30)), "AC" + "D".repeat(14), "a tidy song");
        check(Beat.stepOf(java.util.Arrays.asList(0L, 500L, 1010L, 1500L)) == 125 && Beat.bpm(125) == 120, "tapping the speed in: 120 beats a minute");
        Random rnd = new Random(11);
        for (int i = 0; i < 3000; i++) {
            String b = "";
            for (int k = 0; k < 12; k++) {
                int p = rnd.nextInt(4), st = rnd.nextInt(16);
                String was = b;
                if (rnd.nextInt(3) > 0) { b = Beat.put(b, p, 16, st, 1 + rnd.nextInt(6)); check(Beat.length(b, p, 16, st) > 0, "it's there: " + b); }
                else { b = Beat.erase(b, p, st); check(Beat.startOf(b, p, st) < 0, "it's gone: " + b); }
                for (int o = 0; o < 4; o++) if (o != p) for (int c = 0; c < 16; c++) check(Beat.length(b, o, 16, c) == Beat.length(was, o, 16, c), "other patterns stay");
                check(b.equals(Beat.tidy(b)), "always tidy: " + b);
            }
        }

        same(beats(onBeat(1, 100, "A", "x...x", "..x"), 99), "0:1/20 200:2/20 400:1/20", "taps on their steps");
        same(beats(onBeat(2, 100, "AB", "x/.x", "x"), 99), "0:1/20 0:2/20 900:1/20 1600:1/20 1600:2/20 2500:1/20", "a song of two patterns, two rounds");
        same(beats(onBeat(1, 100, "A", "x---....", "..x....x"), 99), "0:1/390 200:2/20 700:2/20", "a finger stays down while another one taps");
        same(beats(onBeat(1, 100, "A", "xx"), 99), "0:1/20 100:1/20", "next to each other");
        Taps.Sequence q = onBeat(1, 40, "A", "xxxxxxxx"); q.spots.get(0).press = 500;
        same(beats(q, 99), "0:1/30 40:1/30 80:1/30 120:1/30 160:1/30 200:1/30 240:1/30 280:1/30", "a long press gets shorter when the next one is close");
        q = onBeat(1, 100, "A", "x.x"); q.speed = 2;
        same(beats(q, 99), "0:1/20 100:1/20", "twice as fast");
        q = onBeat(2, 100, "A", "x......x"); q.gap = 1000;
        same(beats(q, 99), "0:1/20 700:1/20 1800:1/20 2500:1/20", "a pause between rounds");
        q = onBeat(0, 100, "A", "x...x"); q.limit = 1000;
        same(beats(q, 99), "0:1/20 400:1/20 800:1/20", "until the time is up");
        String[] many = new String[14];
        for (int i = 0; i < 14; i++) many[i] = i < 7 ? "x-------" : "....x---";
        q = onBeat(1, 100, "A", many);
        String s = beats(q, 99);
        check(s.split(" ").length == 14 && s.contains("0:1/390 ") && s.contains("400:8/390"), "no more than ten fingers: the ones that are down go up first: " + s);
        // not in its turn: at the start, at the end, on its own clock
        q = onBeat(1, 100, "A", "x...x", "x", "x", "x");
        q.spots.get(1).when = Taps.AT_START; q.spots.get(1).wait = 300; q.spots.get(2).when = Taps.AT_END; q.spots.get(3).off = true;
        same(beats(q, 99), "0:2/20 300:1/20 700:1/20 1100:3/20", "a start and an end around the beat");
        q = onBeat(0, 200, "A", "x.x.x.x", ""); q.spots.get(1).when = Taps.ON_CLOCK; q.spots.get(1).clock = 1; q.spots.get(1).wait = 50; q.limit = 2500;
        s = beats(q, 99);
        for (int t = 0; t < 2500; t += 400) check((" " + s).contains(" " + (t + 30) + ":1/"), "a clock in between doesn't move the beat: " + t + " in " + s);
        check(s.contains("1000:2/"), "and the clock goes too: " + s);
        q = onBeat(3, 100, "A", "", ""); check(Taps.pack(q, new Taps.Tap[1], Long.MAX_VALUE) == null, "nothing on the grid: it's over");
        q = onBeat(0, 100, "A", "", ""); q.spots.get(1).when = Taps.ON_CLOCK; q.spots.get(1).clock = 1; q.spots.get(1).wait = 50;
        same(story(q, 3, 0, 0), "0:2 1000:2 2000:2", "nothing on the grid, but a clock");
        q = onBeat(400, 50, "A", "x...x", "..x"); q.spots.get(1).chance = 40; q.spots.get(0).every = 2;
        int ones = 0, twos = 0;
        for (String h : beats(q, 9999).split(" ")) {
            long at = Long.parseLong(h.substring(0, h.indexOf(':')));
            boolean one = h.contains(":1/");
            if (one) ones++; else twos++;
            check(one ? at % 800 == 0 || at % 800 == 200 : at % 400 == 100, "chance and every 2 rounds stay on the beat: " + h);
        }
        check(ones == 400 && twos > 120 && twos < 200, "how often: " + ones + ", " + twos);
        // behind: it leaves out what's over and goes on where the beat is
        q = onBeat(0, 100, "A", "xxxxxxxx");
        q.next(); q.sync(1230);
        long was = -1;
        for (int i = 0; i < 30; i++) { Taps.Tap t = q.next(); check(t.start == 1230 || t.start % 100 == 0, "back on the beat: " + t.start); check(t.start > was, "never backwards"); was = t.start; }
        check(q.late > 5, "and says how many: " + q.late);
        // any grid: every tap on its step, for a long run
        for (int n = 0; n < 60; n++) {
            String[] li = new String[1 + rnd.nextInt(6)];
            for (int i = 0; i < li.length; i++) { li[i] = ""; for (int k = rnd.nextInt(7); k > 0; k--) li[i] = Beat.put(li[i], rnd.nextInt(2), 8, rnd.nextInt(8), 1 + rnd.nextInt(4)); }
            int ms = 40 + rnd.nextInt(200);
            q = onBeat(3, ms, "ABBA", li);
            int want = 0;
            for (String b : li) for (int c = 0; c < 8; c++) want += 6 * ((Beat.length(b, 0, 8, c) > 0 ? 1 : 0) + (Beat.length(b, 1, 8, c) > 0 ? 1 : 0));
            s = beats(q, 99999);
            String[] h = s.isEmpty() ? new String[0] : s.split(" ");
            check(h.length == want, "all of them play: " + h.length + " of " + want);
            for (String x : h) check(Long.parseLong(x.substring(0, x.indexOf(':'))) % ms == 0, "on its step: " + x + " with " + ms);
        }
        // from the waits
        List<long[]> hits = new ArrayList<>();
        for (int i = 0; i < 4; i++) hits.add(new long[] { i, i * 250, i == 3 ? 240 : 0 });
        Beat.Fit f = Beat.from(hits, 1000, 4);
        check(f.steps == 8 && f.ms == 125 && f.song.equals("A") && f.lines[2].equals("....x") && f.lines[3].equals("......x-"), "from the waits: " + f.steps + " of " + f.ms + " " + String.join(" ", f.lines));
        hits.clear();
        for (int i = 0; i < 40; i++) hits.add(new long[] { 0, i * 100, 0 });
        f = Beat.from(hits, 4000, 1);
        check(f.song.length() > 1 && f.lines[0].split("/").length == f.song.length(), "a long round takes more patterns: " + f.song);
    }

    /** What a spot does besides being tapped in its turn. */
    static void parts() {
        Taps.Spot a = spot(1, 100), b = spot(2, 100), c = spot(3, 100), d = spot(4, 100);
        // once at the start, once at the end
        a.when = Taps.AT_START; d.when = Taps.AT_END;
        same(story(seq(2, d, b, c, a), 99, 0, 0), "0:1 100:2 200:3 300:2 400:3 500:4", "a start and an end");
        Taps.Sequence q = seq(0, a, b, d); q.limit = 450;
        same(story(q, 99, 0, 0), "0:1 100:2 200:2 300:2 400:2 450:4", "the end when the time is up");
        same(story(seq(0, a, d), 99, 0, 0), "0:1 100:4", "only a start and an end");
        q = seq(3, a, b, d); q.gap = 1000;
        same(story(q, 99, 0, 0), "0:1 100:2 1200:2 2300:2 2400:4", "no pause after the last round");
        // on its own clock
        c.when = Taps.ON_CLOCK; c.clock = 1;
        b.wait = 400;
        same(story(seq(6, b, c), 99, 0, 0), "0:3 30:2 430:2 830:2 1000:3 1230:2 1630:2 2000:3 2030:2", "a spot on its own clock goes in between");
        b.wait = 5000;
        same(story(seq(2, b, c), 99, 0, 0).substring(0, 41), "0:3 30:2 1000:3 2000:3 3000:3 4000:3 5000:3 5030:2".substring(0, 41), "a long wait doesn't hold it up");
        c.times = 2; c.wait = 150;
        same(story(seq(0, c), 5, 0, 0), "0:3 150:3 1000:3 1150:3 2000:3", "only a clock, two times in a row");
        q = seq(0, c, d); q.limit = 1100;
        same(story(q, 99, 0, 0), "0:3 150:3 1000:3 1100:4", "a clock and an end");
        c.times = 1; c.wait = 100; b.wait = 100;
        // fingers together
        Taps.Spot e = spot(5, 9999); e.together = true; e.press = 80; e.when = Taps.AT_START; e.every = 7;
        same(story(seq(2, b, e, spot(6, 100)), 99, 0, 0), "0:2+5 100:6 200:2+5 300:6", "two fingers: the first one says when");
        same(story(seq(2, e, spot(6, 100)), 99, 0, 0), "0:5 9999:6 10099:6", "the first spot can't join anything");
        b.off = true;
        same(story(seq(1, b, e, spot(6, 100)), 99, 0, 0), "0:5 9999:6", "its partner is off: on its own");
        b.off = false; e.every = 1; e.when = 0;
        q = seq(1, b, e); q.order = Taps.SHUFFLE;
        check(Taps.pack(q, new Taps.Tap[1], Long.MAX_VALUE).length == 80, "as long as the longest finger");
        Taps.Spot[] many = new Taps.Spot[24];
        for (int i = 0; i < 24; i++) { many[i] = spot(i + 1, 40); many[i].together = i % 12 != 0; }
        Taps.Pack p = Taps.pack(seq(1, many), new Taps.Tap[1], Long.MAX_VALUE);
        check(p.fingers(p.taps.size()) == Taps.PACK_MAX, "ten fingers at most: " + p.fingers(p.taps.size()));
        // speed, random waits, chance, one of them
        q = seq(1, spot(1, 1000), spot(2, 1000), spot(3, 0)); q.speed = 2;
        same(story(q, 99, 0, 0), "0:1 500:2 1000:3", "twice as fast");
        Taps.Spot r = spot(1, 100); r.waitMax = 200;
        List<long[]> t = play(seq(300, r), 300);
        long lo = 999, hi = 0;
        for (int i = 1; i < t.size(); i++) { long g = t.get(i)[0] - t.get(i - 1)[0]; lo = Math.min(lo, g); hi = Math.max(hi, g); }
        check(lo >= 100 && lo < 105 && hi <= 200 && hi > 195, "a random wait: " + lo + " to " + hi);
        Taps.Spot ch = spot(2, 50); ch.chance = 30;
        int n = order(seq(1000, spot(1, 50), ch), 5000).replace("1", "").length();
        check(n > 240 && n < 360, "a chance of 30%: " + n + " of 1000");
        ch.when = Taps.ON_CLOCK; ch.clock = 1; ch.chance = 50;
        q = seq(0, ch); q.limit = 1000000;
        n = play(q, 5000).size();
        check(n > 440 && n < 560, "a clock with a chance of 50%: " + n + " of 1000");
        q = seq(900, spot(1, 50), spot(2, 50), spot(3, 50)); q.order = Taps.ONE_OF_THEM;
        String one = order(q, 5000);
        check(one.length() == 900 && one.replace("1", "").length() > 500 && one.replace("1", "").length() < 700, "one of them a round");
        // a slide
        Taps.Spot sl = spot(1, 100); sl.slide = true; sl.x2 = 900; sl.y2 = 5000;
        q = seq(1, sl); q.maxX = 500; q.maxY = 800; q.spread = 5;
        Taps.Tap s = q.next();
        check(s.slide && s.x2 == 499 && s.y2 == 799, "a slide stays on the screen");
        // pictures
        Taps.Spot look = spot(1, 100); look.look = Taps.TAP_PICTURE;
        same(story(seq(2, look, spot(2, 100)), 99, 0, 1000), "50:1 150:2 300:1 400:2", "a picture that's there");
        same(story(seq(1, look, spot(2, 100)), 99, 700, 5000), "770:1 870:2", "a picture that comes later");
        same(story(seq(2, look, spot(2, 100)), 99, 99999, 1000), "miss 1130:2 miss 2360:2", "a picture that never comes is left out");
        same(story(seq(1, look, spot(2, 100)), 99, 99999, 0), "miss 50:2", "looks once");
        c.when = Taps.ON_CLOCK; c.clock = 1;
        String st = story(seq(1, look, spot(2, 100), c), 99, 3500, 9000);
        check(st.startsWith("0:3 ") && st.contains(" 1000:3 ") && st.split(":3").length >= 5 && st.contains(":1 ") && st.endsWith(":2"), "waiting for a picture doesn't stop a clock: " + st);
        look.look = Taps.IF_NOT_SEEN;
        same(story(seq(1, look, spot(2, 100)), 99, 0, 0), "miss 50:2", "only if it's not there, and it is");
        look.look = Taps.TAP_PICTURE; look.when = Taps.ON_CLOCK; look.clock = 1;
        same(story(seq(0, look), 3, 99999, 0), "miss miss miss", "a clock that never finds its picture");
        Taps.Sequence w = seq(0, look, spot(2, 300)); w.limit = 2900;
        st = story(w, 99, 1500, 0);
        check(st.startsWith("miss 50:2 350:2") && st.contains("2050:1"), "a clock looks again at its next time: " + st);
        // the phone was busy: goes on from there instead of hurrying after it
        q = seq(0, spot(1, 100));
        q.next(); q.sync(5000);
        check(q.nextAt() == 5000, "goes on from now");
        q.next();
        check(q.nextAt() == 5100, "...with its normal wait");
        // anything goes: never stuck, never two at once, always ends
        Random rnd = new Random(11);
        for (int k = 0; k < 400; k++) {
            Taps.Spot[] any = new Taps.Spot[1 + rnd.nextInt(6)];
            for (int i = 0; i < any.length; i++) {
                Taps.Spot x = any[i] = spot(i + 1, rnd.nextInt(400));
                x.when = rnd.nextInt(4); x.clock = 1 + rnd.nextInt(3); x.times = 1 + rnd.nextInt(3); x.every = 1 + rnd.nextInt(3); x.off = rnd.nextInt(5) == 0;
                x.together = rnd.nextInt(3) == 0; x.press = 1 + rnd.nextInt(90); x.chance = rnd.nextInt(3) == 0 ? 40 : 100; x.waitMax = rnd.nextInt(600); x.look = rnd.nextInt(4) == 0 ? 1 + rnd.nextInt(3) : 0;
            }
            q = seq(1 + rnd.nextInt(5), any); q.rnd = rnd; q.order = rnd.nextInt(4); q.gap = rnd.nextInt(3) * 100; q.limit = 20000;
            if (rnd.nextBoolean()) q.speed = 0.5 + rnd.nextInt(4);
            story(q, 5000, rnd.nextInt(3000), rnd.nextInt(1000));
            check(q.next() == null, "ends");
        }
    }

    /** The same sequence, from the start. */
    static Taps.Sequence again(Taps.Sequence q) {
        Taps.Sequence n = new Taps.Sequence();
        n.spots.addAll(q.spots); n.rnd = new Random(3); n.rounds = q.rounds; n.gap = q.gap; n.order = q.order;
        return n;
    }
}
