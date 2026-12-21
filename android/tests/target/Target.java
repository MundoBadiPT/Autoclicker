package com.mundobadipt.target;

import android.app.Activity;
import android.os.Bundle;
import android.util.Log;
import android.view.MotionEvent;
import android.view.View;

/** Only for the emulator test: writes every touch it gets to the log (time, x, y, how long it was down). */
public final class Target extends Activity {
    private long downAt;
    private int x, y;

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        View v = new View(this);
        v.setBackgroundColor(0xFF205080);
        v.setOnTouchListener((w, e) -> {
            if (e.getActionMasked() == MotionEvent.ACTION_DOWN) { downAt = e.getEventTime(); x = Math.round(e.getRawX()); y = Math.round(e.getRawY()); }
            else if (e.getActionMasked() == MotionEvent.ACTION_UP) Log.i("TapTarget", "tap " + downAt + " " + x + " " + y + " " + (e.getEventTime() - downAt));
            else if (e.getActionMasked() == MotionEvent.ACTION_CANCEL) Log.i("TapTarget", "cancel " + downAt);
            return true;
        });
        setContentView(v);
    }
}
