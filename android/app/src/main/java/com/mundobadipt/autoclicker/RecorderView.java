package com.mundobadipt.autoclicker;

import android.accessibilityservice.GestureDescription;
import android.content.Context;
import android.graphics.Canvas;
import android.graphics.Paint;
import android.graphics.Path;
import android.view.Gravity;
import android.view.MotionEvent;
import android.widget.FrameLayout;
import android.widget.LinearLayout;
import android.widget.TextView;

import java.util.ArrayList;
import java.util.List;

/**
 * Records taps and swipes as macro steps. It catches each touch, saves it, then lets the same touch through
 * to the app below (replayed with a gesture), so you can play normally while recording.
 */
final class RecorderView extends FrameLayout {
    interface Done { void on(List<Store.Step> steps); }

    private final ClickService svc;
    private final Done done;
    private final List<Store.Step> steps = new ArrayList<>();
    private final LinearLayout bar;
    private final TextView info;
    private boolean barTop = true, passing, finished, down;   // down: this touch began while recording
    private float sx, sy, lx, ly;
    private long downT, lastUp = -1;
    private final Path trail = new Path();
    private final Paint border = new Paint(), trailPaint = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final int[] loc = new int[2];

    RecorderView(ClickService svc, Done done) {
        super(svc);
        this.svc = svc;
        this.done = done;
        setWillNotDraw(false);
        border.setStyle(Paint.Style.STROKE);
        border.setStrokeWidth(Ui.dp(4));
        border.setColor(0xCCFF4D6D);
        trailPaint.setStyle(Paint.Style.STROKE);
        trailPaint.setStrokeWidth(Ui.dp(4));
        trailPaint.setStrokeCap(Paint.Cap.ROUND);
        trailPaint.setColor(Ui.alpha(Ui.pal.accent2(), 0.8f));

        Context c = svc;
        bar = Ui.column(c);
        bar.setPadding(Ui.dp(12), Ui.dp(10), Ui.dp(12), Ui.dp(12));
        bar.setBackground(Ui.shape(Ui.alpha(Ui.solidCard(), 0.95f), Ui.pal.line, 18));
        info = Ui.text(c, "", 14, Ui.pal.text, true);
        info.setPadding(Ui.dp(2), 0, Ui.dp(2), Ui.dp(8));
        bar.addView(info);
        TextView undo = Ui.button(c, "Undo", v -> undo());
        TextView move = Ui.button(c, "Move bar", v -> { barTop = !barTop; placeBar(); });
        TextView stop = Ui.accentButton(c, "■ Stop", v -> finish());
        bar.addView(Ui.buttonRow(c, undo, move, stop));
        bar.setClickable(true);   // touches on the bar never become spots or recorded taps
        addView(bar);
        placeBar();
        updateInfo();
    }

    void setPassing(boolean p) { passing = p; updateInfo(); }

    void finish() {
        if (finished) return;
        finished = true;
        done.on(steps);
    }

    private void undo() {
        if (steps.isEmpty()) return;
        steps.remove(steps.size() - 1);
        if (!steps.isEmpty() && steps.get(steps.size() - 1).kind == Store.WAIT) steps.remove(steps.size() - 1);
        lastUp = -1;
        updateInfo();
    }

    private void updateInfo() {
        int n = 0;
        for (Store.Step s : steps) if (s.kind != Store.WAIT) n++;
        info.setText("● Recording: " + n + (n == 1 ? " touch" : " touches") + (passing ? "  ·  sending…" : "")
                + "\nUse the app below as normal. Volume Down also stops.");
    }

    private void placeBar() {
        FrameLayout.LayoutParams lp = new FrameLayout.LayoutParams(LayoutParams.MATCH_PARENT, LayoutParams.WRAP_CONTENT,
                barTop ? Gravity.TOP : Gravity.BOTTOM);
        lp.leftMargin = lp.rightMargin = Ui.dp(10);
        lp.topMargin = Ui.dp(44);
        lp.bottomMargin = Ui.dp(56);
        bar.setLayoutParams(lp);
    }

    @Override public boolean onTouchEvent(MotionEvent e) {
        if (finished || passing) { down = false; return true; }
        float x = e.getRawX(), y = e.getRawY();
        getLocationOnScreen(loc);
        switch (e.getActionMasked()) {
            case MotionEvent.ACTION_DOWN:
                down = true;
                sx = lx = x; sy = ly = y; downT = e.getEventTime();
                trail.reset();
                trail.moveTo(x - loc[0], y - loc[1]);
                invalidate();
                return true;
            case MotionEvent.ACTION_MOVE:
                if (!down) return true;
                lx = x; ly = y;
                trail.lineTo(x - loc[0], y - loc[1]);
                invalidate();
                return true;
            case MotionEvent.ACTION_UP:
                if (!down) return true;
                down = false;
                lx = x; ly = y;
                add(e.getEventTime());
                trail.reset();
                invalidate();
                return true;
            case MotionEvent.ACTION_CANCEL:
                down = false;
                trail.reset();
                invalidate();
                return true;
            default:
                return true;
        }
    }

    private static int round10(long ms) { return (int) (Math.round(ms / 10.0) * 10); }

    private void add(long upT) {
        long dur = Math.max(1, upT - downT);
        if (lastUp >= 0) {
            long wait = downT - lastUp;
            if (wait >= 30) { Store.Step w = new Store.Step(Store.WAIT); w.ms = round10(Math.min(wait, 3_600_000L)); steps.add(w); }
        }
        lastUp = upT;
        Store.Step s;
        GestureDescription g;
        int x = Math.round(sx), y = Math.round(sy), x2 = Math.round(lx), y2 = Math.round(ly);
        if (Math.hypot(x2 - x, y2 - y) < Ui.dp(14)) {
            if (dur < 400) { s = new Store.Step(Store.TAP); s.ms = (int) Math.max(20, Math.min(dur, 150)); }
            else { s = new Store.Step(Store.HOLD); s.ms = round10(Math.min(dur, 55_000)); }
            s.x = x; s.y = y;
            g = Engine.press(x, y, s.ms);
        } else {
            s = new Store.Step(Store.SWIPE);
            s.x = x; s.y = y; s.x2 = x2; s.y2 = y2;
            s.ms = (int) Math.max(50, Math.min(dur, 10_000));
            g = Engine.swipe(x, y, x2, y2, s.ms);
        }
        steps.add(s);
        updateInfo();
        svc.replayThrough(g, s.ms);
    }

    @Override protected void onDraw(Canvas c) {
        c.drawColor(0x14FF4D6D);
        float b = Ui.dp(2);
        c.drawRect(b, b, getWidth() - b, getHeight() - b, border);
        c.drawPath(trail, trailPaint);
    }
}
