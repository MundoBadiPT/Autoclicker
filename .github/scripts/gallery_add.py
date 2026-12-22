"""Turns an approved "share a macro" issue into a Gallery entry: docs/macros/<id>.acsession plus a line in
docs/macros/index.json. Run by .github/workflows/gallery.yml. Everything in the issue is untrusted data: it is
only parsed and checked, never run.

Writes a short summary for the issue comment to the file named by GALLERY_SUMMARY (and prints it).
Exits 1 with the reason in that file when the submission can't be added."""
import datetime
import io
import json
import os
import re
import sys
import urllib.request
import zipfile

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
MACROS = os.path.join(ROOT, "docs", "macros")
INDEX = os.path.join(MACROS, "index.json")
ANDROID_INDEX = os.path.join(MACROS, "android.json")
MAX_BYTES = 8 * 1024 * 1024
ATTACHMENT = re.compile(r"https://github\.com/(?:user-attachments/files|[\w.-]+/[\w.-]+/files)/\d+/[^\s)\]>\"']+")
KEY_LINE = re.compile(r"^[A-Za-z][A-Za-z0-9_]*=")
# Android macro text (Store.toText in the Android app): step words, numbers and "xN" repeats.
ANDROID_WORDS = {"tap": 2, "double": 2, "hold": 2, "swipe": 4, "wait": 1, "back": 0, "home": 0, "recents": 0, "notifications": 0}
ANDROID_LINE = re.compile(r"^(-?)([a-z]+)((?:\s+-?\d{1,7})*)(\s+x\d{1,6})?$")


def section(body, label):
    m = re.search(r"^###\s+" + re.escape(label) + r"\s*\n(.*?)(?=^###\s|\Z)", body, re.S | re.M)
    v = m.group(1).strip() if m else ""
    return "" if v == "_No response_" else v


def download(url):
    req = urllib.request.Request(url, headers={"User-Agent": "autoclicker-gallery"})
    with urllib.request.urlopen(req, timeout=60) as r:
        data = r.read(MAX_BYTES + 1)
    if len(data) > MAX_BYTES:
        raise ValueError("the file is bigger than 8 MB")
    return data


def session_text(data):
    """The session file's text, from the file itself or from the first session file in a zip."""
    if data[:2] == b"PK":
        with zipfile.ZipFile(io.BytesIO(data)) as z:
            names = [n for n in z.namelist() if n.lower().endswith((".acsession", ".acsession.txt", ".txt")) and not n.endswith("/")]
            if not names:
                raise ValueError("the zip has no .acsession file")
            info = z.getinfo(names[0])
            if info.file_size > MAX_BYTES:
                raise ValueError("the file is bigger than 8 MB")
            data = z.read(names[0])
    try:
        text = data.decode("utf-8-sig")
    except UnicodeDecodeError:
        raise ValueError("it isn't an Autoclicker session file (not text)")
    lines = [l.rstrip("\r") for l in text.split("\n")]
    for l in lines:
        if l == "" or l.startswith("#") or l.startswith("image:") or KEY_LINE.match(l):
            continue
        raise ValueError("it isn't an Autoclicker session file (unexpected line: " + l[:40] + ")")
    if not any(l.startswith("mode=") for l in lines):
        raise ValueError("it isn't an Autoclicker session file (no mode= line)")
    mode = next(l[5:].strip() for l in lines if l.startswith("mode="))
    if mode == "4" and not any(re.match(r"^macro\d*=.", l) for l in lines):
        raise ValueError("it would do nothing: it's in Macro mode but its macros have no steps. Load the session in Autoclicker, "
                         "pick the mode it really uses (like Find image), save it and share it again")
    if mode == "3" and not any(l.startswith("image:") for l in lines):
        raise ValueError("it would do nothing: it finds pictures but has none in it. Share it again from Autoclicker 1.41 or later")
    return "\n".join(lines).rstrip("\n") + "\n"


