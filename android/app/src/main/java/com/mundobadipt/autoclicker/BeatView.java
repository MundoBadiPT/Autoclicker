package com.mundobadipt.autoclicker;

import android.content.Context;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.Paint;
import android.view.MotionEvent;
import android.view.View;
import android.view.ViewConfiguration;

import java.util.ArrayList;
import java.util.List;

/** The beat grid: a line for every spot that plays in the rounds, a box for every step. Tap a box, or drag to the right to keep the finger down. */
final class BeatView extends View {
    private final Store s;
    final List<Integer> lanes = new ArrayList<>();   // the spots that have a line
    int pattern;
    float head = -1;              // the step it's at while you tap it in (-1: not playing)
    Runnable changed;             // after a box was changed
    private final boolean small;  // only shows it
    private final Paint p = new Paint(Paint.ANTI_ALIAS_FLAG), num = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final float slop;
    private int row = -1, step, len;
    private boolean drag, was;    // was: the box you pressed had a tap already
    private float downX;
    private String before;

    BeatView(Context c, Store s, int pattern, boolean small) {
        super(c);
        this.s = s; this.pattern = pattern; this.small = small;
        for (int i = 0; i < s.spots.size(); i++) if (s.hasLine(i)) lanes.add(i);
        num.setTextAlign(Paint.Align.CENTER);
        num.setTextSize(Ui.dp(small ? 9 : 12));
        num.setFakeBoldText(true);
        slop = ViewConfiguration.get(c).getScaledTouchSlop();
        setContentDescription("Beat grid");
    }

    static int color(int spot) { return Ui.pal.kinds[spot % Ui.pal.kinds.length]; }

    private int rowH() { return Ui.dp(small ? 14 : 44); }
    private float left() { return Ui.dp(small ? 0 : 30); }
    private float cell() { return (getWidth() - left()) / s.beatSteps; }

    @Override protected void onMeasure(int w, int h) { setMeasuredDimension(MeasureSpec.getSize(w), Math.max(1, lanes.size()) * rowH()); }

    @Override protected void onDraw(Canvas c) {
        float x0 = left(), w = cell(), gap = Ui.dp(small ? 1 : 1.5f);
        int h = rowH();
        for (int r = 0; r < lanes.size(); r++) {
            Store.Spot sp = s.spots.get(lanes.get(r));
            int col = color(lanes.get(r));
            boolean plays = !sp.off && sp.look == Taps.NO_PICTURE;
            float y = r * h;
            if (!small) {
                p.setColor(Ui.alpha(col, plays ? 1 : 0.35f));
                c.drawCircle(Ui.dp(13), y + h / 2f, Ui.dp(12), p);
                num.setColor(Ui.pal.light ? Color.WHITE : 0xFF14101E);
                c.drawText(String.valueOf(lanes.get(r) + 1), Ui.dp(13), y + h / 2f + Ui.dp(4.5f), num);
            }
            for (int i = 0; i < s.beatSteps; i++) {
                boolean now = head >= 0 && (int) head == i;
                p.setColor(now ? Ui.pal.chipHover : i / 4 % 2 == 0 ? Ui.pal.chip : Ui.alpha(Ui.pal.text, 0.03f));
                c.drawRect(x0 + i * w + gap, y + gap, x0 + (i + 1) * w - gap, y + h - gap, p);
                p.setColor(Ui.pal.line);
                if (i % 4 == 0) c.drawRect(x0 + i * w - Ui.dp(0.5f), y + gap, x0 + i * w + Ui.dp(0.5f), y + h - gap, p);
            }
            for (int i = 0; i < s.beatSteps; i++) {
                int n = Beat.length(sp.beat, pattern, s.beatSteps, i);
                if (n == 0) continue;
                boolean on = head >= i && head < i + n;
                float in = Ui.dp(small ? 1.5f : 3);
                p.setColor(Ui.alpha(on ? Color.WHITE : col, plays ? 1 : 0.35f));
                c.drawRect(x0 + i * w + in, y + in, x0 + (i + n) * w - in, y + h - in, p);
                if (n > 1) {   // where the finger goes down
                    p.setColor(Ui.alpha(0xFF000000, 0.28f));
                    c.drawRect(x0 + (i + 1) * w - in, y + h * 0.42f, x0 + (i + n) * w - in * 2, y + h * 0.58f, p);
                }
            }
        }
    }

    private Store.Spot spot() { return s.spots.get(lanes.get(row)); }

    @Override public boolean onTouchEvent(MotionEvent e) {
        if (small) return false;
        int at = (int) Math.floor((e.getX() - left()) / cell());
        switch (e.getActionMasked()) {
            case MotionEvent.ACTION_DOWN:
                row = (int) (e.getY() / rowH());
                if (row < 0 || row >= lanes.size() || at < 0 || at >= s.beatSteps) { row = -1; return true; }
                downX = e.getX();
                before = spot().beat;
                drag = false;
                int start = Beat.startOf(before, pattern, at);
                was = start >= 0;
                step = was ? start : at;
                return true;
            case MotionEvent.ACTION_MOVE:
                if (row < 0) return true;
                if (!drag && Math.abs(e.getX() - downX) > slop) {
                    drag = true;
                    len = 0;
                    getParent().requestDisallowInterceptTouchEvent(true);   // not the page: this drag is for the finger's time
                }
                if (drag) {
                    int n = Math.max(1, Math.min(s.beatSteps - step, at - step + 1));
                    if (n != len) { len = n; spot().beat = Beat.put(before, pattern, s.beatSteps, step, n); invalidate(); }
                }
                return true;
            case MotionEvent.ACTION_UP:
                if (row < 0) return true;
                if (!drag) spot().beat = was ? Beat.erase(before, pattern, step) : Beat.put(before, pattern, s.beatSteps, step, 1);
                row = -1;
                performHapticFeedback(android.view.HapticFeedbackConstants.KEYBOARD_TAP);
                invalidate();
                if (changed != null) changed.run();
                return true;
            case MotionEvent.ACTION_CANCEL:   // the page scrolls instead
                if (row >= 0) spot().beat = before;
                row = -1;
                invalidate();
                return true;
            default:
                return true;
        }
    }
}
