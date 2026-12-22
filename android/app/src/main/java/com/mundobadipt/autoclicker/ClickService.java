package com.mundobadipt.autoclicker;

import android.accessibilityservice.AccessibilityService;
import android.accessibilityservice.GestureDescription;
import android.content.Intent;
import android.content.res.Configuration;
import android.graphics.Bitmap;
import android.graphics.Color;
import android.graphics.PixelFormat;
import android.graphics.Point;
import android.graphics.Rect;
import android.os.Build;
import android.os.Handler;
import android.os.Looper;
import android.os.SystemClock;
import android.os.VibrationEffect;
import android.os.Vibrator;
import android.util.TypedValue;
import android.view.Gravity;
import android.view.KeyEvent;
import android.view.MotionEvent;
import android.view.View;
import android.view.ViewConfiguration;
import android.view.WindowManager;
import android.view.accessibility.AccessibilityEvent;
import android.widget.LinearLayout;
import android.widget.TextView;
import android.widget.Toast;

import java.io.File;
import java.io.FileOutputStream;
import java.io.OutputStream;
import java.util.ArrayList;
import java.util.HashSet;
import java.util.List;
import java.util.Set;

/**
 * The accessibility service. Android only lets an accessibility service tap on other apps, so this is where
 * runs happen. It also shows the floating panel, the spot picker and the tap recorder over other apps
 * (accessibility overlays need no extra "draw over other apps" permission).
 */
public final class ClickService extends AccessibilityService implements Engine.Listener {
    static ClickService instance;
    /** The app screen, told when a run starts, stops or ticks. */
    static Engine.Listener ui;

    Engine engine;
    private WindowManager wm;
    private final Handler h = new Handler(Looper.getMainLooper());
    private Store store;

    // floating panel
    private LinearLayout panel;
    private WindowManager.LayoutParams panelLp;
    private TextView playBtn, statusText, modeBtn, spotsBtn;
    private TextView bubble;
    private WindowManager.LayoutParams bubbleLp;
    // spots shown while running
    private SpotsView spotsView;
    // picker and recorder
    private PickerView picker;
    private RecorderView recorder;
    private CropView cropper;

    private int countdown = -1;
    private boolean starting;    // the countdown is over, the first tap comes in a moment
    private final Runnable tick = this::tickCountdown, begin = this::beginNow;
    private long lastUiTick;

    @Override protected void onServiceConnected() {
        super.onServiceConnected();
        if (engine != null) engine.stop(null);   // Android can connect again without ending the old connection first
        h.removeCallbacksAndMessages(null);
        removeAll();
        store = Store.get(this);
        Ui.init(this);
        wm = (WindowManager) getSystemService(WINDOW_SERVICE);
        engine = new Engine(this);
        engine.listener = this;
        instance = this;
        tellUi();
    }

    @Override public void onAccessibilityEvent(AccessibilityEvent event) { }

    @Override public void onInterrupt() { if (engine != null) engine.stop("Stopped by Android"); }

    @Override public boolean onUnbind(Intent intent) {
        end();
        tellUi();
        return super.onUnbind(intent);
    }

    @Override public void onDestroy() {
        end();
        super.onDestroy();
    }

    /** Turned off: nothing may go on afterwards, and nothing may hold on to this service. */
    private void end() {
        if (engine != null) engine.stop(null);
        countdown = -1;
        starting = false;
        h.removeCallbacksAndMessages(null);
        removeAll();
        if (instance == this) instance = null;
    }

    @Override public void onConfigurationChanged(Configuration c) {
        super.onConfigurationChanged(c);
        size = null;
        if (panel != null && panelLp != null) turned(panel, panelLp);
        if (bubble != null && bubbleLp != null) turned(bubble, bubbleLp);
    }

    private Point place, moved;    // where the floating window was before the phone was turned, and where that put it

    /** The phone was turned: the floating window stays on the screen, and goes back to its place when the phone is turned back. */
    private void turned(View v, WindowManager.LayoutParams lp) {
        if (moved == null || lp.x != moved.x || lp.y != moved.y) place = new Point(lp.x, lp.y);   // you moved it since
        lp.x = place.x; lp.y = place.y;
        keepOnScreen(v, lp);
        moved = new Point(lp.x, lp.y);
    }

    /** A run is going, or about to. */
    boolean busy() { return engine.running || countdown >= 0 || starting; }

