"use strict";

// Shows a floating "Download video" button over playing videos (like IDM's panel).
(async () => {
  let enabled = true;
  try { enabled = await browser.runtime.sendMessage({ type: "overlayEnabled" }); } catch {}
  if (!enabled) return;

  const MIN_W = 240, MIN_H = 135;
  let host, button, current, hideTimer;

  function ensureButton() {
    if (host) return;
    host = document.createElement("div");
    host.style.cssText = "all:initial;position:fixed;z-index:2147483647;top:0;left:0;display:none;";
    const root = host.attachShadow({ mode: "closed" });
    root.innerHTML = `
      <style>
        .bar { display:flex; gap:2px; padding:2px; border-radius:7px; background:rgba(30,34,27,.92); box-shadow:0 2px 12px rgba(0,0,0,.4); }
        button { display:flex; align-items:center; gap:6px; height:28px; padding:0 10px; border:0; border-radius:5px; cursor:pointer;
                 font:600 12px "Segoe UI",system-ui,sans-serif; color:#e9ebe1; background:transparent; }
        button:hover { background:rgba(233,235,225,.12); }
        button.main { background:#f2c230; color:#1a1a12; }
        button.main:hover { background:#f5cf55; }
        button.sent { background:#8dbf6a !important; color:#1a1a12 !important; }
        button.fail { background:#e46a4e !important; color:#fff !important; }
        svg { width:12px; height:12px; fill:currentColor; }
        .x { padding:0 8px; font-weight:400; opacity:.7; }
      </style>
      <div class="bar">
        <button class="main" data-kind="video" title="Download this video with WHDM">
          <svg viewBox="0 0 16 16"><path d="M6.4 1h3.2v6h3L8 11.6 3.4 7h3zM2 13h12v2H2z"/></svg><span>Download video</span>
        </button>
        <button data-kind="mp3" title="Download only the audio, as MP3">MP3</button>
        <button class="x" data-kind="hide" title="Hide">✕</button>
      </div>`;
    button = root.querySelector(".bar");
    for (const b of root.querySelectorAll("button")) {
      b.addEventListener("click", async (e) => {
        e.preventDefault();
        e.stopPropagation();
        if (!current) return;
        if (b.dataset.kind === "hide") { current.dataset.wdmHidden = "1"; hide(true); return; }
        const label = b.querySelector("span") || b;
        const before = label.textContent;
        const src = current.currentSrc || current.src || "";
        let ok = false;
        try {
          ok = await browser.runtime.sendMessage({
            type: "overlayVideo",
            frameUrl: location.href,
            src: /^https?:/i.test(src) ? src : undefined,
            audioFormat: b.dataset.kind === "mp3" ? "mp3" : undefined,
          });
        } catch {}
        b.classList.add(ok ? "sent" : "fail");
        label.textContent = ok ? "Sent" : "App not running";
        setTimeout(() => { b.classList.remove("sent", "fail"); label.textContent = before; }, 2200);
      });
    }
    host.addEventListener("mouseenter", () => clearTimeout(hideTimer));
    host.addEventListener("mouseleave", () => hide());
    (document.body || document.documentElement).appendChild(host);
  }

  function place(video) {
    const r = video.getBoundingClientRect();
    if (r.width < MIN_W || r.height < MIN_H || r.bottom < 0 || r.top > innerHeight) return hide(true);
    ensureButton();
    host.style.display = "block";
    const top = Math.max(4, r.top + 10);
    const right = Math.min(innerWidth - 4, r.right - 10);
    host.style.top = `${top}px`;
    host.style.left = `${Math.max(4, right - host.offsetWidth)}px`;
  }

  function show(video) {
    if (video.dataset.wdmHidden) return;
    clearTimeout(hideTimer);
    current = video;
    place(video);
  }

  function hide(now) {
    clearTimeout(hideTimer);
    const run = () => { if (host) host.style.display = "none"; current = null; };
    if (now) run(); else hideTimer = setTimeout(run, 1800);
  }

  function videoUnder(e) {
    // Players often put overlays above the <video>, so test by geometry rather than event target.
    for (const v of document.querySelectorAll("video")) {
      const r = v.getBoundingClientRect();
      if (r.width >= MIN_W && r.height >= MIN_H &&
          e.clientX >= r.left && e.clientX <= r.right && e.clientY >= r.top && e.clientY <= r.bottom) return v;
    }
    return null;
  }

  let pending = false;
  document.addEventListener("mousemove", (e) => {
    if (pending) return;
    pending = true;
    requestAnimationFrame(() => {
      pending = false;
      if (host && e.composedPath().includes(host)) return;
      const v = videoUnder(e);
      if (v) show(v);
      else if (current) hide();
    });
  }, { passive: true, capture: true });

  addEventListener("scroll", () => { if (current) place(current); }, { passive: true, capture: true });
  addEventListener("resize", () => { if (current) place(current); }, { passive: true });
  document.addEventListener("fullscreenchange", () => {
    // Re-attach inside the fullscreen element so the button stays visible.
    if (!host) return;
    const fs = document.fullscreenElement;
    (fs && fs.tagName !== "VIDEO" ? fs : document.body || document.documentElement).appendChild(host);
  });
})();
