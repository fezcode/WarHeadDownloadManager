"use strict";
// Injected by "Download selected links": links inside the selection, plus addresses typed in it.
(() => {
  const sel = getSelection();
  if (!sel || sel.rangeCount === 0) return [];
  const frag = sel.getRangeAt(0).cloneContents();
  const links = [...frag.querySelectorAll("a[href]")].map((a) => ({ url: new URL(a.getAttribute("href"), location.href).href }));
  const typed = sel.toString().match(/https?:\/\/[^\s"'<>]+/g) || [];
  return links.concat(typed.map((url) => ({ url })));
})();
