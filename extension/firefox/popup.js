"use strict";

const $ = (id) => document.getElementById(id);
let tab;

function toast(text, ok = true) {
  const t = $("toast");
  t.textContent = text;
  t.className = "toast" + (ok ? "" : " bad");
}

function formatSize(n) {
  if (!n) return "";
  const u = ["B", "KB", "MB", "GB"];
  let i = 0;
  while (n >= 1024 && i < u.length - 1) { n /= 1024; i++; }
  return `${n.toFixed(i ? 1 : 0)} ${u[i]}`;
}

function shortName(url) {
  try {
    const u = new URL(url);
    const last = decodeURIComponent(u.pathname.split("/").filter(Boolean).pop() || u.hostname);
    return last.length > 60 ? last.slice(0, 57) + "…" : last;
  } catch { return url; }
}

async function init() {
  [tab] = await browser.tabs.query({ active: true, currentWindow: true });

  const { running, settings } = await browser.runtime.sendMessage({ type: "status" });
  const st = $("status");
  st.textContent = running ? "connected" : "app not running";
  st.className = "status " + (running ? "ok" : "bad");
  $("intercept").checked = settings.intercept;

  const list = await browser.runtime.sendMessage({ type: "media", tabId: tab.id });
  const ul = $("media");
  if (!list.length) {
    const li = document.createElement("li");
    li.className = "empty";
    li.textContent = "Nothing detected yet. Play the video, or use the button above (works on YouTube, Dailymotion and 1000+ sites).";
    ul.appendChild(li);
  }
  for (const m of list) {
    const li = document.createElement("li");
    const kind = document.createElement("span");
    kind.className = "kind " + m.kind;
    kind.textContent = m.kind === "stream" ? "HLS/DASH" : m.kind;
    const name = document.createElement("span");
    name.className = "name";
    name.textContent = shortName(m.url);
    name.title = m.url;
    const size = document.createElement("span");
    size.className = "size";
    size.textContent = formatSize(m.size);
    const btn = document.createElement("button");
    btn.textContent = "Download";
    btn.addEventListener("click", async () => {
      const ok = await browser.runtime.sendMessage({
        type: "downloadUrl", url: m.url, referer: tab.url, title: tab.title,
        kind: m.kind === "stream" ? "media" : "file",
      });
      toast(ok ? "Sent to WHDM." : "The app is not running.", ok);
    });
    li.append(kind, name, size, btn);
    ul.appendChild(li);
  }
}

$("pageVideo").addEventListener("click", async () => {
  const ok = await browser.runtime.sendMessage({ type: "pageVideo", tab });
  toast(ok ? "Sent to WHDM – choose the quality in the app." : "The app is not running.", ok);
});

$("pageAudio").addEventListener("click", async () => {
  const ok = await browser.runtime.sendMessage({ type: "pageVideo", tab, audioFormat: "mp3" });
  toast(ok ? "Sent to WHDM as MP3." : "The app is not running.", ok);
});

$("pageUrl").addEventListener("click", async () => {
  const ok = await browser.runtime.sendMessage({ type: "downloadUrl", url: tab.url, referer: tab.url, title: tab.title });
  toast(ok ? "Sent to WHDM." : "The app is not running.", ok);
});

$("allLinks").addEventListener("click", async () => {
  try {
    const ok = await browser.runtime.sendMessage({ type: "allLinks", tab });
    toast(ok ? "Links sent – pick which to download in the app." : "The app is not running.", ok);
  } catch (e) {
    toast("Cannot read links on this page.", false);
  }
});

$("intercept").addEventListener("change", (e) => browser.storage.local.set({ intercept: e.target.checked }));
$("options").addEventListener("click", () => { browser.runtime.openOptionsPage(); window.close(); });

init();
