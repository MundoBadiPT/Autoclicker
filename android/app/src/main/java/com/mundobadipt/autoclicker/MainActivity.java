package com.mundobadipt.autoclicker;

import android.app.Activity;
import android.app.Dialog;
import android.content.ClipData;
import android.content.ClipboardManager;
import android.content.Intent;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.graphics.Color;
import android.graphics.drawable.ColorDrawable;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.provider.Settings;
import android.text.InputType;
import android.util.TypedValue;
import android.view.Gravity;
import android.view.View;
import android.view.ViewGroup;
import android.view.Window;
import android.widget.EditText;
import android.widget.FrameLayout;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.PopupWindow;
import android.widget.ScrollView;
import android.widget.TextView;
import android.widget.Toast;

import java.util.List;

/** The app screen: Click, Sequence, Macro, Picture and Settings tabs, with the Start button at the bottom (near your thumb). */
public final class MainActivity extends Activity implements Engine.Listener {
    static final int TAB_CLICK = 0, TAB_SEQUENCE = 1, TAB_MACRO = 2, TAB_PICTURE = 3, TAB_SETTINGS = 4;
    private static final String[] TAB_NAMES = { "Click", "Sequence", "Macro", "Picture", "Settings" };
    private static final String[] TAB_ICONS = { "●", "⋯", "≡", "▣", "⚙" };

    private static final String PRIVACY = "https://github.com/MundoBadiPT/Autoclicker/blob/main/PRIVACY.md";

    private Store s;
    private int tab = TAB_CLICK;
    private final int[] scrollY = new int[TAB_NAMES.length];
    private int openSpot = -1, openStep = -1, openWhen = -1;

