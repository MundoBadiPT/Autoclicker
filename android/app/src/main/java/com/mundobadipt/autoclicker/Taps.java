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
    /** Fingers on the beat grid stay down this long at most, so Stop never has to wait long for them. */
    static final int MAX_HOLD_MS = 10000;

    /** Ways through an area. */
    static final int RANDOM = 0, ROWS = 1, ZIGZAG = 2;
    /** Orders of a sequence. */
    static final int IN_ORDER = 0, SHUFFLE = 1, THERE_AND_BACK = 2, ONE_OF_THEM = 3, ON_BEAT = 4;
    /** When a spot plays: in its turn, once at the start, once at the end, or on its own clock (between the others). */
    static final int IN_TURN = 0, AT_START = 1, AT_END = 2, ON_CLOCK = 3;
    /** What a spot does with its picture. */
    static final int NO_PICTURE = 0, TAP_PICTURE = 1, IF_SEEN = 2, IF_NOT_SEEN = 3;

    static final class Tap {
        int x, y;
        int press;      // ms the finger is down
        int wait;       // ms from the start of this tap to the start of the next one
        String label;
        boolean slide;  // the finger moves on to x2, y2 while it's down
        int x2, y2;
        List<Tap> with; // more fingers that go down at the same moment, or "after" ms later
        int after;
        Spot spot;      // Sequence mode: where it comes from
        long start;     // when it should start, on the sequence's clock
        long lookingSince = -1;   // looking for its picture since then (-1: not yet)
        private Unit unit;
        private long mine, gap;   // ms from its start until its own next one, and how much of that is the pause between rounds
        private long then = -1;   // on the beat: when the next one is, no matter when this one really was
        Tap() { }
        Tap(int x, int y, int press, int wait) { this.x = x; this.y = y; this.press = press; this.wait = wait; }

        int fingers() { return with == null ? 1 : 1 + with.size(); }

        /** Until the last finger is up. */
        int length() {
            int n = press;
            if (with != null) for (Tap t : with) n = Math.max(n, t.after + t.press);
            return n;
        }

        /** Its picture has to be looked for first. */
        boolean looks() { return spot != null && spot.look != NO_PICTURE; }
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
            for (int i = 0; i < taps.size(); i++) if (at.get(i) + taps.get(i).length() <= ms) n++;
            return n;
        }

        /** The fingers of the first n taps. */
        int fingers(int n) {
            int f = 0;
            for (int i = 0; i < n; i++) f += taps.get(i).fingers();
            return f;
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
        int at = 0, fingers = 0;
        while (true) {
            p.taps.add(t);
            p.at.add(at);
            fingers += t.fingers();
            p.length = at + t.length();
            at += period(t.wait, t.length());
            p.next = at;
            if (t.looks()) return p;   // it only happens once its picture was looked for
            if (p.next - p.at.get(p.at.size() - 1) > PACK_GAP_MS || fingers >= PACK_MAX || at >= PACK_MS || at >= msLeft) return p;
            t = from.next();
            if (t == null) return p;
            at = p.next = (int) Math.max(at, t.start - p.taps.get(0).start);   // on the beat, a step can be left out (by its chance)
            if (t.looks() || at + t.length() > PACK_MS || fingers + t.fingers() > PACK_MAX) { ahead[0] = t; return p; }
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
        boolean off;
        int waitMax;             // a random wait between wait and this (0: always wait)
        int chance = 100;        // percent of its turns
        int when = IN_TURN;
        int clock = 10;          // ON_CLOCK: seconds from one time to the next
        boolean together;        // pressed at the same moment as the spot before it
        boolean slide;
        int x2, y2;
        int look = NO_PICTURE;
        String name;
        String beat = "";        // its line on the beat grid (see Beat)
    }

    /** Spots pressed at the same moment (mostly just one). The first one says when, how often and how long to wait. */
    private static final class Unit {
        final List<Spot> spots = new ArrayList<>();
        long due, began;         // on its own clock: when it goes on, and when it began this time
        int rep;
        Tap again;               // still looking for its picture
        Spot first() { return spots.get(0); }
    }

    /**
     * Decides what comes next with its own clock: every track (the rounds, and each spot on its own clock) knows when it
     * wants to go on, and the one that's due first is next. Times are ms since the run began.
     */
    static final class Sequence implements Source {
        private static final int START = 0, ROUNDS = 1, END = 2, OVER = 3;
        private static final long NEVER = Long.MAX_VALUE / 4;

        final List<Spot> spots = new ArrayList<>();
        int extra, spread, rounds, gap, order;
        long limit;                      // ms until the rounds end (0: no limit)
        double speed = 1;                // all waits get this much shorter
        int beatMs = 200, beatSteps = 16;    // ON_BEAT: a round is the whole song
        String beatSong = "A";
        int late;                        // steps that were over before the phone got to them
        int maxX = Integer.MAX_VALUE, maxY = Integer.MAX_VALUE;
        Random rnd = new Random();
        int round = -1;                  // the round going on (from 0)
        private List<Unit> starts, turns, ends, clocks;
        private int part = START;
        private final List<Unit> now = new ArrayList<>();
        private int idx, rep;
        private Tap again;               // the rounds: still looking for its picture
        private long at;                 // when the next tap starts
        private long due;                // when the rounds go on
        private final List<Spot> lines = new ArrayList<>();   // on the beat: the spots with a line
        private double began;            // when this round began
        private int cell, cells;         // the step it's at, and how many a round has
        private boolean onGrid;          // there's something on the grid to play

        /** Puts the spots that are pressed together into units, and those into the parts they play in. */
        private void arrange() {
            starts = new ArrayList<>(); turns = new ArrayList<>(); ends = new ArrayList<>(); clocks = new ArrayList<>();
            Unit u = null;
            boolean joins = false;       // is there a spot before this one that it belongs to? (it may be off)
            for (Spot s : spots) {
                if (!s.together || !joins || (u != null && u.spots.size() >= PACK_MAX)) u = null;
                joins = true;
                if (s.off) continue;
                if (u == null && order == ON_BEAT && s.when == IN_TURN) {
                    if (s.look == NO_PICTURE) lines.add(s);   // looking for a picture takes too long to stay on the beat
                    joins = false;
                    continue;
                }
                if (u == null) {
                    u = new Unit();
                    (s.when == AT_START ? starts : s.when == AT_END ? ends : s.when == ON_CLOCK ? clocks : turns).add(u);
                }
                u.spots.add(s);
            }
            now.addAll(starts);
        }

        /** The real time, now and then: when the run is behind (it had to look for a picture, or the phone was busy), it goes on from here. */
        void sync(long real) { if (real > at + 60) at = real; }

        /** When the next tap starts, on the real clock. */
        long nextAt() { return Math.max(at, earliest()); }

        private long earliest() {
            long t = due;
            if (part == ROUNDS) {
                for (Unit u : clocks) t = Math.min(t, u.due);
                if (limit > 0) t = Math.min(t, limit);
            }
            return t;
        }

        @Override public Tap next() {
            if (turns == null) arrange();
            while (part != OVER) {
                at = Math.max(at, earliest());
                if (part == ROUNDS && limit > 0 && at >= limit) { finish(); continue; }
                Unit c = null;
                if (part == ROUNDS) for (Unit u : clocks) if (u.due <= at && (c == null || u.due < c.due)) c = u;
                if (c != null) {
                    if (c.again != null) { Tap t = c.again; c.again = null; place(t, at); return t; }
                    if (c.rep == 0) c.began = at;
                    Tap t = make(c, true);
                    if (++c.rep >= Math.max(1, c.first().times)) { c.rep = 0; t.mine = Math.max(t.mine, c.began + untilTurn(c) - at); }
                    place(t, at);
                    return t;
                }
                if (part == ROUNDS && onGrid) { Tap t = beat(); if (t == null) continue; place(t, at); return t; }
                if (again != null) { Tap t = again; again = null; place(t, at); return t; }
                if (idx >= now.size() && !nextRound()) continue;
                if (idx >= now.size()) continue;
                Unit u = now.get(idx);
                Tap t = make(u, false);
                if (++rep >= Math.max(1, u.first().times)) { rep = 0; idx++; }
                if (part == ROUNDS && idx >= now.size() && gap > 0 && (rounds <= 0 || round + 1 < rounds)) { t.gap = Math.round(gap / speed); t.mine += t.gap; }
                place(t, at);
                return t;
            }
            return null;
        }

        private double step() { return Math.max(Beat.MIN_MS, beatMs / speed); }

        /** The steps a spot's tap takes that starts on this step of the round (0: none starts here). */
        private int hit(Spot s, int c) {
            return round % Math.max(1, s.every) != 0 ? 0 : Beat.length(s.beat, beatSong.charAt(c / beatSteps) - 'A', beatSteps, c % beatSteps);
        }

        private boolean any(int c) { for (Spot s : lines) if (hit(s, c) > 0) return true; return false; }

        /**
         * The next tap on the beat grid, or null when it isn't time yet (or it's over). Every step is counted from the start of
         * the round, so it never drifts. Android can't add a finger to a gesture that's going on, so what starts while another
         * finger is still down goes in the same tap, with its own start.
         */
        private Tap beat() {
            double step = step();
            if (cell >= cells) {
                if (rounds > 0 && round + 1 >= rounds) { finish(); return null; }
                began = round < 0 ? at : began + cells * step + gap / speed;
                if (at > began + cells * step) began = at;   // the phone was busy for a whole round
                round++;
                cell = 0;
            }
            while (cell < cells && !any(cell)) cell++;
            due = Math.round(began + cell * step + (cell >= cells && gap > 0 && (rounds <= 0 || round + 1 < rounds) ? gap / speed : 0));
            if (cell >= cells || due > at) return null;
            if (at - due >= step) { late++; cell++; return null; }   // too late: the next step is already due
            int from = cell;
            Tap first = null;
            for (; cell < cells; cell++) {
                int after = (int) Math.round((cell - from) * step);
                if (cell > from && after >= first.length() + LIFT_MS) break;
                List<Tap> now = new ArrayList<>();
                for (Spot s : lines) {
                    int n = hit(s, cell);
                    if (n == 0 || !lucky(s)) continue;
                    int own = cell + 1;                          // its finger is up again before its own next tap
                    while (own < cells && hit(s, own) == 0) own++;
                    Tap t = finger(s);
                    t.after = after;
                    t.press = (int) Math.max(1, Math.min(n > 1 ? n * step - LIFT_MS : s.press, Math.min(MAX_HOLD_MS, (own - cell) * step - LIFT_MS)));
                    now.add(t);
                }
                if (now.isEmpty()) { if (first == null) { cell++; return null; } continue; }
                if (first != null && (first.fingers() + now.size() > PACK_MAX || after > MAX_HOLD_MS)) {   // no room: those that are down go up first
                    cut(first, after - LIFT_MS);
                    break;
                }
                for (Tap t : now) {
                    if (first == null) { first = t; continue; }
                    if (first.fingers() >= PACK_MAX) break;
                    if (first.with == null) first.with = new ArrayList<>();
                    first.with.add(t);
                }
            }
            int next = cell;
            while (next < cells && !any(next)) next++;
            first.then = Math.round(began + next * step);
            Spot s = first.spot;
            first.label = "Round " + (round + 1) + " · " + (first.with != null ? first.fingers() + " fingers" : s.name != null && !s.name.isEmpty() ? s.name : "spot " + s.nr);
            return first;
        }

        private static void cut(Tap t, int end) {
            t.press = Math.max(1, Math.min(t.press, end - t.after));
            if (t.with != null) for (Tap w : t.with) cut(w, end);
        }

        /** ms from one time of a spot on its own clock to the next. The times its chance leaves out are in it. */
        private long untilTurn(Unit u) {
            long ms = 0;
            do ms += Math.max(1, u.first().clock) * 1000L; while (!lucky(u.first()) && ms < 100000000);
            return ms;
        }

        private boolean lucky(Spot s) { return s.chance >= 100 || rnd.nextInt(100) < s.chance; }

        private Tap make(Unit u, boolean clock) {
            Tap t = finger(u.first());
            for (int i = 1; i < u.spots.size(); i++) {
                if (t.with == null) t.with = new ArrayList<>();
                t.with.add(finger(u.spots.get(i)));
            }
            Spot s = u.first();
            double wait = s.wait + (s.waitMax > s.wait ? rnd.nextInt(s.waitMax - s.wait + 1) : 0) + (extra > 0 ? rnd.nextInt(extra + 1) : 0);
            t.unit = clock ? u : null;
            t.mine = Math.max(Math.round(wait / speed), t.length() + LIFT_MS);
            String name = s.name != null && !s.name.isEmpty() ? s.name : "spot " + s.nr + "/" + spots.size();
            t.label = part == START ? "Start · " + name : part == END ? "End · " + name : "Round " + (round + 1) + " · " + name;
            return t;
        }

        private Tap finger(Spot s) {
            int dx = jitter(rnd, 0, spread), dy = jitter(rnd, 0, spread);
            Tap t = new Tap(clamp(s.x + dx, maxX), clamp(s.y + dy, maxY), s.press, 0);
            if (s.slide) { t.slide = true; t.x2 = clamp(s.x2 + dx, maxX); t.y2 = clamp(s.y2 + dy, maxY); }
            t.spot = s;
            return t;
        }

        /** The tap starts at this time: works out when everything goes on after it. */
        void place(Tap t, long when) {
            at = t.start = when;
            wake(t, t.then >= 0 ? t.then : when + t.mine);
            long next = Math.max(when + t.length() + LIFT_MS, earliest());
            t.wait = (int) Math.min(Integer.MAX_VALUE / 2, next - when);
            at = next;
        }

        private void wake(Tap t, long when) { if (t.unit != null) t.unit.due = when; else due = when; }

        /** Its picture isn't there yet: comes back with the same tap after this many ms. Others can go meanwhile. */
        void later(Tap t, long real, int ms) {
            if (t.unit != null) t.unit.again = t; else again = t;
            at = real;
            wake(t, real + ms);
        }

        /** Its picture never came: goes on without this tap and its wait (a spot on its own clock waits for its next time). */
        void skip(Tap t, long real) {
            at = real;
            if (t.unit != null) { t.unit.rep = 0; wake(t, Math.max(real, t.unit.began + untilTurn(t.unit))); }
            else wake(t, real + t.gap);
        }

        private void finish() {
            part = END;
            now.clear();
            now.addAll(ends);
            idx = rep = 0;
            again = null;
            due = at;
        }

        /** Gets the next round ready (or the next part). False when there is nothing in it. */
        private boolean nextRound() {
            idx = rep = 0;
            now.clear();
            if (part == END) { part = OVER; return false; }
            if (part == START) {
                part = ROUNDS;
                for (Unit u : clocks) u.due = at + (lucky(u.first()) ? 0 : untilTurn(u));
                if (order == ON_BEAT) {
                    cells = cell = beatSong.length() * beatSteps;
                    round = 0;                                    // for "every so many rounds": round 0 has them all
                    for (int c = 0; c < cells && !onGrid; c++) onGrid = any(c);
                    round = -1;
                    if (onGrid) return false;
                }
                if (turns.isEmpty() && !clocks.isEmpty()) { round = 0; due = NEVER; }   // they are the run
                if (!clocks.isEmpty()) return false;
            }
            if (turns.isEmpty()) { finish(); return false; }
            // Rounds in which no spot has its turn are skipped.
            for (int i = 0; i <= 100000 && now.isEmpty(); i++) {
                round++;
                if (rounds > 0 && round >= rounds) { round = rounds - 1; finish(); return false; }
                for (Unit u : turns) {
                    Spot s = u.first();
                    if (round % Math.max(1, s.every) == 0 && lucky(s)) now.add(u);
                }
            }
            if (now.isEmpty()) { finish(); return false; }
            if (order == SHUFFLE) java.util.Collections.shuffle(now, rnd);
            else if (order == THERE_AND_BACK && round % 2 == 1) java.util.Collections.reverse(now);
            else if (order == ONE_OF_THEM) { Unit u = now.get(rnd.nextInt(now.size())); now.clear(); now.add(u); }
            return true;
        }
    }

    static int jitter(Random rnd, int v, int spread) { return spread > 0 ? v + rnd.nextInt(spread * 2 + 1) - spread : v; }

    static int clamp(int v, int max) { return Math.max(0, Math.min(max - 1, v)); }
}
