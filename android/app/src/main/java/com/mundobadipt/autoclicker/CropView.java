package com.mundobadipt.autoclicker;

import android.content.Context;
import android.graphics.Bitmap;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.Paint;
import android.graphics.Rect;
import android.graphics.RectF;
import android.view.Gravity;
import android.view.MotionEvent;
import android.widget.FrameLayout;
import android.widget.LinearLayout;
import android.widget.TextView;

/**
 * Shows a frozen screenshot over the whole screen and lets you drag a box around the thing Autoclicker should find.
 * Drag on empty space to draw a new box, drag inside the box to move it, drag a corner to resize it.
 */
final class CropView extends FrameLayout {
    interface Result {
        /** box is in screenshot pixels; null when cancelled. retake asks for a new screenshot in a few seconds. */
        void on(Rect box, boolean retake);
    }

    private final Bitmap shot;
    private final Result result;
    private final LinearLayout bar;
    private final TextView saveBtn, sizeText;
    private boolean barTop = true;
    private final int[] loc = new int[2];
    private final RectF box = new RectF();           // in screen pixels
    private float sx, sy, scaleX = 1, scaleY = 1;
    private int drag;                                // 0 new box, 1 move, 2..5 corners
    private final RectF start = new RectF();
    private final Paint dim = new Paint(), edge = new Paint(Paint.ANTI_ALIAS_FLAG), knob = new Paint(Paint.ANTI_ALIAS_FLAG),
            img = new Paint(Paint.FILTER_BITMAP_FLAG);

    CropView(Context c, Bitmap shot, int screenW, int screenH, Result result) {
        super(c);
        this.shot = shot;
        this.result = result;
        if (shot.getWidth() > 0 && shot.getHeight() > 0) {
            scaleX = screenW / (float) shot.getWidth();
            scaleY = screenH / (float) shot.getHeight();
        }
        setWillNotDraw(false);
        dim.setColor(0x99000000);
        edge.setStyle(Paint.Style.STROKE);
        edge.setStrokeWidth(Ui.dp(2.5f));
        edge.setColor(Ui.pal.accent());
        knob.setColor(Color.WHITE);

        bar = Ui.column(c);
        bar.setPadding(Ui.dp(12), Ui.dp(10), Ui.dp(12), Ui.dp(12));
        bar.setBackground(Ui.shape(Ui.alpha(Ui.solidCard(), 0.95f), Ui.pal.line, 18));
        TextView h = Ui.text(c, "Drag a box around the button or thing to find. Keep it small and only around what never changes.", 14, Ui.pal.text, true);
        h.setPadding(Ui.dp(2), 0, Ui.dp(2), Ui.dp(4));
        bar.addView(h);
        sizeText = Ui.text(c, "", 12, Ui.pal.muted, false);
        sizeText.setPadding(Ui.dp(2), 0, Ui.dp(2), Ui.dp(8));
        bar.addView(sizeText);
        TextView cancel = Ui.button(c, "Cancel", v -> result.on(null, false));
        TextView retake = Ui.button(c, "Retake in 3 s", v -> result.on(null, true));
        TextView move = Ui.button(c, "Move bar", v -> { barTop = !barTop; placeBar(); });
        saveBtn = Ui.accentButton(c, "Save", v -> { Rect r = shotBox(); if (r != null) result.on(r, false); });
        bar.addView(Ui.buttonRow(c, cancel, retake, move, saveBtn));
        bar.setClickable(true);
        addView(bar);
        placeBar();
        refresh();
    }

    private void placeBar() {
        FrameLayout.LayoutParams lp = new FrameLayout.LayoutParams(LayoutParams.MATCH_PARENT, LayoutParams.WRAP_CONTENT,
                barTop ? Gravity.TOP : Gravity.BOTTOM);
        lp.leftMargin = lp.rightMargin = Ui.dp(10);
        lp.topMargin = Ui.dp(44);
        lp.bottomMargin = Ui.dp(56);
        bar.setLayoutParams(lp);
    }

    /** The box in screenshot pixels, or null if it is too small. */
    private Rect shotBox() {
        Rect r = new Rect(Math.round(box.left / scaleX), Math.round(box.top / scaleY), Math.round(box.right / scaleX), Math.round(box.bottom / scaleY));
        r.intersect(0, 0, shot.getWidth(), shot.getHeight());
        return r.width() >= 12 && r.height() >= 12 ? r : null;
    }

    private void refresh() {
        Rect r = shotBox();
        saveBtn.setAlpha(r != null ? 1f : 0.4f);
        sizeText.setText(r == null ? "No box yet." : r.width() + " × " + r.height() + " px"
                + (r.width() * r.height() > 300 * 300 ? " · big boxes are slower and break more easily" : ""));
        invalidate();
    }

    @Override public boolean onTouchEvent(MotionEvent e) {
        float x = e.getRawX(), y = e.getRawY();
        switch (e.getActionMasked()) {
            case MotionEvent.ACTION_DOWN:
                sx = x; sy = y;
                start.set(box);
                drag = 0;
                float grab = Ui.dp(32);
                if (!box.isEmpty()) {
                    float[][] corners = { { box.left, box.top }, { box.right, box.top }, { box.left, box.bottom }, { box.right, box.bottom } };
                    for (int i = 0; i < 4; i++) if (Math.hypot(corners[i][0] - x, corners[i][1] - y) < grab) { drag = 2 + i; break; }
                    if (drag == 0 && box.contains(x, y)) drag = 1;
                }
                if (drag == 0) box.set(x, y, x, y);
                refresh();
                return true;
            case MotionEvent.ACTION_MOVE:
                float dx = x - sx, dy = y - sy;
                switch (drag) {
                    case 0: box.set(Math.min(sx, x), Math.min(sy, y), Math.max(sx, x), Math.max(sy, y)); break;
                    case 1: box.set(start); box.offset(dx, dy); break;
                    case 2: box.set(Math.min(start.left + dx, start.right), Math.min(start.top + dy, start.bottom), start.right, start.bottom); break;
                    case 3: box.set(start.left, Math.min(start.top + dy, start.bottom), Math.max(start.right + dx, start.left), start.bottom); break;
                    case 4: box.set(Math.min(start.left + dx, start.right), start.top, start.right, Math.max(start.bottom + dy, start.top)); break;
                    default: box.set(start.left, start.top, Math.max(start.right + dx, start.left), Math.max(start.bottom + dy, start.top)); break;
                }
                refresh();
                return true;
            default:
                refresh();
                return true;
        }
    }

    @Override protected void onDraw(Canvas c) {
        getLocationOnScreen(loc);
        c.save();
        c.translate(-loc[0], -loc[1]);
        c.scale(scaleX, scaleY);
        c.drawBitmap(shot, 0, 0, img);
        c.restore();
        c.save();
        c.translate(-loc[0], -loc[1]);
        if (box.isEmpty()) {
            c.drawRect(0, 0, getWidth() + loc[0], getHeight() + loc[1], dim);
        } else {
            float W = getWidth() + loc[0], H = getHeight() + loc[1];
            c.drawRect(0, 0, W, box.top, dim);
            c.drawRect(0, box.bottom, W, H, dim);
            c.drawRect(0, box.top, box.left, box.bottom, dim);
            c.drawRect(box.right, box.top, W, box.bottom, dim);
            c.drawRect(box, edge);
            float k = Ui.dp(6);
            c.drawCircle(box.left, box.top, k, knob);
            c.drawCircle(box.right, box.top, k, knob);
            c.drawCircle(box.left, box.bottom, k, knob);
            c.drawCircle(box.right, box.bottom, k, knob);
        }
        c.restore();
    }
}
