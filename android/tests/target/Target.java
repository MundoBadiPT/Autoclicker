package com.mundobadipt.target;
import android.app.Activity; import android.graphics.*; import android.os.Bundle; import android.os.SystemClock; import android.util.Log; import android.view.*;
public final class Target extends Activity {
    long downAt; int x, y;
    @Override protected void onCreate(Bundle b) { super.onCreate(b); View v = new Farm(this);
        v.setOnTouchListener((w, e) -> { if (e.getActionMasked() == MotionEvent.ACTION_DOWN) { downAt = e.getEventTime(); x = Math.round(e.getRawX()); y = Math.round(e.getRawY()); ((Farm) w).hit(x, y); }
            else if (e.getActionMasked() == MotionEvent.ACTION_UP) Log.i("TapTarget", "tap " + downAt + " " + x + " " + y + " " + (e.getEventTime() - downAt)); return true; });
        setContentView(v); }
    static final class Farm extends View {
        final long[] at = new long[600]; int n; final Paint p = new Paint(3); static final int T = 135;
        Farm(Activity a) { super(a); }
        void hit(int x, int y) { int i = y / T * 8 + x / T; if (i < 600) at[i] = SystemClock.uptimeMillis(); n++; invalidate(); }
        @Override protected void onDraw(Canvas c) { c.drawColor(0xFF26462C); long now = SystemClock.uptimeMillis();
            for (int r = 1; r * T < getHeight() - T; r++) for (int k = 0; k < 8; k++) { int i = r * 8 + k; long a = at[i] == 0 ? 99999 : now - at[i]; float x = k * T, y = r * T; p.setColor(a < 420 ? 0xFF78E678 : 0xFF68482E); c.drawRect(x + 5, y + 5, x + T - 5, y + T - 5, p);
                if (a < 420) { p.setColor(0xFF000000); p.setTextSize(48); p.setFakeBoldText(true); c.drawText("+1", x + 40, y + 84, p); } else { float f = Math.min(1, (a - 420) / 2600f); p.setColor(0xFF46B44B); c.drawCircle(x + T / 2f, y + T / 2f, 8 + f * 30, p); if (f >= 1) { p.setColor(0xFFF05A50); c.drawCircle(x + T / 2f, y + T / 2f, 12, p); } } }
            p.setColor(-1); p.setTextSize(50); p.setFakeBoldText(true); c.drawText("Test farm   Harvested: " + n, 40, 118, p); postInvalidateDelayed(33); }
    }
}