    /** Volume Down stops a run (or a countdown, or a recording). */
    @Override protected boolean onKeyEvent(KeyEvent e) {
        if (e.getKeyCode() != KeyEvent.KEYCODE_VOLUME_DOWN || !store.volumeStop) return false;
        if (!busy() && recorder == null) return false;
        if (e.getAction() == KeyEvent.ACTION_DOWN) {
            if (recorder != null) recorder.finish();
            else stopRun();
        }
        return true;
    }

    // ---------- screen ----------

    private volatile Point size;   // the last known screen size: asking Android for every tap is slow
    private long sizeAt;

    Point screen() {
        long now = SystemClock.uptimeMillis();
        Point p = size;          // turning the phone clears it, and the picture search asks from its own thread
        if (p == null || now - sizeAt > 1000) { size = p = readScreen(); sizeAt = now; }
        return new Point(p);
    }

    @SuppressWarnings("deprecation")
    private Point readScreen() {
        Point p = new Point();
        if (Build.VERSION.SDK_INT >= 30) {
            Rect b = wm.getMaximumWindowMetrics().getBounds();
            p.set(b.width(), b.height());
        } else {
            wm.getDefaultDisplay().getRealSize(p);
        }
        return p;
    }

    int screenW() { return screen().x; }
    int screenH() { return screen().y; }

    int[] clickSpot(Store s) {
        if (s.clickX >= 0 && s.clickY >= 0) return new int[] { s.clickX, s.clickY };
        Point p = screen();
        return new int[] { p.x / 2, p.y / 2 };
    }

    /** True where the floating panel (or bubble) is: a tap there would press its buttons. */
    boolean onOurWindow(int x, int y) {
        View v = panel != null ? panel : bubble;
        WindowManager.LayoutParams lp = panel != null ? panelLp : bubbleLp;
        if (v == null || lp == null || v.getVisibility() != View.VISIBLE) return false;
        int m = Ui.dp(8);
        return x >= lp.x - m && y >= lp.y - m && x < lp.x + v.getWidth() + m && y < lp.y + v.getHeight() + m;
    }

    private WindowManager.LayoutParams overlayParams(int w, int h, boolean touchable) {
        int flags = WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE | WindowManager.LayoutParams.FLAG_LAYOUT_IN_SCREEN
                | WindowManager.LayoutParams.FLAG_LAYOUT_NO_LIMITS;
        if (!touchable) flags |= WindowManager.LayoutParams.FLAG_NOT_TOUCHABLE;
        WindowManager.LayoutParams lp = new WindowManager.LayoutParams(w, h,
                WindowManager.LayoutParams.TYPE_ACCESSIBILITY_OVERLAY, flags, PixelFormat.TRANSLUCENT);
        lp.gravity = Gravity.TOP | Gravity.START;
        if (Build.VERSION.SDK_INT >= 28)
            lp.layoutInDisplayCutoutMode = WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_SHORT_EDGES;
        return lp;
    }

    private void add(View v, WindowManager.LayoutParams lp) {
        try { wm.addView(v, lp); } catch (RuntimeException ignored) { }
    }

    private void remove(View v) {
        if (v == null) return;
        try { wm.removeViewImmediate(v); } catch (RuntimeException ignored) { }
    }

    private void removeAll() {
        remove(panel); panel = null;
        remove(bubble); bubble = null;
        remove(spotsView); spotsView = null;
        remove(picker); picker = null;
        remove(recorder); recorder = null;
        remove(cropper); cropper = null;
    }

    // ---------- runs ----------

    private boolean rehearse;    // the next run only shows what it would do

    /** Starts a run after a countdown, so you have time to get to your game. */
    void startRun(int mode, int delaySecs) { startRun(mode, delaySecs, false); }

    void startRun(int mode, int delaySecs, boolean rehearse) {
        h.removeCallbacksAndMessages(null);      // a start that was still counting down, or a screenshot that was coming
        starting = false;
        if (recorder != null) recorder.finish();
        this.rehearse = rehearse;
        store.mode = mode;
        showPanel();
        if (engine.running) engine.stop(null);
        countdown = Math.max(0, delaySecs);
        tickCountdown();
    }

    private void tickCountdown() {
        if (countdown < 0) return;
        if (countdown == 0) {
            countdown = -1;
            starting = true;
            // A short pause so the app has slid away before the first tap.
            h.postDelayed(begin, 450);
            updatePanel();
            tellUi();
            return;
        }
        if (statusText != null) statusText.setText("Starting in " + countdown);
        updatePanel();
        tellUi();
        countdown--;
        h.postDelayed(tick, 1000);
    }

