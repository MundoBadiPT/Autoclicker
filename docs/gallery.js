// Shared by macros.html and game.html: loads the Gallery (macros/index.json, android.json, votes.json, games.json) and draws cards.
var Gallery = (function () {
  var REPO = "https://github.com/MundoBadiPT/Autoclicker";
  var votes = {}, games = {};

  function el(tag, cls, text) { var e = document.createElement(tag); if (cls) e.className = cls; if (text != null) e.textContent = text; return e; }

  /** "Any Roblox game" -> "any-roblox-game": a game page's address (game.html?g=...). */
  function slug(name) { return (name || "").toLowerCase().replace(/[^a-z0-9]+/g, "-").replace(/^-+|-+$/g, "") || "any-game"; }
  function gameUrl(name) { return "game.html?g=" + encodeURIComponent(slug(name)); }

  // autoclicker://import?url=<this file's full https address>&name=<name>
  function openLink(m) {
    var url = new URL("macros/" + m.file, location.href).href;
    return "autoclicker://import?url=" + encodeURIComponent(url) + "&name=" + encodeURIComponent(m.name);
  }

  function voteOf(m) { return votes[(m.file || "").replace(/\.(acsession|acmacro)$/, "")] || {}; }
  function score(m) { var v = voteOf(m); return (v.verified ? 100000 : 0) + (v.up || 0) - (v.down || 0); }

  function card(m, gameLink) {
    var c = el("article", "card");
    c.appendChild(el("h3", null, m.name));
    var meta = el("div", "meta");
    if (gameLink) { var a = el("a", null, m.game || "Any game"); a.href = gameUrl(m.game); meta.appendChild(a); }
    else meta.appendChild(document.createTextNode(m.game || "Any game"));
    if (m.author) meta.appendChild(document.createTextNode(" · by " + m.author));
    c.appendChild(meta);
    c.appendChild(el("p", null, m.about || ""));
    var v = voteOf(m);
    var b = el("div", "badges");
    b.appendChild(el("span", "badge", m.android ? "Android" : "Windows"));
    if (v.verified) {
      var ok = el("span", "badge ok", "\u2713 Verified");
      if (v.verifiedBy && v.verifiedBy.length) ok.title = "Verified by " + v.verifiedBy.join(", ");
      b.appendChild(ok);
    }
    var h = /^(\d+)\/(\d+)$/.exec(m.health || "");
    if (h && +h[2] > 0) { var w = el("span", "badge", "Works " + Math.round(100 * h[1] / h[2]) + "%"); w.title = "Worked in " + h[1] + " of " + h[2] + " runs for its author"; b.appendChild(w); }
    if ((v.up || 0) + (v.down || 0) > 0) b.appendChild(el("span", "badge", "\u25B2 " + (v.up || 0) + "  \u25BC " + (v.down || 0)));
    if (b.childNodes.length) c.appendChild(b);
    if (m.tags && m.tags.length) {
      var t = el("div", "tags");
      m.tags.forEach(function (x) { t.appendChild(el("span", null, x)); });
      c.appendChild(t);
    }
    var row = el("div", "row");
    if (m.android) {
      c.appendChild(el("p", "sub", "Get it in Autoclicker for Android: Macro tab > Browse Gallery. Spots are fitted to your screen."));
      var see = el("a", "btn ghost", "See the steps");
      see.href = "macros/" + m.file;
      row.appendChild(see);
    } else {
      var open = el("a", "btn", "Open in Autoclicker");
      open.href = openLink(m);
      var dl = el("a", "btn ghost", "Download");
      dl.href = "macros/" + m.file;
      dl.setAttribute("download", m.file);
      row.appendChild(open);
      row.appendChild(dl);
    }
    var issue = m.issue || v.issue;
    if (issue) {
      var vote = el("a", "btn ghost", "Vote");
      vote.href = REPO + "/issues/" + (+issue);
      vote.title = "Thumbs up if it worked for you, thumbs down if it didn't";
      vote.target = "_blank";
      vote.rel = "noopener";
      row.appendChild(vote);
    }
    c.appendChild(row);
    return c;
  }

  function json(url) { return fetch(url, { cache: "no-cache" }).then(function (r) { return r.ok ? r.json() : null; }).catch(function () { return null; }); }

  /** Calls back with the macros (verified and best voted first, then newest), or null when the list can't load. */
  function load(done) {
    Promise.all([json("macros/index.json"), json("macros/votes.json"), json("macros/games.json"), json("macros/android.json")]).then(function (r) {
      if (!Array.isArray(r[0])) { done(null); return; }
      votes = r[1] || {};
      games = r[2] || {};
      var all = r[0].filter(function (m) { return m && m.name && m.file && /^[\w.-]+\.acsession$/.test(m.file); });
      (Array.isArray(r[3]) ? r[3] : []).forEach(function (m) {
        if (m && m.name && m.file && /^[\w.-]+\.acmacro$/.test(m.file)) { m.android = true; all.push(m); }
      });
      all.sort(function (a, b) { return score(b) - score(a) || (b.added || "").localeCompare(a.added || ""); });
      done(all);
    });
  }

  /** A game's extra info from games.json (by its page name): { tips: [...], rules: "...", about: "..." }. */
  function gameInfo(name) { return games[slug(name)] || {}; }

  /** A link to the share form with the game filled in. */
  function shareUrl(name) { return REPO + "/issues/new?template=share-macro.yml&game=" + encodeURIComponent(name || "") + "&title=" + encodeURIComponent("Gallery: "); }

  return { el: el, slug: slug, gameUrl: gameUrl, card: card, load: load, gameInfo: gameInfo, shareUrl: shareUrl, score: score };
})();
