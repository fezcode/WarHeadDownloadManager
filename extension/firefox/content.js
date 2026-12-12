"use strict";

// Tell the background which sources the page's players load. Firefox can replay media from its cache
// without a network request, so this finds music and video that request watching would miss.
// Runs whatever the Download bar setting is; the background ignores it when detection is off.
function reportMedia(m) {
  const url = m.currentSrc || m.src || "";
  if (!/^https?:/i.test(url)) return; // blob: and data: players have no address to download
  const kind = m.tagName === "AUDIO" || (m.videoWidth === 0 && m.videoHeight === 0) ? "audio" : "video";
  browser.runtime.sendMessage({ type: "pageMedia", url, kind }).catch(() => {});
}
document.addEventListener("loadedmetadata", (e) => { if (e.target instanceof HTMLMediaElement) reportMedia(e.target); }, true);
// Players that finished loading before this script ran (it starts once the page is idle).
for (const m of document.querySelectorAll("video, audio")) if (m.readyState >= 1) reportMedia(m);

// A small Download bar on video and audio players: over a video's top-right corner, or just above
// an audio player. Built with plain DOM in a closed shadow root, so page styles cannot reach it.
(async () => {
  let enabled = true;
  try { enabled = await browser.runtime.sendMessage({ type: "overlayEnabled" }); } catch {}
  if (!enabled) return;

  const VIDEO_MIN = { w: 240, h: 135 };
  const AUDIO_MIN = { w: 160, h: 20 };
  const BAR_HEIGHT = 32;
  const SVG = "http://www.w3.org/2000/svg";
  let host, bar, mainLabel, current, hideTimer;

  const CSS = `
    .bar { display:flex; gap:2px; padding:2px; border-radius:7px; background:rgba(30,34,27,.94);
           box-shadow:0 2px 12px rgba(0,0,0,.4); font:600 12px/1 "Segoe UI",system-ui,sans-serif; }
    button { display:flex; align-items:center; gap:6px; height:28px; padding:0 10px 1px; margin:0; border:0; border-radius:5px;
             cursor:pointer; font:inherit; color:#e9ebe1; background:transparent; }
    button:hover { background:rgba(233,235,225,.12); }
    button.main { background:#f2c230; color:#1a1a12; }
    button.main:hover { background:#f5cf55; }
    button.sent { background:#8dbf6a !important; color:#1a1a12 !important; }
    button.fail { background:#e46a4e !important; color:#fff !important; }
    svg { width:12px; height:12px; fill:currentColor; flex:none; }
    .hide { padding:0 8px 1px; font-weight:400; opacity:.7; }
  `;

  function el(tag, props = {}, ...children) {
    const node = document.createElement(tag);
    Object.assign(node, props);
    node.append(...children);
    return node;
  }

  function arrowIcon() {
    const svg = document.createElementNS(SVG, "svg");
    svg.setAttribute("viewBox", "0 0 16 16");
    const path = document.createElementNS(SVG, "path");
    path.setAttribute("d", "M6.4 1h3.2v6h3L8 11.6 3.4 7h3zM2 13h12v2H2z");
    svg.append(path);
    return svg;
  }

  function ensureBar() {
    if (host) return;
    host = document.createElement("div");
    host.style.cssText = "all:initial;position:fixed;z-index:2147483647;top:0;left:0;display:none;";
    const root = host.attachShadow({ mode: "closed" });

    mainLabel = el("span", { textContent: "Download video" });
    const main = el("button", { className: "main", title: "Download with WHDM" }, arrowIcon(), mainLabel);
    main.dataset.kind = "main";
    const mp3 = el("button", { title: "Download only the audio, as MP3", textContent: "MP3" });
    mp3.dataset.kind = "mp3";
    const close = el("button", { className: "hide", title: "Hide for this player", textContent: "✕" });
    close.dataset.kind = "hide";
    bar = el("div", { className: "bar" }, main, mp3, close);
    root.append(el("style", { textContent: CSS }), bar);

    for (const b of [main, mp3, close]) b.addEventListener("click", (e) => act(e, b));
    host.addEventListener("mouseenter", () => clearTimeout(hideTimer));
    host.addEventListener("mouseleave", () => hide());
    (document.body || document.documentElement).append(host);
  }

  async function act(e, b) {
    e.preventDefault();
    e.stopPropagation();
    if (!current) return;
    if (b.dataset.kind === "hide") { current.dataset.wdmHidden = "1"; hide(true); return; }
    const isAudio = current.tagName === "AUDIO";
    const src = current.currentSrc || current.src || "";
    let ok = false;
    try {
      ok = await browser.runtime.sendMessage({
        type: "overlayVideo",
        frameUrl: location.href,
        src: /^https?:/i.test(src) ? src : undefined,
        // MP3 converts; Download audio keeps the original format; Download video lets you choose in WHDM.
        audioFormat: b.dataset.kind === "mp3" ? "mp3" : isAudio ? "original" : undefined,
      });
    } catch {}
    const label = b.dataset.kind === "main" ? mainLabel : b;
    const before = label.textContent;
    b.classList.add(ok ? "sent" : "fail");
    label.textContent = ok ? "Sent" : "WHDM not running";
    setTimeout(() => { b.classList.remove("sent", "fail"); label.textContent = before; }, 2200);
  }

  function minFor(media) { return media.tagName === "AUDIO" ? AUDIO_MIN : VIDEO_MIN; }

  function place(media) {
    const r = media.getBoundingClientRect();
    const min = minFor(media);
    if (r.width < min.w || r.height < min.h || r.bottom < 0 || r.top > innerHeight) return hide(true);
    ensureBar();
    mainLabel.textContent = media.tagName === "AUDIO" ? "Download audio" : "Download video";
    host.style.display = "block";
    let top;
    if (media.tagName === "AUDIO") {
      // Above the player so its controls stay usable; below it when there is no room above.
      top = r.top - BAR_HEIGHT - 6 >= 4 ? r.top - BAR_HEIGHT - 6 : r.bottom + 6;
    } else {
      top = Math.max(4, r.top + 10);
    }
    const right = Math.min(innerWidth - 4, r.right - (media.tagName === "AUDIO" ? 0 : 10));
    host.style.top = `${top}px`;
    host.style.left = `${Math.max(4, right - host.offsetWidth)}px`;
  }

  function show(media) {
    if (media.dataset.wdmHidden) return;
    clearTimeout(hideTimer);
    current = media;
    place(media);
  }

  function hide(now) {
    clearTimeout(hideTimer);
    const run = () => { if (host) host.style.display = "none"; current = null; };
    if (now) run(); else hideTimer = setTimeout(run, 1800);
  }

  // Players often put their own layers above the media element, so test by geometry, not event target.
  // Audio players count a little beyond their edges so the bar above them stays reachable.
  function mediaUnder(e) {
    for (const m of document.querySelectorAll("video, audio")) {
      if (m.tagName === "AUDIO" && !m.controls) continue;
      const r = m.getBoundingClientRect();
      const min = minFor(m);
      if (r.width < min.w || r.height < min.h) continue;
      const pad = m.tagName === "AUDIO" ? BAR_HEIGHT + 8 : 0;
      if (e.clientX >= r.left && e.clientX <= r.right && e.clientY >= r.top - pad && e.clientY <= r.bottom + pad) return m;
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
      const m = mediaUnder(e);
      if (m) show(m);
      else if (current) hide();
    });
  }, { passive: true, capture: true });

  addEventListener("scroll", () => { if (current) place(current); }, { passive: true, capture: true });
  addEventListener("resize", () => { if (current) place(current); }, { passive: true });
  document.addEventListener("fullscreenchange", () => {
    // Re-attach inside the fullscreen element so the bar stays visible.
    if (!host) return;
    const fs = document.fullscreenElement;
    (fs && fs.tagName !== "VIDEO" ? fs : document.body || document.documentElement).append(host);
  });
})();
