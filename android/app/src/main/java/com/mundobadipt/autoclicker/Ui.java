package com.mundobadipt.autoclicker;

import android.content.Context;
import android.graphics.Bitmap;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.ColorFilter;
import android.graphics.Paint;
import android.graphics.PixelFormat;
import android.graphics.RadialGradient;
import android.graphics.Rect;
import android.graphics.RectF;
import android.graphics.Shader;
import android.graphics.Typeface;
import android.graphics.drawable.Drawable;
import android.graphics.drawable.GradientDrawable;
import android.graphics.drawable.StateListDrawable;
import android.text.Editable;
import android.text.InputType;
import android.text.TextWatcher;
import android.util.TypedValue;
import android.view.Gravity;
import android.view.HapticFeedbackConstants;
import android.view.MotionEvent;
import android.view.View;
import android.view.ViewGroup;
import android.view.inputmethod.EditorInfo;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.TextView;

/**
 * The Aurora Glass look, built in code: a glowing backdrop, see-through cards, square buttons in menus,
 * a rounded Start button and pill switches (the project's UI rules).
 */
final class Ui {
    static Pal pal = Pal.get(0);
    static float density = 3f;

    interface IntCb { void on(int v); }
    interface BoolCb { void on(boolean v); }

    static void init(Context c) {
        pal = Pal.get(Store.get(c).theme);
        density = c.getResources().getDisplayMetrics().density;
    }

    static int dp(float v) { return Math.round(v * density); }

    static int alpha(int color, float a) {
        int al = Math.round(Color.alpha(color) * a);
        return (Math.max(0, Math.min(255, al)) << 24) | (color & 0xFFFFFF);
    }

    static int mix(int a, int b, float t) {
        return Color.argb(Math.round(Color.alpha(a) + (Color.alpha(b) - Color.alpha(a)) * t),
                Math.round(Color.red(a) + (Color.red(b) - Color.red(a)) * t),
                Math.round(Color.green(a) + (Color.green(b) - Color.green(a)) * t),
                Math.round(Color.blue(a) + (Color.blue(b) - Color.blue(a)) * t));
    }

    /** A solid color for cards drawn where there is no backdrop behind them (the floating panel over a game). */
    static int solidCard() { return mix(pal.bg, pal.light ? Color.WHITE : pal.card, 0.6f); }

    // ---------- backgrounds ----------

    /** The window background: the theme color with three soft color glows. */
    static final class Backdrop extends Drawable {
        private final Paint p = new Paint(Paint.FILTER_BITMAP_FLAG);
        private int lastW, lastH;
        private Bitmap glow;     // drawn once, small, then stretched: the glows are soft anyway

        @Override public void draw(Canvas c) {
            Rect b = getBounds();
            int w = b.width(), h = b.height();
            if (w <= 0 || h <= 0) { c.drawColor(pal.bg); return; }
            if (w != lastW || h != lastH) {
                lastW = w; lastH = h;
                glow = paint(Math.max(1, w / 4), Math.max(1, h / 4));
            }
            c.drawBitmap(glow, null, b, p);
        }

        private static Bitmap paint(int w, int h) {
            float r = Math.max(w, h) * 0.55f;
            Shader g1 = new RadialGradient(w * 0.1f, h * 0.06f, r, pal.glow1, pal.glow1 & 0xFFFFFF, Shader.TileMode.CLAMP);
            Shader g2 = new RadialGradient(w * 0.98f, h * 0.38f, r * 0.85f, pal.glow2, pal.glow2 & 0xFFFFFF, Shader.TileMode.CLAMP);
            Shader g3 = new RadialGradient(w * 0.25f, h * 0.98f, r * 0.9f, pal.glow3, pal.glow3 & 0xFFFFFF, Shader.TileMode.CLAMP);
            Bitmap out = Bitmap.createBitmap(w, h, Bitmap.Config.ARGB_8888);
            Canvas c = new Canvas(out);
            Paint p = new Paint();
            p.setDither(true);
            c.drawColor(pal.bg);
            for (Shader g : new Shader[] { g1, g2, g3 }) { p.setShader(g); c.drawRect(0, 0, w, h, p); }
            return out;
        }
        @Override public void setAlpha(int a) { }
        @Override public void setColorFilter(ColorFilter cf) { }
        @Override public int getOpacity() { return PixelFormat.OPAQUE; }
    }

