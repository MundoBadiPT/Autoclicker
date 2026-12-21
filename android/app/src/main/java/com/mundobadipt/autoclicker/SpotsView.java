package com.mundobadipt.autoclicker;

import android.content.Context;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.Paint;
import android.graphics.Rect;
import android.view.View;

import java.util.ArrayList;
import java.util.List;

/** Draws the spots of a run over the screen. It never catches touches. */
final class SpotsView extends View {
    final List<int[]> points = new ArrayList<>();
    boolean numbered;
    Rect area;
    private final Paint ring = new Paint(Paint.ANTI_ALIAS_FLAG), fill = new Paint(Paint.ANTI_ALIAS_FLAG), num = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final int[] loc = new int[2];

    SpotsView(Context c) {
        super(c);
        ring.setStyle(Paint.Style.STROKE);
        ring.setStrokeWidth(Ui.dp(2));
        ring.setColor(Ui.alpha(Ui.pal.accent(), 0.75f));
        fill.setColor(Ui.alpha(Ui.pal.accent(), 0.22f));
        num.setColor(Color.WHITE);
        num.setTextAlign(Paint.Align.CENTER);
        num.setTextSize(Ui.dp(11));
        num.setFakeBoldText(true);
    }

    @Override protected void onDraw(Canvas c) {
        getLocationOnScreen(loc);
        if (area != null) c.drawRect(area.left - loc[0], area.top - loc[1], area.right - loc[0], area.bottom - loc[1], ring);
        float r = Ui.dp(14);
        for (int i = 0; i < points.size(); i++) {
            float x = points.get(i)[0] - loc[0], y = points.get(i)[1] - loc[1];
            c.drawCircle(x, y, r, fill);
            c.drawCircle(x, y, r, ring);
            if (numbered) c.drawText(String.valueOf(i + 1), x, y + Ui.dp(4), num);
            else c.drawCircle(x, y, Ui.dp(3), ring);
        }
    }
}
