package com.mundobadipt.autoclicker;

/**
 * Finds a small picture inside a screenshot. Plain Java on ARGB pixel arrays (no Android classes), so it is easy to test.
 *
 * How it stays fast on a phone: for each place on the screen it first checks a few sample pixels of the picture and
 * gives up on that place at the first misses. Only places that pass get the full check.
 */
final class Finder {
    /** How exact a match must be: share of pixels that must match, and how far each color channel may be off. */
    static final double[] MIN_MATCH = { 0.80, 0.90, 0.97 };
    static final int[] TOLERANCE = { 48, 36, 20 };

    static final class Tpl {
        final int w, h;
        final int[] px;
        final int[] sample;     // pixel indexes checked first
        final int[] grid;       // pixel indexes of the full check
        Tpl(int[] px, int w, int h) {
            this.px = px; this.w = w; this.h = h;
            grid = pick(w, h, 24);
            sample = pickSamples(px, w, h);
        }
    }

    /** Evenly spread pixel indexes, at most n x n of them. */
    private static int[] pick(int w, int h, int n) {
        int cols = Math.min(w, n), rows = Math.min(h, n);
        int[] out = new int[cols * rows];
        int k = 0;
        for (int r = 0; r < rows; r++) {
            int y = rows == 1 ? h / 2 : r * (h - 1) / (rows - 1);
            for (int c = 0; c < cols; c++) {
                int x = cols == 1 ? w / 2 : c * (w - 1) / (cols - 1);
                out[k++] = y * w + x;
            }
        }
        return out;
    }

    /** 12 sample pixels from a grid away from the edges, the most unusual colors first (they rule out places fastest). */
    private static int[] pickSamples(int[] px, int w, int h) {
        int[] cand = new int[36];
        int k = 0;
        for (int r = 0; r < 6; r++)
            for (int c = 0; c < 6; c++) {
                int x = (int) Math.round((c + 1) * (w - 1) / 7.0), y = (int) Math.round((r + 1) * (h - 1) / 7.0);
                cand[k++] = y * w + x;
            }
        // average color of the picture
        long sr = 0, sg = 0, sb = 0;
        for (int i : cand) { int p = px[i]; sr += (p >> 16) & 255; sg += (p >> 8) & 255; sb += p & 255; }
        int ar = (int) (sr / cand.length), ag = (int) (sg / cand.length), ab = (int) (sb / cand.length);
        int[] far = new int[cand.length];
        for (int i = 0; i < cand.length; i++) far[i] = diff(px[cand[i]], ar, ag, ab);
        int n = Math.min(12, cand.length);
        int[] out = new int[n];
        boolean[] used = new boolean[cand.length];
        for (int j = 0; j < n; j++) {
            int best = -1;
            for (int i = 0; i < cand.length; i++) if (!used[i] && (best < 0 || far[i] > far[best])) best = i;
            used[best] = true;
            out[j] = cand[best];
        }
        return out;
    }

    private static int diff(int p, int r, int g, int b) {
        return Math.max(Math.abs(((p >> 16) & 255) - r), Math.max(Math.abs(((p >> 8) & 255) - g), Math.abs((p & 255) - b)));
    }

    private static boolean near(int a, int b, int tol) {
        return Math.abs(((a >> 16) & 255) - ((b >> 16) & 255)) <= tol
                && Math.abs(((a >> 8) & 255) - ((b >> 8) & 255)) <= tol
                && Math.abs((a & 255) - (b & 255)) <= tol;
    }

    /**
     * Looks for the picture on the screen. Returns { x, y, score in % } of its top left corner for the best place,
     * or null if no place matches well enough. exact: 0 loose, 1 normal, 2 exact.
     */
    static int[] find(int[] scr, int sw, int sh, Tpl t, int exact) {
        if (t.w > sw || t.h > sh || t.w < 2 || t.h < 2) return null;
        exact = Math.max(0, Math.min(2, exact));
        double minMatch = MIN_MATCH[exact];
        int tol = TOLERANCE[exact];
        int[] s = t.sample, g = t.grid, tp = t.px;
        int sampleMiss = Math.max(1, (int) Math.ceil(s.length * (1 - minMatch) * 2));
        int gridMiss = (int) Math.floor(g.length * (1 - minMatch));
        // sample offsets inside the screen array (template index -> screen offset)
        int[] so = new int[s.length], go = new int[g.length];
        for (int i = 0; i < s.length; i++) so[i] = (s[i] / t.w) * sw + s[i] % t.w;
        for (int i = 0; i < g.length; i++) go[i] = (g[i] / t.w) * sw + g[i] % t.w;
        int bestScore = -1, bx = 0, by = 0;
        for (int y = 0; y + t.h <= sh; y++) {
            int row = y * sw;
            for (int x = 0; x + t.w <= sw; x++) {
                int base = row + x;
                int miss = 0;
                for (int i = 0; i < s.length; i++)
                    if (!near(scr[base + so[i]], tp[s[i]], tol) && ++miss > sampleMiss) break;
                if (miss > sampleMiss) continue;
                miss = 0;
                for (int i = 0; i < g.length; i++)
                    if (!near(scr[base + go[i]], tp[g[i]], tol) && ++miss > gridMiss) break;
                if (miss > gridMiss) continue;
                int score = (int) Math.round(100.0 * (g.length - miss) / g.length);
                if (score > bestScore) {
                    bestScore = score; bx = x; by = y;
                    if (score >= 99) return new int[] { bx, by, bestScore };
                }
            }
        }
        return bestScore < 0 ? null : new int[] { bx, by, bestScore };
    }
}
