package com.mundobadipt.autoclicker;

import android.content.Context;
import android.content.SharedPreferences;

import java.io.File;

import org.json.JSONArray;
import org.json.JSONObject;

import java.util.ArrayList;
import java.util.List;

/** Everything the app remembers: settings, the Sequence spots and the macros. Saved as JSON in SharedPreferences. */
final class Store {
    // Start modes, like the Windows app's tabs.
    static final int MODE_CLICK = 0, MODE_SEQUENCE = 1, MODE_MACRO = 2, MODE_PICTURE = 3;

    // Click tab
    int mode = MODE_CLICK;
    int interval = 100;          // in the unit below
    int unit = 0;                // 0 ms, 1 s, 2 min
    int randomMs = 0;            // extra random wait, 0..randomMs
    int tapType = 0;             // 0 tap, 1 double tap, 2 hold
    int pressMs = 20;            // how long one tap presses
    int holdMs = 500;            // hold length for tapType 2
    int spread = 0;              // random offset in px around the spot
    int clickX = -1, clickY = -1;
    boolean useArea;             // tap all over an area instead of one spot
    int areaX, areaY, areaW, areaH;   // areaW 0: not picked yet
    int areaPath = Taps.RANDOM;  // the way through the area
    int areaGap = 120;           // px between two places (rows and zigzag)
    boolean breaks;              // rest now and then
    int breakAfter = 20, breakMs = 1000;
    int stopMode = 0;            // 0 never, 1 after N taps, 2 after N seconds
    int stopCount = 100, stopSecs = 60;

    // Sequence tab
    final List<Spot> spots = new ArrayList<>();
    int seqStop = 0;             // 0 forever, 1 after seqRounds rounds, 2 after seqSecs seconds
    int seqRounds = 10, seqSecs = 600;
    int seqGap = 0;              // ms between rounds
    int seqOrder = Taps.IN_ORDER;
    int seqSpeed = 1;            // place in SPEEDS
    boolean seqBeat;             // plays on the beat grid (see Beat): the waits and the order don't count
    int beatMs = 200, beatSteps = 16;
    String beatSong = "A";
    static final double[] SPEEDS = { 0.5, 1, 2, 4 };
    static final int SLIDE_MS = 300;   // a slide without a time of its own
    /** All sequences. The one at seqIndex is the one above: only its name counts in here. */
    final List<Seq> seqs = new ArrayList<>();
    int seqIndex = 0;

    // Macro tab
    final List<Macro> macros = new ArrayList<>();
    int macroIndex = 0;

    // Picture tab: taps a picture wherever it shows up on the screen (Android 11 and newer)
    final List<Pic> pics = new ArrayList<>();
    int picWait = 1000;          // ms after a tap before looking again
    int picScan = 600;           // ms between looks when nothing was found
    int picExact = 1;            // 0 loose, 1 normal, 2 exact (see Finder)
    int picStop = 0;             // 0 never, 1 after N taps, 2 when no picture was seen for N seconds
    int picStopCount = 100, picLostSecs = 30;

    // Settings
    int theme = 0;
    int startDelay = 3;          // seconds before a run starts from the app
    boolean volumeStop = true;
    boolean showSpots = true;
    boolean vibrate = true;
    boolean backToApp = true;    // come back to the app after picking spots
    int panelSize = 1;           // 0 small, 1 normal, 2 big
    int panelX = -1, panelY = -1;
    long totalTaps = 0;
    boolean seenIntro = false;
    boolean autoUpdate = true;   // check GitHub for a new version now and then
    long lastUpdateCheck = 0;
    boolean consent = false;     // Google Play version: agreed to how Accessibility is used
    String skipVersion = "";     // "Skip this version" on the update card