    static GradientDrawable shape(int fill, int stroke, float radiusDp) {
        GradientDrawable d = new GradientDrawable();
        d.setColor(fill);
        if (stroke != 0) d.setStroke(Math.max(1, dp(1)), stroke);
        d.setCornerRadius(dp(radiusDp));
        return d;
    }

    static GradientDrawable gradient(int a, int b, float radiusDp) {
        GradientDrawable d = new GradientDrawable(GradientDrawable.Orientation.TL_BR, new int[] { a, b });
        d.setCornerRadius(dp(radiusDp));
        return d;
    }

    static Drawable pressable(Drawable normal, Drawable pressed) {
        StateListDrawable s = new StateListDrawable();
        s.addState(new int[] { android.R.attr.state_pressed }, pressed);
        s.addState(new int[] {}, normal);
        return s;
    }

    /** A see-through card. Cards keep their rounded corners. */
    static GradientDrawable card() { return shape(pal.glass, pal.line, 18); }

    // ---------- text ----------

    private static final Typeface BOLD = Typeface.create("sans-serif-medium", Typeface.BOLD);

    static TextView text(Context c, String s, float sp, int color, boolean bold) {
        TextView t = new TextView(c);
        t.setText(s);
        t.setTextSize(TypedValue.COMPLEX_UNIT_SP, sp);
        t.setTextColor(color);
        if (bold) t.setTypeface(BOLD);
        return t;
    }

    static TextView title(Context c, String s) { return text(c, s, 20, pal.text, true); }

    /** Small caps label over a control. */
    static TextView caption(Context c, String s) {
        TextView t = text(c, s.toUpperCase(), 12, pal.muted, true);
        t.setLetterSpacing(0.08f);
        t.setPadding(0, dp(12), 0, dp(6));
        return t;
    }

    static TextView hint(Context c, String s) {
        TextView t = text(c, s, 13, pal.faint, false);
        t.setPadding(0, dp(6), 0, 0);
        return t;
    }

    // ---------- buttons ----------

    /** A square button (menus and cards use square clickable regions). Tall enough for a thumb. */
    static TextView button(Context c, String s, View.OnClickListener l) {
        TextView t = text(c, s, 15, pal.text, true);
        t.setGravity(Gravity.CENTER);
        t.setMinHeight(dp(52));
        t.setPadding(dp(14), dp(6), dp(14), dp(6));
        t.setBackground(pressable(shape(pal.chip, pal.line, 0), shape(Ui.mix(pal.chipHover, pal.accent(), 0.25f), pal.accent(), 0)));
        t.setOnClickListener(haptic(l));
        return t;
    }

    /** The main action of a card: a square button with the accent colors. */
    static TextView accentButton(Context c, String s, View.OnClickListener l) {
        TextView t = button(c, s, l);
        t.setTextColor(Color.WHITE);
        t.setBackground(pressable(gradient(pal.accent(), pal.accent2(), 0), gradient(mix(pal.accent(), Color.BLACK, 0.2f), mix(pal.accent2(), Color.BLACK, 0.2f), 0)));
        return t;
    }

    static TextView dangerButton(Context c, String s, View.OnClickListener l) {
        TextView t = button(c, s, l);
        t.setTextColor(pal.light ? 0xFFC81E3C : 0xFFFF8FA3);
        return t;
    }

    /** The big rounded Start button (kept rounded on purpose). */
    static void styleStart(TextView t, boolean running) {
        t.setTextColor(Color.WHITE);
        int a = running ? Pal.DANGER : pal.accent(), b = running ? Pal.DANGER2 : pal.accent2();
        t.setBackground(pressable(gradient(a, b, 18), gradient(mix(a, Color.BLACK, 0.2f), mix(b, Color.BLACK, 0.2f), 18)));
    }

    static View.OnClickListener haptic(final View.OnClickListener l) {
        return v -> {
            v.performHapticFeedback(HapticFeedbackConstants.VIRTUAL_KEY);
            if (l != null) l.onClick(v);
        };
    }

