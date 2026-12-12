"use strict";

// ───────────────────────────── Settings ─────────────────────────────

const DEFAULTS = {
  port: 47800,
  intercept: true,
  // Empty list = take over every download. Otherwise only these extensions.
  extensions:
    "zip rar 7z tar gz tgz bz2 xz iso exe msi apk dmg pkg deb rpm appimage " +
    "mp4 mkv webm avi mov wmv flv m4v mpg mpeg 3gp ts " +
    "mp3 m4a aac flac wav ogg opus wma " +
    "pdf epub doc docx xls xlsx ppt pptx bin img torrent",
  minSizeKB: 0,
  sniffMedia: true,
  overlay: true,
};

let settings = { ...DEFAULTS };

browser.storage.local.get(DEFAULTS).then((s) => (settings = { ...DEFAULTS, ...s }));
browser.storage.onChanged.addListener((changes, area) => {
  if (area !== "local") return;
  for (const [k, v] of Object.entries(changes)) settings[k] = v.newValue;
});

const api = (path) => `http://127.0.0.1:${settings.port}${path}`;

// ───────────────────────────── App communication ─────────────────────────────

async function request(path, body, timeoutMs = 2500) {
  const ctrl = new AbortController();
  const timer = setTimeout(() => ctrl.abort(), timeoutMs);
  try {
    const res = await fetch(api(path), {
      method: body ? "POST" : "GET",
      headers: body ? { "Content-Type": "application/json", "X-WDM": "1" } : {},
      body: body ? JSON.stringify(body) : undefined,
      signal: ctrl.signal,
      cache: "no-store",
    });
    return res.ok;
  } catch {
    return false;
  } finally {
    clearTimeout(timer);
  }
}

async function isAppRunning() {
  return request("/ping", null, 1500);
}

async function cookieHeader(url) {
  try {
    let cookies;
    try {
      cookies = await browser.cookies.getAll({ url, firstPartyDomain: null });
    } catch {
      cookies = await browser.cookies.getAll({ url });
    }
    return cookies.map((c) => `${c.name}=${c.value}`).join("; ");
  } catch {
    return "";
  }
}

/** Sends one download to the app. Returns true if the app accepted it. */
async function sendToApp({ url, referer, filename, kind = "auto", mediaHint, title, fileSize, audioFormat }) {
  if (!/^https?:/i.test(url)) return false;
  const payload = {
    url,
    referer: referer || undefined,
    filename: filename || undefined,
    kind,
    mediaHint: mediaHint && /^https?:/i.test(mediaHint) ? mediaHint : undefined,
    title: title || undefined,
    fileSize: fileSize > 0 ? fileSize : undefined,
    audioFormat: audioFormat || undefined,
    cookies: await cookieHeader(url),
    userAgent: navigator.userAgent,
  };
  const ok = await request("/add", payload);
  if (!ok) notifyNotRunning();
  return ok;
}

async function sendManyToApp(items, referer) {
  if (!items.length) return false;
  const ok = await request("/add", {
    url: "",
    referer,
    cookies: referer ? await cookieHeader(referer) : undefined,
    userAgent: navigator.userAgent,
    items,
  });
  if (!ok) notifyNotRunning();
  return ok;
}

let lastWarn = 0;
function notifyNotRunning() {
  if (Date.now() - lastWarn < 10000) return;
  lastWarn = Date.now();
  browser.notifications.create({
    type: "basic",
    iconUrl: "icons/icon-96.png",
    title: "WarHead Download Manager",
    message: `The app is not running (or not listening on port ${settings.port}). Start WHDM.exe and try again.`,
  });
}

// ───────────────────────────── Download interception ─────────────────────────────

// URLs we hand back to Firefox (app not running) must not be captured again.
const bypass = new Set();