    static final class Spot {
        int x, y, wait = 100, times = 1;
        int every = 1;           // has its turn every this many rounds
        int press = 0;           // ms the finger is down (0: the press time of the Click tab)
        boolean off;
        String name = "";
        int waitMax = 0;         // a random wait between wait and this (0: always the same)
        int chance = 100;        // percent
        int when = Taps.IN_TURN;
        int clock = 10;          // Taps.ON_CLOCK: every this many seconds
        boolean together;        // pressed at the same moment as the spot before it
        boolean slide;           // slides on to x2, y2
        int x2, y2;
        int look = Taps.NO_PICTURE;
        Pic pic;                 // what it looks for (null: not picked, or deleted)
        int lookMs = 3000;       // how long it looks before it's left out
        String beat = "";        // its line on the beat grid
        int taps, misses;        // what it did in the last run (not saved)
        Spot() {}
        Spot(int x, int y) { this.x = x; this.y = y; }
        Spot copy() {
            Spot p = new Spot(x, y);
            p.wait = wait; p.times = times; p.every = every; p.press = press; p.off = off; p.name = name; p.waitMax = waitMax; p.chance = chance;
            p.when = when; p.clock = clock; p.together = together; p.slide = slide; p.x2 = x2; p.y2 = y2; p.look = look; p.pic = pic; p.lookMs = lookMs; p.beat = beat;
            return p;
        }
    }

    static final class Seq {
        String name = "Sequence";
        final List<Spot> spots = new ArrayList<>();
        int stop = 0, rounds = 10, secs = 600, gap = 0, order = Taps.IN_ORDER, speed = 1;
        boolean beat;
        int beatMs = 200, beatSteps = 16;
        String song = "A";
    }

    /** On the beat, does this spot have a line? Only spots that play in the rounds do, not the ones that go together with one that plays at another time. */
    boolean hasLine(int i) {
        boolean joins = false, other = false;   // like Taps.Sequence.arrange
        int n = 0;
        for (int j = 0; j <= i; j++) {
            Spot p = spots.get(j);
            if (!p.together || !joins || n >= Taps.PACK_MAX) { other = false; n = 0; }
            joins = true;
            boolean line = !other && p.when == Taps.IN_TURN;
            if (j == i) return line;
            if (p.off) continue;
            if (line) joins = false;
            else { other = true; n++; }
        }
        return false;
    }

    /** It's on the beat, but no spot that's on has a tap on the grid (and none has its own clock). */
    boolean beatEmpty() {
        if (!seqBeat) return false;
        for (int k = 0; k < spots.size(); k++) {
            Spot p = spots.get(k);
            if (p.off) continue;
            if (p.when == Taps.ON_CLOCK) return false;
            if (!hasLine(k) || p.look != Taps.NO_PICTURE) continue;
            for (char c : beatSong.toCharArray()) for (int i = 0; i < beatSteps; i++) if (Beat.length(p.beat, c - 'A', beatSteps, i) > 0) return false;
        }
        return true;
    }

    static final String BEAT_EMPTY = "Nothing on the beat grid yet. Tap some boxes in the Sequence tab first.";

    Seq seq() {
        if (seqs.isEmpty()) { Seq q = new Seq(); q.name = "Sequence 1"; seqs.add(q); }
        if (seqIndex < 0 || seqIndex >= seqs.size()) seqIndex = 0;
        return seqs.get(seqIndex);
    }

    /** Puts the open sequence back in the list. */
    private void putAway() {
        Seq q = seq();
        q.spots.clear(); q.spots.addAll(spots);
        q.stop = seqStop; q.rounds = seqRounds; q.secs = seqSecs; q.gap = seqGap; q.order = seqOrder; q.speed = seqSpeed;
        q.beat = seqBeat; q.beatMs = beatMs; q.beatSteps = beatSteps; q.song = beatSong;
    }

    private void open(int i) {
        seqIndex = i;
        Seq q = seq();
        spots.clear(); spots.addAll(q.spots);
        seqStop = q.stop; seqRounds = q.rounds; seqSecs = q.secs; seqGap = q.gap; seqOrder = q.order; seqSpeed = q.speed;
        seqBeat = q.beat; beatMs = q.beatMs; beatSteps = q.beatSteps; beatSong = q.song;
    }

    void openSeq(int i) { putAway(); open(i); }

