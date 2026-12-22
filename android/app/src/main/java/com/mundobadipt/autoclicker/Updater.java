package com.mundobadipt.autoclicker;

import android.app.PendingIntent;
import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;
import android.content.pm.PackageInstaller;
import android.net.Uri;
import android.os.Build;
import android.os.Handler;
import android.os.Looper;
import android.provider.Settings;
import android.widget.Toast;

import org.json.JSONArray;
import org.json.JSONObject;

import java.io.ByteArrayOutputStream;
import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.HttpURLConnection;
import java.net.URL;

/**
 * Updates the app from GitHub, like the Windows app does: looks at the repo's releases for the newest "android-vX.Y.Z"
 * release, downloads its APK and hands it to Android's installer (which asks the user to confirm).
 * Every release is signed with the same key, so it installs over the old version and keeps spots, macros and pictures.
 * The only internet use of the app.
 */
final class Updater {
    static final String RELEASES = "https://api.github.com/repos/MundoBadiPT/Autoclicker/releases?per_page=100";
    static final String APK_NAME = "Autoclicker-Android.apk";
    /** How often the app checks on its own. */
    static final long CHECK_EVERY_MS = 12L * 3600 * 1000;

    static final class Info {
        String version, notes, apkUrl, pageUrl;
        long size;
    }

    interface Checked { void on(Info newer, String error); }
    interface Progress { void on(int percent); }
    interface Done { void on(File apk, String error); }

    private static Handler main;

    private static void post(Runnable r) {
        synchronized (Updater.class) { if (main == null) main = new Handler(Looper.getMainLooper()); }
        main.post(r);
    }
    private static volatile boolean busy;

    static boolean busy() { return busy; }

    /** Finds the newest Android release. Calls back on the main thread with it if it is newer than this app, else null. */
    static void check(Context c, String current, Checked cb) {
        new Thread(() -> {
            Info best = null;
            String err = null;
            try {
                JSONArray a = new JSONArray(new String(get(RELEASES, 2_000_000), "UTF-8"));
                for (int i = 0; i < a.length(); i++) {
                    JSONObject r = a.getJSONObject(i);
                    String tag = r.optString("tag_name");
                    if (!tag.startsWith("android-v") || r.optBoolean("draft") || r.optBoolean("prerelease")) continue;
                    String ver = tag.substring(9);
                    JSONArray assets = r.optJSONArray("assets");
                    if (assets == null) continue;
                    for (int j = 0; j < assets.length(); j++) {
                        JSONObject as = assets.getJSONObject(j);
                        if (!APK_NAME.equals(as.optString("name"))) continue;
                        if (best == null || compare(ver, best.version) > 0) {
                            best = new Info();
                            best.version = ver;
                            best.notes = shortNotes(r.optString("body"));
                            best.apkUrl = as.optString("browser_download_url");
                            best.size = as.optLong("size");
                            best.pageUrl = r.optString("html_url");
                        }
                    }
                }
            } catch (Exception e) {
                err = "Couldn't reach GitHub. Check your internet and try again.";
            }
            final Info newer = best != null && compare(best.version, current) > 0 ? best : null;
            final String error = err;
            post(() -> cb.on(newer, error));
        }, "autoclicker-update-check").start();
    }

    /** Downloads the APK to the app's cache. Progress and the result come back on the main thread. */
    static void download(Context c, Info info, Progress progress, Done done) {
        if (busy) return;
        busy = true;
        final Context app = c.getApplicationContext();
        new Thread(() -> {
            File f = new File(app.getCacheDir(), "update.apk");
            String err = null;
            HttpURLConnection con = null;
            try {
                con = open(info.apkUrl);
                long total = con.getContentLengthLong() > 0 ? con.getContentLengthLong() : info.size;
                try (InputStream in = con.getInputStream(); OutputStream out = new FileOutputStream(f)) {
                    byte[] buf = new byte[64 * 1024];
                    long got = 0;
                    int last = -1, n;
                    while ((n = in.read(buf)) > 0) {
                        out.write(buf, 0, n);
                        got += n;
                        if (total > 0) {
                            int p = (int) (got * 100 / total);
                            if (p != last) { last = p; final int pp = p; post(() -> progress.on(pp)); }
                        }
                    }
                    if (info.size > 0 && got != info.size) err = "The download was cut off. Try again.";
                }
            } catch (Exception e) {
                err = "Couldn't download the update. Check your internet and try again.";
            } finally {
                if (con != null) con.disconnect();
            }
            if (err != null) f.delete();
            final String error = err;
            post(() -> { busy = false; done.on(error == null ? f : null, error); });
        }, "autoclicker-update-download").start();
    }

