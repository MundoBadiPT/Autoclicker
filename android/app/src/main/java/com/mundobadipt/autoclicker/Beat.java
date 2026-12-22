package com.mundobadipt.autoclicker;

import java.util.Arrays;
import java.util.List;

/**
 * The beat grid of a sequence. Every spot has a line with up to four patterns (A to D) of up to 16 steps, kept as text:
 * "x" is a tap on that step, "-" right after it keeps the finger down, "." is a rest, "/" goes to the next pattern.
 * "x...x---" is a tap, a rest of three, and a finger that stays down for four steps. The same as in the Windows app.
 * Plain Java, so it is easy to test.
 */
final class Beat {
    static final int PATTERNS = 4, MAX_STEPS = 16, MAX_SONG = 16;
    static final int MIN_MS = 30, MAX_MS = 5000;
    static final int[] STEPS = { 8, 16 };

    private Beat() { }

    /** One pattern of a line as 16 characters. */
    private static char[] row(String beat, int pattern) {
        char[] row = new char[MAX_STEPS];
        Arrays.fill(row, '.');
        String[] parts = (beat == null ? "" : beat).split("/", -1);
        if (pattern < 0 || pattern >= parts.length || pattern >= PATTERNS) return row;
        char last = '.';
        for (int i = 0; i < Math.min(MAX_STEPS, parts[pattern].length()); i++) {
            char c = parts[pattern].charAt(i);
            if (c != 'x' && !(c == '-' && last != '.')) c = '.';   // nothing to hold: a rest
            row[i] = last = c;
        }
        return row;
    }

    private static String with(String beat, int pattern, char[] row) {
        StringBuilder b = new StringBuilder();
        int keep = 0;
        for (int p = 0; p < PATTERNS; p++) {
            String t = new String(p == pattern ? row : row(beat, p)).replaceAll("\\.+$", "");
            if (p > 0) b.append('/');
            b.append(t);
            if (!t.isEmpty()) keep = b.length();
        }
        b.setLength(keep);
        return b.toString();
    }

    /** The same line in its shortest form (what's saved). */
    static String tidy(String beat) { return with(beat, 0, row(beat, 0)); }

    static String tidySong(String s) {
        StringBuilder b = new StringBuilder();
        for (char c : (s == null ? "" : s).toCharArray()) if (c >= 'A' && c < 'A' + PATTERNS && b.length() < MAX_SONG) b.append(c);
        return b.length() == 0 ? "A" : b.toString();
    }

    /** How many steps the tap that starts here takes (0: none starts here). It ends with the pattern. */
    static int length(String beat, int pattern, int steps, int step) {
        if (step < 0 || step >= steps) return 0;
        char[] row = row(beat, pattern);
        if (row[step] != 'x') return 0;
        int n = 1;
        while (step + n < steps && row[step + n] == '-') n++;
        return n;
    }

    /** Where the tap that covers this step starts (-1: a rest). */
    static int startOf(String beat, int pattern, int step) {
        char[] row = row(beat, pattern);
        if (step < 0 || step >= MAX_STEPS || row[step] == '.') return -1;
        while (step > 0 && row[step] == '-') step--;
        return step;
    }

    /** Puts a tap on a step, len steps long. What it covers goes, and one it cuts into gets shorter. */
    static String put(String beat, int pattern, int steps, int step, int len) {
        if (step < 0 || step >= steps) return tidy(beat);
        char[] row = row(beat, pattern);
        len = Math.max(1, Math.min(len, steps - step));
        for (int i = 0; i < len; i++) row[step + i] = i == 0 ? 'x' : '-';
        for (int i = step + len; i < MAX_STEPS && row[i] == '-'; i++) row[i] = '.';
        return with(beat, pattern, row);
    }

    /** Takes away the tap that covers this step. */
    static String erase(String beat, int pattern, int step) {
        int at = startOf(beat, pattern, step);
        if (at < 0) return tidy(beat);
        char[] row = row(beat, pattern);
        row[at] = '.';
        for (int i = at + 1; i < MAX_STEPS && row[i] == '-'; i++) row[i] = '.';
        return with(beat, pattern, row);
    }