    private void beginNow() {
        if (!starting) return;
        starting = false;
        if (panel == null && bubble == null) { tellUi(); return; }
        String err = engine.start(store, store.mode, rehearse);
        if (err != null) {
            Toast.makeText(this, err, Toast.LENGTH_LONG).show();
            updatePanel();
            if (statusText != null) statusText.setText("Not started");
            tellUi();
            return;
        }
        if (!engine.running) { updatePanel(); tellUi(); return; }   // over before it began (nowhere to tap): no spots to show
        moveClearOfSpots();
        showSpots(true);
        buzz();
    }

    void stopRun() {
        boolean was = busy();
        countdown = -1;
        starting = false;
        h.removeCallbacksAndMessages(null);
        engine.stop(null);
        showSpots(false);
        if (picker == null && cropper == null && recorder == null) setFloatingVisible(true);   // it was hidden for a screenshot that isn't coming now
        if (was) { buzz(); store.save(this); }
        updatePanel();
        tellUi();
    }

    @Override public void onEngine() {
        if (!engine.running) { showSpots(false); store.save(this); }
        long now = SystemClock.uptimeMillis();
        if (!engine.running || now - lastUiTick > 100) {
            lastUiTick = now;
            updatePanel();
            tellUi();
        }
    }

    @Override public void onRehearsed(Taps.Pack p) {
        if (spotsView == null) return;
        Set<Integer> now = new HashSet<>();
        for (Taps.Tap t : p.taps) {
            now.add(t.spot.nr);
            if (t.with != null) for (Taps.Tap w : t.with) if (w.after == 0) now.add(w.spot.nr);
        }
        spotsView.light(now);
        // on the beat, fingers can come later in the same gesture
        for (Taps.Tap t : p.taps) if (t.with != null) for (Taps.Tap w : t.with)
            if (w.after > 0) h.postDelayed(() -> { if (spotsView != null && engine.rehearsing) spotsView.light(java.util.Collections.singleton(w.spot.nr)); }, w.after);
    }

    private void tellUi() { if (ui != null) ui.onEngine(); }

    /** The panel changed spots or pictures while the app may be on screen: what it shows is old. */
    private void tellUiChanged() { if (ui != null) ui.onChanged(); }

    private void buzz() {
        if (!store.vibrate) return;
        try {
            Vibrator v = (Vibrator) getSystemService(VIBRATOR_SERVICE);
            if (v == null) return;
            if (Build.VERSION.SDK_INT >= 26) v.vibrate(VibrationEffect.createOneShot(30, VibrationEffect.DEFAULT_AMPLITUDE));
            else v.vibrate(30);
        } catch (RuntimeException ignored) { }
    }

    // ---------- floating panel ----------

    private float panelScale() { return store.panelSize == 0 ? 0.82f : store.panelSize == 2 ? 1.25f : 1f; }

