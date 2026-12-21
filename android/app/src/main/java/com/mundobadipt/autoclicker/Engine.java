package com.mundobadipt.autoclicker;

import android.accessibilityservice.AccessibilityService;
import android.accessibilityservice.GestureDescription;
import android.graphics.Path;
import android.graphics.Point;
import android.os.Build;
import android.os.Handler;
import android.os.Looper;
import android.os.SystemClock;

import java.util.ArrayList;
import java.util.List;
import java.util.Random;

/**
 * Runs the taps. Each tap or swipe is sent with dispatchGesture, and the next one waits until Android says the
 * last one finished (a new gesture would cancel the one still going). Everything runs on the main thread.
 */
final class Engine {
    /** The fastest gap between two taps. Faster than this, phones drop taps or lag. */
    static final int MIN_GAP_MS = 10;
    static final int DOUBLE_GAP_MS = 80;
    private static final int GLOBAL_ACTION_WAIT = 350;
    /** Android allows about 3 screenshots a second (333 ms apart). */
    private static final int SHOT_GAP_MS = 360;

    /** A step that starts this late is still counted from its planned time. */
    private static final int CATCH_UP_MS = 60;

    interface Listener { void onEngine(); }

    private final ClickService svc;
    private final Handler h = new Handler(Looper.getMainLooper());
    private final Random rnd = new Random();
    Listener listener;

    boolean running;
    int mode;
    long taps;
    long startedAt;
    String status = "";
    String lastResult = "";

    // what this run uses (copied at start, so edits in the app don't change a run halfway)
    private Store cfg;
    private final List<Store.Step> steps = new ArrayList<>();
    private int rounds, gap;
    private int round, idx, rep, fails;
    private Taps.Source source;                    // Click and Sequence mode: where the taps come from
    private final Taps.Tap[] ahead = new Taps.Tap[1];
    private Taps.Pack pack;                        // the taps going on right now
    private long packAt;
    private long due;                              // when the next step should start, so small delays don't add up (0: whenever)
    private int seq;          // id of the current wait; callbacks from older gestures are ignored
    private Looker looker;    // Picture mode
    private long lastSeen;
    private int shotFails;

    // reactions (Macro mode): while the macro runs, look for their pictures and do what they say
    /** A picture seen longer ago than this may have moved: look again instead of reacting to it. */
    private static final int STALE_MS = 1500;
    private static final class React { Store.When w; final List<Store.Step> steps = new ArrayList<>(); }
    private final List<React> reacts = new ArrayList<>();
    private int watchEvery;
    private Looker.Hit pending;   // seen, and waiting for the current tap to end
    private long pendingAt;
    private React cur;            // the reaction going on now (the macro is paused meanwhile)
    private int rIdx, rRep;
    private boolean rested;
    private long waitEnd;         // when the macro's current wait is over (0: it isn't waiting)
    int reactions;

    Engine(ClickService svc) { this.svc = svc; }

    /** Starts a run. Returns an error to show, or null. */
    String start(Store s, int mode) {
        stop(null);
        cfg = s;
        this.mode = mode;
        source = null;
        ahead[0] = null;
        pack = null;
        due = 0;
        steps.clear();
        reacts.clear();
        pending = null;
        cur = null;
        waitEnd = 0;
        shotFails = reactions = 0;
        round = idx = rep = fails = 0;
        taps = 0;
        if (mode == Store.MODE_CLICK) {
            source = clicks(s);
        } else if (mode == Store.MODE_SEQUENCE) {
            Taps.Sequence q = sequence(s);
            if (q.spots.isEmpty()) return "Add a spot in the Sequence tab first.";
            source = q;
        } else if (mode == Store.MODE_MACRO) {
            Store.Macro m = s.macro();
            for (Store.Step st : m.steps) if (!st.off) steps.add(st.copy());
            if (steps.isEmpty()) return "This macro has no steps yet.";
            rounds = m.repeat; gap = m.gap;
            String err = loadReactions(m);
            if (err != null) return err;
        } else if (mode == Store.MODE_PICTURE) {
            if (Build.VERSION.SDK_INT < 30) return "Picture mode needs Android 11 or newer.";
            looker = new Looker(svc, s.pics, false);
            if (looker.count() == 0) { looker.close(); looker = null; return "Capture a picture in the Picture tab first."; }
        }
        running = true;
        startedAt = lastSeen = SystemClock.uptimeMillis();
        status = mode == Store.MODE_PICTURE ? "Looking" : "Running";
        changed();
        if (!reacts.isEmpty()) watch(0);
        step();
        return null;
    }