    /** Adds a sequence and opens it. */
    void addSeq(Seq q) { putAway(); seqs.add(q); open(seqs.size() - 1); }

    void removeSeq() {
        seq();
        seqs.remove(seqIndex);
        open(Math.max(0, seqIndex - 1));
    }

    Seq copySeq() {
        putAway();
        Seq a = seq(), b = new Seq();
        b.name = freeSeqName(a.name + " copy");
        for (Spot p : a.spots) b.spots.add(p.copy());
        b.stop = a.stop; b.rounds = a.rounds; b.secs = a.secs; b.gap = a.gap; b.order = a.order; b.speed = a.speed;
        b.beat = a.beat; b.beatMs = a.beatMs; b.beatSteps = a.beatSteps; b.song = a.song;
        return b;
    }

    String freeSeqName(String want) {
        String n = want;
        for (int i = 2; ; i++) {
            boolean taken = false;
            for (Seq q : seqs) taken |= q.name.equals(n);
            if (!taken) return n;
            n = want + " " + i;
        }
    }

    /** A captured picture. The image is a PNG in files/pictures; capW and capH are the screenshot size it came from. */
    static final class Pic {
        String name = "Picture", file = "";
        int capW, capH;
        boolean off;
    }

    static File picDir(Context c) {
        File d = new File(c.getFilesDir(), "pictures");
        if (!d.isDirectory()) d.mkdirs();
        return d;
    }

    static File picFile(Context c, Pic p) { return new File(picDir(c), p.file); }

    // Step kinds. New kinds go at the end (saved by number).
    static final int TAP = 0, DOUBLE = 1, HOLD = 2, SWIPE = 3, WAIT = 4, BACK = 5, HOME = 6, RECENTS = 7, NOTIFS = 8;
    static final String[] KIND_NAMES = { "Tap", "Double tap", "Hold", "Swipe", "Wait", "Back", "Home", "Recent apps", "Notifications" };

    static final class Step {
        int kind, x, y, x2, y2, ms, times = 1;
        boolean off;
        Step() {}
        Step(int kind) { this.kind = kind; ms = defaultMs(kind); }

        static int defaultMs(int kind) {
            switch (kind) {
                case HOLD: return 600;
                case SWIPE: return 300;
                case WAIT: return 500;
                case BACK: case HOME: case RECENTS: case NOTIFS: return 0;
                default: return 30;
            }
        }
        boolean hasSpot() { return kind == TAP || kind == DOUBLE || kind == HOLD || kind == SWIPE; }
        Step copy() {
            Step s = new Step(); s.kind = kind; s.x = x; s.y = y; s.x2 = x2; s.y2 = y2; s.ms = ms; s.times = times; s.off = off; return s;
        }
    }

    // What a reaction does when its picture shows up.
    static final int WHEN_TAP = 0, WHEN_PLAY = 1, WHEN_STOP = 2;

    /** A reaction: when this picture shows up while the macro runs, do something, then go on. */
    static final class When {
        Pic pic;                 // null when the picture was deleted
        int act = WHEN_TAP;
        Macro play;              // WHEN_PLAY: the macro to play once (null: not picked, or deleted)
        boolean restart;         // afterwards: start the macro over instead of carrying on
        int rest = 1000;         // ms to wait before the macro goes on
        boolean off;
        When copy() {
            When w = new When(); w.pic = pic; w.act = act; w.play = play; w.restart = restart; w.rest = rest; w.off = off; return w;
        }
    }

    static final class Macro {
        String name = "Macro";
        final List<Step> steps = new ArrayList<>();
        final List<When> whens = new ArrayList<>();
        int watch = 1000;        // ms between looks for the reactions' pictures
        int repeat = 1;          // 0 forever
        int gap = 0;             // ms between repeats
        int fromW, fromH;        // screen size it was made on, when read from text (not saved)
        Macro copy() {
            Macro m = new Macro(); m.name = name; m.repeat = repeat; m.gap = gap;
            for (Step s : steps) m.steps.add(s.copy());
            for (When w : whens) m.whens.add(w.copy());
            m.watch = watch;
            return m;
        }
    }

