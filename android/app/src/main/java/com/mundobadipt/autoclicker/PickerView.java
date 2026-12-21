package com.mundobadipt.autoclicker;

import android.content.Context;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.Paint;
import android.view.Gravity;
import android.view.MotionEvent;
import android.widget.FrameLayout;
import android.widget.LinearLayout;
import android.widget.TextView;

import java.util.ArrayList;
import java.util.List;

/** A see-through layer over the whole screen to choose spots: tap to place, drag to move. */
final class PickerView extends FrameLayout {
    static final int ONE = 0, MANY = 1, SWIPE = 2, AREA = 3;

    interface Result { void on(List<int[]> points, boolean ok); }

    private final int mode;
    private final List<int[]> pts = new ArrayList<>();
    private final Result result;
    private final LinearLayout bar;
    private final TextView doneBtn;
    private boolean barTop = true, touching;
    private int dragIdx = -1;
    private final int[] loc = new int[2];
    private final Paint ring = new Paint(Paint.ANTI_ALIAS_FLAG), fill = new Paint(Paint.ANTI_ALIAS_FLAG),
            line = new Paint(Paint.ANTI_ALIAS_FLAG), num = new Paint(Paint.ANTI_ALIAS_FLAG), tag = new Paint(Paint.ANTI_ALIAS_FLAG);

    PickerView(Context c, int mode, List<int[]> start, String hint, Result result) {
        super(c);
        this.mode = mode;
        this.result = result;
        for (int[] p : start) pts.add(new int[] { p[0], p[1] });
        setWillNotDraw(false);

        ring.setStyle(Paint.Style.STROKE);
        ring.setStrokeWidth(Ui.dp(2.5f));
        ring.setColor(Ui.pal.accent());
        fill.setColor(Ui.alpha(Ui.pal.accent(), 0.3f));
        line.setStrokeWidth(Ui.dp(1));
        line.setColor(0xB3FFFFFF);
        num.setColor(Color.WHITE);
        num.setTextAlign(Paint.Align.CENTER);
        num.setTextSize(Ui.dp(13));
        num.setFakeBoldText(true);
        tag.setColor(Color.WHITE);
        tag.setTextSize(Ui.dp(13));
        tag.setFakeBoldText(true);
        tag.setShadowLayer(Ui.dp(3), 0, 0, Color.BLACK);

        bar = Ui.column(c);
        bar.setPadding(Ui.dp(12), Ui.dp(10), Ui.dp(12), Ui.dp(12));
        bar.setBackground(Ui.shape(Ui.alpha(Ui.solidCard(), 0.95f), Ui.pal.line, 18));
        TextView h = Ui.text(c, hint, 14, Ui.pal.text, true);
        h.setPadding(Ui.dp(2), 0, Ui.dp(2), Ui.dp(8));
        bar.addView(h);
        TextView cancel = Ui.button(c, "Cancel", v -> result.on(pts, false));
        TextView undo = Ui.button(c, mode == MANY ? "Undo" : "Clear", v -> {
            if (!pts.isEmpty()) pts.remove(pts.size() - 1);
            if (mode != MANY) pts.clear();
            refresh();
        });
        TextView move = Ui.button(c, "Move bar", v -> { barTop = !barTop; placeBar(); });
        doneBtn = Ui.accentButton(c, "Done", v -> { if (ready()) result.on(pts, true); });
        bar.addView(Ui.buttonRow(c, cancel, undo, move, doneBtn));
        bar.setClickable(true);   // touches on the bar never become spots or recorded taps
        addView(bar);
        placeBar();
        refresh();
    }

    private boolean ready() {
        if (mode == SWIPE || mode == AREA) return pts.size() == 2;
        return !pts.isEmpty();
    }

