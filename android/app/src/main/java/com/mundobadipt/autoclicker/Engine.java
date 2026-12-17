package com.mundobadipt.autoclicker;

import android.accessibilityservice.AccessibilityService;
import android.accessibilityservice.GestureDescription;
import android.graphics.Path;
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
    private static final int GLOBAL_ACTION_WAIT = 350;
    /** Android allows about 3 screenshots a second (333 ms apart). */
    private static final int SHOT_GAP_MS = 360;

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
    private final List<Store.Spot> spots = new ArrayList<>();
    private final List<Store.Step> steps = new ArrayList<>();
    private int rounds, gap, interval;
    private int round, idx, rep, fails;
    private int seq;          // id of the current wait; callbacks from older gestures are ignored
    private Looker looker;    // Picture mode
    private long lastSeen;
    private int shotFails;

    Engine(ClickService svc) { this.svc = svc; }

    /** Starts a run. Returns an error to show, or null. */
    String start(Store s, int mode) {
        stop(null);
        cfg = s;
        this.mode = mode;
        spots.clear();
        steps.clear();
        round = idx = rep = fails = 0;
        taps = 0;
        interval = s.intervalMs();
        if (mode == Store.MODE_SEQUENCE) {
            for (Store.Spot p : s.spots) if (!p.off) spots.add(p);
            if (spots.isEmpty()) return "Add a spot in the Sequence tab first.";
            rounds = s.seqRounds; gap = s.seqGap;
        } else if (mode == Store.MODE_MACRO) {
            Store.Macro m = s.macro();
            for (Store.Step st : m.steps) if (!st.off) steps.add(st.copy());
            if (steps.isEmpty()) return "This macro has no steps yet.";
            rounds = m.repeat; gap = m.gap;
        } else if (mode == Store.MODE_PICTURE) {
            if (Build.VERSION.SDK_INT < 30) return "Picture mode needs Android 11 or newer.";
            looker = new Looker(svc, s.pics);
            if (looker.count() == 0) { looker.close(); looker = null; return "Capture a picture in the Picture tab first."; }
            shotFails = 0;
        }
        running = true;
        startedAt = lastSeen = SystemClock.uptimeMillis();
        status = mode == Store.MODE_PICTURE ? "Looking" : "Running";
        changed();
        step();
        return null;
    }

    void stop(String why) {
        if (!running) return;
        running = false;
        seq++;
        h.removeCallbacksAndMessages(null);
        if (looker != null) { looker.close(); looker = null; }
        lastResult = why != null ? why : "Stopped after " + taps + (taps == 1 ? " tap" : " taps");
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
            case Store.MODE_SEQUENCE: stepSequence(); break;
            case Store.MODE_MACRO: stepMacro(); break;
            case Store.MODE_PICTURE: stepPicture(); break;
            default: stepClick(); break;
        }
    }

    private void stepClick() {
        if (cfg.stopMode == 1 && taps >= cfg.stopCount) { stop("Done: " + taps + " taps"); return; }
        if (cfg.stopMode == 2 && elapsed() >= cfg.stopSecs * 1000L) { stop("Done: " + cfg.stopSecs + " s, " + taps + " taps"); return; }
        int[] pt = svc.clickSpot(cfg);
        int x = jitter(pt[0], cfg.spread, svc.screenW()), y = jitter(pt[1], cfg.spread, svc.screenH());
        GestureDescription g;
        int dur;
        if (cfg.tapType == 1) { dur = cfg.pressMs * 2 + 80; g = doubleTap(x, y, cfg.pressMs); }
        else if (cfg.tapType == 2) { dur = cfg.holdMs; g = press(x, y, cfg.holdMs); }
        else { dur = cfg.pressMs; g = press(x, y, cfg.pressMs); }
        int wait = interval + (cfg.randomMs > 0 ? rnd.nextInt(cfg.randomMs + 1) : 0);
        status = taps + 1 + " taps";
        fire(g, dur, wait, 1);
    }

    private void stepSequence() {
        if (idx >= spots.size()) {
            idx = 0; rep = 0; round++;
            if (rounds > 0 && round >= rounds) { stop("Done: " + round + (round == 1 ? " round" : " rounds")); return; }
            if (gap > 0) { waitThen(gap); return; }
        }
        Store.Spot p = spots.get(idx);
        int x = jitter(p.x, cfg.spread, svc.screenW()), y = jitter(p.y, cfg.spread, svc.screenH());
        status = "Round " + (round + 1) + " · spot " + (idx + 1) + "/" + spots.size();
        if (++rep >= Math.max(1, p.times)) { rep = 0; idx++; }
        int wait = Math.max(MIN_GAP_MS, p.wait) + (cfg.randomMs > 0 ? rnd.nextInt(cfg.randomMs + 1) : 0);
        fire(press(x, y, cfg.pressMs), cfg.pressMs, wait, 1);
    }

    private void stepMacro() {
        if (idx >= steps.size()) {
            idx = 0; rep = 0; round++;
            if (rounds > 0 && round >= rounds) { stop("Done: macro ran " + round + (round == 1 ? " time" : " times")); return; }
            if (gap > 0) { waitThen(gap); return; }
        }
        Store.Step s = steps.get(idx);
        status = "Step " + (idx + 1) + "/" + steps.size() + (rounds == 1 ? "" : " · run " + (round + 1));
        if (++rep >= Math.max(1, s.times)) { rep = 0; idx++; }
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
                if (err == AccessibilityService.ERROR_TAKE_SCREENSHOT_NO_ACCESSIBILITY_ACCESS) {
                    stop("Android won't let Autoclicker see the screen yet. Turn Autoclicker off and on again in Accessibility settings.");
                    return;
                }
                // Too soon after the last screenshot, or a hiccup: try again shortly.
                if (++shotFails >= 20) { stop("Android stopped giving screenshots. Try again."); return; }
                waitThen(Math.max(400, cfg.picScan));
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
        changed();
        h.postDelayed(() -> { if (running && id == seq) step(); }, ms);
    }

    /** Sends a gesture, then waits until "wait" ms after it started (and at least until it ended). */
    private void fire(GestureDescription g, int durMs, final int wait, int count) {
        final int id = ++seq;
        final long t0 = SystemClock.uptimeMillis();
        boolean ok;
        try {
            ok = svc.dispatchGesture(g, new AccessibilityService.GestureResultCallback() {
                @Override public void onCompleted(GestureDescription d) { next(id, t0, wait); }
                @Override public void onCancelled(GestureDescription d) { next(id, t0, wait); }
            }, h);
        } catch (RuntimeException e) {
            ok = false;
        }
        if (!ok) {
            if (++fails >= 5) { stop("Android refused the taps. Turn Autoclicker off and on again in Accessibility settings."); return; }
            h.postDelayed(() -> next(id, t0, wait), 200);
            return;
        }
        fails = 0;
        taps += count;
        changed();
        // Some phones never call back: go on anyway once the gesture surely ended.
        h.postDelayed(() -> next(id, t0, wait), durMs + 1500L);
    }

    private void next(int id, long t0, int wait) {
        if (!running || id != seq) return;
        final int nid = ++seq;
        long left = wait - (SystemClock.uptimeMillis() - t0);
        h.postDelayed(() -> { if (running && nid == seq) step(); }, Math.max(MIN_GAP_MS, left));
    }

    // ---------- gestures ----------

    private int jitter(int v, int spread, int max) {
        if (spread > 0) v += rnd.nextInt(spread * 2 + 1) - spread;
        return Math.max(0, Math.min(max - 1, v));
    }

    private static long dur(long ms) { return Math.max(1, Math.min(ms, GestureDescription.getMaxGestureDuration() - 100)); }

    static GestureDescription press(int x, int y, int ms) {
        Path p = new Path();
        p.moveTo(Math.max(0, x), Math.max(0, y));
        return new GestureDescription.Builder().addStroke(new GestureDescription.StrokeDescription(p, 0, dur(ms))).build();
    }

    static GestureDescription doubleTap(int x, int y, int ms) {
        Path p = new Path();
        p.moveTo(Math.max(0, x), Math.max(0, y));
        long d = dur(ms);
        return new GestureDescription.Builder()
                .addStroke(new GestureDescription.StrokeDescription(p, 0, d))
                .addStroke(new GestureDescription.StrokeDescription(p, d + 80, d))
                .build();
    }

    static GestureDescription swipe(int x, int y, int x2, int y2, int ms) {
        Path p = new Path();
        p.moveTo(Math.max(0, x), Math.max(0, y));
        p.lineTo(Math.max(0, x2), Math.max(0, y2));
        return new GestureDescription.Builder().addStroke(new GestureDescription.StrokeDescription(p, 0, dur(ms))).build();
    }
}