    void showPanel() {
        Ui.init(this);
        if (bubble != null) { remove(bubble); bubble = null; }
        if (panel != null) {
            if (picker == null && cropper == null && recorder == null) panel.setVisibility(View.VISIBLE);
            updatePanel();
            return;
        }
        float f = panelScale();
        int bw = Ui.dp(64 * f), bh = Ui.dp(52 * f);
        panel = Ui.column(this);
        panel.setPadding(Ui.dp(6), Ui.dp(4), Ui.dp(6), Ui.dp(6));
        panel.setBackground(Ui.shape(Ui.alpha(Ui.solidCard(), 0.94f), Ui.pal.line, 18));
        panel.setGravity(Gravity.CENTER_HORIZONTAL);

        TextView grip = Ui.text(this, "⠿", 18 * f, Ui.pal.muted, true);
        grip.setGravity(Gravity.CENTER);
        panel.addView(grip, new LinearLayout.LayoutParams(bw, Ui.dp(28 * f)));

        playBtn = Ui.text(this, "▶", 24 * f, Color.WHITE, true);
        playBtn.setGravity(Gravity.CENTER);
        playBtn.setOnClickListener(Ui.haptic(v -> {
            if (busy()) stopRun();
            else startRun(store.mode, 0);
        }));
        playBtn.setOnTouchListener(stopOnTouch);
        panel.addView(playBtn, new LinearLayout.LayoutParams(bw, Ui.dp(64 * f)));

        statusText = Ui.text(this, "", 11 * f, Ui.pal.muted, true);
        statusText.setGravity(Gravity.CENTER);
        statusText.setMaxLines(3);
        LinearLayout.LayoutParams sp = new LinearLayout.LayoutParams(bw, LinearLayout.LayoutParams.WRAP_CONTENT);
        sp.topMargin = Ui.dp(4); sp.bottomMargin = Ui.dp(4);
        panel.addView(statusText, sp);

        modeBtn = panelButton("", v -> {
            if (busy()) return;
            store.mode = (store.mode + 1) % 4;
            store.save(this);
            updatePanel();
            tellUi();
        }, bw, bh);
        spotsBtn = panelButton("◎\nSpots", v -> editSpotsFromPanel(), bw, bh);
        panelButton("⌂\nApp", v -> openApp(-1), bw, bh);
        panelButton("–\nHide", v -> collapse(), bw, bh);
        panelButton("✕\nClose", v -> { stopRun(); remove(panel); panel = null; }, bw, bh);

        panelLp = overlayParams(WindowManager.LayoutParams.WRAP_CONTENT, WindowManager.LayoutParams.WRAP_CONTENT, true);
        Point s = screen();
        panelLp.x = store.panelX >= 0 ? store.panelX : s.x - Ui.dp(96 * f);
        panelLp.y = store.panelY >= 0 ? store.panelY : s.y / 4;
        new Drag(panel, panelLp, null).attach(grip);
        new Drag(panel, panelLp, null).attach(statusText);
        add(panel, panelLp);
        final View made = panel;
        final WindowManager.LayoutParams madeLp = panelLp;
        made.post(() -> { if (panel == made) keepOnScreen(made, madeLp); });
        updatePanel();
    }

    /** Rebuilds the floating windows in the new theme. */
    void refreshLook() {
        Ui.init(this);
        if (panel != null) { remove(panel); panel = null; showPanel(); }
        else if (bubble != null) { remove(bubble); bubble = null; showPanel(); collapse(); }
    }

    private TextView panelButton(String label, View.OnClickListener l, int w, int h) {
        TextView b = Ui.button(this, label, l);
        b.setTextSize(TypedValue.COMPLEX_UNIT_SP, 11 * panelScale());
        b.setPadding(0, 0, 0, 0);
        b.setMinHeight(0);
        b.setLineSpacing(0, 0.95f);
        LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(w, h);
        p.topMargin = Ui.dp(4);
        panel.addView(b, p);
        return b;
    }

    private boolean swallow;     // the rest of the touch that stopped the run

    /**
     * Stops as soon as a finger lands on the button. Waiting until it lifts isn't enough: during fast taps, Android
     * cancels the touch of a real finger when the next tap starts, so the press would get lost.
     */
    private final View.OnTouchListener stopOnTouch = (v, e) -> {
        if (e.getActionMasked() == MotionEvent.ACTION_DOWN) {
            swallow = busy();
            if (swallow) stopRun();
            return swallow;
        }
        if (!swallow) return false;
        if (e.getActionMasked() == MotionEvent.ACTION_UP || e.getActionMasked() == MotionEvent.ACTION_CANCEL) swallow = false;
        return true;
    };

    // what the panel shows now, so only real changes are drawn (this runs many times a second)
    private TextView shownOn;
    private boolean shownBusy;
    private int shownMode = -1;

    private static void setText(TextView t, String s) { if (!s.contentEquals(t.getText())) t.setText(s); }

    void updatePanel() {
        boolean busy = busy();
        TextView main = bubble != null ? bubble : playBtn;
        boolean same = main == shownOn && busy == shownBusy && store.mode == shownMode;
        if (statusText != null && countdown < 0)
            setText(statusText, engine.running ? engine.status : engine.lastResult.isEmpty() ? "Ready" : engine.lastResult);
        if (same) return;
        shownOn = main; shownBusy = busy; shownMode = store.mode;
        if (playBtn != null) {
            playBtn.setText(busy ? "■" : "▶");
            Ui.styleStart(playBtn, busy);
        }
        if (modeBtn != null) {
            modeBtn.setText(new String[] { "●\nClick", "⋯\nSequence", "≡\nMacro", "▣\nPicture" }[store.mode]);
            modeBtn.setAlpha(busy ? 0.5f : 1f);
        }
        if (spotsBtn != null) spotsBtn.setText(store.mode == Store.MODE_PICTURE ? "▣\nCapture" : "◎\nSpots");
        if (bubble != null) {
            bubble.setText(busy ? "■" : "▶");
            bubble.setBackground(Ui.gradient(busy ? Pal.DANGER : Ui.pal.accent(), busy ? Pal.DANGER2 : Ui.pal.accent2(), 999));
        }
    }

