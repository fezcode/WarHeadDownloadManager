"use strict";
// Injected by "Download all links": every link and media source on the page (or frame).
// The value of the last expression is what tabs.executeScript returns.
(() => {
  const out = [];
  const add = (url, filename) => { if (/^https?:/i.test(url || "")) out.push({ url, filename: filename || undefined }); };
  for (const a of document.querySelectorAll("a[href]")) add(a.href, a.getAttribute("download"));
  for (const m of document.querySelectorAll("video, audio, video source, audio source")) add(m.currentSrc || m.src);
  return out;
})();