    /** Deletes a macro, and forgets it in the reactions that played it. */
    void removeMacro(Macro m) {
        macros.remove(m);
        for (Macro o : macros) for (When w : o.whens) if (w.play == m) w.play = null;
    }

    /** Takes a picture off the list, and forgets it in the reactions and spots that used it. */
    void removePic(Pic p) {
        pics.remove(p);
        for (Spot sp : spots) if (sp.pic == p) sp.pic = null;
        for (Seq q : seqs) for (Spot sp : q.spots) if (sp.pic == p) sp.pic = null;
        for (Macro o : macros) for (When w : o.whens) if (w.pic == p) w.pic = null;
    }

    boolean hasArea() { return useArea && areaW > 0 && areaH > 0; }

    /** The real ms from tap to tap in Click mode. A tap can't start before the one before it ended. */
    int periodMs() {
        return Taps.period(intervalMs(), tapType == 2 ? holdMs : tapType == 1 ? pressMs * 2 + Engine.DOUBLE_GAP_MS : pressMs);
    }

    int intervalMs() {
        long ms = unit == 2 ? interval * 60000L : unit == 1 ? interval * 1000L : interval;
        return (int) Math.max(Engine.MIN_GAP_MS, Math.min(ms, 24L * 3600 * 1000));
    }

    Macro macro() {
        if (macros.isEmpty()) { Macro m = new Macro(); m.name = "Macro 1"; macros.add(m); }
        if (macroIndex < 0 || macroIndex >= macros.size()) macroIndex = 0;
        return macros.get(macroIndex);
    }

    // ---- saving ----

    private static Store cached;

    static synchronized Store get(Context c) {
        if (cached == null) cached = load(c.getApplicationContext());
        return cached;
    }

    private static SharedPreferences prefs(Context c) { return c.getSharedPreferences("autoclicker", Context.MODE_PRIVATE); }

    private static Store load(Context c) {
        Store s = new Store();
        String json = prefs(c).getString("data", null);
        if (json != null) {
            try { s.read(new JSONObject(json)); } catch (Exception e) {
                s = new Store();
                prefs(c).edit().putString("data_unreadable", json).apply();   // nothing is lost for good: the next save writes over the other one
            }
        }
        s.macro();
        s.seq();
        return s;
    }

    private String saved;        // what is on disk, so nothing is written when nothing changed

    synchronized void save(Context c) {
        try {
            String json = write().toString();
            if (json.equals(saved)) return;
            prefs(c).edit().putString("data", json).apply();
            saved = json;
        } catch (Exception ignored) { }
    }

