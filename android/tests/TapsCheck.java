package com.mundobadipt.autoclicker;

import java.util.ArrayList;
import java.util.HashSet;
import java.util.List;
import java.util.Random;
import java.util.Set;

/**
 * Checks where and when Click and Sequence mode tap (Taps.java), without a phone.
 * Run it from the android folder: javac -d /tmp/taps app/src/main/java/com/mundobadipt/autoclicker/Taps.java tests/TapsCheck.java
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
                if (i > 0) check(p.at.get(i) >= p.at.get(i - 1) + p.taps.get(i - 1).press + Taps.LIFT_MS, "the finger goes up between two taps");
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
        System.out.println(failed == 0 ? "All " + checks + " tap checks passed" : failed + " of " + checks + " tap checks failed");
        if (failed > 0) System.exit(1);
    }

    /** The same sequence, from the start. */
    static Taps.Sequence again(Taps.Sequence q) {
        Taps.Sequence n = new Taps.Sequence();
        n.spots.addAll(q.spots); n.rnd = new Random(3); n.rounds = q.rounds; n.gap = q.gap; n.order = q.order;
        return n;
    }
}
