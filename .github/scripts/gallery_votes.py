"""Counts the Gallery's votes: thumbs up / thumbs down reactions on each macro's issue, and the Verified vote
(a thumbs up from someone in .github/gallery-verifiers.txt). Writes docs/macros/votes.json, which the app's
Gallery and the website read. A macro without an issue (added by hand) gets a "Votes: <name>" issue first.
Run by .github/workflows/gallery-votes.yml with GITHUB_TOKEN and GITHUB_REPOSITORY."""
import json
import os
import re
import sys
import urllib.error
import urllib.request

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
MACROS = os.path.join(ROOT, "docs", "macros")
INDEX = os.path.join(MACROS, "index.json")
VOTES = os.path.join(MACROS, "votes.json")
VERIFIERS = os.path.join(ROOT, ".github", "gallery-verifiers.txt")
API = "https://api.github.com/repos/" + os.environ.get("GITHUB_REPOSITORY", "MundoBadiPT/Autoclicker")


def call(method, path, body=None):
    req = urllib.request.Request(API + path, method=method, data=json.dumps(body).encode() if body is not None else None)
    req.add_header("Authorization", "Bearer " + os.environ["GITHUB_TOKEN"])
    req.add_header("Accept", "application/vnd.github+json")
    req.add_header("User-Agent", "autoclicker-gallery-votes")
    with urllib.request.urlopen(req, timeout=60) as r:
        return json.loads(r.read() or b"null")


def verifiers():
    try:
        with open(VERIFIERS, encoding="utf-8") as f:
            return {l.strip().lower() for l in f if l.strip() and not l.strip().startswith("#")}
    except OSError:
        return set()


def reactions(issue):
    """Each person's thumbs up / thumbs down on the issue: {login: "+1" or "-1"} (both: the last one counts)."""
    votes = {}
    for page in range(1, 51):
        batch = call("GET", "/issues/%d/reactions?per_page=100&page=%d" % (issue, page))
        for r in batch or []:
            if r.get("content") in ("+1", "-1") and r.get("user"):
                votes[r["user"]["login"]] = r["content"]
        if not batch or len(batch) < 100:
            break
    return votes


def vote_issue(entry):
    """Makes the issue people vote on for a macro added by hand, and gives its number."""
    body = ("Vote for **%s** (%s) here: react with \U0001F44D if it worked for you, \U0001F44E if it didn't.\n\n"
            "The Gallery in Autoclicker and the website's Shared macros page show the votes within the hour."
            % (entry.get("name", ""), entry.get("game", "")))
    issue = call("POST", "/issues", {"title": "Votes: " + entry.get("name", entry["file"]), "body": body, "labels": ["gallery votes"]})
    call("PATCH", "/issues/%d" % issue["number"], {"state": "closed", "state_reason": "completed"})
    return issue["number"]


def tally(entry, votes, trusted):
    author = (entry.get("author") or "").lower()
    up = sum(1 for who, v in votes.items() if v == "+1" and who.lower() != author)
    down = sum(1 for who, v in votes.items() if v == "-1" and who.lower() != author)
    by = sorted(who for who, v in votes.items() if v == "+1" and who.lower() in trusted)
    against = any(v == "-1" and who.lower() in trusted for who, v in votes.items())
    return {"issue": entry["issue"], "up": up, "down": down, "verified": bool(by) and not against, "verifiedBy": by}


def main():
    with open(INDEX, encoding="utf-8") as f:
        text = f.read()
    entries = json.loads(text)
    trusted = verifiers()
    added = False
    for e in entries:
        if not isinstance(e.get("issue"), int):
            e["issue"] = vote_issue(e)
            added = True
    if added:
        sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
        from gallery_add import write_index
        write_index(entries)
    try:
        with open(os.path.join(MACROS, "android.json"), encoding="utf-8") as f:
            android = [e for e in json.load(f) if isinstance(e.get("issue"), int)]
    except (OSError, ValueError):
        android = []
    out = {}
    for e in entries + android:
        fid = os.path.splitext(e.get("file", ""))[0]
        if not re.match(r"^[\w.-]+$", fid):
            continue
        try:
            out[fid] = tally(e, reactions(e["issue"]), trusted)
        except urllib.error.HTTPError as ex:
            print("Issue #%s: %s" % (e.get("issue"), ex))
    new = json.dumps(out, indent=2, sort_keys=True, ensure_ascii=False) + "\n"
    try:
        with open(VOTES, encoding="utf-8") as f:
            old = f.read()
    except OSError:
        old = ""
    if new != old:
        with open(VOTES, "w", encoding="utf-8", newline="\n") as f:
            f.write(new)
    print(new)


if __name__ == "__main__":
    main()