function extensionOf(name) {
  const clean = (name || "").split(/[?#]/)[0];
  const base = clean.split(/[\\/]/).pop() || "";
  const dot = base.lastIndexOf(".");
  return dot > 0 ? base.slice(dot + 1).toLowerCase() : "";
}

function shouldIntercept(item) {
  if (!settings.intercept) return false;
  if (!/^https?:/i.test(item.url)) return false; // blob:, data:, file: stay in Firefox
  if (bypass.has(item.url)) {
    bypass.delete(item.url);
    return false;
  }
  if (settings.minSizeKB > 0 && item.totalBytes > 0 && item.totalBytes < settings.minSizeKB * 1024) return false;
  const list = (settings.extensions || "").toLowerCase().split(/[\s,;]+/).filter(Boolean);
  if (list.length === 0) return true;
  const ext = extensionOf(item.filename) || extensionOf(item.finalUrl || item.url);
  return list.includes(ext);
}

browser.downloads.onCreated.addListener(async (item) => {
  if (!shouldIntercept(item)) return;
  // Pause right away so Firefox doesn't keep downloading while we talk to the app.
  try { await browser.downloads.pause(item.id); } catch { /* may not be pausable yet */ }

  const filename = (item.filename || "").split(/[\\/]/).pop();
  const ok = await sendToApp({
    url: item.finalUrl || item.url,
    referer: item.referrer,
    filename,
    kind: "file",
    fileSize: item.totalBytes,
  });

  if (ok) {
    try { await browser.downloads.cancel(item.id); } catch {}
    try { await browser.downloads.erase({ id: item.id }); } catch {}
  } else {
    try { await browser.downloads.resume(item.id); } catch {}
  }
});

// ───────────────────────────── Media sniffing ─────────────────────────────

/** tabId → Map(url → {url, kind, type, size, title}) */
const media = new Map();

const MEDIA_EXT = /\.(mp4|m4v|webm|mkv|mov|flv|avi|mp3|m4a|aac|ogg|oga|opus|flac|wav)(?:$|[?#])/i;
const MANIFEST_EXT = /\.(m3u8|mpd|f4m)(?:$|[?#])/i;
const SEGMENT = /\.(ts|m4s|vtt|webvtt|srt|key|init)(?:$|[?#])|[?&](range|bytestart)=|\/seg-\d|\/segment|\/chunk|\/frag/i;
// Sites whose raw streams are pieces of adaptive playback; the page URL (via yt-dlp) is what works there.
const PAGE_ONLY_HOSTS = /(^|\.)(googlevideo\.com|youtube\.com|ytimg\.com|dmcdn\.net|fbcdn\.net|cdninstagram\.com|twimg\.com|tiktokcdn\.com|ttwstatic\.com)$/i;

function header(headers, name) {
  const h = headers.find((x) => x.name.toLowerCase() === name);
  return h ? h.value : "";
}

function classify(details) {
  const url = details.url;
  const type = header(details.responseHeaders, "content-type").toLowerCase().split(";")[0].trim();
  const length = parseInt(header(details.responseHeaders, "content-length"), 10) || 0;
  let host = "";
  try { host = new URL(url).hostname; } catch { return null; }
  if (PAGE_ONLY_HOSTS.test(host)) return null;

  const isManifest =
    MANIFEST_EXT.test(url) ||
    type === "application/vnd.apple.mpegurl" || type === "application/x-mpegurl" ||
    type === "audio/mpegurl" || type === "audio/x-mpegurl" || type === "application/dash+xml";
  if (isManifest) {
    // HLS variant playlists (child .m3u8) are skipped when we already have a master from the same folder.
    return { url, kind: "stream", type: type || "manifest", size: 0 };
  }

  const isMedia = (type.startsWith("video/") || type.startsWith("audio/") || MEDIA_EXT.test(url)) &&
    type !== "video/mp2t" && type !== "video/iso.segment" && !SEGMENT.test(url);
  if (!isMedia) return null;
  if (details.statusCode === 206) {
    // A ranged response: only useful if it shows the whole file size.
    const range = header(details.responseHeaders, "content-range");
    const total = parseInt((range.split("/")[1] || ""), 10);
    if (!(total > 300 * 1024)) return null;
    return { url, kind: type.startsWith("audio/") ? "audio" : "video", type, size: total };
  }
  if (length && length < 300 * 1024) return null; // thumbnails, ads, beeps
  return { url, kind: type.startsWith("audio/") ? "audio" : "video", type, size: length };
}

function remember(tabId, found) {
  let list = media.get(tabId);
  if (!list) media.set(tabId, (list = new Map()));
  const known = list.get(found.url);
  if (known) {
    // A size from the network beats the unknown size a player report carries.
    if (!known.size && found.size) known.size = found.size;
    return;
  }
  // Keep the list short: cap at 50 entries, dropping the oldest.
  if (list.size >= 50) list.delete(list.keys().next().value);
  list.set(found.url, { ...found, time: Date.now() });
  updateBadge(tabId);
}

browser.webRequest.onHeadersReceived.addListener(
  (details) => {
    if (!settings.sniffMedia || details.tabId < 0) return;
    if (details.statusCode >= 400) return;
    const found = classify(details);
    if (found) remember(details.tabId, found);
  },
  { urls: ["<all_urls>"], types: ["media", "xmlhttprequest", "object", "other"] },
  ["responseHeaders"]
);

function updateBadge(tabId) {
  const n = media.get(tabId)?.size || 0;
  browser.browserAction.setBadgeText({ tabId, text: n ? String(n) : "" });
  browser.browserAction.setBadgeBackgroundColor({ tabId, color: "#F2C230" });
  browser.browserAction.setBadgeTextColor({ tabId, color: "#1A1A12" });
}

browser.tabs.onUpdated.addListener((tabId, info) => {
  if (info.url) {
    // New page in this tab: forget media of the old one.
    media.delete(tabId);
    updateBadge(tabId);
  }
});
browser.tabs.onRemoved.addListener((tabId) => media.delete(tabId));

// ───────────────────────────── Actions ─────────────────────────────

async function downloadPageVideo(tab, hint, audioFormat) {
  // Fallback for pages yt-dlp cannot read: the media the page played. For audio, music comes first.
  const sniffed = [...(media.get(tab.id)?.values() || [])].sort((a, b) => b.time - a.time);
  const order = audioFormat ? ["audio", "stream", "video"] : ["stream", "video", "audio"];
  const stream = order.map((k) => sniffed.find((m) => m.kind === k)).find(Boolean);
  return sendToApp({
    url: tab.url,
    referer: tab.url,
    kind: "media",
    title: tab.title,
    mediaHint: hint || stream?.url,
    audioFormat,
  });
}

async function collectLinks(tabId) {
  const results = await browser.tabs.executeScript(tabId, { allFrames: true, file: "/collect-links.js" });
  return results.flat().filter(Boolean);
}

async function downloadAllLinks(tab) {
  const links = await collectLinks(tab.id);
  const sniffed = [...(media.get(tab.id)?.values() || [])].map((m) => ({ url: m.url, kind: m.kind === "stream" ? "media" : undefined }));
  const seen = new Set();
  const items = [...sniffed, ...links].filter((l) => {
    if (seen.has(l.url)) return false;
    seen.add(l.url);
    return true;
  }).map((l) => ({ ...l, referer: tab.url }));
  return sendManyToApp(items, tab.url);
}

// ───────────────────────────── Context menus ─────────────────────────────

browser.contextMenus.create({ id: "wdm-link", title: "Download with WHDM", contexts: ["link"] });
browser.contextMenus.create({ id: "wdm-media", title: "Download this video or song with WHDM", contexts: ["video", "audio"] });
browser.contextMenus.create({ id: "wdm-image", title: "Download image with WHDM", contexts: ["image"] });
browser.contextMenus.create({ id: "wdm-page-video", title: "Download video from this page", contexts: ["page", "frame", "video"] });
browser.contextMenus.create({ id: "wdm-page-audio", title: "Download audio (MP3) from this page", contexts: ["page", "frame", "video", "audio"] });
browser.contextMenus.create({ id: "wdm-link-audio", title: "Download audio (MP3) from this link", contexts: ["link"] });
browser.contextMenus.create({ id: "wdm-all", title: "Download all links with WHDM…", contexts: ["page"] });
browser.contextMenus.create({ id: "wdm-selection", title: "Download selected links with WHDM…", contexts: ["selection"] });

browser.contextMenus.onClicked.addListener(async (info, tab) => {
  switch (info.menuItemId) {
    case "wdm-link":
      return sendToApp({ url: info.linkUrl, referer: info.pageUrl, filename: info.linkText && /\.\w{2,5}$/.test(info.linkText) ? info.linkText : undefined });
    case "wdm-media": {
      // blob:/MSE players have no direct file: let yt-dlp read the page instead. An <audio> keeps its format.
      const src = info.srcUrl || "";
      const audioFormat = info.mediaType === "audio" ? "original" : undefined;
      if (/^https?:/i.test(src) && !MANIFEST_EXT.test(src))
        return sendToApp({ url: info.frameUrl || info.pageUrl, referer: info.pageUrl, kind: "media", title: tab.title, mediaHint: src, audioFormat });
      return downloadPageVideo({ ...tab, url: info.frameUrl || info.pageUrl }, MANIFEST_EXT.test(src) ? src : undefined, audioFormat);
    }
    case "wdm-image":
      return sendToApp({ url: info.srcUrl, referer: info.pageUrl, kind: "file" });
    case "wdm-page-video":
      return downloadPageVideo({ ...tab, url: info.frameUrl || info.pageUrl });
    case "wdm-page-audio":
      return downloadPageVideo({ ...tab, url: info.frameUrl || info.pageUrl }, undefined, "mp3");
    case "wdm-link-audio":
      return sendToApp({ url: info.linkUrl, referer: info.pageUrl, kind: "media", audioFormat: "mp3" });
    case "wdm-all":
      return downloadAllLinks(tab);
    case "wdm-selection": {
      const results = await browser.tabs.executeScript(tab.id, { allFrames: true, file: "/collect-selection.js" });
      return sendManyToApp(results.flat(), tab.url);
    }
  }
});

browser.commands.onCommand.addListener(async (command) => {
  if (command !== "download-page-video") return;
  const [tab] = await browser.tabs.query({ active: true, currentWindow: true });
  if (tab) downloadPageVideo(tab);
});

// ───────────────────────────── Messages from popup / content script ─────────────────────────────

browser.runtime.onMessage.addListener(async (msg, sender) => {
  switch (msg.type) {
    case "status":
      return { running: await isAppRunning(), settings };
    case "media": {
      const list = [...(media.get(msg.tabId)?.values() || [])].sort((a, b) => b.time - a.time);
      return list;
    }
    case "pageVideo": {
      const tab = msg.tab || sender.tab;
      return downloadPageVideo(tab, undefined, msg.audioFormat);
    }
    case "overlayVideo": {
      // From the "Download video" button over a <video>. Use the frame URL (embedded players work best).
      const tab = sender.tab;
      const pageUrl = msg.frameUrl || tab.url;
      return sendToApp({ url: pageUrl, referer: tab.url, kind: "media", title: tab.title, mediaHint: msg.src, audioFormat: msg.audioFormat });
    }
    case "downloadUrl":
      return sendToApp({ url: msg.url, referer: msg.referer, kind: msg.kind || "auto", title: msg.title, audioFormat: msg.audioFormat });
    case "allLinks":
      return downloadAllLinks(msg.tab);
    case "overlayEnabled":
      return settings.overlay;
    case "pageMedia": {
      // A player on the page loaded this source. Covers media Firefox replays from its cache,
      // which never reaches webRequest.
      if (!settings.sniffMedia || !sender.tab || !/^https?:/i.test(msg.url || "")) return;
      let host = "";
      try { host = new URL(msg.url).hostname; } catch { return; }
      if (PAGE_ONLY_HOSTS.test(host)) return;
      const kind = MANIFEST_EXT.test(msg.url) ? "stream" : msg.kind === "audio" ? "audio" : "video";
      remember(sender.tab.id, { url: msg.url, kind, type: kind, size: 0 });
      return;
    }
  }
});
