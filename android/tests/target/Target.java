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
 * Started with "counter", it shows how often its big round button was tapped (for the pictures and the video in the store).
 */
public final class Target extends Activity {
    private final SparseArray<long[]> down = new SparseArray<>();
    private boolean button, counter;
    private int place, count;
    private long hitAt;
    static final float[][] PLACES = { { 0.6f, 0.3f }, { 0.8f, 0.55f }, { 0.55f, 0.7f }, { 0.8f, 0.35f } };

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        button = getIntent().getBooleanExtra("button", false);
        counter = getIntent().getBooleanExtra("counter", false);
        setContentView(new Board(this));
    }

    private final class Board extends View {
        private final Paint paint = new Paint();

        Board(Context c) { super(c); setBackgroundColor(0xFF205080); }

        private int size() { return getWidth() / 6; }
        private int left() { return Math.round(getWidth() * PLACES[place][0]) - size() / 2; }
        private int top() { return Math.round(getHeight() * PLACES[place][1]) - size() / 2; }

        @Override protected void onDraw(Canvas c) {
            if (counter) drawCounter(c);
            if (!button) return;
            int s = size(), x = left(), y = top();
            paint.setColor(0xFFFFC020);
            c.drawRect(x, y, x + s, y + s, paint);
            paint.setColor(0xFF702010);
            c.drawRect(x + s / 5f, y + s / 5f, x + s / 2f, y + s / 1.2f, paint);
            c.drawCircle(x + s * 0.72f, y + s * 0.4f, s * 0.15f, paint);
        }

        private void drawCounter(Canvas c) {
            float w = getWidth(), x = w / 2, y = getHeight() / 2f, r = w * 0.2f;
            c.drawColor(0xFF10131F);
            paint.setAntiAlias(true);
            paint.setTextAlign(Paint.Align.CENTER);
            paint.setColor(0xFF9AA3C0); paint.setTextSize(w * 0.05f);
            c.drawText("Tap counter", x, y - r * 2.9f, paint);
            paint.setColor(0xFFFFFFFF); paint.setTextSize(w * 0.2f);
            c.drawText(String.valueOf(count), x, y - r * 1.7f, paint);
            float t = Math.min(1, (android.os.SystemClock.uptimeMillis() - hitAt) / 350f);
            if (count > 0 && t < 1) {
                paint.setColor(0xFF2FD3F0); paint.setAlpha((int) (120 * (1 - t)));
                c.drawCircle(x, y, r * (1 + 0.5f * t), paint);
                postInvalidateOnAnimation();
            }
            paint.setColor(0xFF2A3050); paint.setAlpha(255);
            c.drawCircle(x, y, r, paint);
            paint.setColor(0xFF39406A);
            c.drawCircle(x, y, r * 0.8f, paint);
        }

        @Override public boolean onTouchEvent(MotionEvent e) {
            int i = e.getActionIndex(), id = e.getPointerId(i);
            // getRawX(i) needs Android 10: the finger's place on the screen is the view's place plus the place in the view
            int[] at = new int[2];
            getLocationOnScreen(at);
            int x = Math.round(e.getX(i) + at[0]), y = Math.round(e.getY(i) + at[1]);
            switch (e.getActionMasked()) {
                case MotionEvent.ACTION_DOWN:
                case MotionEvent.ACTION_POINTER_DOWN:
                    down.put(id, new long[] { e.getEventTime(), x, y });
                    break;
                case MotionEvent.ACTION_UP:
                case MotionEvent.ACTION_POINTER_UP:
                    long[] d = down.get(id);
                    if (d == null) break;
                    Log.i("TapTarget", "tap " + d[0] + " " + d[1] + " " + d[2] + " " + (e.getEventTime() - d[0]) + " " + x + " " + y);
                    if (counter) { count++; hitAt = android.os.SystemClock.uptimeMillis(); invalidate(); }
                    int s = size();
                    if (button && e.getX(i) >= left() && e.getY(i) >= top() && e.getX(i) < left() + s && e.getY(i) < top() + s) {
                        place = (place + 1) % PLACES.length;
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
