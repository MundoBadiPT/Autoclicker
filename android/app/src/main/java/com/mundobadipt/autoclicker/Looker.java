package com.mundobadipt.autoclicker;

import android.accessibilityservice.AccessibilityService;
import android.annotation.TargetApi;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.graphics.Point;
import android.hardware.HardwareBuffer;
import android.os.Handler;
import android.os.HandlerThread;
import android.os.Looper;
import android.view.Display;

import java.util.ArrayList;
import java.util.List;
import java.util.concurrent.Executor;

/**
 * The eyes of Picture mode and of a macro's reactions: takes a screenshot through the accessibility service (Android 11 and newer) and looks for
 * the captured pictures in it. The searching runs on its own thread; answers come back on the main thread.
 * Nothing is saved or sent anywhere: each screenshot is thrown away right after the search.
 */
@TargetApi(30)
final class Looker {
    static final class Hit {
        int x, y, score, pic;
        String name;
    }

    interface Seen {
        /** hit is null when no picture is on screen. error is 0, or an ERROR_TAKE_SCREENSHOT_* code. */
        void on(Hit hit, int error);
    }

    interface Shot { void on(Bitmap bmp, int error); }

    private final ClickService svc;
    private final HandlerThread thread = new HandlerThread("autoclicker-look");
    private final Handler work, main = new Handler(Looper.getMainLooper());
    private final Executor workExec;
    private final List<Bitmap> originals = new ArrayList<>();
    private final List<String> names = new ArrayList<>();
    private final List<int[]> caps = new ArrayList<>();
    private Finder.Tpl[] tpls;
    private int[] tplFactor;
    private int forW, forH;
    private int[] scr = new int[0];   // kept between looks: a new one each time would keep the phone cleaning up memory
    private volatile boolean closed;

    /** Loads the pictures (without the ones that are off, unless evenOff). Pictures whose file is gone are skipped. */
    Looker(ClickService svc, List<Store.Pic> pics, boolean evenOff) {
        this.svc = svc;
        for (Store.Pic p : pics) {
            if (p.off && !evenOff) continue;
            Bitmap b = BitmapFactory.decodeFile(Store.picFile(svc, p).getPath());
            if (b == null) continue;
            originals.add(b);
            names.add(p.name);
            caps.add(new int[] { p.capW, p.capH });
        }
        thread.start();
        work = new Handler(thread.getLooper());
        workExec = r -> { if (!work.post(r)) r.run(); };   // after close too: a screenshot that comes late has to be let go of
    }

    int count() { return originals.size(); }

    void close() {
        closed = true;
        work.post(() -> {        // the last thing this thread does, so nothing uses them any more
            for (Bitmap b : originals) b.recycle();
            tpls = null;
            scr = new int[0];
        });
        thread.quitSafely();
    }

    /** Takes one screenshot as a normal (software) bitmap. Calls back on the main thread. */
    static void shoot(AccessibilityService svc, Shot done) {
        Handler m = new Handler(Looper.getMainLooper());
        try {
            svc.takeScreenshot(Display.DEFAULT_DISPLAY, svc.getMainExecutor(), new AccessibilityService.TakeScreenshotCallback() {
                @Override public void onSuccess(AccessibilityService.ScreenshotResult r) { done.on(toSoftware(r), 0); }
                @Override public void onFailure(int code) { done.on(null, code); }
            });
        } catch (RuntimeException e) {
            m.post(() -> done.on(null, AccessibilityService.ERROR_TAKE_SCREENSHOT_INTERNAL_ERROR));
        }
    }

    private static Bitmap toSoftware(AccessibilityService.ScreenshotResult r) {
        HardwareBuffer hb = r.getHardwareBuffer();
        try {
            Bitmap hw = Bitmap.wrapHardwareBuffer(hb, r.getColorSpace());
            if (hw == null) return null;
            Bitmap sw = hw.copy(Bitmap.Config.ARGB_8888, false);
            hw.recycle();
            return sw;
        } catch (RuntimeException | OutOfMemoryError e) {
            return null;
        } finally {
            hb.close();
        }
    }

    /** Takes a screenshot and looks for the pictures, first picture in the list first. */
    void look(int exact, Seen seen) { look(exact, -1, seen); }