    private void read(JSONObject o) throws Exception {
        mode = o.optInt("mode", mode); interval = o.optInt("interval", interval); unit = o.optInt("unit", unit);
        randomMs = o.optInt("randomMs", randomMs); tapType = o.optInt("tapType", tapType); pressMs = o.optInt("pressMs", pressMs);
        holdMs = o.optInt("holdMs", holdMs); spread = o.optInt("spread", spread);
        clickX = o.optInt("clickX", clickX); clickY = o.optInt("clickY", clickY);
        stopMode = o.optInt("stopMode", stopMode); stopCount = o.optInt("stopCount", stopCount); stopSecs = o.optInt("stopSecs", stopSecs);
        useArea = o.optBoolean("useArea"); areaX = o.optInt("areaX"); areaY = o.optInt("areaY"); areaW = o.optInt("areaW"); areaH = o.optInt("areaH");
        areaPath = Math.max(Taps.RANDOM, Math.min(Taps.ZIGZAG, o.optInt("areaPath"))); areaGap = Math.max(1, o.optInt("areaGap", areaGap));
        breaks = o.optBoolean("breaks"); breakAfter = Math.max(1, o.optInt("breakAfter", breakAfter)); breakMs = Math.max(0, o.optInt("breakMs", breakMs));
        macroIndex = o.optInt("macroIndex", 0);
        theme = o.optInt("theme", 0); startDelay = o.optInt("startDelay", startDelay);
        volumeStop = o.optBoolean("volumeStop", volumeStop); showSpots = o.optBoolean("showSpots", showSpots);
        vibrate = o.optBoolean("vibrate", vibrate); backToApp = o.optBoolean("backToApp", backToApp);
        panelSize = o.optInt("panelSize", panelSize); panelX = o.optInt("panelX", -1); panelY = o.optInt("panelY", -1);
        totalTaps = o.optLong("totalTaps", 0); seenIntro = o.optBoolean("seenIntro", false);
        consent = o.optBoolean("consent", false);
        autoUpdate = o.optBoolean("autoUpdate", true); lastUpdateCheck = o.optLong("lastUpdateCheck", 0); skipVersion = o.optString("skipVersion", "");
        picWait = o.optInt("picWait", picWait); picScan = o.optInt("picScan", picScan); picExact = o.optInt("picExact", picExact);
        picStop = o.optInt("picStop", picStop); picStopCount = o.optInt("picStopCount", picStopCount); picLostSecs = o.optInt("picLostSecs", picLostSecs);
        if (mode < MODE_CLICK || mode > MODE_PICTURE) mode = MODE_CLICK;
        JSONArray pa = o.optJSONArray("pics");
        if (pa != null) for (int i = 0; i < pa.length(); i++) {
            JSONObject po = pa.getJSONObject(i);
            Pic p = new Pic();
            p.name = po.optString("name", "Picture " + (i + 1)); p.file = po.optString("file", "");
            p.capW = po.optInt("capW"); p.capH = po.optInt("capH"); p.off = po.optBoolean("off");
            if (!p.file.isEmpty()) pics.add(p);
        }
        // The open sequence is at the top level (that's all older versions had), the others are in "seqs".
        JSONArray qa = o.optJSONArray("seqs");
        if (qa != null) for (int i = 0; i < qa.length(); i++) {
            JSONObject qo = qa.getJSONObject(i);
            Seq q = readSeq(qo);
            q.name = qo.optString("name", "Sequence " + (i + 1));
            seqs.add(q);
        }
        seqIndex = o.optInt("seqIndex", 0);
        Seq open = readSeq(o);
        open.name = seq().name;
        seqs.set(seqIndex, open);
        open(seqIndex);
        JSONArray m = o.optJSONArray("macros");
        if (m != null) for (int i = 0; i < m.length(); i++) {
            JSONObject mo = m.getJSONObject(i);
            Macro mac = new Macro();
            mac.name = mo.optString("name", "Macro " + (i + 1)); mac.repeat = mo.optInt("repeat", 1); mac.gap = mo.optInt("gap", 0);
            JSONArray st = mo.optJSONArray("steps");
            if (st != null) for (int j = 0; j < st.length(); j++) {
                JSONObject so = st.getJSONObject(j);
                int kind = so.optInt("k");
                if (kind < 0 || kind >= KIND_NAMES.length) continue;   // a step kind from a newer version
                Step s = new Step(); s.kind = kind;
                s.x = so.optInt("x"); s.y = so.optInt("y"); s.x2 = so.optInt("x2"); s.y2 = so.optInt("y2");
                s.ms = so.optInt("ms"); s.times = so.optInt("t", 1); s.off = so.optBoolean("off");
                mac.steps.add(s);
            }
            mac.watch = mo.optInt("watch", mac.watch);
            macros.add(mac);
        }
        // Reactions point at pictures and other macros, so they're read once all of those are there.
        if (m != null) for (int i = 0; i < m.length(); i++) {
            JSONArray wa = m.getJSONObject(i).optJSONArray("whens");
            if (wa != null) for (int j = 0; j < wa.length(); j++) {
                JSONObject wo = wa.getJSONObject(j);
                When w = new When();
                w.act = wo.optInt("act");
                if (w.act < WHEN_TAP || w.act > WHEN_STOP) continue;   // from a newer version
                String file = wo.optString("pic", "");
                for (Pic p : pics) if (p.file.equals(file)) w.pic = p;
                int play = wo.optInt("play", -1);
                if (play >= 0 && play < macros.size()) w.play = macros.get(play);
                w.restart = wo.optBoolean("restart"); w.rest = wo.optInt("rest", w.rest); w.off = wo.optBoolean("off");
                macros.get(i).whens.add(w);
            }
        }
    }