    private LinearLayout root;
    private ScrollView scroll;
    private LinearLayout page;
    private TextView startBtn, serviceChip;
    private TextView styled;             // the Start button as it was last drawn
    private boolean styledRunning;
    private final TextView[] tabViews = new TextView[TAB_NAMES.length];

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        s = Store.get(this);
        tab = s.mode;
        if (getIntent() != null) tab = getIntent().getIntExtra("tab", tab);
        if (tab < 0 || tab >= TAB_NAMES.length) tab = TAB_CLICK;
        build();
    }

    @Override protected void onNewIntent(Intent i) {
        super.onNewIntent(i);
        setIntent(i);
        int t = i.getIntExtra("tab", -1);
        if (t >= 0 && t < TAB_NAMES.length) { saveScroll(); tab = t; }
    }

    @Override protected void onResume() {
        super.onResume();
        ClickService.ui = this;
        showPage();
        refreshStart();
        checkForUpdate(false);
        if (needsConsent() && !consentAsked) showConsent(false);
    }

    @Override protected void onPause() {
        super.onPause();
        saveScroll();
        if (ClickService.ui == this) ClickService.ui = null;
        s.save(this);
    }

    @Override public void onEngine() { runOnUiThread(this::refreshStart); }

    @Override public void onChanged() {
        runOnUiThread(() -> { if (ClickService.ui == this) { openSpot = -1; keepScrollAndShow(); } });
    }

    private static boolean busy() { return ClickService.instance != null && ClickService.instance.busy(); }

    private static boolean serviceOn() { return ClickService.instance != null; }

    // ---------- frame ----------

    @SuppressWarnings("deprecation")
    private void build() {
        Ui.init(this);
        Window w = getWindow();
        w.setStatusBarColor(Color.TRANSPARENT);
        w.setNavigationBarColor(Color.TRANSPARENT);
        int ui = View.SYSTEM_UI_FLAG_LAYOUT_STABLE | View.SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN | View.SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION;
        if (Ui.pal.light) {
            ui |= View.SYSTEM_UI_FLAG_LIGHT_STATUS_BAR;
            if (Build.VERSION.SDK_INT >= 26) ui |= View.SYSTEM_UI_FLAG_LIGHT_NAVIGATION_BAR;
        }
        w.getDecorView().setSystemUiVisibility(ui);
        w.setBackgroundDrawable(new Ui.Backdrop());

        root = Ui.column(this);
        root.setOnApplyWindowInsetsListener((v, ins) -> {
            int top = ins.getSystemWindowInsetTop(), bottom = ins.getSystemWindowInsetBottom();
            int left = ins.getSystemWindowInsetLeft(), right = ins.getSystemWindowInsetRight();
            v.setPadding(left, top, right, bottom);
            return ins;
        });

        // header
        LinearLayout head = Ui.row(this);
        head.setPadding(Ui.dp(20), Ui.dp(14), Ui.dp(16), Ui.dp(8));
        LinearLayout names = Ui.column(this);
        names.addView(Ui.text(this, "Autoclicker", 24, Ui.pal.text, true));
        names.addView(Ui.text(this, "for Android · v" + version(), 12, Ui.pal.faint, false));
        head.addView(names, Ui.weight(1));
        serviceChip = Ui.text(this, "", 12, Ui.pal.text, true);
        serviceChip.setPadding(Ui.dp(12), Ui.dp(8), Ui.dp(12), Ui.dp(8));
        serviceChip.setOnClickListener(Ui.haptic(v -> { if (!serviceOn()) openAccessibility(); }));
        head.addView(serviceChip);
        root.addView(head);

        scroll = new ScrollView(this);
        scroll.setFillViewport(true);
        scroll.setClipToPadding(false);
        page = Ui.column(this);
        page.setPadding(Ui.dp(14), Ui.dp(4), Ui.dp(14), Ui.dp(20));
        scroll.addView(page, new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT));
        root.addView(scroll, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, 0, 1));

        // bottom: the Start button right above the tabs, where the thumb is
        LinearLayout bottom = Ui.column(this);
        bottom.setPadding(Ui.dp(14), Ui.dp(8), Ui.dp(14), 0);
        startBtn = Ui.text(this, "Start", 20, Color.WHITE, true);
        startBtn.setGravity(Gravity.CENTER);
        startBtn.setOnClickListener(Ui.haptic(v -> onStartPressed()));
        bottom.addView(startBtn, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, Ui.dp(68)));
        LinearLayout tabs = Ui.row(this);
        LinearLayout.LayoutParams tp = Ui.fill();
        tp.topMargin = Ui.dp(8);
        for (int i = 0; i < TAB_NAMES.length; i++) {
            final int t = i;
            TextView tv = Ui.text(this, TAB_ICONS[i] + "\n" + TAB_NAMES[i], 11, Ui.pal.muted, true);
            tv.setMaxLines(2);
            tv.setGravity(Gravity.CENTER);
            tv.setMinHeight(Ui.dp(60));
            tv.setLineSpacing(Ui.dp(2), 1f);
            tv.setOnClickListener(Ui.haptic(v -> pickTab(t)));
            tabViews[i] = tv;
            LinearLayout.LayoutParams p = Ui.weight(1);
            if (i > 0) p.leftMargin = Ui.dp(3);
            tabs.addView(tv, p);
        }
        bottom.addView(tabs, tp);
        root.addView(bottom);
        setContentView(root);
        root.requestApplyInsets();
    }

    private String version() {
        try { return getPackageManager().getPackageInfo(getPackageName(), 0).versionName; } catch (Exception e) { return "?"; }
    }

    private void pickTab(int t) {
        saveScroll();
        listMax = LIST_PART;
        tab = t;
        // The Start mode follows the Click, Sequence and Macro tabs (like the Windows app). Settings keeps it.
        if (t != TAB_SETTINGS && !busy()) {
            s.mode = t;
            s.save(this);
            if (ClickService.instance != null) ClickService.instance.updatePanel();
        }
        showPage();
        refreshStart();
    }

    private void saveScroll() { if (scroll != null) scrollY[tab] = scroll.getScrollY(); }

    private void showPage() {
        page.removeAllViews();
        for (int i = 0; i < TAB_NAMES.length; i++) {
            boolean on = i == tab;
            tabViews[i].setTextColor(on ? Color.WHITE : Ui.pal.muted);
            tabViews[i].setBackground(on ? Ui.gradient(Ui.pal.accent(), Ui.pal.accent2(), 0)
                    : Ui.pressable(Ui.shape(Ui.pal.chip, Ui.pal.line, 0), Ui.shape(Ui.pal.chipHover, Ui.pal.accent(), 0)));
        }
        boolean on = serviceOn();
        serviceChip.setText(on ? "● Ready" : "● Off: tap to turn on");
        serviceChip.setTextColor(on ? (Ui.pal.light ? 0xFF047857 : 0xFF6EE7B7) : (Ui.pal.light ? 0xFFC81E3C : 0xFFFF8FA3));
        serviceChip.setBackground(Ui.shape(Ui.pal.chip, Ui.pal.line, 0));
        if (!on) add(setupCard());
        if (update != null && !updateHidden && (updateForced || !update.version.equals(s.skipVersion))) add(updateCard());
        switch (tab) {
            case TAB_SEQUENCE: buildSequence(); break;
            case TAB_MACRO: buildMacro(); break;
            case TAB_PICTURE: buildPicture(); break;
            case TAB_SETTINGS: buildSettings(); break;
            default: buildClick(); break;
        }
        final int y = scrollY[tab];
        scroll.post(() -> scroll.scrollTo(0, y));
    }

    private void add(View v) {
        LinearLayout.LayoutParams p = Ui.fill();
        p.topMargin = Ui.dp(12);
        page.addView(v, p);
    }

    private void refreshStart() {
        if (startBtn == null) return;
        ClickService svc = ClickService.instance;
        boolean running = busy();
        String mode = TAB_NAMES[s.mode];
        startBtn.setText(running ? "■  Stop  ·  " + (svc.engine.running ? svc.engine.status.replace("\n", " · ") : "Starting") : "▶  Start " + mode);
        if (startBtn == styled && running == styledRunning) return;   // only the text changes during a run
        styled = startBtn; styledRunning = running;
        startBtn.setTextSize(TypedValue.COMPLEX_UNIT_SP, running ? 17 : 20);
        Ui.styleStart(startBtn, running);
    }

    // ---------- start ----------

    private void onStartPressed() {
        ClickService svc = ClickService.instance;
        if (svc == null) {
            Toast.makeText(this, "First turn on Autoclicker in Accessibility (see the card at the top).", Toast.LENGTH_LONG).show();
            if (tab == TAB_SETTINGS) tab = s.mode;
            showPage();
            scroll.post(() -> scroll.smoothScrollTo(0, 0));
            return;
        }
        if (svc.busy()) { svc.stopRun(); refreshStart(); return; }
        if (needsConsent()) { showConsent(false); return; }
        String err = check(s.mode);
        if (err != null) { Toast.makeText(this, err, Toast.LENGTH_LONG).show(); return; }
        s.save(this);
        svc.startRun(s.mode, s.startDelay);
        Toast.makeText(this, s.startDelay > 0 ? "Starting in " + s.startDelay + " s. Volume Down stops." : "Starting. Volume Down stops.", Toast.LENGTH_SHORT).show();
        moveTaskToBack(true);
    }

    private String check(int mode) {
        if (mode == Store.MODE_CLICK && s.useArea && !s.hasArea()) return "Pick an area first: tap \"Pick area on screen\".";
        if (mode == Store.MODE_SEQUENCE) {
            for (Store.Spot p : s.spots) if (!p.off) return s.beatEmpty() ? Store.BEAT_EMPTY : null;
            return "Add a spot first: tap \"Add or move spots on screen\".";
        }
        if (mode == Store.MODE_MACRO) {
            for (Store.Step st : s.macro().steps) if (!st.off) return null;
            return "This macro has no steps yet. Add some or record your taps.";
        }
        if (mode == Store.MODE_PICTURE) {
            if (Build.VERSION.SDK_INT < 30) return "Picture mode needs Android 11 or newer.";
            for (Store.Pic p : s.pics) if (!p.off) return null;
            return "Capture a picture first: tap \"Capture a picture\".";
        }
        return null;
    }

    // ---------- setup ----------

    private View setupCard() {
        LinearLayout c = Ui.cardBox(this, "Turn on Autoclicker");
        c.setBackground(Ui.shape(Ui.alpha(Ui.pal.accent(), 0.16f), Ui.pal.accent(), 18));
        c.addView(Ui.hint(this, "Android only lets an app tap for you through Accessibility. It taps and swipes for you, and only looks at the screen to find your pictures (screenshots never leave your phone)."));
        c.addView(step("1", "Tap Open Accessibility, find Autoclicker (often under \"Downloaded apps\" or \"Installed apps\") and turn it on."));
        if (!BuildConfig.PLAY) c.addView(step("2", "If Android says \"Restricted setting\": tap Open app info, then ⋮ at the top right, then \"Allow restricted settings\". Then do step 1 again."));
        // Android only restricts apps that didn't come from a store, so the Google Play version doesn't need the app info page.
        View open = Ui.accentButton(this, "Open Accessibility", v -> openAccessibility());
        c.addView(BuildConfig.PLAY ? Ui.buttonRow(this, open) : Ui.buttonRow(this, open, Ui.button(this, "Open app info", v -> openAppInfo())), Ui.gapTop(12));
        return c;
    }

    private View step(String n, String text) {
        LinearLayout r = Ui.row(this);
        r.setGravity(Gravity.TOP);
        r.setPadding(0, Ui.dp(10), 0, 0);
        TextView num = Ui.text(this, n, 13, Color.WHITE, true);
        num.setGravity(Gravity.CENTER);
        num.setBackground(Ui.gradient(Ui.pal.accent(), Ui.pal.accent2(), 999));
        r.addView(num, new LinearLayout.LayoutParams(Ui.dp(24), Ui.dp(24)));
        TextView t = Ui.text(this, text, 14, Ui.pal.text, false);
        t.setPadding(Ui.dp(10), 0, 0, 0);
        r.addView(t, Ui.weight(1));
        return r;
    }

    // ---------- consent (Google Play version) ----------

    private boolean consentAsked;        // once each time the app is opened; after "No thanks" only when it's needed
    private Dialog consentDialog;

    private boolean needsConsent() { return BuildConfig.PLAY && !s.consent; }

    /**
     * Google Play wants an app that uses Accessibility to say what for, on its own screen, and to get a clear yes before
     * it's turned on. Leaving the screen any other way than "I agree" is a no. Keep the text true: Google checks it.
     */
    private void showConsent(final boolean thenOpen) {
        consentAsked = true;
        if (consentDialog != null && consentDialog.isShowing()) return;
        LinearLayout c = Ui.cardBox(this, "How Autoclicker uses Accessibility");
        c.setBackground(Ui.shape(Ui.solidCard(), Ui.pal.line, 18));
        LinearLayout text = Ui.column(this);
        text.addView(Ui.text(this, "Autoclicker uses Android's AccessibilityService API. It's the only way Android lets an app tap in other apps for you. With it, Autoclicker:", 15, Ui.pal.text, false));
        text.addView(point("Taps and swipes", "on the screen, only at the places and times you set up, and only after you press Start."));
        text.addView(point("Shows its panel", "with the Start and Stop buttons over other apps. While you pick a spot or record, it notes where you touch."));
        text.addView(point("Takes screenshots", "only while you capture a picture, or while a run looks for one of your pictures. They are compared on this phone and then thrown away. Only the small picture you cut out yourself is kept."));
        text.addView(point("Notices the Volume Down button", "so that it can stop a run. It doesn't read what you type."));
        TextView end = Ui.text(this, "Nothing it sees through Accessibility is collected or shared. This app has no internet access.\n\nYou can turn it off at any time in Android's Accessibility settings.", 15, Ui.pal.text, false);
        end.setPadding(0, Ui.dp(12), 0, 0);
        text.addView(end);
        ScrollView sv = new ScrollView(this);
        sv.addView(text);
        c.addView(sv, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, 0, 1));
        final Dialog d = dialog(c);
        d.setCanceledOnTouchOutside(false);
        c.addView(Ui.buttonRow(this, Ui.button(this, "No thanks", v -> d.dismiss()), Ui.accentButton(this, "I agree", v -> {
            s.consent = true;
            s.save(this);
            d.dismiss();
            if (thenOpen) openAccessibility();
        })), Ui.gapTop(14));
        if (d.getWindow() != null) d.getWindow().setLayout((int) (getResources().getDisplayMetrics().widthPixels * 0.94f), (int) (getResources().getDisplayMetrics().heightPixels * 0.86f));
        consentDialog = d;
        d.show();
    }

    private View point(String title, String text) {
        android.text.SpannableString t = new android.text.SpannableString("•  " + title + " " + text);
        t.setSpan(new android.text.style.StyleSpan(android.graphics.Typeface.BOLD), 3, 3 + title.length(), 0);
        TextView v = Ui.text(this, "", 15, Ui.pal.text, false);
        v.setText(t);
        v.setPadding(0, Ui.dp(10), 0, 0);
        return v;
    }

    private void openAccessibility() {
        if (needsConsent()) { showConsent(true); return; }
        try { startActivity(new Intent(Settings.ACTION_ACCESSIBILITY_SETTINGS)); }
        catch (Exception e) { Toast.makeText(this, "Open Settings > Accessibility yourself.", Toast.LENGTH_LONG).show(); }
    }

    private void openAppInfo() {
        try { startActivity(new Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.parse("package:" + getPackageName()))); }
        catch (Exception e) { Toast.makeText(this, "Open Settings > Apps > Autoclicker yourself.", Toast.LENGTH_LONG).show(); }
    }

    /** Hides the app so you can pick spots over your game. */
    private boolean goPick() {
        if (needsConsent()) { showConsent(!serviceOn()); return false; }
        if (!serviceOn()) {
            Toast.makeText(this, "Turn on Autoclicker in Accessibility first.", Toast.LENGTH_LONG).show();
            return false;
        }
        if (busy()) ClickService.instance.stopRun();
        s.save(this);
        moveTaskToBack(true);
        return true;
    }

    // ---------- Click tab ----------

    private void buildClick() {
        LinearLayout where = Ui.cardBox(this, "Where to tap");
        final LinearLayout whereBody = Ui.column(this);
        where.addView(Ui.seg(this, new String[] { "One spot", "An area" }, s.useArea ? 1 : 0, v -> { s.useArea = v == 1; fillWhere(whereBody); }), Ui.gapTop(10));
        where.addView(whereBody);
        fillWhere(whereBody);
        add(where);

        LinearLayout fast = Ui.cardBox(this, "How fast");
        fast.addView(Ui.caption(this, "Tap every"));
        final TextView rate = Ui.hint(this, "");
        fast.addView(new Ui.NumField(this, s.interval, 1, 100000, 1, null, v -> { s.interval = v; rate.setText(rateText()); }));
        LinearLayout.LayoutParams sp = Ui.gapTop(6);
        fast.addView(Ui.seg(this, new String[] { "ms", "seconds", "minutes" }, s.unit, v -> { s.unit = v; rate.setText(rateText()); }), sp);
        rate.setText(rateText());
        fast.addView(rate);
        fast.addView(Ui.caption(this, "Random extra wait"));
        fast.addView(new Ui.NumField(this, s.randomMs, 0, 600000, 10, "ms", v -> s.randomMs = v));
        fast.addView(Ui.hint(this, "Adds 0 to this many ms to each wait."));
        final LinearLayout breakBody = Ui.column(this);
        fast.addView(Ui.switchRow(this, "Take breaks", "Tap a few times, rest, and go on.", s.breaks, v -> { s.breaks = v; fillBreaks(breakBody); }), Ui.gapTop(8));
        fast.addView(breakBody);
        fillBreaks(breakBody);
        add(fast);

        LinearLayout type = Ui.cardBox(this, "Tap type");
        final LinearLayout typeBody = Ui.column(this);
        type.addView(Ui.seg(this, new String[] { "Tap", "Double tap", "Hold" }, s.tapType, v -> { s.tapType = v; fillTapType(typeBody, rate); rate.setText(rateText()); }), Ui.gapTop(10));
        type.addView(typeBody);
        fillTapType(typeBody, rate);
        add(type);

        LinearLayout stop = Ui.cardBox(this, "Stop after");
        final LinearLayout stopBody = Ui.column(this);
        stop.addView(Ui.seg(this, new String[] { "Never", "Taps", "Time" }, s.stopMode, v -> { s.stopMode = v; fillStop(stopBody); }), Ui.gapTop(10));
        stop.addView(stopBody);
        fillStop(stopBody);
        add(stop);
    }

    private String rateText() {
        int ms = s.periodMs();
        if (ms > s.intervalMs())
            return String.format(java.util.Locale.US, "About %.1f a second. That is the fastest with this press time: a shorter one goes faster.", 1000.0 / ms);
        if (ms < 1000) return String.format(java.util.Locale.US, "About %.1f taps a second.", 1000.0 / ms);
        return String.format(java.util.Locale.US, "One tap every %.1f seconds.", ms / 1000.0);
    }

    private void fillWhere(LinearLayout b) {
        b.removeAllViews();
        if (s.useArea) {
            b.addView(Ui.hint(this, s.hasArea() ? "Area: " + s.areaW + " x " + s.areaH + " px at " + s.areaX + ", " + s.areaY : "Not picked yet. Tap the button and drag a box over your game."));
            b.addView(Ui.accentButton(this, "▢  Pick area on screen", v -> {
                if (goPick()) ClickService.instance.pickClickOrSequence(Store.MODE_CLICK, s.backToApp);
            }), Ui.gapTop(10));
            b.addView(Ui.caption(this, "Way through the area"));
            b.addView(Ui.seg(this, new String[] { "Random", "Row by row", "Zigzag" }, s.areaPath, v -> { s.areaPath = v; fillWhere(b); }));
            if (s.areaPath == Taps.RANDOM) { b.addView(Ui.hint(this, "Every tap lands somewhere else in the area.")); return; }
            final TextView count = Ui.hint(this, areaText());
            b.addView(Ui.caption(this, "Distance between taps"));
            b.addView(new Ui.NumField(this, s.areaGap, 1, 2000, 10, "px", v -> { s.areaGap = v; count.setText(areaText()); }));
            b.addView(count);
            return;
        }
        b.addView(Ui.hint(this, s.clickX >= 0 ? "Spot: " + s.clickX + ", " + s.clickY : "Not picked yet: taps the middle of the screen."));
        b.addView(Ui.accentButton(this, "◎  Pick spot on screen", v -> {
            if (goPick()) ClickService.instance.pickClickOrSequence(Store.MODE_CLICK, s.backToApp);
        }), Ui.gapTop(10));
        b.addView(Ui.caption(this, "Random spread"));
        b.addView(new Ui.NumField(this, s.spread, 0, 500, 1, "px", v -> s.spread = v));
        b.addView(Ui.hint(this, "Each tap lands up to this far from the spot, so they are not all on the same pixel. Also used by Sequence."));
    }

    private String areaText() {
        if (!s.hasArea()) return "Covers the whole area evenly, then starts over.";
        long n = (long) Taps.across(s.areaW, s.areaGap) * Taps.across(s.areaH, s.areaGap);
        return n + (n == 1 ? " place" : " places") + " to tap, then it starts over.";
    }

    private void fillBreaks(LinearLayout b) {
        b.removeAllViews();
        if (!s.breaks) return;
        b.addView(Ui.caption(this, "Taps before a break"));
        b.addView(new Ui.NumField(this, s.breakAfter, 1, 1000000, 1, null, v -> s.breakAfter = v));
        b.addView(Ui.caption(this, "Break"));
        b.addView(new Ui.NumField(this, s.breakMs, 0, 3600000, 100, "ms", v -> s.breakMs = v));
    }

    private void fillTapType(LinearLayout b, final TextView rate) {
        b.removeAllViews();
        if (s.tapType == 2) {
            b.addView(Ui.caption(this, "Hold for"));
            b.addView(new Ui.NumField(this, s.holdMs, 1, 59000, 10, "ms", v -> { s.holdMs = v; rate.setText(rateText()); }));
        } else {
            b.addView(Ui.caption(this, "Press time"));
            b.addView(new Ui.NumField(this, s.pressMs, 1, 1000, 1, "ms", v -> { s.pressMs = v; rate.setText(rateText()); }));
            b.addView(Ui.hint(this, "How long each tap touches the screen. Some games need 30 ms or more."));
        }
    }

    private void fillStop(LinearLayout b) {
        b.removeAllViews();
        if (s.stopMode == 1) {
            b.addView(Ui.caption(this, "Number of taps"));
            b.addView(new Ui.NumField(this, s.stopCount, 1, 10000000, 1, null, v -> s.stopCount = v));
        } else if (s.stopMode == 2) {
            b.addView(Ui.caption(this, "Seconds"));
            b.addView(new Ui.NumField(this, s.stopSecs, 1, 86400, 1, "s", v -> s.stopSecs = v));
        } else {
            b.addView(Ui.hint(this, "Runs until you stop it: the ■ button on the floating panel, Volume Down, or Stop here."));
        }
    }

    // ---------- Sequence tab ----------

    private void buildSequence() {
        final Store.Seq q = s.seq();
        LinearLayout top = Ui.cardBox(this, null);
        top.addView(Ui.caption(this, "Sequence"));
        TextView pickBtn = Ui.button(this, q.name + "   ▾", null);
        pickBtn.setGravity(Gravity.CENTER_VERTICAL | Gravity.START);
        pickBtn.setOnClickListener(Ui.haptic(this::showSeqList));
        top.addView(pickBtn);
        top.addView(Ui.buttonRow(this,
                Ui.button(this, "Rename", v -> ask("Rename sequence", q.name, t -> { q.name = t; keepScrollAndShow(); })),
                Ui.button(this, "Copy", v -> { s.addSeq(s.copySeq()); openSpot = -1; keepScrollAndShow(); }),
                Ui.dangerButton(this, "Delete", v -> confirm("Delete \"" + q.name + "\"?", "Its " + s.spots.size() + " spots are deleted too.", "Delete", () -> {
                    s.removeSeq(); openSpot = -1; keepScrollAndShow();
                }))), Ui.gapTop(8));
        top.addView(Ui.buttonRow(this, Ui.button(this, "★  Ready-made", v -> showRecipes()), Ui.button(this, "◌  Rehearse", v -> rehearse())), Ui.gapTop(8));
        top.addView(Ui.hint(this, "Rehearse shows what it would do, at its real speed, and taps nothing."));
        add(top);

        LinearLayout c = Ui.cardBox(this, "Spots (" + s.spots.size() + ")");
        c.addView(Ui.hint(this, s.seqBeat ? "They play on the beat grid below. Open a spot for more: slides, its own clock, a start and an end." : "Taps your spots one after the other, then starts over. Open a spot for more: slides, two fingers, its own clock, pictures."));
        c.addView(Ui.accentButton(this, "◎  Add or move spots on screen", v -> {
            if (goPick()) ClickService.instance.pickClickOrSequence(Store.MODE_SEQUENCE, s.backToApp);
        }), Ui.gapTop(10));
        for (int i = 0; i < shown(s.spots.size(), openSpot); i++) c.addView(spotRow(i), Ui.gapTop(8));
        moreRow(c, s.spots.size(), openSpot);
        if (!s.spots.isEmpty())
            c.addView(Ui.dangerButton(this, "Clear all spots", v -> confirm("Clear all spots?", "This removes all " + s.spots.size() + " spots.", "Clear", () -> {
                s.spots.clear(); openSpot = -1; s.save(this); showPage();
            })), Ui.gapTop(12));
        add(c);

        add(beatCard());

        LinearLayout r = Ui.cardBox(this, "Rounds");
        final LinearLayout body = Ui.column(this);
        r.addView(Ui.seg(this, new String[] { "Forever", "Set number", "For a time" }, s.seqStop, v -> { s.seqStop = v; fillRounds(body); }), Ui.gapTop(10));
        r.addView(body);
        fillRounds(body);
        if (s.seqBeat) r.addView(Ui.hint(this, "On the beat, a round is the whole song."));
        else {
            r.addView(Ui.caption(this, "Order"));
            r.addView(Ui.seg(this, new String[] { "In order", "Shuffle", "There and back", "Any one" }, s.seqOrder, v -> s.seqOrder = v));
            r.addView(Ui.hint(this, "Any one: each round taps only one of the spots, picked at random."));
        }
        r.addView(Ui.caption(this, "Speed"));
        r.addView(Ui.seg(this, new String[] { "0.5x", "1x", "2x", "4x" }, s.seqSpeed, v -> s.seqSpeed = v));
        r.addView(Ui.caption(this, "Pause between rounds"));
        r.addView(new Ui.NumField(this, s.seqGap, 0, 3600000, 10, "ms", v -> s.seqGap = v));
        r.addView(Ui.hint(this, "Press time and random spread come from the Click tab."));
        add(r);
    }

    // ---------- the beat grid ----------

    private int beatPattern;                             // the pattern the grid shows
    private final List<Long> speedTaps = new java.util.ArrayList<>();   // tapping the speed

    private LinearLayout beatCard() {
        final LinearLayout c = Ui.cardBox(this, "Beat grid");
        c.addView(Ui.switchRow(this, "Play on the beat", "Every spot has a line, every box is a moment. For combos, rhythm games and exact timing.", s.seqBeat, v -> {
            s.seqBeat = v;
            boolean empty = true;
            for (Store.Spot p : s.spots) empty &= p.beat.isEmpty();
            if (v && empty) beatFromWaits();
            beatPattern = 0;
            keepScrollAndShow();
        }));
        if (!s.seqBeat) return c;
        final int pat = beatPattern;
        final BeatView grid = new BeatView(this, s, pat, false);
        if (grid.lanes.isEmpty()) {
            c.addView(Ui.hint(this, s.spots.isEmpty() ? "Add your spots first." : "Only spots that play in every round have a line. Yours play at the start, at the end or on their own clock."));
            return c;
        }
        String[] names = new String[Beat.PATTERNS];
        for (int i = 0; i < names.length; i++) {
            boolean any = false;
            for (int k : grid.lanes) any |= Beat.any(s.spots.get(k).beat, i);
            names[i] = (char) ('A' + i) + (any ? " •" : "");
        }
        c.addView(Ui.seg(this, names, pat, v -> { beatPattern = v; keepScrollAndShow(); }), Ui.gapTop(10));
        grid.changed = () -> s.save(this);
        c.addView(grid, Ui.gapTop(10));
        c.addView(Ui.hint(this, "Tap a box to tap there. Drag to the right to keep the finger down. Boxes below each other go down together, up to 10 fingers."));
        if (s.beatSong.indexOf('A' + pat) < 0) c.addView(Ui.hint(this, "Pattern " + (char) ('A' + pat) + " isn't in the song below yet."));
        for (int k : grid.lanes) if (s.spots.get(k).look != Taps.NO_PICTURE) {
            c.addView(Ui.hint(this, "Spot " + (k + 1) + " looks for a picture. That takes too long to stay on the beat, so it's left out."));
            break;
        }
        c.addView(Ui.buttonRow(this,
                Ui.accentButton(this, "Tap it in", v -> showPads()),
                Ui.button(this, "Fill", v -> showFill()),
                Ui.button(this, "Clear", v -> { for (int k : grid.lanes) { Store.Spot p = s.spots.get(k); p.beat = Beat.clear(p.beat, pat); } keepScrollAndShow(); })), Ui.gapTop(10));

        c.addView(Ui.caption(this, "Song"));
        c.addView(Ui.text(this, s.beatSong.replaceAll("(.)", "$1  ").trim(), 20, Ui.pal.accent(), true));
        View[] more = new View[Beat.PATTERNS + 1];
        for (int i = 0; i < Beat.PATTERNS; i++) {
            final char ch = (char) ('A' + i);
            more[i] = Ui.button(this, "+ " + ch, v -> { if (s.beatSong.length() < Beat.MAX_SONG) s.beatSong += ch; keepScrollAndShow(); });
        }
        more[Beat.PATTERNS] = Ui.button(this, "⌫", v -> { if (s.beatSong.length() > 1) s.beatSong = s.beatSong.substring(0, s.beatSong.length() - 1); keepScrollAndShow(); });
        c.addView(Ui.buttonRow(this, more), Ui.gapTop(8));

        c.addView(Ui.caption(this, "One box"));
        final TextView bpm = Ui.hint(this, "= " + Beat.bpm(s.beatMs) + " beats a minute (4 boxes to a beat)");
        final Ui.NumField ms = new Ui.NumField(this, s.beatMs, Beat.MIN_MS, Beat.MAX_MS, 5, "ms", v -> { s.beatMs = v; bpm.setText("= " + Beat.bpm(v) + " beats a minute (4 boxes to a beat)"); });
        c.addView(ms);
        c.addView(bpm);
        c.addView(Ui.button(this, "Tap here to your song's beat", v -> {
            long now = android.os.SystemClock.uptimeMillis();
            if (!speedTaps.isEmpty() && now - speedTaps.get(speedTaps.size() - 1) > 2500) speedTaps.clear();
            speedTaps.add(now);
            if (speedTaps.size() > 9) speedTaps.remove(0);
            int n = Beat.stepOf(speedTaps);
            if (n > 0) { ms.set(n); s.beatMs = n; bpm.setText("= " + Beat.bpm(n) + " beats a minute (4 boxes to a beat)"); }
            else bpm.setText("Keep tapping…");
        }), Ui.gapTop(8));
        c.addView(Ui.caption(this, "Boxes in a pattern"));
        c.addView(Ui.seg(this, new String[] { "8", "16" }, s.beatSteps == 8 ? 0 : 1, v -> { s.beatSteps = Beat.STEPS[v]; keepScrollAndShow(); }));
        return c;
    }

    /** Lays the spots out on the grid the way they play now. */
    private void beatFromWaits() {
        List<long[]> hits = new java.util.ArrayList<>();
        long at = 0, last = 0;
        int before = 0;
        for (int i = 0; i < s.spots.size(); i++) {
            Store.Spot p = s.spots.get(i);
            if (p.off || !s.hasLine(i) || p.look != Taps.NO_PICTURE) continue;
            int press = p.press > 0 ? p.press : p.slide ? Store.SLIDE_MS : s.pressMs, held = press >= 150 ? press : 0;
            if (p.together && before > 0) { hits.add(new long[] { i, last, held }); continue; }
            before++;
            for (int k = 0; k < Math.min(p.times, 64); k++) { hits.add(new long[] { i, last = at, held }); at += Math.max(p.wait, press + Taps.LIFT_MS); }
        }
        if (hits.isEmpty()) return;
        // a very short round: a few of them go on the grid
        long total = at + s.seqGap;
        int turns = (int) Math.min(8, (8L * Beat.MIN_MS + total - 1) / total), n = hits.size();
        for (int k = 1; k < turns; k++) for (int i = 0; i < n; i++) { long[] h = hits.get(i); hits.add(new long[] { h[0], h[1] + k * total, h[2] }); }
        Beat.Fit f = Beat.from(hits, total * turns, s.spots.size());
        for (int i = 0; i < f.lines.length; i++) s.spots.get(i).beat = f.lines[i];
        s.beatMs = f.ms; s.beatSteps = f.steps; s.beatSong = f.song;
        if (s.seqGap > 0) { s.seqGap = 0; Toast.makeText(this, "The pause between rounds is on the grid now.", Toast.LENGTH_SHORT).show(); }
    }

    private void showPads() {
        LinearLayout c = Ui.cardBox(this, "Tap it in · pattern " + (char) ('A' + beatPattern));
        c.setBackground(Ui.shape(Ui.solidCard(), Ui.pal.line, 18));
        c.addView(Ui.hint(this, "Play along with the ticks. Your taps land on the nearest box. Keep a pad down to hold it."));
        final BeatView grid = new BeatView(this, s, beatPattern, true);
        c.addView(grid, Ui.gapTop(10));
        LinearLayout.LayoutParams lp = Ui.gapTop(12);
        lp.height = Math.min(Ui.dp(320), (int) (getResources().getDisplayMetrics().heightPixels * 0.42f));
        c.addView(new PadsView(this, s, grid), lp);
        final String[] was = new String[s.spots.size()];
        for (int i = 0; i < was.length; i++) was[i] = s.spots.get(i).beat;
        final Dialog d = dialog(c);
        c.addView(Ui.buttonRow(this,
                Ui.button(this, "Undo all", v -> { for (int i = 0; i < was.length; i++) s.spots.get(i).beat = was[i]; }),
                Ui.button(this, "Empty it", v -> { for (int k : grid.lanes) s.spots.get(k).beat = Beat.clear(s.spots.get(k).beat, beatPattern); }),
                Ui.accentButton(this, "Done", v -> d.dismiss())), Ui.gapTop(12));
        d.setOnDismissListener(x -> keepScrollAndShow());
        d.show();
    }

    private void showFill() {
        LinearLayout c = Ui.cardBox(this, "Fill pattern " + (char) ('A' + beatPattern));
        c.setBackground(Ui.shape(Ui.solidCard(), Ui.pal.line, 18));
        final Dialog d = dialog(c);
        LinearLayout list = Ui.column(this);
        final int pat = beatPattern, n = s.beatSteps;
        fill(list, d, "One after the other", "Your spots take turns, one on every second box.", (b, k, all) -> {
            b = Beat.clear(b, pat);
            for (int i = k; i * 2 < n; i += all) b = Beat.put(b, pat, n, i * 2, 1);
            return b;
        });
        fill(list, d, "All together", "Every spot goes down on every beat.", (b, k, all) -> Beat.spread(b, pat, n, n / 4, 0));
        fill(list, d, "A groove", "Each spot in its own rhythm, spread out evenly.", (b, k, all) -> Beat.spread(b, pat, n, new int[] { 4, 3, 5, 7, 2, 6 }[k % 6] * n / 16 + (n == 8 ? 1 : 0), k));
        final java.util.Random dice = new java.util.Random();
        fill(list, d, "Surprise me", "Something new every time.", (b, k, all) -> Beat.spread(b, pat, n, 1 + dice.nextInt(n / 2), dice.nextInt(n)));
        fill(list, d, "One box later", "Everything moves to the right.", (b, k, all) -> Beat.shift(b, pat, n, 1));
        for (int i = 0; i < Beat.PATTERNS; i++) {
            final int from = i;
            boolean any = false;
            for (Store.Spot p : s.spots) any |= Beat.any(p.beat, i);
            if (i != pat && any) fill(list, d, "Copy pattern " + (char) ('A' + i), "Then change a few boxes, for a bit of variety.", (b, k, all) -> Beat.copy(b, from, pat));
        }
        addScrolling(c, list, 500);
        c.addView(Ui.button(this, "Cancel", v -> d.dismiss()), Ui.gapTop(12));
        d.show();
    }

    private interface LineCb { String on(String beat, int k, int all); }

    private void fill(LinearLayout list, Dialog d, String name, String what, final LineCb cb) {
        recipe(list, d, name, what, () -> {
            List<Store.Spot> l = new java.util.ArrayList<>();
            for (int i = 0; i < s.spots.size(); i++) if (s.hasLine(i) && !s.spots.get(i).off && s.spots.get(i).look == Taps.NO_PICTURE) l.add(s.spots.get(i));
            for (int k = 0; k < l.size(); k++) l.get(k).beat = cb.on(l.get(k).beat, k, l.size());
            keepScrollAndShow();
        });
    }

    private void fillRounds(LinearLayout b) {
        b.removeAllViews();
        if (s.seqStop == 1) {
            b.addView(Ui.caption(this, "Rounds"));
            b.addView(new Ui.NumField(this, s.seqRounds, 1, 1000000, 1, null, v -> s.seqRounds = v));
        } else if (s.seqStop == 2) {
            b.addView(Ui.caption(this, "Time"));
            b.addView(new Ui.NumField(this, s.seqSecs, 1, 864000, 10, "s", v -> s.seqSecs = v));
        } else for (Store.Spot p : s.spots) {
            if (p.off || p.when != Taps.AT_END) continue;
            b.addView(Ui.hint(this, "A spot plays at the end, but \"Forever\" has no end. Pick a number or a time."));
            break;
        }
    }

    private void rehearse() {
        ClickService svc = ClickService.instance;
        if (svc != null) {
            String err = check(Store.MODE_SEQUENCE);
            if (err != null) { Toast.makeText(this, err, Toast.LENGTH_LONG).show(); return; }
        }
        if (!goPick()) return;
        svc.startRun(Store.MODE_SEQUENCE, 0, true);
        Toast.makeText(this, "Rehearsing: nothing is tapped. Volume Down stops.", Toast.LENGTH_SHORT).show();
    }

    private void showSeqList(View anchor) {
        LinearLayout list = Ui.column(this);
        list.setBackground(Ui.shape(Ui.solidCard(), Ui.pal.line, 0));
        list.setPadding(Ui.dp(4), Ui.dp(4), Ui.dp(4), Ui.dp(4));
        final PopupWindow pop = new PopupWindow((View) null, anchor.getWidth(), ViewGroup.LayoutParams.WRAP_CONTENT, true);
        for (int i = 0; i < s.seqs.size(); i++) {
            final int idx = i;
            Store.Seq q = s.seqs.get(i);
            int n = i == s.seqIndex ? s.spots.size() : q.spots.size();
            TextView row = Ui.button(this, (i == s.seqIndex ? "✓  " : "     ") + q.name + "   ·   " + n + (n == 1 ? " spot" : " spots"), v -> {
                pop.dismiss(); s.openSeq(idx); openSpot = -1; scrollY[TAB_SEQUENCE] = 0; keepScrollAndShow();
            });
            row.setGravity(Gravity.CENTER_VERTICAL | Gravity.START);
            if (i == s.seqIndex) row.setTextColor(Ui.pal.accent());
            list.addView(row, Ui.gapTop(i == 0 ? 0 : 4));
        }
        list.addView(Ui.accentButton(this, "+  New sequence", v -> {
            pop.dismiss();
            newSeq("Sequence " + (s.seqs.size() + 1)); keepScrollAndShow();
        }), Ui.gapTop(4));
        ScrollView sv = new ScrollView(this);
        sv.addView(list, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT));
        pop.setContentView(sv);
        pop.setBackgroundDrawable(new ColorDrawable(0));
        pop.setElevation(Ui.dp(12));
        pop.showAsDropDown(anchor);
    }

    /** Opens a new, empty sequence. An empty one that's open already is used instead. */
    private void newSeq(String name) {
        openSpot = -1;
        beatPattern = 0;
        if (s.spots.isEmpty()) {
            s.seqBeat = false;
            s.seq().name = s.seq().name.equals(name) ? name : s.freeSeqName(name);
            return;
        }
        Store.Seq q = new Store.Seq();
        q.name = s.freeSeqName(name);
        s.addSeq(q);
    }

    // ---------- ready-made sequences ----------

    private void showRecipes() {
        LinearLayout c = Ui.cardBox(this, "Ready-made sequences");
        c.setBackground(Ui.shape(Ui.solidCard(), Ui.pal.line, 18));
        c.addView(Ui.hint(this, "Open your game first, then pick one and show it the spots. You can change everything after."));
        final Dialog d = dialog(c);
        LinearLayout list = Ui.column(this);
        recipe(list, d, "Clicker game", "Taps the big target non-stop, and buys your upgrades every 20 seconds in between.", () -> askSpots(true, false, PickerView.ONE, "Tap the big target.", t ->
                askSpots(false, true, PickerView.MANY, "Tap every upgrade button, the best one first.", up -> {
                    newSeq("Clicker game");
                    addSpot(t.get(0), "Big target", 50);
                    for (int i = 0; i < up.size(); i++) { Store.Spot p = addSpot(up.get(i), "Upgrade " + (i + 1), 150); p.when = Taps.ON_CLOCK; p.clock = 20; }
                })));
        recipe(list, d, "Many fingers", "Presses all your spots at the very same moment, again and again. For two thumbs, piano games and combos.", () -> askSpots(true, true, PickerView.MANY, "Tap every spot to press together (10 at most).", pts -> {
            newSeq("Many fingers");
            for (int i = 0; i < pts.size(); i++) addSpot(pts.get(i), "", 200).together = i > 0;
        }));
        recipe(list, d, "Farm, then sell", "Taps your field, sells every 5 rounds, and sells what's left when the 10 minutes are over.", () -> askSpots(true, false, PickerView.MANY, "Tap every spot of your field.", f ->
                askSpots(false, true, PickerView.ONE, "Tap the Sell button.", sell -> {
                    newSeq("Farm, then sell");
                    for (int[] p : f) addSpot(p, "", 100);
                    addSpot(sell.get(0), "Sell", 500).every = 5;
                    addSpot(sell.get(0), "Sell the rest", 500).when = Taps.AT_END;
                    s.seqStop = 2; s.seqSecs = 600;
                })));
        recipe(list, d, "Scroll and look", "Slides over the screen and waits 3 to 6 seconds, a bit different each time. For feeds and long lists.", () -> askSpots(true, true, PickerView.SWIPE, "Draw the slide with your finger, from start to end.", pts -> {
            newSeq("Scroll and look");
            Store.Spot p = addSpot(pts.get(0), "Scroll", 3000);
            p.slide = true; p.x2 = pts.get(1)[0]; p.y2 = pts.get(1)[1]; p.waitMax = 6000;
        }));
        recipe(list, d, "Random route", "Visits your spots in a new order every round, with waits that are never the same.", () -> askSpots(true, true, PickerView.MANY, "Tap every spot to visit.", pts -> {
            newSeq("Random route");
            for (int[] p : pts) addSpot(p, "", 300).waitMax = 900;
            s.seqOrder = Taps.SHUFFLE;
        }));
        recipe(list, d, "Rhythm game", "On the beat grid: a line for every lane of your game. Tap in your song's speed, then play your own notes in.", () -> askSpots(true, true, PickerView.MANY, "Tap every lane, from left to right (10 at most).", pts -> {
            newSeq("Rhythm game");
            String[] lines = { "x.......x/x---....x", "..x...x...x...x/......x.....x", "....x.......x/....x-....x", "......x---......x/............x---" };
            for (int i = 0; i < pts.size(); i++) addSpot(pts.get(i), "Lane " + (i + 1), 200).beat = lines[i % lines.length];
            s.seqBeat = true; s.beatMs = 125; s.beatSteps = 16; s.beatSong = "AB";
        }));
        recipe(list, d, "Combo on the beat", "Hits your target twice a beat, and presses your skills in between without missing a hit.", () -> askSpots(true, false, PickerView.ONE, "Tap the target to attack.", t ->
                askSpots(false, true, PickerView.MANY, "Tap every skill button.", sk -> {
                    newSeq("Combo on the beat");
                    addSpot(t.get(0), "Attack", 100).beat = "x.x.x.x.x.x.x.x";
                    for (int i = 0; i < sk.size(); i++) addSpot(sk.get(i), "Skill " + (i + 1), 100).beat = Beat.put("", i / 8 % 4, 16, (i * 4 + 3) % 16 - i / 4 % 2 * 2, 1);
                    s.seqBeat = true; s.beatMs = 125; s.beatSteps = 16; s.beatSong = sk.size() > 8 ? "AB" : "A";
                })));
        if (Build.VERSION.SDK_INT >= 30)
            recipe(list, d, "Button that moves", "Looks for your button on the whole screen and taps it wherever it is.", () -> pickPicture(p -> {
                newSeq("Button that moves");
                Store.Spot sp = addSpot(new int[] { 0, 0 }, "The button", 500);
                sp.look = Taps.TAP_PICTURE; sp.pic = p; sp.lookMs = 10000;
            }));
        addScrolling(c, list, 700);
        c.addView(Ui.button(this, "Cancel", v -> d.dismiss()), Ui.gapTop(12));
        d.show();
    }

    private void recipe(LinearLayout list, final Dialog d, String name, String what, final Runnable go) {
        LinearLayout row = Ui.column(this);
        row.setPadding(Ui.dp(12), Ui.dp(10), Ui.dp(12), Ui.dp(10));
        row.setBackground(Ui.pressable(Ui.shape(Ui.pal.chip, Ui.pal.line, 0), Ui.shape(Ui.pal.chipHover, Ui.pal.accent(), 0)));
        row.addView(Ui.text(this, name, 15, Ui.pal.text, true));
        row.addView(Ui.text(this, what, 12, Ui.pal.muted, false));
        row.setOnClickListener(Ui.haptic(v -> { d.dismiss(); go.run(); }));
        list.addView(row, Ui.gapTop(6));
    }

    /** Asks for spots over your game, for a ready-made sequence. first hides this app, last comes back to it. */
    private void askSpots(boolean first, final boolean last, int mode, String hint, final ClickService.PickDone done) {
        if (first && !goPick()) return;
        final ClickService svc = ClickService.instance;
        if (svc == null) return;
        svc.pick(mode, new java.util.ArrayList<>(), hint, pts -> {
            done.done(pts);
            if (last) { s.save(this); svc.openApp(TAB_SEQUENCE); }
        });
    }

    private Store.Spot addSpot(int[] at, String name, int wait) {
        Store.Spot p = new Store.Spot(at[0], at[1]);
        p.name = name; p.wait = wait;
        s.spots.add(p);
        return p;
    }

    // A long recording has hundreds of steps: showing them all at once makes the page slow to open.
    private static final int LIST_PART = 60;
    private int listMax = LIST_PART;

    /** How many rows of a list to show (always up to the open one). */
    private int shown(int count, int open) {
        int n = Math.max(listMax, open + 1);
        return count <= n + 5 ? count : n;
    }

    private void moreRow(LinearLayout c, int count, int open) {
        int left = count - shown(count, open);
        if (left <= 0) return;
        c.addView(Ui.button(this, "Show " + Math.min(left, LIST_PART) + " more  (" + left + " hidden)", v -> { listMax = shown(count, open) + LIST_PART; keepScrollAndShow(); }), Ui.gapTop(8));
    }

    private View spotRow(final int i) {
        final Store.Spot p = s.spots.get(i);
        final boolean line = s.seqBeat && s.hasLine(i), joins = p.together && i > 0 && !line;
        LinearLayout box = Ui.column(this);
        box.setBackground(Ui.shape(Ui.pal.chip, Ui.pal.line, 0));
        LinearLayout head = Ui.row(this);
        head.setMinimumHeight(Ui.dp(56));
        head.setPadding(Ui.dp(joins ? 26 : 10), Ui.dp(6), Ui.dp(6), Ui.dp(6));
        TextView num = Ui.text(this, String.valueOf(i + 1), 13, Color.WHITE, true);
        num.setGravity(Gravity.CENTER);
        num.setBackground(Ui.gradient(Ui.pal.accent(), Ui.pal.accent2(), 999));
        head.addView(num, new LinearLayout.LayoutParams(Ui.dp(28), Ui.dp(28)));
        LinearLayout texts = Ui.column(this);
        texts.setPadding(Ui.dp(10), 0, 0, 0);
        texts.addView(Ui.text(this, p.name.isEmpty() ? spotPlace(p) : p.name, 15, p.off ? Ui.pal.faint : Ui.pal.text, true));
        texts.addView(Ui.text(this, spotDetail(p, joins, line), 12, Ui.pal.faint, false));
        if (p.taps + p.misses > 0)
            texts.addView(Ui.text(this, "Last run: tapped " + p.taps + "×" + (p.misses > 0 ? ", picture missed " + p.misses + "×" : ""), 12,
                    p.misses > 0 ? Pal.DANGER : Ui.pal.accent(), false));
        head.addView(texts, Ui.weight(1));
        TextView chev = Ui.text(this, openSpot == i ? "▲" : "▼", 14, Ui.pal.muted, true);
        chev.setPadding(Ui.dp(8), 0, Ui.dp(8), 0);
        head.addView(chev);
        head.setBackground(Ui.pressable(new ColorDrawable(0), Ui.shape(Ui.pal.chipHover, 0, 0)));
        head.setOnClickListener(Ui.haptic(v -> { openSpot = openSpot == i ? -1 : i; keepScrollAndShow(); }));
        box.addView(head);
        if (openSpot == i) box.addView(spotEditor(p, i, joins));
        return box;
    }

    private static String spotPlace(Store.Spot p) {
        if (p.look == Taps.TAP_PICTURE) return p.pic == null ? "A picture" : p.pic.name;
        return p.x + ", " + p.y + (p.slide ? "  →  " + p.x2 + ", " + p.y2 : "");
    }

    /** What a spot does besides being tapped, in a few words. */
    private static String spotDetail(Store.Spot p, boolean joins, boolean onBeat) {
        String press = p.press > 0 ? " · press " + p.press + " ms" : "";
        if (onBeat) {
            int n = 0;
            for (int k = 0; k < Beat.PATTERNS; k++) for (int i = 0; i < Beat.MAX_STEPS; i++) if (Beat.length(p.beat, k, Beat.MAX_STEPS, i) > 0) n++;
            String b = p.look != Taps.NO_PICTURE ? "looks for a picture: not on the beat" : n == 0 ? "nothing on the grid yet" : n + (n == 1 ? " tap" : " taps") + " on the grid";
            return b + (p.slide ? " · slides" : "") + (p.every > 1 ? " · every " + p.every + " rounds" : "") + (p.chance < 100 ? " · " + p.chance + "%" : "") + press + (p.off ? " · off" : "");
        }
        if (joins) return "together with the one above" + (p.slide ? " · slides" : "") + press + (p.off ? " · off" : "");
        String t = p.when == Taps.AT_START ? "once at the start · " : p.when == Taps.AT_END ? "once at the end · " : p.when == Taps.ON_CLOCK ? "every " + p.clock + " s · " : "";
        t += "wait " + p.wait + (p.waitMax > p.wait ? "-" + p.waitMax : "") + " ms";
        if (p.slide) t += " · slides";
        if (p.times > 1) t += " · " + p.times + "×";
        if (p.when == Taps.IN_TURN && p.every > 1) t += " · every " + p.every + " rounds";
        if ((p.when == Taps.IN_TURN || p.when == Taps.ON_CLOCK) && p.chance < 100) t += " · " + p.chance + "%";
        if (p.look != Taps.NO_PICTURE) t += p.look == Taps.TAP_PICTURE ? " · finds its picture" : (p.look == Taps.IF_SEEN ? " · if it sees " : " · unless it sees ") + (p.pic == null ? "…" : p.pic.name);
        return t + press + (p.off ? " · off" : "");
    }

    private View spotEditor(final Store.Spot p, final int i, boolean joins) {
        LinearLayout ed = Ui.column(this);
        ed.setPadding(Ui.dp(10), 0, Ui.dp(10), Ui.dp(10));
        ed.addView(Ui.switchRow(this, "On", "Off spots are skipped.", !p.off, v -> { p.off = !v; }));
        ed.addView(Ui.caption(this, "Does"));
        ed.addView(Ui.seg(this, new String[] { "Tap", "Slide" }, p.slide ? 1 : 0, v -> {
            if (v == 0) { p.slide = false; keepScrollAndShow(); } else pickSlide(p);
        }));
        if (p.slide) ed.addView(Ui.button(this, "↗  Draw the slide again", v -> pickSlide(p)), Ui.gapTop(6));
        if (i > 0) ed.addView(Ui.switchRow(this, "Together with the spot above", "Both go down at the very same moment, like two fingers.", p.together, v -> { p.together = v; keepScrollAndShow(); }));
        if (!joins) {
            ed.addView(Ui.caption(this, "When it plays"));
            ed.addView(Ui.seg(this, new String[] { "In turn", "Start", "End", "Own clock" }, p.when, v -> { p.when = v; keepScrollAndShow(); }));
            if (p.when == Taps.ON_CLOCK) {
                ed.addView(Ui.caption(this, "Again every"));
                ed.addView(new Ui.NumField(this, p.clock, 1, 86400, 1, "s", v -> p.clock = v));
                ed.addView(Ui.hint(this, "Goes in between the others, even while they wait. Good for skills and upgrades."));
            } else if (p.when != Taps.IN_TURN) {
                ed.addView(Ui.hint(this, p.when == Taps.AT_START ? "Once, before round 1." : "Once, after the last round or when the time is up. Not when you press Stop."));
            }
            ed.addView(Ui.caption(this, "Wait after this tap"));
            ed.addView(new Ui.NumField(this, p.wait, 0, 3600000, 10, "ms", v -> p.wait = v));
            ed.addView(Ui.caption(this, "Or a random wait up to"));
            ed.addView(new Ui.NumField(this, p.waitMax, 0, 3600000, 10, "ms", v -> p.waitMax = v));
            ed.addView(Ui.hint(this, "0 = always the same wait."));
            ed.addView(Ui.caption(this, "Times in a row"));
            ed.addView(new Ui.NumField(this, p.times, 1, 10000, 1, "×", v -> p.times = v));
            if (p.when == Taps.IN_TURN) {
                ed.addView(Ui.caption(this, "Once every"));
                ed.addView(new Ui.NumField(this, p.every, 1, 1000, 1, "rounds", v -> p.every = v));
                ed.addView(Ui.hint(this, "1 = every round. With 5, this spot is only tapped in round 1, 6, 11 and so on."));
            }
            if (p.when == Taps.IN_TURN || p.when == Taps.ON_CLOCK) {
                ed.addView(Ui.caption(this, "Chance"));
                ed.addView(new Ui.NumField(this, p.chance, 1, 100, 5, "%", v -> p.chance = v));
            }
        }
        ed.addView(Ui.caption(this, p.slide ? "Slide time" : "Press time"));
        ed.addView(new Ui.NumField(this, p.press, 0, 59000, 10, "ms", v -> p.press = v));
        ed.addView(Ui.hint(this, p.slide ? "0 = " + Store.SLIDE_MS + " ms." : "0 = the press time of the Click tab. Use 500 or more to hold."));
        if (!joins && Build.VERSION.SDK_INT >= 30) {
            ed.addView(Ui.caption(this, "Picture"));
            ed.addView(Ui.seg(this, new String[] { "Off", "Find it", "If seen", "If not" }, p.look, v -> {
                p.look = v;
                if (v != Taps.NO_PICTURE && p.pic == null) pickPicture(pic -> p.pic = pic);
                keepScrollAndShow();
            }));
            if (p.look != Taps.NO_PICTURE) {
                ed.addView(Ui.hint(this, p.look == Taps.TAP_PICTURE ? "Taps the picture wherever it is on the screen." : p.look == Taps.IF_SEEN ? "Taps this spot only when the picture is on the screen." : "Taps this spot only when the picture is not on the screen."));
                LinearLayout row = picHead(p.pic, false, p.pic == null ? "No picture yet" : p.pic.name, "Tap to change it");
                row.setOnClickListener(Ui.haptic(v -> pickPicture(pic -> p.pic = pic)));
                ed.addView(row, Ui.gapTop(6));
                ed.addView(Ui.caption(this, "Keep looking for"));
                ed.addView(new Ui.NumField(this, p.lookMs, 0, 3600000, 500, "ms", v -> p.lookMs = v));
                ed.addView(Ui.hint(this, "0 = look once. After that, this spot is left out this time. The others on their own clock go on meanwhile."));
            }
        }
        ed.addView(Ui.buttonRow(this,
                Ui.button(this, "Name", v -> ask("Name this spot", p.name, true, t -> { p.name = t; keepScrollAndShow(); })),
                Ui.button(this, "Duplicate", v -> { s.spots.add(i + 1, p.copy()); openSpot = i + 1; keepScrollAndShow(); })), Ui.gapTop(12));
        ed.addView(Ui.buttonRow(this,
                Ui.button(this, "↑ Up", v -> { moveItem(s.spots, i, -1); openSpot = Math.max(0, i - 1); keepScrollAndShow(); }),
                Ui.button(this, "↓ Down", v -> { moveItem(s.spots, i, 1); openSpot = Math.min(s.spots.size() - 1, i + 1); keepScrollAndShow(); }),
                Ui.dangerButton(this, "Delete", v -> { s.spots.remove(p); openSpot = -1; keepScrollAndShow(); })), Ui.gapTop(8));
        return ed;
    }

    /** Draws a spot's slide over your game. */
    private void pickSlide(final Store.Spot p) {
        if (!goPick()) return;
        final ClickService svc = ClickService.instance;
        svc.pick(PickerView.SWIPE, new java.util.ArrayList<>(), "Draw the slide with your finger, from start to end.", pts -> {
            if (pts.size() < 2) return;
            p.slide = true;
            p.x = pts.get(0)[0]; p.y = pts.get(0)[1]; p.x2 = pts.get(1)[0]; p.y2 = pts.get(1)[1];
            s.save(this);
            svc.openApp(TAB_SEQUENCE);
        });
    }

    private static <T> void moveItem(List<T> list, int i, int d) {
        int j = i + d;
        if (j < 0 || j >= list.size()) return;
        T t = list.remove(i);
        list.add(j, t);
    }

    private void keepScrollAndShow() {
        s.save(this);
        saveScroll();
        showPage();
    }

    // ---------- Macro tab ----------

    private static final int[] KIND_COLOR = { 0, 0, 0, 0, 2, 3, 3, 3, 3 };   // index into the theme's step colors

    private void buildMacro() {
        final Store.Macro m = s.macro();
        LinearLayout top = Ui.cardBox(this, null);
        top.addView(Ui.caption(this, "Macro"));
        TextView pickBtn = Ui.button(this, m.name + "   ▾", null);
        pickBtn.setGravity(Gravity.CENTER_VERTICAL | Gravity.START);
        pickBtn.setOnClickListener(Ui.haptic(this::showMacroList));
        top.addView(pickBtn);
        top.addView(Ui.buttonRow(this,
                Ui.button(this, "Rename", v -> ask("Rename macro", m.name, t -> { m.name = t; keepScrollAndShow(); })),
                Ui.button(this, "Copy", v -> {
                    Store.Macro c = m.copy(); c.name = m.name + " copy";
                    s.macros.add(c); s.macroIndex = s.macros.size() - 1; openStep = openWhen = -1; keepScrollAndShow();
                }),
                Ui.dangerButton(this, "Delete", v -> confirm("Delete \"" + m.name + "\"?", "Its " + m.steps.size() + " steps are deleted too.", "Delete", () -> {
                    s.removeMacro(m); s.macroIndex = Math.max(0, s.macroIndex - 1); s.macro(); openStep = openWhen = -1; keepScrollAndShow();
                }))), Ui.gapTop(8));
        add(top);

        LinearLayout st = Ui.cardBox(this, "Steps (" + m.steps.size() + ")");
        st.addView(Ui.accentButton(this, "●  Record my taps", v -> record()), Ui.gapTop(10));
        st.addView(Ui.hint(this, "Play normally while it records each tap, hold and swipe with its timing."));
        for (int i = 0; i < shown(m.steps.size(), openStep); i++) st.addView(stepRow(m, i), Ui.gapTop(8));
        moreRow(st, m.steps.size(), openStep);
        if (!m.steps.isEmpty())
            st.addView(Ui.dangerButton(this, "Clear all steps", v -> confirm("Clear all steps?", "This removes all " + m.steps.size() + " steps of this macro.", "Clear", () -> {
                m.steps.clear(); openStep = -1; keepScrollAndShow();
            })), Ui.gapTop(12));
        add(st);

        LinearLayout addCard = Ui.cardBox(this, "Add a step");
        LinearLayout grid = Ui.column(this);
        int[] kinds = { Store.TAP, Store.DOUBLE, Store.HOLD, Store.SWIPE, Store.WAIT, Store.BACK, Store.HOME, Store.RECENTS, Store.NOTIFS };
        String[] icons = { "●", "◉", "◍", "↗", "⏱", "◁", "○", "▢", "▼" };
        for (int r = 0; r < 3; r++) {
            View[] row = new View[3];
            for (int c = 0; c < 3; c++) {
                final int k = kinds[r * 3 + c];
                TextView b = Ui.button(this, icons[r * 3 + c] + "\n" + Store.KIND_NAMES[k], v -> addStep(k));
                b.setTextSize(TypedValue.COMPLEX_UNIT_SP, 13);
                b.setMinHeight(Ui.dp(64));
                row[c] = b;
            }
            grid.addView(Ui.buttonRow(this, row), Ui.gapTop(8));
        }
        addCard.addView(grid);
        add(addCard);

        add(reactionsCard(m));

        LinearLayout rep = Ui.cardBox(this, "Repeat");
        final LinearLayout body = Ui.column(this);
        int sel = m.repeat == 1 ? 0 : m.repeat == 0 ? 2 : 1;
        rep.addView(Ui.seg(this, new String[] { "Once", "Set number", "Forever" }, sel, v -> {
            m.repeat = v == 0 ? 1 : v == 2 ? 0 : Math.max(2, m.repeat);
            fillRepeat(body, m);
        }), Ui.gapTop(10));
        rep.addView(body);
        fillRepeat(body, m);
        rep.addView(Ui.caption(this, "Pause between runs"));
        rep.addView(new Ui.NumField(this, m.gap, 0, 3600000, 10, "ms", v -> m.gap = v));
        add(rep);

        LinearLayout share = Ui.cardBox(this, BuildConfig.PLAY ? "Sharing" : "Gallery and sharing");
        if (BuildConfig.PLAY) share.addView(Ui.hint(this, "Copy a macro as text to send it to someone, or paste one you got. Spots are moved to fit your screen."));
        else share.addView(Ui.hint(this, "Get macros other people shared from their phones, or share yours. Spots are moved to fit your screen."));
        if (!BuildConfig.PLAY) share.addView(Ui.buttonRow(this, Ui.accentButton(this, "⇩  Browse Gallery", v -> showGallery()), Ui.button(this, "Share to Gallery", v -> shareToGallery(m))), Ui.gapTop(10));
        share.addView(Ui.buttonRow(this, Ui.button(this, "Copy as text", v -> copyMacro(m)), Ui.button(this, "Paste macro", v -> pasteMacro())), Ui.gapTop(8));
        add(share);
    }

    private void fillRepeat(LinearLayout b, Store.Macro m) {
        b.removeAllViews();
        if (m.repeat > 1) {
            b.addView(Ui.caption(this, "Times"));
            b.addView(new Ui.NumField(this, m.repeat, 2, 1000000, 1, "×", v -> m.repeat = v));
        }
    }

    private String stepDetail(Store.Step st) {
        String t;
        switch (st.kind) {
            case Store.TAP: t = "at " + st.x + ", " + st.y; break;
            case Store.DOUBLE: t = "at " + st.x + ", " + st.y; break;
            case Store.HOLD: t = st.ms + " ms at " + st.x + ", " + st.y; break;
            case Store.SWIPE: t = st.x + ", " + st.y + " → " + st.x2 + ", " + st.y2 + " in " + st.ms + " ms"; break;
            case Store.WAIT: t = st.ms >= 1000 ? String.format(java.util.Locale.US, "%.2f s", st.ms / 1000.0) : st.ms + " ms"; break;
            default: t = "button"; break;
        }
        if (st.times > 1) t += " · " + st.times + "×";
        if (st.off) t += " · off";
        return t;
    }

    private View stepRow(final Store.Macro m, final int i) {
        final Store.Step st = m.steps.get(i);
        LinearLayout box = Ui.column(this);
        box.setBackground(Ui.shape(Ui.pal.chip, Ui.pal.line, 0));
        LinearLayout head = Ui.row(this);
        head.setMinimumHeight(Ui.dp(56));
        head.setPadding(0, 0, Ui.dp(6), 0);
        View stripe = new View(this);
        stripe.setBackgroundColor(Ui.pal.kinds[KIND_COLOR[st.kind]]);
        head.addView(stripe, new LinearLayout.LayoutParams(Ui.dp(5), Ui.dp(56)));
        LinearLayout texts = Ui.column(this);
        texts.setPadding(Ui.dp(12), Ui.dp(4), 0, Ui.dp(4));
        texts.addView(Ui.text(this, (i + 1) + "  " + Store.KIND_NAMES[st.kind], 15, st.off ? Ui.pal.faint : Ui.pal.text, true));
        texts.addView(Ui.text(this, stepDetail(st), 12, Ui.pal.faint, false));
        head.addView(texts, Ui.weight(1));
        TextView chev = Ui.text(this, openStep == i ? "▲" : "▼", 14, Ui.pal.muted, true);
        chev.setPadding(Ui.dp(8), 0, Ui.dp(8), 0);
        head.addView(chev);
        head.setBackground(Ui.pressable(new ColorDrawable(0), Ui.shape(Ui.pal.chipHover, 0, 0)));
        head.setOnClickListener(Ui.haptic(v -> { openStep = openStep == i ? -1 : i; keepScrollAndShow(); }));
        box.addView(head);
        if (openStep == i) {
            LinearLayout ed = Ui.column(this);
            ed.setPadding(Ui.dp(10), 0, Ui.dp(10), Ui.dp(10));
            ed.addView(Ui.switchRow(this, "On", "Off steps are skipped.", !st.off, v -> st.off = !v));
            if (st.hasSpot()) {
                ed.addView(Ui.button(this, st.kind == Store.SWIPE ? "↗  Draw the swipe again" : "◎  Pick the spot again", v -> pickForStep(st, false)), Ui.gapTop(6));
            }
            if (st.kind == Store.TAP || st.kind == Store.DOUBLE) {
                ed.addView(Ui.caption(this, "Press time"));
                ed.addView(new Ui.NumField(this, st.ms, 1, 1000, 1, "ms", v -> st.ms = v));
            } else if (st.kind == Store.HOLD) {
                ed.addView(Ui.caption(this, "Hold for"));
                ed.addView(new Ui.NumField(this, st.ms, 1, 59000, 10, "ms", v -> st.ms = v));
            } else if (st.kind == Store.SWIPE) {
                ed.addView(Ui.caption(this, "Swipe time"));
                ed.addView(new Ui.NumField(this, st.ms, 1, 59000, 10, "ms", v -> st.ms = v));
            } else if (st.kind == Store.WAIT) {
                ed.addView(Ui.caption(this, "Wait"));
                ed.addView(new Ui.NumField(this, st.ms, 0, 3600000, 10, "ms", v -> st.ms = v));
            }
            ed.addView(Ui.caption(this, "Times in a row"));
            ed.addView(new Ui.NumField(this, st.times, 1, 10000, 1, "×", v -> st.times = v));
            ed.addView(Ui.buttonRow(this,
                    Ui.button(this, "↑ Up", v -> { moveItem(m.steps, i, -1); openStep = Math.max(0, i - 1); keepScrollAndShow(); }),
                    Ui.button(this, "↓ Down", v -> { moveItem(m.steps, i, 1); openStep = Math.min(m.steps.size() - 1, i + 1); keepScrollAndShow(); })), Ui.gapTop(12));
            ed.addView(Ui.buttonRow(this,
                    Ui.button(this, "Duplicate", v -> { m.steps.add(i + 1, st.copy()); openStep = i + 1; keepScrollAndShow(); }),
                    Ui.dangerButton(this, "Delete", v -> { m.steps.remove(i); openStep = -1; keepScrollAndShow(); })), Ui.gapTop(8));
            box.addView(ed);
        }
        return box;
    }

    // ---------- reactions (Macro tab) ----------

    private View reactionsCard(final Store.Macro m) {
        LinearLayout c = Ui.cardBox(this, "Reactions (" + m.whens.size() + ")");
        if (Build.VERSION.SDK_INT < 30) {
            c.addView(Ui.hint(this, "Macros can react to what's on screen, but that needs Android 11 or newer: older Android doesn't let apps like this see the screen."));
            return c;
        }
        c.addView(Ui.hint(this, "While this macro runs, Autoclicker also watches for pictures. When one shows up, it reacts, then goes back to the macro. Example: when \"You died\" shows up, tap Respawn."));
        for (int i = 0; i < m.whens.size(); i++) c.addView(whenRow(m, i), Ui.gapTop(8));
        c.addView(Ui.accentButton(this, "+  When I see a picture…", v -> pickPicture(p -> {
            Store.When w = new Store.When();
            w.pic = p;
            m.whens.add(w);
            openWhen = m.whens.size() - 1;
        })), Ui.gapTop(10));
        if (!m.whens.isEmpty()) {
            c.addView(Ui.caption(this, "Look every"));
            c.addView(new Ui.NumField(this, m.watch, 400, 600000, 100, "ms", v -> m.watch = v));
            c.addView(Ui.hint(this, "Slower saves battery. The top picture is checked first. How exact comes from the Picture tab."));
        }
        return c;
    }

    private String whenDetail(Store.When w) {
        String t = w.act == Store.WHEN_STOP ? "stop" : w.act == Store.WHEN_PLAY ? (w.play == null ? "play a macro (not picked)" : "play " + w.play.name) : "tap it";
        if (w.act != Store.WHEN_STOP) t += w.restart ? ", then start over" : ", then carry on";
        return t + (w.off ? " · off" : "");
    }

    private View whenRow(final Store.Macro m, final int i) {
        final Store.When w = m.whens.get(i);
        LinearLayout box = Ui.column(this);
        box.setBackground(Ui.shape(Ui.pal.chip, Ui.pal.line, 0));
        LinearLayout head = picHead(w.pic, w.off, "When I see " + (w.pic == null ? "… (no picture)" : w.pic.name), whenDetail(w));
        TextView chev = Ui.text(this, openWhen == i ? "▲" : "▼", 14, Ui.pal.muted, true);
        chev.setPadding(Ui.dp(8), 0, Ui.dp(8), 0);
        head.addView(chev);
        head.setOnClickListener(Ui.haptic(v -> { openWhen = openWhen == i ? -1 : i; keepScrollAndShow(); }));
        box.addView(head);
        if (openWhen != i) return box;
        LinearLayout ed = Ui.column(this);
        ed.setPadding(Ui.dp(10), 0, Ui.dp(10), Ui.dp(10));
        ed.addView(Ui.switchRow(this, "On", "Off reactions are not looked for.", !w.off, v -> { w.off = !v; keepScrollAndShow(); }));
        ed.addView(Ui.button(this, "▣  Change the picture", v -> pickPicture(p -> w.pic = p)), Ui.gapTop(6));
        ed.addView(Ui.caption(this, "Then"));
        ed.addView(Ui.seg(this, new String[] { "Tap it", "Play a macro", "Stop" }, w.act, v -> { w.act = v; keepScrollAndShow(); }));
        if (w.act == Store.WHEN_PLAY) {
            TextView b = Ui.button(this, (w.play == null ? "Pick a macro" : w.play.name) + "   ▾", null);
            b.setGravity(Gravity.CENTER_VERTICAL | Gravity.START);
            b.setOnClickListener(Ui.haptic(v -> pickReactionMacro(m, w)));
            ed.addView(b, Ui.gapTop(8));
            ed.addView(Ui.hint(this, "Plays its steps once."));
        }
        if (w.act != Store.WHEN_STOP) {
            ed.addView(Ui.caption(this, "Wait after"));
            ed.addView(new Ui.NumField(this, w.rest, 0, 3600000, 100, "ms", v -> w.rest = v));
            ed.addView(Ui.caption(this, "After that"));
            ed.addView(Ui.seg(this, new String[] { "Carry on", "Start over" }, w.restart ? 1 : 0, v -> { w.restart = v == 1; keepScrollAndShow(); }));
            ed.addView(Ui.hint(this, w.restart ? "Goes back to step 1 of this macro." : "Goes on where the macro was."));
        }
        ed.addView(Ui.buttonRow(this,
                Ui.button(this, "↑ Up", v -> { moveItem(m.whens, i, -1); openWhen = Math.max(0, i - 1); keepScrollAndShow(); }),
                Ui.button(this, "↓ Down", v -> { moveItem(m.whens, i, 1); openWhen = Math.min(m.whens.size() - 1, i + 1); keepScrollAndShow(); }),
                Ui.dangerButton(this, "Delete", v -> { m.whens.remove(i); openWhen = -1; keepScrollAndShow(); })), Ui.gapTop(12));
        box.addView(ed);
        return box;
    }

    /** A row with a picture's thumbnail, a name and a line below it. */
    private LinearLayout picHead(Store.Pic p, boolean off, String name, String detail) {
        LinearLayout head = Ui.row(this);
        head.setMinimumHeight(Ui.dp(64));
        head.setPadding(Ui.dp(8), Ui.dp(6), Ui.dp(6), Ui.dp(6));
        ImageView img = new ImageView(this);
        img.setScaleType(ImageView.ScaleType.FIT_CENTER);
        img.setBackground(Ui.shape(Ui.alpha(Color.BLACK, 0.25f), Ui.pal.line, 8));
        Bitmap thumb = p == null ? null : thumb(p, new int[2]);
        if (thumb != null) img.setImageBitmap(thumb);
        img.setAlpha(off ? 0.4f : 1f);
        head.addView(img, new LinearLayout.LayoutParams(Ui.dp(52), Ui.dp(52)));
        LinearLayout texts = Ui.column(this);
        texts.setPadding(Ui.dp(10), 0, 0, 0);
        texts.addView(Ui.text(this, name, 15, off ? Ui.pal.faint : Ui.pal.text, true));
        if (detail != null) texts.addView(Ui.text(this, detail, 12, Ui.pal.faint, false));
        head.addView(texts, Ui.weight(1));
        head.setBackground(Ui.pressable(new ColorDrawable(0), Ui.shape(Ui.pal.chipHover, 0, 0)));
        return head;
    }

    /** Picks a captured picture for a reaction, or captures a new one over your game. */
    private void pickPicture(final ClickService.PicDone cb) {
        LinearLayout c = Ui.cardBox(this, "Which picture?");
        c.setBackground(Ui.shape(Ui.solidCard(), Ui.pal.line, 18));
        c.addView(Ui.hint(this, "Open your game where the picture shows first, then come back and capture it. Or use one you already have."));
        final Dialog d = dialog(c);
        c.addView(Ui.accentButton(this, "▣  Capture a new picture", v -> {
            d.dismiss();
            if (goPick()) ClickService.instance.capturePicture(true, p -> { cb.done(p); s.save(this); });
        }), Ui.gapTop(10));
        if (!s.pics.isEmpty()) {
            LinearLayout list = Ui.column(this);
            for (final Store.Pic p : s.pics) {
                LinearLayout row = picHead(p, false, p.name, null);
                row.setOnClickListener(Ui.haptic(v -> { d.dismiss(); cb.done(p); keepScrollAndShow(); }));
                list.addView(row, Ui.gapTop(4));
            }
            addScrolling(c, list, s.pics.size() * 68);
        }
        c.addView(Ui.button(this, "Cancel", v -> d.dismiss()), Ui.gapTop(12));
        d.show();
    }

    private void pickReactionMacro(Store.Macro m, final Store.When w) {
        LinearLayout c = Ui.cardBox(this, "Play which macro?");
        c.setBackground(Ui.shape(Ui.solidCard(), Ui.pal.line, 18));
        final Dialog d = dialog(c);
        LinearLayout list = Ui.column(this);
        int n = 0;
        for (final Store.Macro o : s.macros) {
            if (o == m) continue;
            n++;
            TextView row = Ui.button(this, (o == w.play ? "✓  " : "") + o.name + "   ·   " + o.steps.size() + " steps", v -> { d.dismiss(); w.play = o; keepScrollAndShow(); });
            row.setGravity(Gravity.CENTER_VERTICAL | Gravity.START);
            list.addView(row, Ui.gapTop(4));
        }
        if (n == 0) c.addView(Ui.hint(this, "This is your only macro. Tap its name at the top, then New macro, and record what to do when the picture shows up. Then pick it here."));
        else addScrolling(c, list, n * 56);
        c.addView(Ui.button(this, "Cancel", v -> d.dismiss()), Ui.gapTop(12));
        d.show();
    }

    /** Adds a list that scrolls once it is taller than about half the screen. */
    private void addScrolling(LinearLayout to, View list, int aboutDp) {
        ScrollView sv = new ScrollView(this);
        sv.addView(list);
        int max = (int) (getResources().getDisplayMetrics().heightPixels * 0.45f);
        LinearLayout.LayoutParams p = Ui.gapTop(8);
        p.height = Ui.dp(aboutDp) > max ? max : ViewGroup.LayoutParams.WRAP_CONTENT;
        to.addView(sv, p);
    }

    private void addStep(int kind) {
        Store.Step st = new Store.Step(kind);
        if (st.hasSpot()) { pickForStep(st, true); return; }
        Store.Macro m = s.macro();
        m.steps.add(st);
        openStep = kind == Store.WAIT ? m.steps.size() - 1 : -1;
        keepScrollAndShow();
        scroll.post(() -> scrollY[tab] = scroll.getScrollY());
    }

    /** Hides the app, picks the spot (or swipe) over your game, then saves the step and comes back. */
    private void pickForStep(final Store.Step st, final boolean isNew) {
        if (!goPick()) return;
        final Store.Macro m = s.macro();
        final ClickService svc = ClickService.instance;
        List<int[]> start = new java.util.ArrayList<>();
        int mode = st.kind == Store.SWIPE ? PickerView.SWIPE : PickerView.ONE;
        if (!isNew && st.kind != Store.SWIPE) start.add(new int[] { st.x, st.y });
        String hint = st.kind == Store.SWIPE ? "Draw the swipe with your finger, from start to end." : "Tap where this step should " + (st.kind == Store.HOLD ? "hold" : "tap") + ".";
        svc.pick(mode, start, hint, pts -> {
            if (pts.isEmpty()) return;
            st.x = pts.get(0)[0]; st.y = pts.get(0)[1];
            if (st.kind == Store.SWIPE && pts.size() > 1) { st.x2 = pts.get(1)[0]; st.y2 = pts.get(1)[1]; }
            if (isNew) { m.steps.add(st); openStep = -1; }
            s.save(this);
            svc.openApp(TAB_MACRO);
        });
    }

    private void record() {
        if (!goPick()) return;
        final ClickService svc = ClickService.instance;
        svc.record(steps -> {
            if (!steps.isEmpty()) {
                Store.Macro m = s.macro();
                if (!m.steps.isEmpty()) {
                    m = new Store.Macro();
                    m.name = "Recording " + (s.macros.size() + 1);
                    s.macros.add(m);
                    s.macroIndex = s.macros.size() - 1;
                }
                m.steps.addAll(steps);
                openStep = -1;
                s.save(this);
            }
            svc.openApp(TAB_MACRO);
        });
    }

    private void showMacroList(View anchor) {
        LinearLayout list = Ui.column(this);
        list.setBackground(Ui.shape(Ui.solidCard(), Ui.pal.line, 0));
        list.setPadding(Ui.dp(4), Ui.dp(4), Ui.dp(4), Ui.dp(4));
        final PopupWindow pop = new PopupWindow((View) null, anchor.getWidth(), ViewGroup.LayoutParams.WRAP_CONTENT, true);
        for (int i = 0; i < s.macros.size(); i++) {
            final int idx = i;
            Store.Macro m = s.macros.get(i);
            TextView row = Ui.button(this, (i == s.macroIndex ? "✓  " : "     ") + m.name + "   ·   " + m.steps.size() + " steps", v -> {
                pop.dismiss(); s.macroIndex = idx; openStep = openWhen = -1; scrollY[TAB_MACRO] = 0; keepScrollAndShow();
            });
            row.setGravity(Gravity.CENTER_VERTICAL | Gravity.START);
            if (i == s.macroIndex) row.setTextColor(Ui.pal.accent());
            list.addView(row, Ui.gapTop(i == 0 ? 0 : 4));
        }
        list.addView(Ui.accentButton(this, "+  New macro", v -> {
            pop.dismiss();
            Store.Macro m = new Store.Macro();
            m.name = "Macro " + (s.macros.size() + 1);
            s.macros.add(m); s.macroIndex = s.macros.size() - 1; openStep = openWhen = -1; keepScrollAndShow();
        }), Ui.gapTop(4));
        ScrollView sv = new ScrollView(this);
        sv.addView(list, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT));
        pop.setContentView(sv);
        pop.setBackgroundDrawable(new ColorDrawable(0));
        pop.setElevation(Ui.dp(12));
        pop.showAsDropDown(anchor);
    }

    private void copyMacro(Store.Macro m) {
        ClipboardManager cm = (ClipboardManager) getSystemService(CLIPBOARD_SERVICE);
        if (cm == null) return;
        cm.setPrimaryClip(ClipData.newPlainText("Autoclicker macro", Store.toText(m, screenSize()[0], screenSize()[1])));
        Toast.makeText(this, "Copied \"" + m.name + "\" as text." + (m.whens.isEmpty() ? "" : " Its reactions stay on this phone."), Toast.LENGTH_SHORT).show();
    }

    private void pasteMacro() {
        ClipboardManager cm = (ClipboardManager) getSystemService(CLIPBOARD_SERVICE);
        String text = null;
        if (cm != null && cm.hasPrimaryClip() && cm.getPrimaryClip().getItemCount() > 0) {
            CharSequence t = cm.getPrimaryClip().getItemAt(0).coerceToText(this);
            if (t != null) text = t.toString();
        }
        Store.Macro m = Store.fromText(text);
        if (m == null) { Toast.makeText(this, "The clipboard has no Autoclicker macro.", Toast.LENGTH_LONG).show(); return; }
        int[] sz = screenSize();
        boolean fitted = Store.fit(m, sz[0], sz[1]);
        s.macros.add(m);
        s.macroIndex = s.macros.size() - 1;
        openStep = -1;
        keepScrollAndShow();
        Toast.makeText(this, "Added \"" + m.name + "\" (" + m.steps.size() + " steps" + (fitted ? ", fitted to your screen" : "") + ").", Toast.LENGTH_SHORT).show();
    }

    /** The full screen size in pixels, the same way the accessibility service measures it. */
    @SuppressWarnings("deprecation")
    private int[] screenSize() {
        if (ClickService.instance != null) { android.graphics.Point p = ClickService.instance.screen(); return new int[] { p.x, p.y }; }
        if (Build.VERSION.SDK_INT >= 30) {
            android.graphics.Rect b = getWindowManager().getMaximumWindowMetrics().getBounds();
            return new int[] { b.width(), b.height() };
        }
        android.graphics.Point p = new android.graphics.Point();
        getWindowManager().getDefaultDisplay().getRealSize(p);
        return new int[] { p.x, p.y };
    }

    // ---------- Gallery ----------

    private void showGallery() {
        LinearLayout c = Ui.cardBox(this, "Gallery");
        c.setBackground(Ui.shape(Ui.solidCard(), Ui.pal.line, 18));
        final TextView state = Ui.hint(this, "Loading…");
        c.addView(state);
        final LinearLayout list = Ui.column(this);
        ScrollView sv = new ScrollView(this);
        sv.addView(list);
        c.addView(sv, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, (int) (getResources().getDisplayMetrics().heightPixels * 0.55f)));
        final Dialog d = dialog(c);
        c.addView(Ui.buttonRow(this, Ui.button(this, "Website", v -> openUrl(Gallery.PAGE)), Ui.button(this, "Close", v -> d.dismiss())), Ui.gapTop(12));
        d.show();
        Gallery.load((entries, err) -> {
            if (!d.isShowing()) return;
            if (err != null) { state.setText(err); return; }
            state.setText(entries.isEmpty() ? "No Android macros yet. Be the first: tap Share to Gallery in the Macro tab."
                    : entries.size() + (entries.size() == 1 ? " macro" : " macros") + " shared from phones. ✓ Verified ones were checked by people the maintainer trusts.");
            for (Gallery.Entry e : entries) list.addView(galleryRow(e, d), Ui.gapTop(8));
        });
    }

    private View galleryRow(final Gallery.Entry e, final Dialog d) {
        LinearLayout box = Ui.column(this);
        box.setBackground(Ui.shape(Ui.pal.chip, Ui.pal.line, 0));
        box.setPadding(Ui.dp(12), Ui.dp(10), Ui.dp(12), Ui.dp(10));
        box.addView(Ui.text(this, e.name, 15, Ui.pal.text, true));
        String meta = e.game + (e.author.isEmpty() ? "" : " · by " + e.author);
        String votes = e.votesText();
        box.addView(Ui.text(this, meta + (votes.isEmpty() ? "" : "\n" + votes), 12, e.verified ? Ui.pal.accent() : Ui.pal.faint, false));
        if (!e.about.isEmpty()) box.addView(Ui.hint(this, e.about));
        box.addView(Ui.buttonRow(this,
                Ui.accentButton(this, "Get it", v -> {
                    ((TextView) v).setText("Getting…");
                    int[] sz = screenSize();
                    Gallery.get(e, sz[0], sz[1], (m, err) -> {
                        if (err != null) { Toast.makeText(this, err, Toast.LENGTH_LONG).show(); ((TextView) v).setText("Get it"); return; }
                        s.macros.add(m);
                        s.macroIndex = s.macros.size() - 1;
                        openStep = -1;
                        d.dismiss();
                        keepScrollAndShow();
                        Toast.makeText(this, "Added \"" + m.name + "\" (" + m.steps.size() + " steps). Check the spots before you start it.", Toast.LENGTH_LONG).show();
                    });
                }),
                Ui.button(this, "Vote", v -> openUrl(e.issueUrl()))), Ui.gapTop(8));
        return box;
    }

    private void shareToGallery(Store.Macro m) {
        boolean any = false;
        for (Store.Step st : m.steps) if (!st.off) { any = true; break; }
        if (!any) { Toast.makeText(this, "This macro has no steps yet. Record or add some first.", Toast.LENGTH_LONG).show(); return; }
        int[] sz = screenSize();
        final String text = Store.toText(m, sz[0], sz[1]);
        final String url = Gallery.shareUrl(m, text, sz[0], sz[1]);
        final boolean fits = url.contains("&macro=");
        LinearLayout c = Ui.cardBox(this, "Share \"" + m.name + "\"?");
        c.setBackground(Ui.shape(Ui.solidCard(), Ui.pal.line, 18));
        c.addView(Ui.hint(this, "This opens a GitHub form in your browser with the macro filled in" + (fits ? "" : " (it's long: the macro is copied, paste it in the Macro box)")
                + ". You need a free GitHub account. Add the game and what it does, then tap Create. It's checked before it shows up in the Gallery."));
        c.addView(Ui.hint(this, "Please don't share macros that cheat, spam other players or break a game's rules."));
        if (!m.whens.isEmpty()) c.addView(Ui.hint(this, "Its reactions aren't shared: their pictures and macros stay on this phone. Say in the form if the macro needs them."));
        final Dialog d = dialog(c);
        c.addView(Ui.buttonRow(this, Ui.button(this, "Cancel", v -> d.dismiss()), Ui.accentButton(this, "Open GitHub", v -> {
            d.dismiss();
            if (!fits) {
                ClipboardManager cm = (ClipboardManager) getSystemService(CLIPBOARD_SERVICE);
                if (cm != null) cm.setPrimaryClip(ClipData.newPlainText("Autoclicker macro", text));
            }
            openUrl(url);
        })), Ui.gapTop(14));
        d.show();
    }

    private void openUrl(String url) {
        try { startActivity(new Intent(Intent.ACTION_VIEW, Uri.parse(url))); }
        catch (Exception e) { Toast.makeText(this, "No browser found to open " + url, Toast.LENGTH_LONG).show(); }
    }

    // ---------- Settings tab ----------

    private void buildSettings() {
        LinearLayout look = Ui.cardBox(this, "Theme");
        look.addView(Ui.hint(this, "The same 18 themes as the Windows app."));
        Pal[] all = Pal.THEMES;
        for (int r = 0; r < (all.length + 2) / 3; r++) {
            View[] row = new View[3];
            for (int c = 0; c < 3; c++) {
                int i = r * 3 + c;
                if (i >= all.length) { View blank = new View(this); row[c] = blank; continue; }
                row[c] = themeTile(i);
            }
            look.addView(Ui.buttonRow(this, row), Ui.gapTop(8));
        }
        add(look);

        LinearLayout run = Ui.cardBox(this, "Running");
        run.addView(Ui.caption(this, "Countdown before a run"));
        run.addView(new Ui.NumField(this, s.startDelay, 0, 60, 1, "s", v -> s.startDelay = v));
        run.addView(Ui.hint(this, "Time to get to your game after tapping Start here. The panel's ▶ starts right away."));
        run.addView(Ui.switchRow(this, "Volume Down stops", "Press Volume Down to stop a run or a recording.", s.volumeStop, v -> s.volumeStop = v), Ui.gapTop(8));
        run.addView(Ui.switchRow(this, "Show spots while running", "Small circles where it taps. They never block taps.", s.showSpots, v -> s.showSpots = v));
        run.addView(Ui.switchRow(this, "Vibrate on start and stop", null, s.vibrate, v -> s.vibrate = v));
        run.addView(Ui.switchRow(this, "Come back here after picking", "After you pick spots on screen, open this app again.", s.backToApp, v -> s.backToApp = v));
        add(run);

        LinearLayout pan = Ui.cardBox(this, "Floating panel");
        pan.addView(Ui.hint(this, "Floats over your games: ▶ start or ■ stop, switch mode, edit spots. Drag it by the top or the status text."));
        pan.addView(Ui.caption(this, "Size"));
        pan.addView(Ui.seg(this, new String[] { "Small", "Normal", "Big" }, s.panelSize, v -> { s.panelSize = v; s.save(this); }));
        pan.addView(Ui.accentButton(this, "Show the panel", v -> {
            if (needsConsent()) { showConsent(!serviceOn()); return; }
            if (!serviceOn()) { Toast.makeText(this, "Turn on Autoclicker in Accessibility first.", Toast.LENGTH_LONG).show(); return; }
            s.save(this);
            ClickService.instance.showPanel();
            moveTaskToBack(true);
        }), Ui.gapTop(12));
        add(pan);

        if (!BuildConfig.PLAY) add(updatesCard());

        LinearLayout about = Ui.cardBox(this, "About");
        about.addView(Ui.hint(this, "Autoclicker for Android " + version() + ". Taps so far: " + s.totalTaps + "."));
        about.addView(Ui.hint(this, BuildConfig.PLAY ? "No ads, no tracking and no internet access. Your spots, macros and pictures stay on this phone." : "No ads. It only goes online to check GitHub for updates (you can turn that off above) and when you open the Gallery. Your spots, macros and pictures stay on this phone."));
        about.addView(Ui.buttonRow(this,
                Ui.button(this, "Accessibility", v -> openAccessibility()),
                BuildConfig.PLAY ? Ui.button(this, "Privacy", v -> openUrl(PRIVACY)) : Ui.button(this, "GitHub page", v -> openUrl(Gallery.REPO))), Ui.gapTop(10));
        add(about);
    }

    // ---------- updates ----------

    private Updater.Info update;          // a newer version, when one was found
    private boolean updateHidden, updateForced, updateChecking;
    private String updateMsg = "";
    private TextView updateStatus, updateBtn;

    private View updatesCard() {
        LinearLayout up = Ui.cardBox(this, "Updates");
        up.addView(Ui.switchRow(this, "Check for updates", "Looks for a new version on GitHub about twice a day when you open the app, and asks before installing.", s.autoUpdate, v -> s.autoUpdate = v));
        updateStatus = Ui.hint(this, updateMsg.isEmpty() ? "You have version " + version() + "." : updateMsg);
        up.addView(updateStatus);
        up.addView(Ui.button(this, "Check now", v -> {
            updateStatus.setText("Checking…");
            checkForUpdate(true);
        }), Ui.gapTop(8));
        return up;
    }

    /** Looks for a newer version: on its own at most every 12 hours, or right away from "Check now". */
    private void checkForUpdate(boolean now) {
        if (BuildConfig.PLAY) return;   // Google Play updates it
        long t = System.currentTimeMillis();
        if (updateChecking) return;
        if (!now && (!s.autoUpdate || Math.abs(t - s.lastUpdateCheck) < Updater.CHECK_EVERY_MS)) return;
        updateChecking = true;
        Updater.check(this, version(), (newer, err) -> {
            updateChecking = false;
            if (isFinishing()) return;
            if (err == null) { s.lastUpdateCheck = t; s.save(this); }
            if (err == null) update = newer;
            if (now && newer != null) { updateHidden = false; updateForced = true; }
            updateMsg = err != null ? err : newer == null ? "You have the newest version (" + version() + ")." : "Version " + newer.version + " is ready: see the card at the top.";
            if (updateStatus != null) updateStatus.setText(updateMsg);
            if (newer != null && (now || !newer.version.equals(s.skipVersion))) {
                saveScroll();
                showPage();
                if (now) scroll.post(() -> scroll.smoothScrollTo(0, 0));
            }
        });
    }

    private View updateCard() {
        final Updater.Info u = update;
        LinearLayout c = Ui.cardBox(this, "Update ready: version " + u.version);
        c.setBackground(Ui.shape(Ui.alpha(Ui.pal.accent(), 0.16f), Ui.pal.accent(), 18));
        c.addView(Ui.hint(this, "You have " + version() + ". Your spots, macros and pictures are kept."
                + (u.size > 0 ? String.format(java.util.Locale.US, " Download: %.1f MB.", u.size / 1048576.0) : "")));
        if (!u.notes.isEmpty()) {
            TextView notes = Ui.text(this, u.notes, 13, Ui.pal.text, false);
            notes.setPadding(0, Ui.dp(8), 0, 0);
            c.addView(notes);
        }
        updateBtn = Ui.accentButton(this, Updater.busy() ? "Downloading…" : "Update now", v -> startUpdate(u));
        c.addView(Ui.buttonRow(this, updateBtn,
                Ui.button(this, "Later", v -> { updateHidden = true; keepScrollAndShow(); }),
                Ui.button(this, "Skip", v -> { s.skipVersion = u.version; updateHidden = true; updateForced = false; keepScrollAndShow(); })), Ui.gapTop(12));
        return c;
    }

    private void startUpdate(Updater.Info u) {
        if (Updater.busy()) return;
        if (!Updater.canInstall(this)) return;
        if (updateBtn != null) updateBtn.setText("Downloading…");
        Updater.download(this, u, p -> { if (updateBtn != null) updateBtn.setText("Downloading " + p + "%"); }, (apk, err) -> {
            if (err != null) {
                Toast.makeText(this, err, Toast.LENGTH_LONG).show();
                if (updateBtn != null) updateBtn.setText("Update now");
                return;
            }
            if (busy()) ClickService.instance.stopRun();
            s.save(this);
            String e = Updater.install(this, apk);
            if (e != null) Toast.makeText(this, e, Toast.LENGTH_LONG).show();
            if (updateBtn != null) updateBtn.setText(e == null ? "Installing…" : "Update now");
        });
    }

    // ---------- Picture tab ----------

    private int openPic = -1;

    private void buildPicture() {
        if (Build.VERSION.SDK_INT < 30) {
            LinearLayout c = Ui.cardBox(this, "Picture mode");
            c.addView(Ui.hint(this, "Picture mode needs Android 11 or newer: older Android doesn't let apps like this see the screen. Click, Sequence and Macro work fine here."));
            add(c);
            return;
        }
        LinearLayout c = Ui.cardBox(this, "Pictures (" + s.pics.size() + ")");
        c.addView(Ui.hint(this, "Capture a button, an icon or anything else. While running, Autoclicker looks at the screen and taps the first picture it finds, wherever it shows up. The top picture is checked first."));
        c.addView(Ui.accentButton(this, "▣  Capture a picture", v -> {
            if (goPick()) ClickService.instance.capturePicture(s.backToApp);
        }), Ui.gapTop(10));
        for (int i = 0; i < s.pics.size(); i++) c.addView(picRow(i), Ui.gapTop(8));
        add(c);

        LinearLayout w = Ui.cardBox(this, "When found");
        w.addView(Ui.caption(this, "Wait after a tap"));
        w.addView(new Ui.NumField(this, s.picWait, 400, 3600000, 100, "ms", v -> s.picWait = v));
        w.addView(Ui.caption(this, "Look again every"));
        w.addView(new Ui.NumField(this, s.picScan, 400, 600000, 100, "ms", v -> s.picScan = v));
        w.addView(Ui.hint(this, "How often it checks the screen while nothing is found. Slower saves battery."));
        w.addView(Ui.caption(this, "How exact"));
        w.addView(Ui.seg(this, new String[] { "Loose", "Normal", "Exact" }, s.picExact, v -> s.picExact = v));
        w.addView(Ui.hint(this, "Loose still finds a picture that glows or changes a little. Exact avoids taps on look-alikes. Press time and random wait come from the Click tab."));
        add(w);

        LinearLayout stop = Ui.cardBox(this, "Stop after");
        final LinearLayout body = Ui.column(this);
        stop.addView(Ui.seg(this, new String[] { "Never", "Taps", "Not seen" }, s.picStop, v -> { s.picStop = v; fillPicStop(body); }), Ui.gapTop(10));
        stop.addView(body);
        fillPicStop(body);
        add(stop);
    }

    private void fillPicStop(LinearLayout b) {
        b.removeAllViews();
        if (s.picStop == 1) {
            b.addView(Ui.caption(this, "Number of taps"));
            b.addView(new Ui.NumField(this, s.picStopCount, 1, 10000000, 1, null, v -> s.picStopCount = v));
        } else if (s.picStop == 2) {
            b.addView(Ui.caption(this, "No picture for"));
            b.addView(new Ui.NumField(this, s.picLostSecs, 1, 86400, 1, "s", v -> s.picLostSecs = v));
            b.addView(Ui.hint(this, "Stops when none of the pictures showed up for this long, like when a level is over."));
        } else {
            b.addView(Ui.hint(this, "Runs until you stop it: the ■ button on the floating panel, Volume Down, or Stop here."));
        }
    }

    private View picRow(final int i) {
        final Store.Pic p = s.pics.get(i);
        LinearLayout box = Ui.column(this);
        box.setBackground(Ui.shape(Ui.pal.chip, Ui.pal.line, 0));
        LinearLayout head = Ui.row(this);
        head.setMinimumHeight(Ui.dp(64));
        head.setPadding(Ui.dp(8), Ui.dp(6), Ui.dp(6), Ui.dp(6));
        ImageView img = new ImageView(this);
        img.setScaleType(ImageView.ScaleType.FIT_CENTER);
        img.setBackground(Ui.shape(Ui.alpha(Color.BLACK, 0.25f), Ui.pal.line, 8));
        int[] size = new int[2];
        Bitmap thumb = thumb(p, size);
        if (thumb != null) img.setImageBitmap(thumb);
        img.setAlpha(p.off ? 0.4f : 1f);
        head.addView(img, new LinearLayout.LayoutParams(Ui.dp(52), Ui.dp(52)));
        LinearLayout texts = Ui.column(this);
        texts.setPadding(Ui.dp(10), 0, 0, 0);
        texts.addView(Ui.text(this, (i + 1) + "  " + p.name, 15, p.off ? Ui.pal.faint : Ui.pal.text, true));
        texts.addView(Ui.text(this, (thumb == null ? "file missing" : size[0] + " × " + size[1] + " px") + (p.off ? " · off" : ""), 12, Ui.pal.faint, false));
        head.addView(texts, Ui.weight(1));
        TextView chev = Ui.text(this, openPic == i ? "▲" : "▼", 14, Ui.pal.muted, true);
        chev.setPadding(Ui.dp(8), 0, Ui.dp(8), 0);
        head.addView(chev);
        head.setBackground(Ui.pressable(new ColorDrawable(0), Ui.shape(Ui.pal.chipHover, 0, 0)));
        head.setOnClickListener(Ui.haptic(v -> { openPic = openPic == i ? -1 : i; keepScrollAndShow(); }));
        box.addView(head);
        if (openPic == i) {
            LinearLayout ed = Ui.column(this);
            ed.setPadding(Ui.dp(10), 0, Ui.dp(10), Ui.dp(10));
            ed.addView(Ui.switchRow(this, "On", "Off pictures are not looked for.", !p.off, v -> { p.off = !v; keepScrollAndShow(); }));
            ed.addView(Ui.buttonRow(this,
                    Ui.button(this, "Rename", v -> ask("Rename picture", p.name, t -> { p.name = t; keepScrollAndShow(); })),
                    Ui.button(this, "↑ Up", v -> { moveItem(s.pics, i, -1); openPic = Math.max(0, i - 1); keepScrollAndShow(); }),
                    Ui.button(this, "↓ Down", v -> { moveItem(s.pics, i, 1); openPic = Math.min(s.pics.size() - 1, i + 1); keepScrollAndShow(); })), Ui.gapTop(8));
            ed.addView(Ui.dangerButton(this, "Delete", v -> confirm("Delete \"" + p.name + "\"?", "The captured picture is deleted from this phone.", "Delete", () -> {
                s.removePic(p);
                Store.picFile(this, p).delete();
                openPic = -1;
                keepScrollAndShow();
            })), Ui.gapTop(8));
            box.addView(ed);
        }
        return box;
    }

    /** A small copy of a picture for its row, and its real size in size[0], size[1]. Null if the file is gone. */
    private Bitmap thumb(Store.Pic p, int[] size) {
        String path = Store.picFile(this, p).getPath();
        BitmapFactory.Options o = new BitmapFactory.Options();
        o.inJustDecodeBounds = true;
        BitmapFactory.decodeFile(path, o);
        if (o.outWidth <= 0) return null;
        size[0] = o.outWidth; size[1] = o.outHeight;
        int want = Ui.dp(52), sample = 1;
        while (Math.max(o.outWidth, o.outHeight) / (sample * 2) >= want) sample *= 2;
        o = new BitmapFactory.Options();
        o.inSampleSize = sample;
        return BitmapFactory.decodeFile(path, o);
    }

    private View themeTile(final int i) {
        Pal p = Pal.THEMES[i];
        boolean sel = i == s.theme;
        TextView t = Ui.text(this, p.name, 13, p.text, true);
        t.setGravity(Gravity.CENTER);
        t.setMinHeight(Ui.dp(64));
        android.graphics.drawable.GradientDrawable bg = new android.graphics.drawable.GradientDrawable(
                android.graphics.drawable.GradientDrawable.Orientation.TL_BR, new int[] { p.bg, Ui.mix(p.bg, p.accent(), 0.45f), Ui.mix(p.bg, p.accent2(), 0.35f) });
        bg.setCornerRadius(0);
        bg.setStroke(Ui.dp(sel ? 3 : 1), sel ? Ui.pal.accent() : Ui.pal.line);
        t.setBackground(bg);
        t.setOnClickListener(Ui.haptic(v -> {
            s.theme = i;
            s.save(this);
            Ui.init(this);
            if (ClickService.instance != null) ClickService.instance.refreshLook();
            saveScroll();
            build();
            showPage();
            refreshStart();
        }));
        return t;
    }

    // ---------- small dialogs (square buttons, rounded card) ----------

    interface TextCb { void on(String t); }

    private Dialog dialog(View content) {
        Dialog d = new Dialog(this);
        d.requestWindowFeature(Window.FEATURE_NO_TITLE);
        d.setContentView(content);
        if (d.getWindow() != null) {
            d.getWindow().setBackgroundDrawable(new ColorDrawable(0));
            d.getWindow().setLayout((int) (getResources().getDisplayMetrics().widthPixels * 0.9f), ViewGroup.LayoutParams.WRAP_CONTENT);
        }
        return d;
    }

    private void ask(String title, String initial, TextCb cb) { ask(title, initial, false, cb); }

    private void ask(String title, String initial, boolean mayBeEmpty, TextCb cb) {
        LinearLayout c = Ui.cardBox(this, title);
        c.setBackground(Ui.shape(Ui.solidCard(), Ui.pal.line, 18));
        final EditText e = new EditText(this);
        e.setText(initial);
        e.setSelectAllOnFocus(true);
        e.setSingleLine(true);
        e.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_CAP_SENTENCES);
        e.setTextColor(Ui.pal.text);
        e.setBackground(Ui.shape(Ui.pal.light ? 0x99FFFFFF : 0x22000000, Ui.pal.line, 0));
        e.setPadding(Ui.dp(12), 0, Ui.dp(12), 0);
        e.setMinHeight(Ui.dp(52));
        c.addView(e, Ui.gapTop(12));
        final Dialog d = dialog(c);
        c.addView(Ui.buttonRow(this, Ui.button(this, "Cancel", v -> d.dismiss()), Ui.accentButton(this, "OK", v -> {
            String t = e.getText().toString().trim();
            if (mayBeEmpty || !t.isEmpty()) cb.on(t);
            d.dismiss();
        })), Ui.gapTop(14));
        d.show();
        e.requestFocus();
    }

    private void confirm(String title, String msg, String ok, Runnable yes) {
        LinearLayout c = Ui.cardBox(this, title);
        c.setBackground(Ui.shape(Ui.solidCard(), Ui.pal.line, 18));
        c.addView(Ui.hint(this, msg));
        final Dialog d = dialog(c);
        c.addView(Ui.buttonRow(this, Ui.button(this, "Cancel", v -> d.dismiss()), Ui.dangerButton(this, ok, v -> { d.dismiss(); yes.run(); })), Ui.gapTop(14));
        d.show();
    }
}
