"use strict";
/* Looping demo scenes, one per tool id. Each returns the inner HTML of a 640x360 .scene. */
const WT = t => `<div class="wt"><i></i><i></i><i></i><span style="margin-left:6px">${t}</span></div>`;
const CAPS = (a, b, c) => `<div class="caps"><div class="c1"><b>01</b>${a}</div><div class="c2"><b>02</b>${b}</div><div class="c3"><b>03</b>${c}</div></div><div class="progress"></div>`;

const DEMOS = {
  piecemaker: () => `
    <div class="grid-bg"></div>
    <div class="win psd">${WT("poster.psd · Photoshop")}</div>
    <div class="win ae">${WT("poster · After Effects")}
      ${["Background", "Panel", "Title text", "Button"].map((n, i) => `<div class="row" style="top:${36 + i * 46}px;animation-delay:${i * .12}s">${n}<u></u></div>`).join("")}
    </div>
    <div class="ly l1" style="--dx:330px;--dy:3px;--s:.15;animation-delay:0s"></div>
    <div class="ly l2" style="--dx:300px;--dy:26px;--s:.2;animation-delay:.12s"></div>
    <div class="ly l3" style="--dx:282px;--dy:66px;--s:.26;animation-delay:.24s"></div>
    <div class="ly l4" style="--dx:270px;--dy:35px;--s:.3;animation-delay:.36s"></div>
    <div class="scan-psd"></div>
    ${CAPS("Pick a PSD", "Every layer is cut out as its own PNG", "Rebuilt in After Effects, ready to animate")}`,

  pasteimage: () => `
    <div class="grid-bg"></div>
    <div class="win web">${WT("browser · Figma · anywhere")}</div>
    <div class="img"></div>
    <div class="key k1"><span>Ctrl</span><span>C</span></div>
    <div class="win ae">${WT("Comp 1 · After Effects")}<div class="view"></div><div class="lrow"><span style="color:var(--acc)">■</span>Pasted / pasted_001.png</div></div>
    <div class="ghost"></div>
    <div class="key k2"><span>Alt</span><span>Shift</span><span>V</span></div>
    ${CAPS("Copy any image", "Alt+Shift+V in After Effects", "Saved as PNG and placed in your comp")}`,

  warp: () => `
    <div class="grid-bg"></div>
    <div class="win chat">${WT("#project-chat")}
      <div class="msg"><b>Sam</b><span>the new designs are up 👇</span><u>drive.google.com/drive/folders/1hG…</u></div>
    </div>
    <div class="ctx"><i>Open link</i><i class="hl">Copy link</i><i>Copy text</i></div>
    <div class="card"><div class="ci"></div><b>Open folder: Poster</b><span>G:\\My Drive\\Design\\Poster</span><u>Open in Explorer</u></div>
    <div class="win exp">${WT("Poster")}
      <div class="crumbs">G: › My Drive › Design › Poster</div>
      ${["Poster.psd", "Logo.psd", "Icons", "Exports"].map((n, i) => `<div class="file" style="top:${74 + i * 30}px;animation-delay:${i * .06}s"><i class="${i > 1 ? "fo" : "ps"}"></i>${n}</div>`).join("")}
    </div>
    <div class="cursor"></div>
    ${CAPS("Right-click a Drive link, Copy link", "Warp pops up with the folder on G:", "One click: you're there in Explorer")}`,

  rendergever: () => `
    <div class="grid-bg"></div>
    <div class="win ae">${WT("Adobe After Effects - Poster_V03.aep")}
      <div class="comp"><i></i></div>
      ${[0, 1, 2, 3].map(n => `<div class="ly" style="top:${196 + n * 20}px"><b style="left:${20 + n * 34}px;width:${300 - n * 40}px"></b></div>`).join("")}<div class="ph"></div>
    </div>
    <div class="keys">${["Ctrl", "Alt", "Shift", "Q"].map(k => `<kbd>${k}</kbd>`).join("")}</div>
    <div class="prog"><em>RenderGever</em><b>Poster_V03.aep</b><span class="s1">Comp 1 of 2: Main comp</span><span class="s2">Done. 2 comps rendered</span><div class="track"><i></i></div><u>Open folder</u></div>
    ${CAPS("Press your hotkey in After Effects", "It renders in the background, you keep animating", "Done: open the folder in one click")}`,
};

/* Tools without a scene of their own get a title card built from the catalog. */
const CARD = t => `
    <div class="grid-bg"></div>
    <div class="ring"></div><div class="ring r2"></div>
    <div class="gl"><svg viewBox="0 0 48 48">${t.glyph}</svg></div>
    <div class="nm">${esc(t.name)}</div>
    ${CAPS(...[0, 1, 2].map(i => esc(t.howto[i] || "")))}`;

/* Mount a scene into a container and keep it scaled to the container's width. */
function mountDemo(container, id, opts = {}) {
  const make = DEMOS[id] || (() => CARD(byId(id)));
  const sc = document.createElement("div");
  sc.className = "scene " + ({ piecemaker: "pm", pasteimage: "pi", warp: "wp", rendergever: "rg" }[id] || "cd");
  sc.innerHTML = make();
  container.appendChild(sc);
  const fit = () => {
    const w = opts.width || container.clientWidth;
    sc.style.transform = `scale(${w / 640})`;
  };
  fit();
  if (!opts.width) new ResizeObserver(fit).observe(container);
  return sc;
}