    private Seq readSeq(JSONObject o) throws Exception {
        Seq q = new Seq();
        int rounds = o.optInt("seqRounds", 0);   // 0 was "forever" once
        q.stop = Math.max(0, Math.min(2, o.optInt("seqStop", rounds > 0 ? 1 : 0)));
        if (rounds > 0) q.rounds = rounds;
        q.secs = Math.max(1, o.optInt("seqSecs", q.secs));
        q.gap = Math.max(0, o.optInt("seqGap"));
        q.order = Math.max(Taps.IN_ORDER, Math.min(Taps.ONE_OF_THEM, o.optInt("seqOrder")));
        q.speed = Math.max(0, Math.min(SPEEDS.length - 1, o.optInt("seqSpeed", q.speed)));
        q.beat = o.optBoolean("seqBeat"); q.beatMs = Beat.fit(o.optInt("beatMs", q.beatMs)); q.beatSteps = o.optInt("beatSteps", 16) == 8 ? 8 : 16; q.song = Beat.tidySong(o.optString("beatSong", "A"));
        JSONArray a = o.optJSONArray("spots");
        if (a != null) for (int i = 0; i < a.length(); i++) {
            JSONObject p = a.getJSONObject(i);
            Spot sp = new Spot(p.optInt("x"), p.optInt("y"));
            sp.wait = Math.max(0, p.optInt("wait", 100)); sp.times = Math.max(1, p.optInt("times", 1)); sp.off = p.optBoolean("off");
            sp.every = Math.max(1, p.optInt("every", 1)); sp.press = Math.max(0, p.optInt("press"));
            sp.name = p.optString("name", ""); sp.waitMax = Math.max(0, p.optInt("waitMax")); sp.chance = Math.max(1, Math.min(100, p.optInt("chance", 100)));
            sp.when = Math.max(Taps.IN_TURN, Math.min(Taps.ON_CLOCK, p.optInt("when"))); sp.clock = Math.max(1, p.optInt("clock", sp.clock));
            sp.together = p.optBoolean("together"); sp.slide = p.optBoolean("slide"); sp.x2 = p.optInt("x2"); sp.y2 = p.optInt("y2");
            sp.look = Math.max(Taps.NO_PICTURE, Math.min(Taps.IF_NOT_SEEN, p.optInt("look"))); sp.lookMs = Math.max(0, p.optInt("lookMs", sp.lookMs));
            String file = p.optString("pic", "");
            for (Pic pic : pics) if (pic.file.equals(file)) sp.pic = pic;
            sp.beat = Beat.tidy(p.optString("beat", ""));
            q.spots.add(sp);
        }
        return q;
    }

    private static void writeSeq(JSONObject o, Seq q) throws Exception {
        o.put("seqStop", q.stop).put("seqRounds", q.rounds).put("seqSecs", q.secs).put("seqGap", q.gap).put("seqOrder", q.order).put("seqSpeed", q.speed);
        o.put("seqBeat", q.beat).put("beatMs", q.beatMs).put("beatSteps", q.beatSteps).put("beatSong", q.song);
        JSONArray a = new JSONArray();
        for (Spot sp : q.spots) {
            JSONObject p = new JSONObject().put("x", sp.x).put("y", sp.y).put("wait", sp.wait).put("times", sp.times).put("off", sp.off)
                    .put("every", sp.every).put("press", sp.press);
            // only what's used, so what's saved stays small
            if (!sp.name.isEmpty()) p.put("name", sp.name);
            if (sp.waitMax > 0) p.put("waitMax", sp.waitMax);
            if (sp.chance < 100) p.put("chance", sp.chance);
            if (sp.when != Taps.IN_TURN) p.put("when", sp.when);
            if (sp.clock != 10) p.put("clock", sp.clock);
            if (sp.together) p.put("together", true);
            if (sp.slide) p.put("slide", true).put("x2", sp.x2).put("y2", sp.y2);
            if (sp.look != Taps.NO_PICTURE) p.put("look", sp.look);
            if (sp.pic != null) p.put("pic", sp.pic.file);
            if (sp.lookMs != 3000) p.put("lookMs", sp.lookMs);
            if (!sp.beat.isEmpty()) p.put("beat", sp.beat);
            a.put(p);
        }
        o.put("spots", a);
    }

