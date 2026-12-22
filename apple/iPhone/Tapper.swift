/// The script that taps inside a web page. iOS doesn't let an app touch other apps, or make real touches at all, so it sends the
/// page the same events a finger would: pointer and touch events, then mouse events and a click, in Safari's order.
/// It runs in every frame, next to the page's own scripts (they can't see its variables, and it can't see theirs).
enum Tapper {
    static let script = #"""
    (function () {
      var TAG = 'autoclicker-tap-1', nextId = 1;

      function under(x, y) {
        var el = document.elementFromPoint(x, y);
        while (el && el.shadowRoot) {
          var inner = el.shadowRoot.elementFromPoint(x, y);
          if (!inner || inner === el) break;
          el = inner;
        }
        return el || document.body || document.documentElement;
      }

      function pointer(el, type, p, id, down) {
        return el.dispatchEvent(new PointerEvent(type, { bubbles: true, cancelable: true, composed: true, view: window, pointerId: id,
          pointerType: 'touch', isPrimary: true, clientX: p.x, clientY: p.y, screenX: p.x, screenY: p.y,
          button: type === 'pointermove' ? -1 : 0, buttons: down ? 1 : 0, width: 20, height: 20, pressure: down ? 0.5 : 0 }));
      }
      function touch(el, type, p, id, down) {
        if (typeof TouchEvent === 'undefined' || typeof Touch === 'undefined') return true;
        try {
          var t = new Touch({ identifier: id, target: el, clientX: p.x, clientY: p.y, screenX: p.x, screenY: p.y,
            pageX: p.x + window.scrollX, pageY: p.y + window.scrollY, radiusX: 10, radiusY: 10, force: 1 });
          return el.dispatchEvent(new TouchEvent(type, { bubbles: true, cancelable: true, composed: true, view: window,
            touches: down ? [t] : [], targetTouches: down ? [t] : [], changedTouches: [t] }));
        } catch (e) { return true; }
      }
      function mouse(el, type, p, down, detail) {
        return el.dispatchEvent(new MouseEvent(type, { bubbles: true, cancelable: true, composed: true, view: window, clientX: p.x, clientY: p.y,
          screenX: p.x, screenY: p.y, button: 0, buttons: down ? 1 : 0, detail: detail }));
      }

      function press(o) {
        var from = { x: o.x, y: o.y }, el = under(o.x, o.y);
        if (!el) return;
        if (el.tagName === 'IFRAME' && el.contentWindow) {
          var r = el.getBoundingClientRect(), dx = r.left + el.clientLeft, dy = r.top + el.clientTop, f = Object.assign({}, o);
          f.x -= dx; f.y -= dy;
          if (o.slide) f.slide = { x: o.slide.x - dx, y: o.slide.y - dy };
          el.contentWindow.postMessage({ tag: TAG, tap: f }, '*');
          return;
        }
        var id = nextId++, moved = false;
        pointer(el, 'pointerover', from, id, true);
        pointer(el, 'pointerenter', from, id, true);
        var mouseToo = pointer(el, 'pointerdown', from, id, true);
        var clickToo = touch(el, 'touchstart', from, id, true);

        function up(p) {
          pointer(el, 'pointerup', p, id, false);
          clickToo = touch(el, 'touchend', p, id, false) && clickToo;
          pointer(el, 'pointerout', p, id, false);
          pointer(el, 'pointerleave', p, id, false);
          if (!clickToo || moved) return;
          if (mouseToo) { mouse(el, 'mousemove', p, false, 0); mouse(el, 'mousedown', p, true, o.nr); mouse(el, 'mouseup', p, false, o.nr); }
          mouse(el, 'click', p, false, o.nr);
          if (o.nr === 2) mouse(el, 'dblclick', p, false, 2);
        }

        if (!o.slide) {
          setTimeout(function () { up(from); if (o.nr < o.clicks) setTimeout(function () { press(Object.assign({}, o, { nr: o.nr + 1 })); }, o.gap); }, o.press);
          return;
        }
        moved = true;
        var began = performance.now();
        (function step() {
          var f = Math.min(1, (performance.now() - began) / Math.max(o.press, 50));
          var p = { x: from.x + (o.slide.x - from.x) * f, y: from.y + (o.slide.y - from.y) * f };
          pointer(el, 'pointermove', p, id, true);
          touch(el, 'touchmove', p, id, true);
          if (f < 1) setTimeout(step, 12); else up(p);
        })();
      }

      // x and y come in points of the screen. A page that's zoomed in is shifted and bigger.
      window.__autoclickerTap = function (o) {
        var v = window.visualViewport;
        function fit(p) { return v ? { x: p.x / v.scale + v.offsetLeft, y: p.y / v.scale + v.offsetTop } : p; }
        var p = fit(o);
        o.x = p.x; o.y = p.y;
        if (o.slide) o.slide = fit(o.slide);
        o.nr = 1;
        press(o);
      };
      window.addEventListener('message', function (e) {
        if (!e.data || e.data.tag !== TAG) return;
        e.stopImmediatePropagation();
        if (e.source === window.parent) press(e.data.tap);
      }, true);
    })();
    """#

    static func call(_ tap: Tap, x: Double, y: Double) -> String {
        let slide = tap.slide.map { "{x:\($0.x),y:\($0.y)}" } ?? "null"
        return "window.__autoclickerTap&&window.__autoclickerTap({x:\(x),y:\(y),press:\(tap.press),clicks:\(tap.clicks),gap:\(Tap.doubleGap(tap.press)),slide:\(slide)})"
    }

    /// A page to try it on, without internet.
    static let practice = #"""
    <!doctype html><html lang="en"><head><meta charset="utf-8"><title>Practice page</title>
    <meta name="viewport" content="width=device-width, initial-scale=1">
    <style>
      body { margin: 0; min-height: 100vh; font: 17px -apple-system, sans-serif; background: #0b0d1a; color: #f3f4fb; text-align: center; -webkit-user-select: none; }
      h1 { font-size: 20px; margin: 0; padding: 26px 20px 4px; } p { color: #a9aecb; margin: 6px 24px; }
      button { font: 600 26px -apple-system, sans-serif; color: #fff; border: 0; border-radius: 28px; width: 200px; height: 130px; margin: 22px 0 10px;
        background: linear-gradient(135deg, #8b6bff, #2fd3f0); touch-action: manipulation; }
      button.hit { filter: brightness(1.35); } b { color: #f3f4fb; }
    </style></head><body>
    <h1>Practice page</h1><p>Put a spot on the button, then press Start.</p>
    <button id="b" aria-label="Cookie">Tap me</button>
    <p id="n" role="status">Taps: 0</p><p id="r">&nbsp;</p>
    <p>To play a web game, type its address at the top.</p>
    <script>
      var n = 0, t = [], b = document.getElementById('b');
      b.addEventListener('click', function () {
        var now = performance.now(); n++; t.push(now); t = t.filter(function (x) { return x > now - 2000; });
        document.getElementById('n').textContent = 'Taps: ' + n;
        if (t.length > 1) document.getElementById('r').textContent = ((t.length - 1) * 1000 / (now - t[0])).toFixed(1) + ' per second';
        b.className = 'hit'; setTimeout(function () { b.className = ''; }, 60);
      });
    </script></body></html>
    """#
}