    private void refresh() {
        doneBtn.setAlpha(ready() ? 1f : 0.4f);
        invalidate();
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
        int x = Math.round(e.getRawX()), y = Math.round(e.getRawY());
        switch (e.getActionMasked()) {
            case MotionEvent.ACTION_DOWN:
                touching = true;
                if (mode == ONE) { pts.clear(); pts.add(new int[] { x, y }); dragIdx = 0; }
                else if (mode == SWIPE || mode == AREA) { pts.clear(); pts.add(new int[] { x, y }); pts.add(new int[] { x, y }); dragIdx = 1; }
                else {
                    dragIdx = -1;
                    double best = Ui.dp(36);
                    for (int i = 0; i < pts.size(); i++) {
                        double d = Math.hypot(pts.get(i)[0] - x, pts.get(i)[1] - y);
                        if (d < best) { best = d; dragIdx = i; }
                    }
                    if (dragIdx < 0) { pts.add(new int[] { x, y }); dragIdx = pts.size() - 1; }
                }
                refresh();
                return true;
            case MotionEvent.ACTION_MOVE:
                if (dragIdx >= 0 && dragIdx < pts.size()) { pts.get(dragIdx)[0] = x; pts.get(dragIdx)[1] = y; }
                invalidate();
                return true;
            case MotionEvent.ACTION_UP:
            case MotionEvent.ACTION_CANCEL:
                touching = false;
                if (mode == SWIPE && pts.size() == 2 && Math.hypot(pts.get(0)[0] - pts.get(1)[0], pts.get(0)[1] - pts.get(1)[1]) < Ui.dp(16))
                    pts.clear();   // too short to be a swipe
                if (mode == AREA && pts.size() == 2 && (Math.abs(pts.get(0)[0] - pts.get(1)[0]) < Ui.dp(8) || Math.abs(pts.get(0)[1] - pts.get(1)[1]) < Ui.dp(8)))
                    pts.clear();   // just a tap, not a box
                dragIdx = -1;
                refresh();
                return true;
            default:
                return true;
        }
    }

    @Override protected void onDraw(Canvas c) {
        c.drawColor(0x40000000);
        getLocationOnScreen(loc);
        float r = Ui.dp(20);
        if (mode == SWIPE && pts.size() == 2) {
            float x1 = pts.get(0)[0] - loc[0], y1 = pts.get(0)[1] - loc[1], x2 = pts.get(1)[0] - loc[0], y2 = pts.get(1)[1] - loc[1];
            Paint p = new Paint(ring);
            p.setStrokeWidth(Ui.dp(5));
            c.drawLine(x1, y1, x2, y2, p);
            double a = Math.atan2(y2 - y1, x2 - x1);
            float s = Ui.dp(18);
            c.drawLine(x2, y2, (float) (x2 - s * Math.cos(a - 0.5)), (float) (y2 - s * Math.sin(a - 0.5)), p);
            c.drawLine(x2, y2, (float) (x2 - s * Math.cos(a + 0.5)), (float) (y2 - s * Math.sin(a + 0.5)), p);
            c.drawCircle(x1, y1, r * 0.6f, fill);
            c.drawCircle(x1, y1, r * 0.6f, ring);
            return;
        }
        if (mode == AREA) {
            if (pts.size() < 2) return;
            float x1 = pts.get(0)[0] - loc[0], y1 = pts.get(0)[1] - loc[1], x2 = pts.get(1)[0] - loc[0], y2 = pts.get(1)[1] - loc[1];
            float left = Math.min(x1, x2), top = Math.min(y1, y2), right = Math.max(x1, x2), bottom = Math.max(y1, y2);
            c.drawRect(left, top, right, bottom, fill);
            c.drawRect(left, top, right, bottom, ring);
            c.drawText(Math.round(right - left + 1) + " x " + Math.round(bottom - top + 1), left + Ui.dp(8), top + Ui.dp(20), tag);
            return;
        }
        for (int i = 0; i < pts.size(); i++) {
            float x = pts.get(i)[0] - loc[0], y = pts.get(i)[1] - loc[1];
            boolean active = touching && i == dragIdx;
            if (active || mode == ONE) {
                // thin cross lines over the whole screen for precise placing (the finger hides the spot)
                c.drawLine(0, y, getWidth(), y, line);
                c.drawLine(x, 0, x, getHeight(), line);
            }
            c.drawCircle(x, y, r, fill);
            c.drawCircle(x, y, r, ring);
            if (mode == MANY) c.drawText(String.valueOf(i + 1), x, y + Ui.dp(5), num);
            else c.drawCircle(x, y, Ui.dp(3), ring);
            if (active) c.drawText(pts.get(i)[0] + ", " + pts.get(i)[1], x + Ui.dp(26), y - Ui.dp(26), tag);
        }
    }
}
