package com.mundobadipt.autoclicker;

import android.content.Context;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.Paint;
import android.graphics.Rect;
import android.view.View;

import java.util.ArrayList;
import java.util.HashSet;
import java.util.List;
import java.util.Set;

/** Draws the spots of a run over the screen. It never catches touches. */
final class SpotsView extends View {
    final List<int[]> points = new ArrayList<>();
    final List<Integer> numbers = new ArrayList<>();   // what's written in each one (empty: nothing)
    final List<int[]> lines = new ArrayList<>();       // x, y, x2, y2 of the slides
    private final Set<Integer> lit = new HashSet<>();  // a rehearsal: the numbers that would be tapped now
    Rect area;
    private final Paint ring = new Paint(Paint.ANTI_ALIAS_FLAG), fill = new Paint(Paint.ANTI_ALIAS_FLAG), num = new Paint(Paint.ANTI_ALIAS_FLAG), strong = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final int[] loc = new int[2];

    SpotsView(Context c) {
        super(c);
        ring.setStyle(Paint.Style.STROKE);
        ring.setStrokeWidth(Ui.dp(2));
        ring.setColor(Ui.alpha(Ui.pal.accent(), 0.75f));
        fill.setColor(Ui.alpha(Ui.pal.accent(), 0.22f));
        strong.setColor(Ui.alpha(Ui.pal.accent2(), 0.9f));
        num.setColor(Color.WHITE);
        num.setTextAlign(Paint.Align.CENTER);
        num.setTextSize(Ui.dp(11));
        num.setFakeBoldText(true);
    }

    /** Lights up these spots until the next ones. */
    void light(Set<Integer> which) {
        if (lit.equals(which)) return;
        lit.clear();
        lit.addAll(which);
        invalidate();
    }

    @Override protected void onDraw(Canvas c) {
        getLocationOnScreen(loc);
        if (area != null) c.drawRect(area.left - loc[0], area.top - loc[1], area.right - loc[0], area.bottom - loc[1], ring);
        for (int[] l : lines) c.drawLine(l[0] - loc[0], l[1] - loc[1], l[2] - loc[0], l[3] - loc[1], ring);
        float r = Ui.dp(14);
        for (int i = 0; i < points.size(); i++) {
            float x = points.get(i)[0] - loc[0], y = points.get(i)[1] - loc[1];
            if (i < numbers.size() && lit.contains(numbers.get(i))) c.drawCircle(x, y, r * 1.5f, strong);
            c.drawCircle(x, y, r, fill);
            c.drawCircle(x, y, r, ring);
            if (i < numbers.size()) c.drawText(String.valueOf(numbers.get(i)), x, y + Ui.dp(4), num);
            else c.drawCircle(x, y, Ui.dp(3), ring);
        }
    }
}
