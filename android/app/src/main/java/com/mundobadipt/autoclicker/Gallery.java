package com.mundobadipt.autoclicker;

import android.net.Uri;
import android.os.Handler;
import android.os.Looper;

import org.json.JSONArray;
import org.json.JSONObject;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;

/**
 * The Android side of the Gallery: macros other people shared from their phones. They live in the repo's
 * docs/macros/android.json (separate from the Windows list), with votes in votes.json. Shared from the app
 * through a "Share an Android macro" GitHub issue that the gallery workflow turns into an entry.
 */
final class Gallery {
    static final String BASE = "https://raw.githubusercontent.com/MundoBadiPT/Autoclicker/main/docs/macros/";
    static final String REPO = "https://github.com/MundoBadiPT/Autoclicker";
    static final String PAGE = "https://mundobadipt.github.io/Autoclicker/macros.html";

    static final class Entry {
        String name, game, author, about, file, added;
        int version = 1, issue, up, down, screenW, screenH;
        boolean verified;
        String issueUrl() { return issue > 0 ? REPO + "/issues/" + issue : PAGE; }
        String votesText() {
            String t = verified ? "✓ Verified" : "";
            if (up + down > 0) t += (t.isEmpty() ? "" : " · ") + "▲ " + up + "  ▼ " + down;
            return t;
        }
    }

    interface Loaded { void on(List<Entry> entries, String error); }
    interface Got { void on(Store.Macro macro, String error); }

    private static final Handler main = new Handler(Looper.getMainLooper());

    /** Loads the list, best first (Verified, then most votes, then newest). Calls back on the main thread. */
    static void load(Loaded cb) {
        new Thread(() -> {
            List<Entry> out = new ArrayList<>();
            String err = null;
            try {
                JSONArray a = new JSONArray(new String(Updater.get(BASE + "android.json", 2_000_000), "UTF-8"));
                JSONObject votes = new JSONObject();
                try { votes = new JSONObject(new String(Updater.get(BASE + "votes.json", 2_000_000), "UTF-8")); } catch (Exception ignored) { }
                for (int i = 0; i < a.length(); i++) {
                    JSONObject o = a.getJSONObject(i);
                    Entry e = new Entry();
                    e.name = o.optString("name", "Macro"); e.game = o.optString("game", "Any game");
                    e.author = o.optString("author", ""); e.about = o.optString("about", "");
                    e.file = o.optString("file", ""); e.added = o.optString("added", "");
                    e.version = o.optInt("version", 1); e.issue = o.optInt("issue", 0);
                    String[] wh = o.optString("screen", "").split("x");
                    if (wh.length == 2) { try { e.screenW = Integer.parseInt(wh[0]); e.screenH = Integer.parseInt(wh[1]); } catch (Exception ignored) { } }
                    if (!e.file.matches("[\\w.-]+\\.acmacro")) continue;
                    JSONObject v = votes.optJSONObject(e.file.substring(0, e.file.length() - 8));
                    if (v != null) { e.up = v.optInt("up"); e.down = v.optInt("down"); e.verified = v.optBoolean("verified"); }
                    out.add(e);
                }
                Collections.sort(out, (x, y) -> {
                    if (x.verified != y.verified) return x.verified ? -1 : 1;
                    int sx = x.up - x.down, sy = y.up - y.down;
                    if (sx != sy) return sy - sx;
                    return y.added.compareTo(x.added);
                });
            } catch (Exception ex) {
                err = "Couldn't load the Gallery. Check your internet and try again.";
            }
            final String error = err;
            main.post(() -> cb.on(out, error));
        }, "autoclicker-gallery").start();
    }

    /** Downloads one macro and fits it to this screen. */
    static void get(Entry e, int screenW, int screenH, Got cb) {
        new Thread(() -> {
            Store.Macro m = null;
            String err = null;
            try {
                m = Store.fromText(new String(Updater.get(BASE + e.file, 1_000_000), "UTF-8"));
                if (m == null) err = "That macro has no steps this version can read. Update Autoclicker and try again.";
                else {
                    m.name = e.name;
                    if (m.fromW <= 0 && e.screenW > 0) { m.fromW = e.screenW; m.fromH = e.screenH; }
                    Store.fit(m, screenW, screenH);
                }
            } catch (Exception ex) {
                err = "Couldn't download it. Check your internet and try again.";
            }
            final Store.Macro mm = m;
            final String error = err;
            main.post(() -> cb.on(mm, error));
        }, "autoclicker-gallery-get").start();
    }

    /** The GitHub form to share a macro, filled in. Long macros are left for the person to paste. */
    static String shareUrl(Store.Macro m, String text, int screenW, int screenH) {
        String base = REPO + "/issues/new?template=share-android-macro.yml"
                + "&title=" + Uri.encode("Android macro: " + m.name)
                + "&name=" + Uri.encode(m.name)
                + "&screen=" + Uri.encode(screenW + "x" + screenH);
        String withMacro = base + "&macro=" + Uri.encode(text);
        return withMacro.length() <= 7500 ? withMacro : base;
    }
}