def android_text(raw):
    """Checks Android macro text and returns it tidied. Raises ValueError when it isn't one or does nothing."""
    text = raw.strip()
    m = re.match(r"^```[a-z]*\n(.*?)\n?```$", text, re.S)
    if m:
        text = m.group(1)
    if len(text) > 200_000:
        raise ValueError("the macro is too long")
    out, steps, screen = [], 0, ""
    for raw_line in text.replace("\r", "").split("\n"):
        l = raw_line.strip()
        if not l:
            continue
        if l.startswith("#"):
            s = re.match(r"^# screen:\s*(\d{3,5})x(\d{3,5})$", l)
            if s:
                screen = s.group(1) + "x" + s.group(2)
            out.append(l[:200])
            continue
        if re.match(r"^repeat\s+\d{1,7}(\s+\d{1,8})?$", l):
            out.append(l)
            continue
        m = ANDROID_LINE.match(l)
        if not m or m.group(2) not in ANDROID_WORDS:
            raise ValueError("it isn't an Autoclicker for Android macro (unexpected line: " + l[:40] + ")")
        if len(m.group(3).split()) < ANDROID_WORDS[m.group(2)]:
            raise ValueError("a step is missing its numbers (" + l[:40] + ")")
        if not m.group(1) and m.group(2) != "wait":
            steps += 1
        out.append(l)
    if steps == 0:
        raise ValueError("it would do nothing: it has no taps, swipes or button steps that are on")
    return "\n".join(out) + "\n", screen


def slug(name):
    s = re.sub(r"[^a-z0-9]+", "-", name.lower()).strip("-")[:60].strip("-")
    return s or "macro"


def health(text):
    """The main macro's score ("18/20"): the one with the most runs."""
    best = None
    for m in re.finditer(r"^# health:(\d+)=(\d+)/(\d+)\s*$", text, re.M):
        clean, runs = int(m.group(2)), int(m.group(3))
        if 0 <= clean <= runs and runs > 0 and (best is None or runs > best[1]):
            best = (clean, runs)
    return "%d/%d" % best if best else ""


def line_value(text, key):
    m = re.search(r"^" + re.escape(key) + r"=(.*)$", text, re.M)
    return m.group(1).strip() if m else ""


def write_index(entries, path=INDEX):
    """The index in its usual style: one key per line, lists on one line."""
    out = ["["]
    for i, e in enumerate(entries):
        out.append("  {")
        items = list(e.items())
        for j, (k, v) in enumerate(items):
            out.append("    " + json.dumps(k) + ": " + json.dumps(v, ensure_ascii=False) + ("," if j < len(items) - 1 else ""))
        out.append("  }" + ("," if i < len(entries) - 1 else ""))
    out.append("]")
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(out) + "\n")


def add(issue, fetch=download, today=None):
    body = issue.get("body") or ""
    number = issue["number"]
    title = re.sub(r"^\s*(Gallery|Shared macro)\s*:\s*", "", issue.get("title") or "", flags=re.I).strip()
    name = section(body, "Name") or title
    game = section(body, "Game")
    about = re.sub(r"\s+", " ", section(body, "What it does"))
    if not name:
        raise ValueError("it has no name")
    if "### The Android macro" in body:
        return add_android(issue, name, game, about, today)
    m = ATTACHMENT.search(section(body, "The .acsession file") or body)
    if not m:
        raise ValueError("there is no attached file (drag the .acsession file into the form)")
    text = session_text(fetch(m.group(0)))

    with open(INDEX, encoding="utf-8") as f:
        entries = json.load(f)
    today = today or datetime.date.today().isoformat()
    entry = next((e for e in entries if e.get("issue") == number), None)
    if entry is None:
        base = slug(name)
        taken = {os.path.splitext(e.get("file", ""))[0] for e in entries} | {os.path.splitext(n)[0] for n in os.listdir(MACROS)}
        fid = base if base not in taken else base + "-" + str(number)
        entry = {"name": name, "game": game or "Any game", "author": issue["user"]["login"], "file": fid + ".acsession",
                 "about": about, "tags": [], "added": today, "version": 1}
        entries.append(entry)
        what = "Added"
    else:
        try:
            with open(os.path.join(MACROS, entry["file"]), encoding="utf-8") as f:
                same = f.read() == text
        except OSError:
            same = False
        if same and entry.get("name") == name and (not about or entry.get("about") == about) and (not game or entry.get("game") == game):
            return None   # an edit that changed nothing the Gallery shows (like the title)
        entry.update({"name": name, "about": about or entry.get("about", "")})
        if game:
            entry["game"] = game
        entry["version"] = int(entry.get("version", 1)) + 1
        entry["updated"] = today
        what = "Updated to version %d:" % entry["version"]
    h = health(text)
    if h:
        entry["health"] = h
    window = line_value(text, "winApp")
    if window and re.match(r"^[\w .-]{1,80}$", window):
        entry["window"] = window
    entry["issue"] = number

    with open(os.path.join(MACROS, entry["file"]), "w", encoding="utf-8", newline="\n") as f:
        f.write(text)
    write_index(entries)
    return "%s **%s** (%s) is in the Gallery as `%s`%s." % (
        what, entry["name"], entry["game"], entry["file"], ", it worked in " + h.replace("/", " of ") + " runs for its author" if h else "")


