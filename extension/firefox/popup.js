"use strict";

const $ = (id) => document.getElementById(id);
const SVG = "http://www.w3.org/2000/svg";
let tab;

function toast(text, ok = true) {
  const t = $("toast");
  t.textContent = text;
  t.className = "toast" + (ok ? "" : " bad");
  t.hidden = false;
}

function formatSize(n) {
  if (!n) return "";
  const u = ["B", "KB", "MB", "GB"];
  let i = 0;
  while (n >= 1024 && i < u.length - 1) { n /= 1024; i++; }
  return `${n.toFixed(i ? 1 : 0)} ${u[i]}`;
}

function fileName(url) {
  try {
    const u = new URL(url);
    return decodeURIComponent(u.pathname.split("/").filter(Boolean).pop() || u.hostname);
  } catch { return url; }
}

/** Short file-type label for the tag, as in the app: MP4, M4A, HLS, DASH… */
function tagLabel(m) {
  const ext = (fileName(m.url).split(".").pop() || "").toLowerCase();
  if (m.kind === "stream") return ext === "mpd" ? "DASH" : ext === "f4m" ? "HDS" : "HLS";
  if (/^[a-z0-9]{2,4}$/.test(ext)) return ext.toUpperCase();
  return m.kind === "audio" ? "AUD" : "VID";
}

function downloadIcon() {
  const svg = document.createElementNS(SVG, "svg");
  svg.setAttribute("viewBox", "0 0 16 16");
  const path = document.createElementNS(SVG, "path");
  path.setAttribute("d", "M6.4 1h3.2v6h3L8 11.6 3.4 7h3zM2 13h12v2H2z");
  svg.append(path);
  return svg;
}

async function send(message, done) {
  let ok = false;
  try { ok = await browser.runtime.sendMessage(message); } catch {}
  toast(ok ? done : "WHDM is not running. Start it and try again.", ok);
}

function row(m) {
  const li = document.createElement("li");

  const tag = document.createElement("span");
  tag.className = "tag " + m.kind;
  tag.textContent = tagLabel(m);
  tag.title = m.kind === "stream" ? "Stream (HLS or DASH)" : m.type || m.kind;

  const name = document.createElement("span");
  name.className = "name";
  name.textContent = fileName(m.url);
  name.title = m.url;

  const size = document.createElement("span");
  size.className = "size";
  size.textContent = formatSize(m.size);

  li.append(tag, name, size);

  // Music and streams can also go straight to MP3. Video rows keep the slot empty so every
  // row's size and buttons line up in the same columns.
  const mp3 = document.createElement("button");
  mp3.className = "act";
  mp3.textContent = "MP3";
  if (m.kind === "audio" || m.kind === "stream") {
    mp3.title = "Download as MP3";
    mp3.addEventListener("click", () => send(
      { type: "downloadUrl", url: m.url, referer: tab.url, title: tab.title, kind: "media", audioFormat: "mp3" },
      "Sent to WHDM as MP3."));
  } else {
    mp3.classList.add("ghost");
    mp3.disabled = true;
    mp3.tabIndex = -1;
    mp3.setAttribute("aria-hidden", "true");
  }
  li.append(mp3);

  const dl = document.createElement("button");
  dl.className = "act";
  dl.title = "Download";
  dl.setAttribute("aria-label", "Download " + fileName(m.url));
  dl.append(downloadIcon());
  dl.addEventListener("click", () => send(
    { type: "downloadUrl", url: m.url, referer: tab.url, title: tab.title, kind: m.kind === "stream" ? "media" : "file" },
    "Sent to WHDM."));
  li.append(dl);
  return li;
}

async function init() {
  [tab] = await browser.tabs.query({ active: true, currentWindow: true });

  const { running, settings } = await browser.runtime.sendMessage({ type: "status" });
  const st = $("status");
  st.textContent = running ? "Connected" : "WHDM not running";
  st.className = "status " + (running ? "ok" : "bad");
  $("intercept").checked = settings.intercept;

  const list = await browser.runtime.sendMessage({ type: "media", tabId: tab.id });
  const ul = $("media");
  if (!list.length) {
    const li = document.createElement("li");
    li.className = "empty";
    const strong = document.createElement("strong");
    strong.textContent = "Nothing detected yet";
    const hint = document.createElement("span");
    hint.textContent = "Play the video or song, or use the buttons above. They work on 1800+ sites.";
    li.append(strong, hint);
    ul.append(li);
  }
  for (const m of list) ul.append(row(m));
}

$("pageVideo").addEventListener("click", () =>
  send({ type: "pageVideo", tab }, "Sent to WHDM. Choose the quality there."));
$("pageAudio").addEventListener("click", () =>
  send({ type: "pageVideo", tab, audioFormat: "mp3" }, "Sent to WHDM as MP3."));
$("allLinks").addEventListener("click", () =>
  send({ type: "allLinks", tab }, "Links sent. Pick the ones you want in WHDM."));
$("intercept").addEventListener("change", (e) => browser.storage.local.set({ intercept: e.target.checked }));
$("options").addEventListener("click", () => { browser.runtime.openOptionsPage(); window.close(); });

init();
