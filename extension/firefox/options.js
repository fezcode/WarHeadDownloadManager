"use strict";

const DEFAULTS = {
  port: 47800,
  intercept: true,
  extensions:
    "zip rar 7z tar gz tgz bz2 xz iso exe msi apk dmg pkg deb rpm appimage " +
    "mp4 mkv webm avi mov wmv flv m4v mpg mpeg 3gp ts " +
    "mp3 m4a aac flac wav ogg opus wma " +
    "pdf epub doc docx xls xlsx ppt pptx bin img torrent",
  minSizeKB: 0,
  sniffMedia: true,
  overlay: true,
};
const $ = (id) => document.getElementById(id);

browser.storage.local.get(DEFAULTS).then((s) => {
  $("port").value = s.port;
  $("intercept").checked = s.intercept;
  $("extensions").value = s.extensions;
  $("minSizeKB").value = s.minSizeKB;
  $("sniffMedia").checked = s.sniffMedia;
  $("overlay").checked = s.overlay;
});

$("save").addEventListener("click", async () => {
  const port = parseInt($("port").value, 10);
  await browser.storage.local.set({
    port: port >= 1024 && port <= 65535 ? port : DEFAULTS.port,
    intercept: $("intercept").checked,
    extensions: $("extensions").value.trim(),
    minSizeKB: Math.max(0, parseInt($("minSizeKB").value, 10) || 0),
    sniffMedia: $("sniffMedia").checked,
    overlay: $("overlay").checked,
  });
  $("saved").textContent = "Saved.";
  setTimeout(() => ($("saved").textContent = ""), 2000);
});