    private JSONObject write() throws Exception {
        putAway();
        JSONObject o = new JSONObject();
        o.put("mode", mode).put("interval", interval).put("unit", unit).put("randomMs", randomMs).put("tapType", tapType)
         .put("pressMs", pressMs).put("holdMs", holdMs).put("spread", spread).put("clickX", clickX).put("clickY", clickY)
         .put("stopMode", stopMode).put("stopCount", stopCount).put("stopSecs", stopSecs)
         .put("useArea", useArea).put("areaX", areaX).put("areaY", areaY).put("areaW", areaW).put("areaH", areaH)
         .put("areaPath", areaPath).put("areaGap", areaGap).put("breaks", breaks).put("breakAfter", breakAfter).put("breakMs", breakMs)
         .put("macroIndex", macroIndex).put("seqIndex", seqIndex)
         .put("theme", theme).put("startDelay", startDelay).put("volumeStop", volumeStop).put("showSpots", showSpots)
         .put("vibrate", vibrate).put("backToApp", backToApp).put("panelSize", panelSize).put("panelX", panelX).put("panelY", panelY)
         .put("totalTaps", totalTaps).put("seenIntro", seenIntro)
         .put("autoUpdate", autoUpdate).put("consent", consent).put("lastUpdateCheck", lastUpdateCheck).put("skipVersion", skipVersion)
         .put("picWait", picWait).put("picScan", picScan).put("picExact", picExact).put("picStop", picStop)
         .put("picStopCount", picStopCount).put("picLostSecs", picLostSecs);
        JSONArray pa = new JSONArray();
        for (Pic p : pics) pa.put(new JSONObject().put("name", p.name).put("file", p.file).put("capW", p.capW).put("capH", p.capH).put("off", p.off));
        o.put("pics", pa);
        writeSeq(o, seq());
        JSONArray qa = new JSONArray();
        for (Seq q : seqs) {
            JSONObject qo = new JSONObject().put("name", q.name);
            if (q != seq()) writeSeq(qo, q);
            qa.put(qo);
        }
        o.put("seqs", qa);
        JSONArray m = new JSONArray();
        for (Macro mac : macros) {
            JSONArray st = new JSONArray();
            for (Step s : mac.steps)
                st.put(new JSONObject().put("k", s.kind).put("x", s.x).put("y", s.y).put("x2", s.x2).put("y2", s.y2)
                        .put("ms", s.ms).put("t", s.times).put("off", s.off));
            JSONArray wa = new JSONArray();
            for (When w : mac.whens)
                wa.put(new JSONObject().put("pic", w.pic == null ? "" : w.pic.file).put("act", w.act).put("play", macros.indexOf(w.play))
                        .put("restart", w.restart).put("rest", w.rest).put("off", w.off));
            m.put(new JSONObject().put("name", mac.name).put("repeat", mac.repeat).put("gap", mac.gap).put("steps", st)
                    .put("whens", wa).put("watch", mac.watch));
        }
        o.put("macros", m);
        return o;
    }

    // ---- macro text (copy / paste a macro as plain text) ----

    static final String[] KIND_WORDS = { "tap", "double", "hold", "swipe", "wait", "back", "home", "recents", "notifications" };

    static String toText(Macro m) { return toText(m, 0, 0); }

