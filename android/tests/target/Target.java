package com.mundobadipt.target;

import android.app.Activity;
import android.content.Context;
import android.graphics.Canvas;
import android.graphics.Paint;
import android.os.Bundle;
import android.util.Log;
import android.util.SparseArray;
import android.view.MotionEvent;
import android.view.View;

/**
 * Only for the emulator test: writes every finger it gets to the log (time, x, y, how long it was down, and where it left).
 * Started with "button", it also shows a button that moves to the next place each time it's tapped.
 */
public final class Target extends Activity {
    private final SparseArray<long[]> down = new SparseArray<>();
    private boolean button;
    private int place;
    private android.view.VelocityTracker vt;
    private String path = "";
    static final float[][] PLACES = { { 0.6f, 0.3f }, { 0.8f, 0.55f }, { 0.55f, 0.7f }, { 0.8f, 0.35f } };

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        button = getIntent().getBooleanExtra("button", false);
        setContentView(new Board(this));
    }

    private final class Board extends View {
        private final Paint paint = new Paint();

        Board(Context c) { super(c); setBackgroundColor(0xFF205080); }

        private int size() { return getWidth() / 6; }
        private int left() { return Math.round(getWidth() * PLACES[place][0]) - size() / 2; }
        private int top() { return Math.round(getHeight() * PLACES[place][1]) - size() / 2; }

        private final java.util.List<long[]> rings = new java.util.ArrayList<>();
        private int score;

        @Override protected void onDraw(Canvas c) {
            long now = android.os.SystemClock.uptimeMillis();
            paint.setAntiAlias(true); paint.setColor(0xFFFFFFFF); paint.setTextSize(getWidth() / 14f);
            c.drawText("Chests: " + score, getWidth() / 3f, getHeight() / 9f, paint);
            for (int i = rings.size() - 1; i >= 0; i--) {
                float k = (now - rings.get(i)[0]) / 450f;
                if (k > 1) { rings.remove(i); continue; }
                paint.setColor(((int) (200 * (1 - k)) << 24) | 0x8FE0FF);
                c.drawCircle(rings.get(i)[1], rings.get(i)[2], getWidth() * (0.03f + 0.07f * k), paint);
            }
            if (!rings.isEmpty()) postInvalidateOnAnimation();
            if (!button) return;
            int s = size(), x = left(), y = top();
            paint.setColor(0xFFFFC020);
            c.drawRect(x, y, x + s, y + s, paint);
            paint.setColor(0xFF702010);
            c.drawRect(x + s / 5f, y + s / 5f, x + s / 2f, y + s / 1.2f, paint);
            c.drawCircle(x + s * 0.72f, y + s * 0.4f, s * 0.15f, paint);
        }

        @Override public boolean onTouchEvent(MotionEvent e) {
            int i = e.getActionIndex(), id = e.getPointerId(i);
            // getRawX(i) needs Android 10: the finger's place on the screen is the view's place plus the place in the view
            int[] at = new int[2];
            getLocationOnScreen(at);
            int x = Math.round(e.getX(i) + at[0]), y = Math.round(e.getY(i) + at[1]);
            if (e.getActionMasked() == MotionEvent.ACTION_DOWN) vt = android.view.VelocityTracker.obtain();
            if (vt != null) vt.addMovement(e);
            for (int k = 0; k < e.getHistorySize(); k++) path += " h" + (e.getHistoricalEventTime(k) - e.getDownTime()) + ":" + e.getHistoricalX(i, k) + "," + e.getHistoricalY(i, k);
            path += " a" + e.getActionMasked() + "@" + (e.getEventTime() - e.getDownTime()) + ":" + e.getX(i) + "," + e.getY(i) + "+" + at[0] + "," + at[1];
            if (e.getActionMasked() == MotionEvent.ACTION_UP) { vt.computeCurrentVelocity(1000); Log.i("TapPath", "v=" + Math.round(Math.hypot(vt.getXVelocity(), vt.getYVelocity())) + path); path = ""; }
            switch (e.getActionMasked()) {
                case MotionEvent.ACTION_DOWN:
                case MotionEvent.ACTION_POINTER_DOWN:
                    down.put(id, new long[] { e.getEventTime(), x, y }); rings.add(new long[] { e.getEventTime(), x - at[0], y - at[1] }); invalidate();
                    break;
                case MotionEvent.ACTION_UP:
                case MotionEvent.ACTION_POINTER_UP:
                    long[] d = down.get(id);
                    if (d == null) break;
                    Log.i("TapTarget", "tap " + d[0] + " " + d[1] + " " + d[2] + " " + (e.getEventTime() - d[0]) + " " + x + " " + y);
                    int s = size();
                    if (button && e.getX(i) >= left() && e.getY(i) >= top() && e.getX(i) < left() + s && e.getY(i) < top() + s) {
                        score++; place = (place + 1) % PLACES.length;
                        invalidate();
                    }
                    break;
                case MotionEvent.ACTION_CANCEL:
                    Log.i("TapTarget", "cancel " + e.getDownTime());
                    break;
                default:
                    break;
            }
            return true;
        }
    }
}