    /** Android 8 and newer ask once to allow installing apps from Autoclicker. Returns false (and opens that page) if not allowed yet. */
    static boolean canInstall(Context c) {
        if (Build.VERSION.SDK_INT < 26 || c.getPackageManager().canRequestPackageInstalls()) return true;
        try {
            c.startActivity(new Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES, Uri.parse("package:" + c.getPackageName()))
                    .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK));
        } catch (Exception ignored) { }
        Toast.makeText(c, "Allow \"Install unknown apps\" for Autoclicker, then come back and tap Update again.", Toast.LENGTH_LONG).show();
        return false;
    }

    /** Hands the APK to Android's installer. Android shows its own "Update this app?" screen. */
    static String install(Context c, File apk) {
        PackageInstaller pi = c.getPackageManager().getPackageInstaller();
        PackageInstaller.SessionParams p = new PackageInstaller.SessionParams(PackageInstaller.SessionParams.MODE_FULL_INSTALL);
        p.setAppPackageName(c.getPackageName());
        if (Build.VERSION.SDK_INT >= 31) p.setRequireUserAction(PackageInstaller.SessionParams.USER_ACTION_REQUIRED);
        int id = -1;
        try {
            id = pi.createSession(p);
            try (PackageInstaller.Session s = pi.openSession(id)) {
                try (InputStream in = new FileInputStream(apk); OutputStream out = s.openWrite("app.apk", 0, apk.length())) {
                    byte[] buf = new byte[64 * 1024];
                    int n;
                    while ((n = in.read(buf)) > 0) out.write(buf, 0, n);
                    s.fsync(out);
                }
                Intent done = new Intent(c, Result.class).setPackage(c.getPackageName());
                int flags = PendingIntent.FLAG_UPDATE_CURRENT | (Build.VERSION.SDK_INT >= 31 ? PendingIntent.FLAG_MUTABLE : 0);
                PendingIntent pend = PendingIntent.getBroadcast(c, id, done, flags);
                s.commit(pend.getIntentSender());
            }
            return null;
        } catch (Exception e) {
            if (id >= 0) try { pi.abandonSession(id); } catch (Exception ignored) { }   // else the copied APK stays on the phone
            return "Android couldn't start the install. Download the APK from the website instead.";
        }
    }

    /** Android's installer reports here: show its confirm screen, or say what went wrong. */
    public static final class Result extends BroadcastReceiver {
        @Override public void onReceive(Context c, Intent i) {
            int status = i.getIntExtra(PackageInstaller.EXTRA_STATUS, PackageInstaller.STATUS_FAILURE);
            if (status == PackageInstaller.STATUS_PENDING_USER_ACTION) {
                Intent confirm = i.getParcelableExtra(Intent.EXTRA_INTENT);
                if (confirm != null) {
                    confirm.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
                    try { c.startActivity(confirm); } catch (Exception ignored) { }
                }
            } else if (status != PackageInstaller.STATUS_SUCCESS) {
                String msg = status == PackageInstaller.STATUS_FAILURE_ABORTED ? "Update cancelled."
                        : status == PackageInstaller.STATUS_FAILURE_CONFLICT || status == PackageInstaller.STATUS_FAILURE_INCOMPATIBLE
                        ? "This update can't install over your version. Uninstall Autoclicker and install the new APK from the website."
                        : "The update didn't install. Try again, or get the APK from the website.";
                Toast.makeText(c, msg, Toast.LENGTH_LONG).show();
            }
        }
    }

    // ---------- helpers ----------

    private static HttpURLConnection open(String url) throws Exception {
        // GitHub sends downloads to another https host; follow up to 5 redirects by hand (https only).
        for (int hops = 0; hops < 5; hops++) {
            if (!url.startsWith("https://")) throw new Exception("not https");
            HttpURLConnection con = (HttpURLConnection) new URL(url).openConnection();
            con.setInstanceFollowRedirects(false);
            con.setConnectTimeout(15000);
            con.setReadTimeout(30000);
            con.setRequestProperty("User-Agent", "Autoclicker-Android");
            con.setRequestProperty("Accept", url.contains("api.github.com") ? "application/vnd.github+json" : "*/*");
            int code = con.getResponseCode();
            if (code >= 300 && code < 400) {
                String next = con.getHeaderField("Location");
                con.disconnect();
                if (next == null) throw new Exception("redirect without location");
                url = new URL(new URL(url), next).toString();
                continue;
            }
            if (code != 200) { con.disconnect(); throw new Exception("HTTP " + code); }
            return con;
        }
        throw new Exception("too many redirects");
    }

    static byte[] get(String url, int max) throws Exception {
        HttpURLConnection con = open(url);
        try (InputStream in = con.getInputStream()) {
            ByteArrayOutputStream b = new ByteArrayOutputStream();
            byte[] buf = new byte[16 * 1024];
            int n;
            while ((n = in.read(buf)) > 0) {
                b.write(buf, 0, n);
                if (b.size() > max) throw new Exception("too big");
            }
            return b.toByteArray();
        } finally {
            con.disconnect();
        }
    }

    /** 1 if a is a newer version than b, -1 if older, 0 if the same. Missing parts count as 0. */
    static int compare(String a, String b) {
        String[] x = a.split("[.\\-]"), y = b.split("[.\\-]");
        for (int i = 0; i < Math.max(x.length, y.length); i++) {
            int p = i < x.length ? num(x[i]) : 0, q = i < y.length ? num(y[i]) : 0;
            if (p != q) return p > q ? 1 : -1;
        }
        return 0;
    }

    private static int num(String s) {
        int n = 0;
        for (char ch : s.toCharArray()) { if (ch < '0' || ch > '9') break; n = n * 10 + (ch - '0'); if (n > 1_000_000) break; }
        return n;
    }

    /** The release notes as plain lines, without Markdown marks, at most 8 lines. */
    static String shortNotes(String md) {
        if (md == null) return "";
        StringBuilder b = new StringBuilder();
        int lines = 0;
        for (String raw : md.split("\\r?\\n")) {
            String l = raw.trim();
            if (l.isEmpty() || l.startsWith("`") || l.startsWith("# ")) continue;
            l = l.replaceAll("^#+\\s*", "").replaceAll("^[-*]\\s+", "• ").replace("**", "").replace("`", "");
            if (lines++ >= 8) { b.append("…"); break; }
            b.append(l).append('\n');
        }
        return b.toString().trim();
    }
}