    private void collapse() {
        if (panel == null) return;
        remove(panel);
        int x = panelLp.x, y = panelLp.y;
        panel = null;
        bubble = Ui.text(this, "▶", 20, Color.WHITE, true);
        bubble.setGravity(Gravity.CENTER);
        int size = Ui.dp(52 * panelScale());
        bubbleLp = overlayParams(size, size, true);
        bubbleLp.x = x; bubbleLp.y = y;
        new Drag(bubble, bubbleLp, v -> showPanel()).attach(bubble);
        add(bubble, bubbleLp);
        updatePanel();
    }

    private void keepOnScreen(View v, WindowManager.LayoutParams lp) {
        Point s = screen();
        int w = Math.max(v.getWidth(), Ui.dp(60)), hh = Math.max(v.getHeight(), Ui.dp(60));
        lp.x = Math.max(0, Math.min(s.x - w, lp.x));
        lp.y = Math.max(0, Math.min(s.y - hh, lp.y));
        try { wm.updateViewLayout(v, lp); } catch (RuntimeException ignored) { }
    }

    /** If a spot of this run is under the panel, the panel would catch the tap: move it to a free side. */
    private void moveClearOfSpots() {
        View v = panel != null ? panel : bubble;
        WindowManager.LayoutParams lp = panel != null ? panelLp : bubbleLp;
        if (v == null || lp == null) return;
        List<int[]> pts = runSpots();
        int w = v.getWidth(), hh = v.getHeight();
        Point s = screen();
        int m = Ui.dp(8);
        int[][] tries = { { lp.x, lp.y }, { s.x - w - m, lp.y }, { m, lp.y }, { s.x - w - m, m * 6 }, { m, m * 6 },
                { s.x - w - m, s.y - hh - m * 6 }, { m, s.y - hh - m * 6 }, { s.x - w - m, (s.y - hh) / 2 }, { m, (s.y - hh) / 2 } };
        Rect area = store.mode == Store.MODE_CLICK && store.hasArea()
                ? new Rect(store.areaX, store.areaY, store.areaX + store.areaW, store.areaY + store.areaH) : null;
        for (int[] t : tries) {
            Rect r = new Rect(t[0] - Ui.dp(20), t[1] - Ui.dp(20), t[0] + w + Ui.dp(20), t[1] + hh + Ui.dp(20));
            boolean hit = area != null && Rect.intersects(r, area);
            for (int[] p : pts) if (r.contains(p[0], p[1])) { hit = true; break; }
            if (!hit) {
                if (t[0] != lp.x || t[1] != lp.y) {
                    lp.x = t[0]; lp.y = t[1];
                    try { wm.updateViewLayout(v, lp); } catch (RuntimeException ignored) { }
                }
                return;
            }
        }
    }

    /** The screen points this run taps (for drawing them and keeping the panel away). */
    private List<int[]> runSpots() {
        List<int[]> pts = new ArrayList<>();
        if (store.mode == Store.MODE_PICTURE) return pts;   // found on screen while running
        if (store.mode == Store.MODE_CLICK) { if (!store.hasArea()) pts.add(clickSpot(store)); }
        else if (store.mode == Store.MODE_SEQUENCE) {
            for (Store.Spot p : store.spots) {
                if (p.off) continue;
                if (p.look != Taps.TAP_PICTURE) pts.add(new int[] { p.x, p.y });   // that one is found on screen while running
                if (p.slide && p.look != Taps.TAP_PICTURE) pts.add(new int[] { p.x2, p.y2 });
            }
        }
        else for (Store.Step st : store.macro().steps) {
            if (st.off || !st.hasSpot()) continue;
            pts.add(new int[] { st.x, st.y });
            if (st.kind == Store.SWIPE) pts.add(new int[] { st.x2, st.y2 });
        }
        return pts;
    }

