package com.mundobadipt.autoclicker;

import android.content.Context;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.Paint;
import android.media.AudioManager;
import android.os.SystemClock;
import android.util.SparseArray;
import android.view.MotionEvent;
import android.view.View;

/**
 * Tap it in: a pad for every line of the beat grid. The pattern plays round and round with a soft tick on every beat, and
 * what you tap (with as many fingers as you like) lands on the nearest step. Keep a pad down, and the finger stays down.
 */
final class PadsView extends View {
    private final Store s;
    private final BeatView grid;
    private final AudioManager sound;
    private final long t0 = SystemClock.uptimeMillis() + 600;   // a moment to get your fingers ready
    private final SparseArray<long[]> down = new SparseArray<>();   // finger: pad, step, when
    private final Paint p = new Paint(Paint.ANTI_ALIAS_FLAG), num = new Paint(Paint.ANTI_ALIAS_FLAG);
    private long lastBeat = -1;

    PadsView(Context c, Store s, BeatView grid) {
        super(c);
        this.s = s; this.grid = grid;
        sound = (AudioManager) c.getSystemService(Context.AUDIO_SERVICE);
        num.setTextAlign(Paint.Align.CENTER);
        num.setTextSize(Ui.dp(22));
        num.setFakeBoldText(true);
        setContentDescription("Pads");
    }

    private double stepMs() { return Math.max(Beat.MIN_MS, s.beatMs / Store.SPEEDS[s.seqSpeed]); }
    private int cols() { int n = grid.lanes.size(); return n == 1 ? 1 : n <= 6 ? 2 : 3; }
    private int rows() { return (grid.lanes.size() + cols() - 1) / cols(); }

    private int padAt(float x, float y) {
        int c = (int) (x * cols() / getWidth()), r = (int) (y * rows() / getHeight()), k = r * cols() + c;
        return c < 0 || r < 0 || c >= cols() || k >= grid.lanes.size() ? -1 : k;
    }

    @Override protected void onDraw(Canvas c) {
        long now = SystemClock.uptimeMillis();
        double at = (now - t0) / stepMs();
        if (at >= 0) {
            grid.head = (float) (at % s.beatSteps);
            long beat = (long) (at / 4);
            if (beat != lastBeat) {
                lastBeat = beat;
                if (sound != null) sound.playSoundEffect(AudioManager.FX_KEYPRESS_STANDARD, beat * 4 % s.beatSteps == 0 ? 0.7f : 0.35f);
            }
        }
        // what's held grows while it's down
        for (int i = 0; i < down.size(); i++) hold(down.valueAt(i), now);
        grid.invalidate();
        float w = getWidth() / (float) cols(), h = getHeight() / (float) rows(), in = Ui.dp(4);
        for (int k = 0; k < grid.lanes.size(); k++) {
            float x = k % cols() * w, y = k / cols() * h;
            int spot = grid.lanes.get(k), col = BeatView.color(spot);
            boolean on = false;
            for (int i = 0; i < down.size(); i++) on |= down.valueAt(i)[0] == k;
            int step = (int) grid.head, start = grid.head < 0 ? -1 : Beat.startOf(s.spots.get(spot).beat, grid.pattern, step);
            boolean plays = start >= 0 && Beat.length(s.spots.get(spot).beat, grid.pattern, s.beatSteps, start) > step - start;
            p.setColor(Ui.alpha(col, on ? 1 : plays ? 0.6f : 0.22f));
            c.drawRect(x + in, y + in, x + w - in, y + h - in, p);
            num.setColor(on && !Ui.pal.light ? 0xFF14101E : on ? Color.WHITE : Ui.pal.text);
            String name = s.spots.get(spot).name;
            c.drawText(name.isEmpty() ? String.valueOf(spot + 1) : name.length() > 12 ? name.substring(0, 11) + "…" : name, x + w / 2, y + h / 2 + Ui.dp(8), num);
        }
        postInvalidateOnAnimation();
    }

    private void hold(long[] d, long now) {
        int n = (int) Math.round((now - d[2]) / stepMs());
        n = Math.min(n, (int) (s.beatSteps - d[1]));
        if (n < 2) return;
        Store.Spot sp = s.spots.get(grid.lanes.get((int) d[0]));
        if (Beat.length(sp.beat, grid.pattern, s.beatSteps, (int) d[1]) != n) sp.beat = Beat.put(sp.beat, grid.pattern, s.beatSteps, (int) d[1], n);
    }

    @Override public boolean onTouchEvent(MotionEvent e) {
        int i = e.getActionIndex(), id = e.getPointerId(i);
        switch (e.getActionMasked()) {
            case MotionEvent.ACTION_DOWN:
            case MotionEvent.ACTION_POINTER_DOWN:
                int k = padAt(e.getX(i), e.getY(i));
                long at = Math.round((e.getEventTime() - t0) / stepMs());
                if (k < 0 || at < 0) return true;
                int step = (int) (at % s.beatSteps);
                Store.Spot sp = s.spots.get(grid.lanes.get(k));
                sp.beat = Beat.put(sp.beat, grid.pattern, s.beatSteps, step, 1);
                down.put(id, new long[] { k, step, e.getEventTime() });
                return true;
            case MotionEvent.ACTION_UP:
            case MotionEvent.ACTION_POINTER_UP:
                long[] d = down.get(id);
                if (d != null) hold(d, e.getEventTime());
                down.remove(id);
                return true;
            case MotionEvent.ACTION_CANCEL:
                down.clear();
                return true;
            default:
                return true;
        }
    }
}