    /** The macro as text. With a screen size, adds a "# screen: WxH" line so it can be fitted to other screens. */
    static String toText(Macro m, int screenW, int screenH) {
        StringBuilder b = new StringBuilder();
        b.append("# Autoclicker macro: ").append(m.name).append('\n');
        if (screenW > 0 && screenH > 0) b.append("# screen: ").append(screenW).append('x').append(screenH).append('\n');
        b.append("repeat ").append(m.repeat).append(' ').append(m.gap).append('\n');
        for (Step s : m.steps) {
            b.append(s.off ? "-" : "").append(KIND_WORDS[s.kind]);
            switch (s.kind) {
                case TAP: case DOUBLE: case HOLD: b.append(' ').append(s.x).append(' ').append(s.y).append(' ').append(s.ms); break;
                case SWIPE: b.append(' ').append(s.x).append(' ').append(s.y).append(' ').append(s.x2).append(' ').append(s.y2).append(' ').append(s.ms); break;
                case WAIT: b.append(' ').append(s.ms); break;
                default: break;
            }
            if (s.times > 1) b.append(" x").append(s.times);
            b.append('\n');
        }
        return b.toString();
    }

    /**
     * Moves the macro's spots to fit this screen when it was made on another screen size (same place relative
     * to the screen). Returns true if anything moved.
     */
    static boolean fit(Macro m, int w, int h) {
        if (m.fromW <= 0 || m.fromH <= 0 || w <= 0 || h <= 0 || (m.fromW == w && m.fromH == h)) return false;
        double kx = w / (double) m.fromW, ky = h / (double) m.fromH;
        for (Step s : m.steps) {
            if (!s.hasSpot()) continue;
            s.x = (int) Math.round(s.x * kx); s.y = (int) Math.round(s.y * ky);
            s.x2 = (int) Math.round(s.x2 * kx); s.y2 = (int) Math.round(s.y2 * ky);
        }
        m.fromW = w; m.fromH = h;
        return true;
    }

    /** Reads macro text. Returns null if no step could be read. */
    static Macro fromText(String text) {
        if (text == null) return null;
        Macro m = new Macro();
        for (String raw : text.split("\\r?\\n")) {
            String line = raw.trim();
            if (line.startsWith("# Autoclicker macro:")) { m.name = line.substring(20).trim(); continue; }
            if (line.startsWith("# screen:")) {
                String[] wh = line.substring(9).trim().split("x");
                try { m.fromW = Integer.parseInt(wh[0].trim()); m.fromH = Integer.parseInt(wh[1].trim()); } catch (Exception ignored) { m.fromW = m.fromH = 0; }
                continue;
            }
            if (line.isEmpty() || line.startsWith("#")) continue;
            String[] w = line.split("\\s+");
            try {
                if (w[0].equals("repeat")) { m.repeat = Integer.parseInt(w[1]); if (w.length > 2) m.gap = Integer.parseInt(w[2]); continue; }
                boolean off = w[0].startsWith("-");
                String word = off ? w[0].substring(1) : w[0];
                int kind = -1;
                for (int i = 0; i < KIND_WORDS.length; i++) if (KIND_WORDS[i].equalsIgnoreCase(word)) kind = i;
                if (kind < 0) continue;
                Step s = new Step(kind); s.off = off;
                List<Integer> n = new ArrayList<>();
                for (int i = 1; i < w.length; i++) {
                    if (w[i].startsWith("x")) s.times = Math.max(1, Integer.parseInt(w[i].substring(1)));
                    else n.add(Integer.parseInt(w[i]));
                }
                if (kind == SWIPE && n.size() >= 4) { s.x = n.get(0); s.y = n.get(1); s.x2 = n.get(2); s.y2 = n.get(3); if (n.size() > 4) s.ms = n.get(4); }
                else if (s.hasSpot() && n.size() >= 2) { s.x = n.get(0); s.y = n.get(1); if (n.size() > 2) s.ms = n.get(2); }
                else if (kind == WAIT && n.size() >= 1) s.ms = n.get(0);
                else if (s.hasSpot() || kind == WAIT) continue;
                m.steps.add(s);
            } catch (Exception ignored) { }
        }
        return m.steps.isEmpty() ? null : m;
    }
}