    /** True while a macro with reactions runs: nothing of ours may cover the screen it looks at. */
    boolean watching() { return running && !reacts.isEmpty(); }

    /** Gets the macro's reactions ready. Returns an error to show, or null. */
    private String loadReactions(Store.Macro m) {
        if (Build.VERSION.SDK_INT < 30) return null;   // the app says so on the Reactions card
        List<Store.Pic> pics = new ArrayList<>();
        for (int i = 0; i < m.whens.size(); i++) {
            Store.When w = m.whens.get(i);
            if (w.off) continue;
            String name = "Reaction " + (i + 1);
            String err = null;
            React r = new React();
            r.w = w.copy();
            if (w.pic == null || !Store.picFile(svc, w.pic).isFile()) err = name + " has no picture. Pick one, or turn it off.";
            else if (w.act == Store.WHEN_PLAY) {
                if (w.play != null) for (Store.Step st : w.play.steps) if (!st.off) r.steps.add(st.copy());
                if (w.play == null) err = name + " has no macro to play. Pick one, or turn it off.";
                else if (r.steps.isEmpty()) err = name + " plays \"" + w.play.name + "\", which has no steps yet.";
            }
            if (err != null) { reacts.clear(); return err; }
            reacts.add(r);
            pics.add(w.pic);
        }
        if (reacts.isEmpty()) return null;
        watchEvery = Math.max(400, m.watch);
        looker = new Looker(svc, pics, true);
        if (looker.count() != reacts.size()) {
            looker.close();
            looker = null;
            reacts.clear();
            return "A reaction's picture can't be opened. Capture it again.";
        }
        return null;
    }

    void stop(String why) {
        if (!running) return;
        running = false;
        dropUnfinished();
        seq++;
        h.removeCallbacksAndMessages(null);
        if (looker != null) { looker.close(); looker = null; }
        lastResult = why != null ? why : "Stopped after " + taps + (taps == 1 ? " tap" : " taps");
        if (reactions > 0) lastResult += " · reacted " + reactions + "×";
        status = lastResult;
        if (cfg != null) cfg.totalTaps += taps;
        changed();
    }

    long elapsed() { return running ? SystemClock.uptimeMillis() - startedAt : 0; }

    private void changed() { if (listener != null) listener.onEngine(); }

    // ---------- the loop ----------

    private void step() {
        if (!running) return;
        switch (mode) {
            case Store.MODE_MACRO: stepMacro(); break;
            case Store.MODE_PICTURE: stepPicture(); break;
            default: stepTaps(); break;
        }
    }

    private Taps.Source clicks(Store s) {
        Taps.Click c = new Taps.Click();
<<<<<<< HEAD
        int[] pt = svc.clickSpot(s);
        c.x = pt[0]; c.y = pt[1];
        c.maxX = svc.screenW(); c.maxY = svc.screenH();
=======
>>>>>>> origin/main
        c.press = s.tapType == 2 ? s.holdMs : s.tapType == 1 ? s.pressMs * 2 + DOUBLE_GAP_MS : s.pressMs;
        c.interval = s.intervalMs(); c.extra = s.randomMs; c.spread = s.spread;
        c.limit = s.stopMode == 1 ? s.stopCount : 0;
        if (s.breaks) { c.burst = s.breakAfter; c.rest = s.breakMs; }
        if (s.hasArea()) {
            c.area = true;
            c.ax = s.areaX; c.ay = s.areaY; c.aw = s.areaW; c.ah = s.areaH;
            c.path = s.areaPath; c.gap = s.areaGap;
            c.blocked = svc::onOurWindow;
        }
        return c;
    }

    private Taps.Sequence sequence(Store s) {
        Taps.Sequence q = new Taps.Sequence();
        for (int i = 0; i < s.spots.size(); i++) {
            Store.Spot p = s.spots.get(i);
            if (p.off) continue;
            Taps.Spot t = new Taps.Spot();
            t.x = p.x; t.y = p.y; t.wait = p.wait; t.times = p.times; t.every = p.every;
            t.press = p.press > 0 ? p.press : s.pressMs;
            t.nr = q.spots.size() + 1;
            q.spots.add(t);
        }
        q.extra = s.randomMs; q.spread = s.spread; q.rounds = s.seqRounds; q.gap = s.seqGap; q.order = s.seqOrder;
<<<<<<< HEAD
        q.maxX = svc.screenW(); q.maxY = svc.screenH();
        return q;
    }

=======
        return q;
    }

    /** The phone may have been turned: taps stay on the screen, and without a picked spot in the middle of it. */
    private void fitScreen() {
        Point size = svc.screen();
        if (source instanceof Taps.Click) {
            Taps.Click c = (Taps.Click) source;
            int[] pt = svc.clickSpot(cfg);
            c.x = pt[0]; c.y = pt[1];
            c.maxX = size.x; c.maxY = size.y;
        } else {
            Taps.Sequence q = (Taps.Sequence) source;
            q.maxX = size.x; q.maxY = size.y;
        }
    }