    /** The same, but only for this picture (its place in the list; -1: all of them). */
    void look(int exact, int only, Seen seen) {
        try {
            svc.takeScreenshot(Display.DEFAULT_DISPLAY, workExec, new AccessibilityService.TakeScreenshotCallback() {
                @Override public void onSuccess(AccessibilityService.ScreenshotResult r) {
                    if (closed) { r.getHardwareBuffer().close(); return; }   // the run is over: as big as the screen, don't keep it
                    Bitmap shot = toSoftware(r);
                    Hit hit = null;
                    int err = 0;
                    if (shot == null) err = AccessibilityService.ERROR_TAKE_SCREENSHOT_INTERNAL_ERROR;
                    else {
                        try { hit = search(shot, exact, only); } catch (RuntimeException | OutOfMemoryError e) { err = AccessibilityService.ERROR_TAKE_SCREENSHOT_INTERNAL_ERROR; }
                        shot.recycle();
                    }
                    final Hit h = hit;
                    final int e = err;
                    main.post(() -> seen.on(h, e));
                }
                @Override public void onFailure(int code) { main.post(() -> seen.on(null, code)); }
            });
        } catch (RuntimeException e) {
            main.post(() -> seen.on(null, AccessibilityService.ERROR_TAKE_SCREENSHOT_INTERNAL_ERROR));
        }
    }

    /**
     * Pictures are searched at half size on big screens (4 times less work). A picture captured on a screen of
     * another size, or in the other orientation's size, is resized by the short side first (so it fits any screen).
     */
    private Hit search(Bitmap shot, int exact, int only) {
        int W = shot.getWidth(), H = shot.getHeight();
        if (tpls == null || W != forW || H != forH) prepare(W, H);
        int f = tplFactor[0];
        int sw = W / f, sh = H / f;
        Bitmap small = f == 1 ? shot : Bitmap.createScaledBitmap(shot, sw, sh, true);
        if (scr.length < sw * sh) scr = new int[sw * sh];
        small.getPixels(scr, 0, sw, 0, 0, sw, sh);
        if (small != shot) small.recycle();
        Point real = svc.screen();
        double toX = real.x / (double) W, toY = real.y / (double) H;
        for (int i = 0; i < tpls.length; i++) {
            if (closed) return null;
            Finder.Tpl t = tpls[i];
            if (t == null || (only >= 0 && i != only)) continue;
            int[] r = Finder.find(scr, sw, sh, t, exact);
            if (r == null) continue;
            Hit hit = new Hit();
            hit.x = (int) Math.round((r[0] + t.w / 2.0) * f * toX);
            hit.y = (int) Math.round((r[1] + t.h / 2.0) * f * toY);
            hit.score = r[2];
            hit.pic = i;
            hit.name = names.get(i);
            return hit;
        }
        return null;
    }

    private void prepare(int W, int H) {
        forW = W; forH = H;
        // Use half size only if every picture stays at least 16 px on its short side.
        boolean half = Math.min(W, H) >= 900;
        double[] ks = new double[originals.size()];
        for (int i = 0; i < originals.size(); i++) {
            int[] cap = caps.get(i);
            double k = cap[0] > 0 && cap[1] > 0 ? Math.min(W, H) / (double) Math.min(cap[0], cap[1]) : 1;
            if (Math.abs(k - 1) < 0.04 || k < 0.4 || k > 2.5) k = 1;
            ks[i] = k;
            Bitmap b = originals.get(i);
            if (Math.min(b.getWidth(), b.getHeight()) * k / 2 < 16) half = false;
        }
        int f = half ? 2 : 1;
        tplFactor = new int[] { f };
        tpls = new Finder.Tpl[originals.size()];
        for (int i = 0; i < originals.size(); i++) {
            Bitmap b = originals.get(i);
            int w = (int) Math.round(b.getWidth() * ks[i] / f), h = (int) Math.round(b.getHeight() * ks[i] / f);
            if (w < 2 || h < 2) continue;
            Bitmap s = w == b.getWidth() && h == b.getHeight() ? b : Bitmap.createScaledBitmap(b, w, h, true);
            int[] px = new int[w * h];
            s.getPixels(px, 0, w, 0, 0, w, h);
            if (s != b) s.recycle();
            tpls[i] = new Finder.Tpl(px, w, h);
        }
    }
}