    private void showSpots(boolean on) {
        remove(spotsView);
        spotsView = null;
        if (!on || !(store.showSpots || engine.rehearsing) || engine.watching()) return;   // circles could hide a picture it looks for
        spotsView = new SpotsView(this);
        if (store.mode == Store.MODE_SEQUENCE) {
            for (int i = 0; i < store.spots.size(); i++) {
                Store.Spot p = store.spots.get(i);
                if (p.off || p.look == Taps.TAP_PICTURE) continue;
                spotsView.points.add(new int[] { p.x, p.y });
                spotsView.numbers.add(i + 1);
                if (p.slide) spotsView.lines.add(new int[] { p.x, p.y, p.x2, p.y2 });
            }
        } else {
            spotsView.points.addAll(runSpots());
            if (store.mode != Store.MODE_CLICK) for (int i = 0; i < spotsView.points.size(); i++) spotsView.numbers.add(i + 1);
        }
        if (store.mode == Store.MODE_CLICK && store.hasArea())
            spotsView.area = new Rect(store.areaX, store.areaY, store.areaX + store.areaW, store.areaY + store.areaH);
        add(spotsView, overlayParams(WindowManager.LayoutParams.MATCH_PARENT, WindowManager.LayoutParams.MATCH_PARENT, false));
    }

    private void editSpotsFromPanel() {
        if (busy()) stopRun();
        if (store.mode == Store.MODE_MACRO) { openApp(Store.MODE_MACRO); return; }
        if (store.mode == Store.MODE_PICTURE) { capturePicture(false); return; }
        pickClickOrSequence(store.mode, false);
    }

    /** Opens the picker for the Click spot or the Sequence spots and saves the result. */
    void pickClickOrSequence(int mode, boolean returnToApp) {
        if (mode == Store.MODE_CLICK && store.useArea) {
            List<int[]> start = new ArrayList<>();
            if (store.hasArea()) {
                start.add(new int[] { store.areaX, store.areaY });
                start.add(new int[] { store.areaX + store.areaW - 1, store.areaY + store.areaH - 1 });
            }
            pick(PickerView.AREA, start, "Drag a box over the area to tap in.", pts -> {
                int[] a = pts.get(0), b = pts.get(1);
                store.areaX = Math.min(a[0], b[0]); store.areaY = Math.min(a[1], b[1]);
                store.areaW = Math.abs(a[0] - b[0]) + 1; store.areaH = Math.abs(a[1] - b[1]) + 1;
                store.save(this);
                if (returnToApp) openApp(Store.MODE_CLICK); else tellUiChanged();
            });
        } else if (mode == Store.MODE_CLICK) {
            List<int[]> start = new ArrayList<>();
            if (store.clickX >= 0) start.add(new int[] { store.clickX, store.clickY });
            pick(PickerView.ONE, start, "Tap where Autoclicker should tap. Drag to fine-tune.", pts -> {
                if (!pts.isEmpty()) { store.clickX = pts.get(0)[0]; store.clickY = pts.get(0)[1]; store.save(this); }
                if (returnToApp) openApp(Store.MODE_CLICK); else tellUiChanged();
            });
        } else {
            List<int[]> start = new ArrayList<>();
            for (Store.Spot p : store.spots) start.add(new int[] { p.x, p.y });
            pick(PickerView.MANY, start, "Tap to add spots in order. Drag a spot to move it.", pts -> {
                List<Store.Spot> old = new ArrayList<>(store.spots);
                store.spots.clear();
                for (int i = 0; i < pts.size(); i++) {
                    Store.Spot sp = i < old.size() ? old.get(i) : new Store.Spot();
                    int dx = pts.get(i)[0] - sp.x, dy = pts.get(i)[1] - sp.y;
                    sp.x += dx; sp.y += dy;
                    if (sp.slide) { sp.x2 += dx; sp.y2 += dy; }   // the whole slide moves along
                    store.spots.add(sp);
                }
                store.save(this);
                if (returnToApp) openApp(Store.MODE_SEQUENCE); else tellUiChanged();
            });
        }
    }