>>>>>>> origin/main
    /** Click and Sequence mode: sends the next pack of taps (often just one). */
    private void stepTaps() {
        pack = null;
        boolean click = mode == Store.MODE_CLICK;
        long left = Long.MAX_VALUE;
        if (click && cfg.stopMode == 2) {
            left = cfg.stopSecs * 1000L - elapsed();
            if (left <= 0) { stop("Done: " + cfg.stopSecs + " s, " + taps + " taps"); return; }
        }
<<<<<<< HEAD
=======
        fitScreen();
>>>>>>> origin/main
        Taps.Pack p = Taps.pack(source, ahead, left);
        if (p == null) {
            if (!click) { int n = ((Taps.Sequence) source).round + 1; stop("Done: " + n + (n == 1 ? " round" : " rounds")); }
            else if (cfg.stopMode == 1 && taps >= cfg.stopCount) stop("Done: " + taps + " taps");
            else stop("The panel covers the whole area. Move it, or pick a bigger area.");
            return;
        }
        int n = p.taps.size();
        if (click) status = taps + n + " taps" + speed();
        else status = p.taps.get(n - 1).label;
        GestureDescription g;
        if (click && cfg.tapType == 1) g = doubleTap(p.taps.get(0).x, p.taps.get(0).y, cfg.pressMs);
        else {
            GestureDescription.Builder b = new GestureDescription.Builder();
            for (int i = 0; i < n; i++) {
                Taps.Tap t = p.taps.get(i);
                b.addStroke(new GestureDescription.StrokeDescription(spot(t.x, t.y), p.at.get(i), dur(t.press)));
            }
            g = b.build();
        }
        pack = p;
        packAt = SystemClock.uptimeMillis();
        fire(g, p.length, p.next, n);
    }

    /** The pack was cut short: takes the taps that never happened off the count. The first one surely touched the screen. */
    private void dropUnfinished() {
        if (pack == null) return;
        int lost = pack.taps.size() - Math.max(1, pack.doneAfter(SystemClock.uptimeMillis() - packAt));
        pack = null;
        taps -= lost;
        if (source instanceof Taps.Click && ((Taps.Click) source).limit > 0) ((Taps.Click) source).limit += lost;
    }

    /** The real speed so far, once there is something to measure. */
    private String speed() {
        long ms = elapsed();
        if (ms < 1000 || taps < 5) return "";
        double a = taps * 1000.0 / ms;
<<<<<<< HEAD
        return a < 1 ? "" : "\n" + (a < 10 ? Math.round(a * 10) / 10.0 : Math.round(a)) + "/s";
=======
        return a < 1 ? "" : "\n" + (a < 9.95 ? String.valueOf(Math.round(a * 10) / 10.0) : String.valueOf(Math.round(a))) + "/s";
>>>>>>> origin/main
    }

    private void stepMacro() {
        if (cur != null) { stepReaction(); return; }
        if (pending != null) {
            Looker.Hit hit = pending;
            pending = null;
            if (SystemClock.uptimeMillis() - pendingAt <= STALE_MS) { react(hit); return; }
            watch(0);
        }
        if (waitEnd > 0) {   // a reaction cut into this wait: wait for what is left of it
            long left = waitEnd - SystemClock.uptimeMillis();
            if (left > 0) { macroWait(left); return; }
            waitEnd = 0;
        }
        if (idx >= steps.size()) {
            idx = 0; rep = 0; round++;
            if (rounds > 0 && round >= rounds) { stop("Done: macro ran " + round + (round == 1 ? " time" : " times")); return; }
            if (gap > 0) { macroWait(gap); return; }
        }
        Store.Step s = steps.get(idx);
        status = "Step " + (idx + 1) + "/" + steps.size() + (rounds == 1 ? "" : " · run " + (round + 1));
        if (++rep >= Math.max(1, s.times)) { rep = 0; idx++; }
        if (s.kind == Store.WAIT) macroWait(Math.max(0, s.ms)); else play(s);
    }

    /** A wait of the macro itself. A reaction can cut into it. */
    private void macroWait(long ms) {
        waitEnd = SystemClock.uptimeMillis() + ms;
        waitThen(ms);
    }

    private void play(Store.Step s) {
        switch (s.kind) {
            case Store.TAP: fire(press(s.x, s.y, Math.max(1, s.ms)), s.ms, MIN_GAP_MS, 1); break;
            case Store.DOUBLE: fire(doubleTap(s.x, s.y, Math.max(1, s.ms)), s.ms * 2 + 80, MIN_GAP_MS, 1); break;
            case Store.HOLD: fire(press(s.x, s.y, Math.max(1, s.ms)), s.ms, MIN_GAP_MS, 1); break;
            case Store.SWIPE: fire(swipe(s.x, s.y, s.x2, s.y2, Math.max(1, s.ms)), s.ms, MIN_GAP_MS, 1); break;
            case Store.WAIT: waitThen(Math.max(0, s.ms)); break;
            case Store.BACK: global(AccessibilityService.GLOBAL_ACTION_BACK); break;
            case Store.HOME: global(AccessibilityService.GLOBAL_ACTION_HOME); break;
            case Store.RECENTS: global(AccessibilityService.GLOBAL_ACTION_RECENTS); break;
            case Store.NOTIFS: global(AccessibilityService.GLOBAL_ACTION_NOTIFICATIONS); break;
            default: waitThen(0); break;
        }
    }

    // ---------- reactions ----------

    /** Looks for the reactions' pictures after a while, and again and again until one shows up. */
    private void watch(long delay) {
        final Looker lk = looker;
        h.postDelayed(() -> {
            if (!running || lk == null || lk != looker) return;
            final long t0 = SystemClock.uptimeMillis();
            lk.look(cfg.picExact, (hit, err) -> {
                if (!running || lk != looker) return;
                if (err != 0) { if (!shotFailed(err)) watch(watchEvery); return; }
                shotFails = 0;
                if (hit == null) {
                    long spent = SystemClock.uptimeMillis() - t0;
                    watch(Math.max(0, Math.max(SHOT_GAP_MS, watchEvery) - spent));
                    return;
                }
                pending = hit;
                pendingAt = t0;
                if (waitEnd > 0) { seq++; step(); }   // don't sit out a long wait; a tap or swipe going on ends first
            });
        }, delay);
    }

    private void react(Looker.Hit hit) {
        cur = reacts.get(hit.pic);
        rIdx = rRep = 0;
        rested = false;
        reactions++;
        if (cur.w.act == Store.WHEN_STOP) { stop("Stopped: saw " + hit.name); return; }
        status = "Saw " + hit.name;
        if (cur.w.act == Store.WHEN_PLAY) { stepReaction(); return; }
        int near = Math.min(cfg.spread, 20);
        fire(press(jitter(hit.x, near, svc.screenW()), jitter(hit.y, near, svc.screenH()), cfg.pressMs), cfg.pressMs, MIN_GAP_MS, 1);
    }

    /** The next step of the reaction's macro, then its wait, then back to the macro. */
    private void stepReaction() {
        if (rIdx < cur.steps.size()) {
            Store.Step s = cur.steps.get(rIdx);
            if (++rRep >= Math.max(1, s.times)) { rRep = 0; rIdx++; }
            play(s);
            return;
        }
        if (!rested) { rested = true; waitThen(Math.max(0, cur.w.rest)); return; }
        if (cur.w.restart) { idx = rep = 0; waitEnd = 0; }
        cur = null;
        watch(watchEvery);   // not right away, so the macro moves on even when the picture stays
        step();
    }

    /** Android gave no screenshot. True when that ended the run. */
    private boolean shotFailed(int err) {
        if (err == AccessibilityService.ERROR_TAKE_SCREENSHOT_NO_ACCESSIBILITY_ACCESS) {
            stop("Android won't let Autoclicker see the screen yet. Turn Autoclicker off and on again in Accessibility settings.");
            return true;
        }
        // Too soon after the last screenshot, or a hiccup: the caller tries again shortly.
        if (++shotFails >= 20) { stop("Android stopped giving screenshots. Try again."); return true; }
        return false;
    }

    /** Picture mode: look at the screen; tap the first picture found, or look again a bit later. */
    private void stepPicture() {
        if (cfg.picStop == 1 && taps >= cfg.picStopCount) { stop("Done: " + taps + " taps"); return; }
        if (cfg.picStop == 2 && SystemClock.uptimeMillis() - lastSeen >= cfg.picLostSecs * 1000L) {
            stop("Done: no picture for " + cfg.picLostSecs + " s, " + taps + " taps");
            return;
        }
        final int id = ++seq;
        final Looker lk = looker;
        if (lk == null) return;
        final long t0 = SystemClock.uptimeMillis();
        lk.look(cfg.picExact, (hit, err) -> {
            if (!running || id != seq || lk != looker) return;
            if (err != 0) {
                if (!shotFailed(err)) waitThen(Math.max(400, cfg.picScan));
                return;
            }
            shotFails = 0;
            if (hit == null) {
                status = "Looking · " + taps + (taps == 1 ? " tap" : " taps");
                long spent = SystemClock.uptimeMillis() - t0;
                waitThen(Math.max(SHOT_GAP_MS - spent,
                        Math.max(0, cfg.picScan - spent)));
                return;
            }
            lastSeen = SystemClock.uptimeMillis();
            status = "Tapped " + hit.name + " · " + (taps + 1);
            int x = jitter(hit.x, Math.min(cfg.spread, 20), svc.screenW()), y = jitter(hit.y, Math.min(cfg.spread, 20), svc.screenH());
            int wait = Math.max(400, cfg.picWait) + (cfg.randomMs > 0 ? rnd.nextInt(cfg.randomMs + 1) : 0);
            fire(press(x, y, cfg.pressMs), cfg.pressMs, wait, 1);
        });
    }

    private void global(int action) {
        svc.performGlobalAction(action);
        waitThen(GLOBAL_ACTION_WAIT);
    }

    private void waitThen(long ms) {
        final int id = ++seq;
        due = SystemClock.uptimeMillis() + ms;
        changed();
        h.postDelayed(() -> { if (running && id == seq) step(); }, ms);
    }

    private Runnable lost = () -> { };

    /** Sends a gesture, then waits until "wait" ms after it started (and at least until it ended). */
    private void fire(GestureDescription g, int durMs, final int wait, int count) {
        final int id = ++seq;
        final long now = SystemClock.uptimeMillis();
        // A few ms late? Count from when it should have started, so the speed stays exact.
        final long t0 = due > 0 && now >= due && now - due < CATCH_UP_MS ? due : now;
        boolean ok;
        try {
            ok = svc.dispatchGesture(g, new AccessibilityService.GestureResultCallback() {
                @Override public void onCompleted(GestureDescription d) { next(id, t0, wait); }
                @Override public void onCancelled(GestureDescription d) {
                    // Someone touched the screen: the rest of the pack never happened.
                    if (running && id == seq) dropUnfinished();
                    next(id, t0, wait);
                }
            }, h);
        } catch (RuntimeException e) {
            ok = false;
        }
        if (!ok) {
            if (++fails >= 5) { stop("Android refused the taps. Turn Autoclicker off and on again in Accessibility settings."); return; }
            pack = null;
            h.postDelayed(() -> next(id, t0, wait), 200);
            return;
        }
        fails = 0;
        taps += count;
        changed();
        // Some phones never call back: go on anyway once the gesture surely ended.
        h.removeCallbacks(lost);
        lost = () -> next(id, t0, wait);
        h.postDelayed(lost, durMs + 1500L);
    }

    private void next(int id, long t0, int wait) {
        if (!running || id != seq) return;
        final int nid = ++seq;
        h.removeCallbacks(lost);
        pack = null;
        long now = SystemClock.uptimeMillis();
        due = Math.max(now + Taps.LIFT_MS, t0 + wait);
        h.postDelayed(() -> { if (running && nid == seq) step(); }, due - now);
    }

    // ---------- gestures ----------

    private int jitter(int v, int spread, int max) {
        if (spread > 0) v += rnd.nextInt(spread * 2 + 1) - spread;
        return Math.max(0, Math.min(max - 1, v));
    }

    private static long dur(long ms) { return Math.max(1, Math.min(ms, GestureDescription.getMaxGestureDuration() - 100)); }

    private static Path spot(int x, int y) {
        Path p = new Path();
        p.moveTo(Math.max(0, x), Math.max(0, y));
        return p;
    }

    static GestureDescription press(int x, int y, int ms) {
        return new GestureDescription.Builder().addStroke(new GestureDescription.StrokeDescription(spot(x, y), 0, dur(ms))).build();
    }

    static GestureDescription doubleTap(int x, int y, int ms) {
        Path p = spot(x, y);
        long d = dur(ms);
        return new GestureDescription.Builder()
                .addStroke(new GestureDescription.StrokeDescription(p, 0, d))
                .addStroke(new GestureDescription.StrokeDescription(p, d + DOUBLE_GAP_MS, d))
                .build();
    }

    static GestureDescription swipe(int x, int y, int x2, int y2, int ms) {
        Path p = spot(x, y);
        p.lineTo(Math.max(0, x2), Math.max(0, y2));
        return new GestureDescription.Builder().addStroke(new GestureDescription.StrokeDescription(p, 0, dur(ms))).build();
    }
}