    // ---------- layouts ----------

    static LinearLayout column(Context c) {
        LinearLayout l = new LinearLayout(c);
        l.setOrientation(LinearLayout.VERTICAL);
        return l;
    }

    static LinearLayout row(Context c) {
        LinearLayout l = new LinearLayout(c);
        l.setOrientation(LinearLayout.HORIZONTAL);
        l.setGravity(Gravity.CENTER_VERTICAL);
        return l;
    }

    static LinearLayout.LayoutParams fill() { return new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT); }

    static LinearLayout.LayoutParams weight(float w) {
        return new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, w);
    }

    static LinearLayout.LayoutParams gapTop(int dpTop) {
        LinearLayout.LayoutParams p = fill();
        p.topMargin = dp(dpTop);
        return p;
    }

    /** A card with a title, filled by the caller. */
    static LinearLayout cardBox(Context c, String title) {
        LinearLayout box = column(c);
        box.setBackground(card());
        box.setPadding(dp(16), dp(14), dp(16), dp(16));
        if (title != null) box.addView(title(c, title));
        return box;
    }

    /** Buttons side by side with a small gap, each the same width. */
    static LinearLayout buttonRow(Context c, View... views) {
        LinearLayout r = row(c);
        for (int i = 0; i < views.length; i++) {
            LinearLayout.LayoutParams p = weight(1);
            if (i > 0) p.leftMargin = dp(8);
            r.addView(views[i], p);
        }
        return r;
    }

    // ---------- segmented choice (square) ----------

    static LinearLayout seg(Context c, String[] items, int selected, IntCb cb) {
        final LinearLayout r = row(c);
        final TextView[] tv = new TextView[items.length];
        for (int i = 0; i < items.length; i++) {
            final int idx = i;
            TextView t = text(c, items[i], 14, pal.text, true);
            t.setGravity(Gravity.CENTER);
            t.setMinHeight(dp(48));
            t.setPadding(dp(4), dp(4), dp(4), dp(4));
            t.setOnClickListener(haptic(v -> {
                paintSeg(tv, idx);
                cb.on(idx);
            }));
            tv[i] = t;
            LinearLayout.LayoutParams p = weight(1);
            if (i > 0) p.leftMargin = dp(4);
            r.addView(t, p);
        }
        paintSeg(tv, selected);
        return r;
    }

    private static void paintSeg(TextView[] tv, int sel) {
        for (int i = 0; i < tv.length; i++) {
            boolean on = i == sel;
            tv[i].setTextColor(on ? Color.WHITE : pal.muted);
            tv[i].setBackground(on ? gradient(pal.accent(), pal.accent2(), 0)
                    : pressable(shape(pal.chip, pal.line, 0), shape(pal.chipHover, pal.accent(), 0)));
        }
    }

    // ---------- number field with − and + (square) ----------

    static final class NumField extends LinearLayout {
        final EditText edit;
        int value;
        final int min, max, step;
        IntCb cb;
        private boolean setting;

        NumField(Context c, int value, int min, int max, int step, String suffix, IntCb cb) {
            super(c);
            this.min = min; this.max = max; this.step = step; this.cb = cb;
            setOrientation(HORIZONTAL);
            setGravity(Gravity.CENTER_VERTICAL);
            TextView minus = button(c, "−", v -> bump(-1));
            TextView plus = button(c, "+", v -> bump(1));
            minus.setTextSize(TypedValue.COMPLEX_UNIT_SP, 22);
            plus.setTextSize(TypedValue.COMPLEX_UNIT_SP, 22);
            edit = new EditText(c);
            edit.setInputType(InputType.TYPE_CLASS_NUMBER);
            edit.setImeOptions(EditorInfo.IME_ACTION_DONE);
            edit.setSingleLine(true);
            edit.setGravity(Gravity.CENTER);
            edit.setTextColor(pal.text);
            edit.setTextSize(TypedValue.COMPLEX_UNIT_SP, 17);
            edit.setTypeface(BOLD);
            edit.setBackground(shape(pal.light ? 0x99FFFFFF : 0x22000000, pal.line, 0));
            edit.setMinHeight(dp(52));
            edit.setPadding(dp(6), 0, dp(6), 0);
            LinearLayout.LayoutParams bp = new LinearLayout.LayoutParams(dp(56), dp(52));
            addView(minus, bp);
            LinearLayout.LayoutParams ep = new LinearLayout.LayoutParams(0, dp(52), 1);
            ep.leftMargin = dp(4); ep.rightMargin = dp(4);
            addView(edit, ep);
            if (suffix != null) {
                TextView s = text(c, suffix, 14, pal.muted, true);
                s.setPadding(0, 0, dp(8), 0);
                addView(s);
            }
            addView(plus, new LinearLayout.LayoutParams(dp(56), dp(52)));
            set(value);
            edit.addTextChangedListener(new TextWatcher() {
                @Override public void beforeTextChanged(CharSequence s, int a, int b, int d) { }
                @Override public void onTextChanged(CharSequence s, int a, int b, int d) { }
                @Override public void afterTextChanged(Editable e) {
                    if (setting) return;
                    try {
                        int v = Integer.parseInt(e.toString().trim());
                        int cl = Math.max(NumField.this.min, Math.min(NumField.this.max, v));
                        NumField.this.value = cl;
                        if (NumField.this.cb != null) NumField.this.cb.on(cl);
                    } catch (NumberFormatException ignored) { }
                }
            });
            edit.setOnFocusChangeListener((v, has) -> { if (!has) set(this.value); });
        }

        private void bump(int dir) {
            // Bigger steps for bigger numbers, so a few taps get anywhere.
            int s = step;
            int a = Math.abs(value);
            if (step == 1 && a >= 100) s = a >= 1000 ? 100 : 10;
            else if (step == 10 && a >= 1000) s = a >= 10000 ? 1000 : 100;
            set(value + dir * s);
            if (cb != null) cb.on(value);
        }

        void set(int v) {
            value = Math.max(min, Math.min(max, v));
            setting = true;
            edit.setText(String.valueOf(value));
            setting = false;
        }
    }

    // ---------- pill switch (keeps its rounded look) ----------

    static final class Switch extends View {
        boolean on;
        private final Paint p = new Paint(Paint.ANTI_ALIAS_FLAG);
        private float pos;

        Switch(Context c, boolean on) {
            super(c);
            this.on = on;
            pos = on ? 1 : 0;
        }

        void set(boolean v) { on = v; pos = v ? 1 : 0; invalidate(); }

        @Override protected void onMeasure(int w, int h) { setMeasuredDimension(dp(52), dp(32)); }

        @Override protected void onDraw(Canvas c) {
            float w = getWidth(), h = getHeight(), r = h / 2f;
            p.setShader(null);
            p.setColor(on ? pal.accent() : pal.switchOff);
            c.drawRoundRect(new RectF(0, 0, w, h), r, r, p);
            p.setColor(Color.WHITE);
            float cx = r + (w - 2 * r) * pos;
            c.drawCircle(cx, r, r - dp(4), p);
        }
    }

    /** A whole row you can tap (big target): a label, a hint, and a pill switch at the right. */
    static LinearLayout switchRow(Context c, String label, String hintText, boolean value, BoolCb cb) {
        LinearLayout r = row(c);
        r.setMinimumHeight(dp(56));
        r.setPadding(0, dp(6), 0, dp(6));
        LinearLayout texts = column(c);
        texts.addView(text(c, label, 16, pal.text, true));
        if (hintText != null) texts.addView(text(c, hintText, 13, pal.faint, false));
        r.addView(texts, weight(1));
        final Switch s = new Switch(c, value);
        LinearLayout.LayoutParams sp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT);
        sp.leftMargin = dp(12);
        r.addView(s, sp);
        r.setBackground(pressable(new GradientDrawable(), shape(pal.chip, 0, 0)));
        r.setOnClickListener(haptic(v -> { s.set(!s.on); cb.on(s.on); }));
        return r;
    }

    /** Stops a parent ScrollView from stealing a drag inside a view. */
    static void keepTouch(View v) {
        v.setOnTouchListener((view, e) -> {
            if (e.getActionMasked() == MotionEvent.ACTION_DOWN) view.getParent().requestDisallowInterceptTouchEvent(true);
            return false;
        });
    }
}
