package com.mundobadipt.autoclicker;

import java.util.ArrayList;
import java.util.List;
import java.util.Random;

/**
 * Decides where and when the taps of Click and Sequence mode land. Plain Java (no Android classes), so it is easy to test.
 *
 * Fast taps are sent in packs: one gesture that holds several taps, each with its own start time. Android then plays the
 * whole pack by itself with exact timing, instead of asking the app again for every tap.
 */
final class Taps {
    /** The finger must be up at least this long between two taps. */
    static final int LIFT_MS = 10;
    /** Taps further apart than this are sent one by one. */
    static final int PACK_GAP_MS = 80;
    /** How long a pack may last, so Stop always feels instant. */
    static final int PACK_MS = 240;
    static final int PACK_MAX = 10;

    /** Ways through an area. */
    static final int RANDOM = 0, ROWS = 1, ZIGZAG = 2;
    /** Orders of a sequence. */
    static final int IN_ORDER = 0, SHUFFLE = 1, THERE_AND_BACK = 2;

    static final class Tap {
        int x, y;
        int press;      // ms the finger is down
        int wait;       // ms from the start of this tap to the start of the next one
        String label;
        Tap() { }
        Tap(int x, int y, int press, int wait) { this.x = x; this.y = y; this.press = press; this.wait = wait; }
    }

    /** Several taps in one gesture. */
    static final class Pack {
        final List<Tap> taps = new ArrayList<>();
        final List<Integer> at = new ArrayList<>();   // when each one starts, from the start of the pack
        int length;     // until the last finger is up
        int next;       // when the next pack starts

        /** How many of the taps were over (finger up again) this long after the pack started. */
        int doneAfter(long ms) {
            int n = 0;
            for (int i = 0; i < taps.size(); i++) if (at.get(i) + taps.get(i).press <= ms) n++;
            return n;
        }
    }

    /** Places a tap must not land on (the floating panel: the run would press its own buttons). */
    interface Blocked { boolean at(int x, int y); }

    interface Source {
        /** The next tap, or null when the run is over. */
        Tap next();
    }

    private Taps() { }

    /** The real time between two taps: a tap can't start before the finger was up. */
    static int period(int interval, int press) { return Math.max(interval, press + LIFT_MS); }

    /**
     * Puts the first tap and the ones that follow it closely into one pack. "ahead" keeps a tap that didn't fit any more
     * for the next pack. Returns null when there are no taps left.
     */
    static Pack pack(Source from, Tap[] ahead, long msLeft) {
        Tap t = ahead[0] != null ? ahead[0] : from.next();
        ahead[0] = null;
        if (t == null) return null;
        Pack p = new Pack();
        int at = 0;
        while (true) {
            p.taps.add(t);
            p.at.add(at);
            p.length = at + t.press;
            at += period(t.wait, t.press);
            p.next = at;
            if (p.next - p.at.get(p.at.size() - 1) > PACK_GAP_MS || p.taps.size() >= PACK_MAX || at >= PACK_MS || at >= msLeft) return p;
            t = from.next();
            if (t == null) return p;
            if (at + t.press > PACK_MS) { ahead[0] = t; return p; }
        }
    }

    // ---------- Click mode ----------

    static final class Click implements Source {
        int x, y, press, interval, extra, spread;
        int maxX = Integer.MAX_VALUE, maxY = Integer.MAX_VALUE;
        long limit;                      // 0: no limit
        int burst, rest;                 // after "burst" taps, rest for "rest" ms (burst 0: never)
        boolean area;
        int ax, ay, aw, ah, path, gap = 60;
        Blocked blocked;
        Random rnd = new Random();
        private long n;
        private int spot;                // place in the rows

        @Override public Tap next() {
            if (limit > 0 && n >= limit) return null;
            Tap t = new Tap();
            if (!place(t)) return null;
            n++;
            t.press = press;
            t.wait = interval + (extra > 0 ? rnd.nextInt(extra + 1) : 0);
            if (burst > 0 && n % burst == 0) t.wait = period(t.wait, press) + rest;
            return t;
        }

        private boolean place(Tap t) {
            if (!area) {
                t.x = clamp(jitter(rnd, x, spread), maxX);
                t.y = clamp(jitter(rnd, y, spread), maxY);
                return true;
            }
            int cols = across(aw, gap), rows = across(ah, gap);
            int tries = path == RANDOM ? 200 : cols * rows;
            for (int i = 0; i < tries; i++) {
                if (path == RANDOM) {
                    t.x = ax + rnd.nextInt(Math.max(1, aw));
                    t.y = ay + rnd.nextInt(Math.max(1, ah));
                } else {
                    int row = spot / cols, col = spot % cols;
                    if (path == ZIGZAG && row % 2 == 1) col = cols - 1 - col;
                    // centered, so the edges of the box get the same margin on both sides
                    t.x = ax + (aw - 1 - (cols - 1) * gap) / 2 + col * gap;
                    t.y = ay + (ah - 1 - (rows - 1) * gap) / 2 + row * gap;
                    spot = (spot + 1) % (cols * rows);
                }
                t.x = clamp(t.x, maxX);
                t.y = clamp(t.y, maxY);
                if (blocked == null || !blocked.at(t.x, t.y)) return true;
            }
            return false;
        }
    }

    /** How many places fit next to each other in this many pixels. */
    static int across(int px, int gap) { return Math.max(1, (Math.max(1, px) - 1) / Math.max(1, gap) + 1); }

    // ---------- Sequence mode ----------

    static final class Spot {
        int x, y, wait, times = 1, press, every = 1, nr;
    }

    static final class Sequence implements Source {
        final List<Spot> spots = new ArrayList<>();
        int extra, spread, rounds, gap, order;
        int maxX = Integer.MAX_VALUE, maxY = Integer.MAX_VALUE;
        Random rnd = new Random();
        int round = -1;                  // the round going on (from 0)
        private final List<Spot> now = new ArrayList<>();
        private int idx, rep;

        @Override public Tap next() {
            if (idx >= now.size() && !nextRound()) return null;
            Spot s = now.get(idx);
            Tap t = new Tap(clamp(jitter(rnd, s.x, spread), maxX), clamp(jitter(rnd, s.y, spread), maxY), s.press, 0);
            t.wait = s.wait + (extra > 0 ? rnd.nextInt(extra + 1) : 0);
            t.label = "Round " + (round + 1) + " · spot " + s.nr + "/" + spots.size();
            if (++rep >= Math.max(1, s.times)) { rep = 0; idx++; }
            if (idx >= now.size() && gap > 0 && (rounds <= 0 || round + 1 < rounds)) t.wait = period(t.wait, t.press) + gap;
            return t;
        }

        /** Gets the next round ready. False when all rounds are done. */
        private boolean nextRound() {
            idx = rep = 0;
            now.clear();
            // Rounds in which no spot has its turn are skipped.
            for (int i = 0; i <= 100000 && now.isEmpty(); i++) {
                round++;
                if (rounds > 0 && round >= rounds) { round = rounds - 1; return false; }
                for (Spot s : spots) if (round % Math.max(1, s.every) == 0) now.add(s);
            }
            if (now.isEmpty()) return false;
            if (order == SHUFFLE) java.util.Collections.shuffle(now, rnd);
            else if (order == THERE_AND_BACK && round % 2 == 1) java.util.Collections.reverse(now);
            return true;
        }
    }

    static int jitter(Random rnd, int v, int spread) { return spread > 0 ? v + rnd.nextInt(spread * 2 + 1) - spread : v; }

    static int clamp(int v, int max) { return Math.max(0, Math.min(max - 1, v)); }
}