    static String clear(String beat, int pattern) { return with(beat, pattern, row("", 0)); }
    static String copy(String beat, int from, int to) { return with(beat, to, row(beat, from)); }

    static boolean any(String beat, int pattern) { return new String(row(beat, pattern)).indexOf('x') >= 0; }

    /** So many taps, spread as evenly as the steps allow, starting "from" steps later. */
    static String spread(String beat, int pattern, int steps, int hits, int from) {
        String b = clear(beat, pattern);
        hits = Math.max(0, Math.min(steps, hits));
        for (int k = 0; k < hits; k++) b = put(b, pattern, steps, (k * steps / hits + from) % steps, 1);
        return b;
    }

    /** Turns the pattern around by some steps: what falls off at one end comes back at the other. */
    static String shift(String beat, int pattern, int steps, int by) {
        String b = clear(beat, pattern);
        for (int s = 0; s < steps; s++) {
            int n = length(beat, pattern, steps, s);
            if (n > 0) b = put(b, pattern, steps, ((s + by) % steps + steps) % steps, n);
        }
        return b;
    }

    /** Beats a minute, with four steps to a beat. */
    static int bpm(int stepMs) { return Math.round(15000f / Math.max(1, stepMs)); }

    /** The step that a tapped rhythm asks for (0: not enough taps yet). One tap is one beat of four steps. */
    static int stepOf(List<Long> taps) {
        int n = taps.size();
        if (n < 3) return 0;
        long[] gaps = new long[n - 1];
        for (int i = 1; i < n; i++) gaps[i - 1] = taps.get(i) - taps.get(i - 1);
        Arrays.sort(gaps);
        long mid = gaps[gaps.length / 2], sum = 0;
        int count = 0;
        for (long g : gaps) if (Math.abs(g - mid) <= mid * 0.35) { sum += g; count++; }
        return count == 0 || sum <= 0 ? 0 : fit(Math.round(sum / 4.0 / count));
    }

    static int fit(long ms) { return (int) Math.max(MIN_MS, Math.min(MAX_MS, ms)); }

    /** Steps, step time and song that fit taps at these times (ms, from the start of a round of "total" ms). lines gets each spot's line. */
    static final class Fit { int steps = 16, ms = 200; String song = "A"; String[] lines; }

    /** Puts one round on the grid the way it plays now. hits: spot, when, how long it's held (0: a tap). Takes the smallest grid that fits well. */
    static Fit from(List<long[]> hits, long total, int spots) {
        Fit f = new Fit();
        f.lines = new String[spots];
        Arrays.fill(f.lines, "");
        if (hits.isEmpty() || total <= 0) return f;
        int best = 0;
        double bestCost = Double.MAX_VALUE;
        for (int count : new int[] { 8, 16, 32, 48, 64 }) {
            double step = (double) total / count;
            if (step < MIN_MS && best > 0) break;
            java.util.Set<Long> used = new java.util.HashSet<>();
            double off = 0;
            int lost = 0;
            for (long[] h : hits) {
                long at = Math.min(count - 1, Math.round(h[1] / step));
                off = Math.max(off, Math.abs(h[1] - at * step) / step);
                if (!used.add(h[0] * 1000 + at)) lost++;
            }
            double cost = off + 3.0 * lost + Math.log(count) * 0.07;   // a small grid is easier to read
            if (cost < bestCost) { bestCost = cost; best = count; }
            if (lost == 0 && off <= 0.12) { best = count; break; }
        }
        f.steps = Math.min(MAX_STEPS, best);
        f.ms = fit(Math.round((double) total / best));
        f.song = "ABCD".substring(0, best / f.steps);
        for (long[] h : hits) {
            int at = (int) Math.min(best - 1, Math.round(h[1] * (double) best / total)), p = at / f.steps, s = at % f.steps, k = (int) h[0];
            if (startOf(f.lines[k], p, s) < 0) f.lines[k] = put(f.lines[k], p, f.steps, s, h[2] > 0 ? (int) Math.max(1, Math.round((double) h[2] / f.ms)) : 1);
        }
        return f;
    }
}