    void openApp(int tab) {
        Intent i = new Intent(this, MainActivity.class);
        i.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK | Intent.FLAG_ACTIVITY_REORDER_TO_FRONT | Intent.FLAG_ACTIVITY_SINGLE_TOP);
        if (tab >= 0) i.putExtra("tab", tab);
        try { startActivity(i); } catch (RuntimeException ignored) { }
    }

    // ---------- picker ----------

    interface PickDone { void done(List<int[]> points); }

    void pick(int pickMode, List<int[]> start, String hint, PickDone done) {
        Ui.init(this);
        if (busy()) stopRun();   // else it would tap on the picker
        remove(picker);
        if (panel != null) panel.setVisibility(View.GONE);
        if (bubble != null) bubble.setVisibility(View.GONE);
        picker = new PickerView(this, pickMode, start, hint, (pts, ok) -> {
            remove(picker);
            picker = null;
            if (panel != null) panel.setVisibility(View.VISIBLE);
            if (bubble != null) bubble.setVisibility(View.VISIBLE);
            if (ok) done.done(pts);
            else if (store.backToApp) openApp(-1);
        });
        add(picker, overlayParams(WindowManager.LayoutParams.MATCH_PARENT, WindowManager.LayoutParams.MATCH_PARENT, true));
    }

    // ---------- capturing a picture (Picture mode) ----------

    interface PicDone { void done(Store.Pic p); }

    void capturePicture(boolean returnToApp) { capturePicture(returnToApp, null); }

    /**
     * Takes a screenshot, lets you box the thing to find, and saves it as a new picture. For a reaction or a spot (forReaction
     * isn't null) the picture starts off in the Picture tab, so Picture mode doesn't tap it, and the tab it came from opens after.
     */
    void capturePicture(boolean returnToApp, PicDone forReaction) {
        final int tab = forReaction != null ? store.mode : Store.MODE_PICTURE;
        if (Build.VERSION.SDK_INT < 30) {
            Toast.makeText(this, "Picture mode needs Android 11 or newer.", Toast.LENGTH_LONG).show();
            return;
        }
        Ui.init(this);
        stopRun();
        remove(cropper); cropper = null;
        setFloatingVisible(false);
        // wait for the app (or the panel) to get out of the way first
        h.postDelayed(() -> Looker.shoot(this, (bmp, err) -> {
            if (bmp == null) {
                setFloatingVisible(true);
                Toast.makeText(this, err == ERROR_TAKE_SCREENSHOT_NO_ACCESSIBILITY_ACCESS
                        ? "Android won't let Autoclicker see the screen yet. Turn Autoclicker off and on again in Accessibility settings."
                        : "Couldn't take a screenshot. Try again.", Toast.LENGTH_LONG).show();
                if (returnToApp) openApp(tab);
                return;
            }
            Point sc = screen();
            cropper = new CropView(this, bmp, sc.x, sc.y, (box, retake) -> {
                remove(cropper);
                cropper = null;
                if (retake) {
                    bmp.recycle();
                    Toast.makeText(this, "Taking a new screenshot in 3 s…", Toast.LENGTH_SHORT).show();
                    h.postDelayed(() -> capturePicture(returnToApp, forReaction), 2500);
                    return;
                }
                setFloatingVisible(true);
                if (box != null) {
                    Store.Pic pic = savePicture(bmp, box, forReaction != null);
                    if (pic != null && forReaction != null) forReaction.done(pic);
                    Toast.makeText(this, pic != null ? "Saved " + pic.name : "Couldn't save the picture.", Toast.LENGTH_SHORT).show();
                }
                bmp.recycle();
                if (returnToApp || (box == null && store.backToApp)) openApp(tab);
            });
            add(cropper, overlayParams(WindowManager.LayoutParams.MATCH_PARENT, WindowManager.LayoutParams.MATCH_PARENT, true));
        }), 500);
    }

    private void setFloatingVisible(boolean on) {
        int v = on ? View.VISIBLE : View.GONE;
        if (panel != null) panel.setVisibility(v);
        if (bubble != null) bubble.setVisibility(v);
    }

    /** Saves the boxed part of the screenshot as a PNG and adds it to the Picture tab. Returns it, or null. */
    private Store.Pic savePicture(Bitmap shot, android.graphics.Rect box, boolean forReaction) {
        Bitmap part = null;
        File f = new File(Store.picDir(this), "pic-" + System.currentTimeMillis() + ".png");
        try (OutputStream out = new FileOutputStream(f)) {
            part = Bitmap.createBitmap(shot, box.left, box.top, box.width(), box.height());
            if (!part.compress(Bitmap.CompressFormat.PNG, 100, out)) throw new java.io.IOException("not written");
        } catch (Exception | OutOfMemoryError e) {
            f.delete();
            return null;
        } finally {
            if (part != null && part != shot) part.recycle();
        }
        Store.Pic p = new Store.Pic();
        int n = store.pics.size() + 1;
        p.name = "Picture " + n;
        p.file = f.getName();
        p.capW = shot.getWidth();
        p.capH = shot.getHeight();
        p.off = forReaction;
        store.pics.add(p);
        if (!forReaction) store.mode = Store.MODE_PICTURE;
        store.save(this);
        updatePanel();
        tellUi();
        tellUiChanged();
        return p;
    }

    // ---------- recorder ----------

    interface RecordDone { void done(List<Store.Step> steps); }

    void record(RecordDone done) {
        Ui.init(this);
        stopRun();
        remove(recorder);
        if (panel != null) panel.setVisibility(View.GONE);
        if (bubble != null) bubble.setVisibility(View.GONE);
        recorder = new RecorderView(this, steps -> {
            remove(recorder);
            recorder = null;
            if (panel != null) panel.setVisibility(View.VISIBLE);
            if (bubble != null) bubble.setVisibility(View.VISIBLE);
            done.done(steps);
        });
        recorderLp = overlayParams(WindowManager.LayoutParams.MATCH_PARENT, WindowManager.LayoutParams.MATCH_PARENT, true);
        add(recorder, recorderLp);
    }

    private WindowManager.LayoutParams recorderLp;
    private int passes;          // touches let through so far

    /** Lets a recorded touch through to the app below: the recorder stops catching touches, the gesture is replayed, then it catches again. */
    void replayThrough(GestureDescription g, long durMs) {
        if (recorder == null) return;
        setRecorderTouchable(false);
        final int pass = ++passes;     // what an older touch still has planned must not end this one early
        final Runnable again = () -> { if (pass == passes) setRecorderTouchable(true); };
        final RecorderView r = recorder;
        h.postDelayed(() -> {
            if (recorder != r || pass != passes) return;
            boolean ok;
            try {
                ok = dispatchGesture(g, new GestureResultCallback() {
                    @Override public void onCompleted(GestureDescription d) { h.postDelayed(again, 40); }
                    @Override public void onCancelled(GestureDescription d) { h.postDelayed(again, 40); }
                }, h);
            } catch (RuntimeException e) { ok = false; }
            if (!ok) again.run();
            else h.postDelayed(again, durMs + 1500);
        }, 60);
    }

    private void setRecorderTouchable(boolean on) {
        if (recorder == null || recorderLp == null) return;
        int f = recorderLp.flags;
        if (on) f &= ~WindowManager.LayoutParams.FLAG_NOT_TOUCHABLE;
        else f |= WindowManager.LayoutParams.FLAG_NOT_TOUCHABLE;
        if (f == recorderLp.flags) return;
        recorderLp.flags = f;
        try { wm.updateViewLayout(recorder, recorderLp); } catch (RuntimeException ignored) { }
        recorder.setPassing(!on);
    }

    // ---------- dragging a floating window ----------

    /** Moves a floating window with a finger; a tap without moving clicks. */
    private final class Drag implements View.OnTouchListener {
        private final View win;
        private final WindowManager.LayoutParams lp;
        private final View.OnClickListener tap;
        private float sx, sy;
        private int ox, oy;
        private boolean moved;
        private final int slop = ViewConfiguration.get(ClickService.this).getScaledTouchSlop();

        Drag(View win, WindowManager.LayoutParams lp, View.OnClickListener tap) { this.win = win; this.lp = lp; this.tap = tap; }

        void attach(View v) { v.setOnTouchListener(this); }

        @Override public boolean onTouch(View v, MotionEvent e) {
            switch (e.getActionMasked()) {
                case MotionEvent.ACTION_DOWN:
                    sx = e.getRawX(); sy = e.getRawY(); ox = lp.x; oy = lp.y; moved = false;
                    if (win == bubble && busy()) stopRun();   // it shows a stop sign then
                    return true;
                case MotionEvent.ACTION_MOVE:
                    float dx = e.getRawX() - sx, dy = e.getRawY() - sy;
                    if (!moved && Math.hypot(dx, dy) < slop) return true;
                    moved = true;
                    lp.x = ox + (int) dx; lp.y = oy + (int) dy;
                    try { wm.updateViewLayout(win, lp); } catch (RuntimeException ignored) { }
                    return true;
                case MotionEvent.ACTION_UP:
                    if (moved) {
                        keepOnScreen(win, lp);
                        store.panelX = lp.x; store.panelY = lp.y;
                        store.save(ClickService.this);
                    } else if (tap != null) {
                        v.performHapticFeedback(android.view.HapticFeedbackConstants.VIRTUAL_KEY);
                        tap.onClick(v);
                    }
                    return true;
                default:
                    return true;
            }
        }
    }
}