def add_android(issue, name, game, about, today=None):
    """An Android macro: its text is in the issue itself. Saved as docs/macros/android-<id>.acmacro in android.json."""
    number = issue["number"]
    body = issue.get("body") or ""
    text, screen = android_text(section(body, "The Android macro"))
    if not screen:
        s = re.match(r"^\s*(\d{3,5})\s*[xX×]\s*(\d{3,5})\s*$", section(body, "Screen size"))
        if s:
            screen = s.group(1) + "x" + s.group(2)
            text = text.replace("\n", "\n# screen: " + screen + "\n", 1) if text.startswith("#") else "# screen: " + screen + "\n" + text
    try:
        with open(ANDROID_INDEX, encoding="utf-8") as f:
            entries = json.load(f)
    except OSError:
        entries = []
    today = today or datetime.date.today().isoformat()
    entry = next((e for e in entries if e.get("issue") == number), None)
    if entry is None:
        base = "android-" + slug(name)
        taken = {os.path.splitext(e.get("file", ""))[0] for e in entries} | {os.path.splitext(n)[0] for n in os.listdir(MACROS)}
        fid = base if base not in taken else base + "-" + str(number)
        entry = {"name": name, "game": game or "Any game", "author": issue["user"]["login"], "file": fid + ".acmacro",
                 "about": about, "added": today, "version": 1}
        entries.append(entry)
        what = "Added"
    else:
        try:
            with open(os.path.join(MACROS, entry["file"]), encoding="utf-8") as f:
                same = f.read() == text
        except OSError:
            same = False
        if same and entry.get("name") == name and (not about or entry.get("about") == about) and (not game or entry.get("game") == game):
            return None
        entry.update({"name": name, "about": about or entry.get("about", "")})
        if game:
            entry["game"] = game
        entry["version"] = int(entry.get("version", 1)) + 1
        entry["updated"] = today
        what = "Updated to version %d:" % entry["version"]
    if screen:
        entry["screen"] = screen
    entry["issue"] = number
    with open(os.path.join(MACROS, entry["file"]), "w", encoding="utf-8", newline="\n") as f:
        f.write(text)
    write_index(entries, ANDROID_INDEX)
    return "%s **%s** (%s) is in the Android Gallery as `%s`." % (what, entry["name"], entry["game"], entry["file"])


def main():
    with open(os.environ["GITHUB_EVENT_PATH"], encoding="utf-8") as f:
        issue = json.load(f)["issue"]
    out = os.environ.get("GALLERY_SUMMARY", "/tmp/gallery-summary.md")
    changed = False
    try:
        msg = add(issue)
        ok = True
        changed = msg is not None
        if msg is None:
            msg = "Nothing changed in the Gallery."
    except Exception as ex:   # anything wrong with the submission: say what, change nothing
        msg = "Couldn't add it to the Gallery: " + str(ex) + ". Edit the issue to fix it and it's tried again."
        ok = False
    with open(out, "w", encoding="utf-8") as f:
        f.write(msg + "\n")
    print(msg)
    if os.environ.get("GITHUB_OUTPUT"):
        with open(os.environ["GITHUB_OUTPUT"], "a", encoding="utf-8") as f:
            f.write("changed=%s\n" % ("true" if changed else "false"))
    sys.exit(0 if ok else 1)


if __name__ == "__main__":
    main()
