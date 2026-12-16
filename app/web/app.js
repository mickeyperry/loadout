"use strict";
/* Loadout UI. Talks to the C# host through chrome.webview; uses a mock when opened in a plain browser. */

const $ = (s, r = document) => r.querySelector(s);
const $$ = (s, r = document) => [...r.querySelectorAll(s)];
const esc = s => String(s ?? "").replace(/[&<>"]/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;" }[c]));
const sleep = ms => new Promise(r => setTimeout(r, ms));
const svg = (inner, cls = "") => `<svg class="${cls}" viewBox="0 0 48 48" aria-hidden="true">${inner}</svg>`;
const APPS = {
  ae: ["Ae", "After Effects"], ps: ["Ps", "Photoshop"], pr: ["Pr", "Premiere Pro"],
  vst: ["VST", "Music software"],
  gd: ['<svg viewBox="0 0 24 24" stroke="none"><path d="M8.2 3h7.6l6.2 10.8h-7.6z" fill="#ffc84a"/><path d="M8.2 3 2 13.8l3.8 6.6L12 9.6z" fill="#1fa463"/><path d="M5.8 20.4h12.4l3.8-6.6H9.6z" fill="#4688f4"/></svg>', "Google Drive"],
  win: ['<svg viewBox="0 0 24 24" fill="currentColor" stroke="none"><path d="M3 5.5l7.5-1v7H3zM11.5 4.4L21 3v8.5h-9.5zM3 12.5h7.5v7L3 18.5zM11.5 12.5H21V21l-9.5-1.4z"/></svg>', "Windows"],
};
const badges = list => `<span class="apps">${(list || []).map(a => APPS[a] ? `<span class="appb app-${a}" title="${APPS[a][1]}">${APPS[a][0]}</span>` : "").join("")}</span>`;
const CHECK = '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M4 12.5l5 5L20 6.5"/></svg>';
const CROSS = '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M6 6l12 12M18 6L6 18"/></svg>';

/* ---------------- bridge ---------------- */
const host = window.chrome && window.chrome.webview;
const pending = new Map();
let seq = 0;
const onLog = [];

function call(cmd, extra = {}) {
  if (!host) return mock(cmd, extra);
  return new Promise((resolve, reject) => {
    const id = ++seq;
    pending.set(id, { resolve, reject });
    host.postMessage(Object.assign({ id, cmd }, extra));
  });
}
if (host) host.addEventListener("message", e => {
  const m = e.data;
  if (m.reply !== undefined) {
    const p = pending.get(m.reply); if (!p) return;
    pending.delete(m.reply);
    m.ok ? p.resolve(m.data) : p.reject(new Error(m.error));
  } else if (m.event === "log") onLog.forEach(f => f(m.tool, m.line));
  else if (m.event === "select" && byId(m.tool)) select(m.tool);
  else if (m.event === "states" && !working.size) {
    if (m.tools) { tools = m.tools; if (!byId(sel)) sel = tools[0].id; renderFilters(); renderGrid(); }
    states = m.states; tools.forEach(t => paintSlot(t.id)); renderHud(); renderInspect(); }
  else if (m.event === "selfupdate") toast(`Loadout ${m.version} is out`, "Click here to update and restart", false, () => call("selfupdate").catch(e => toast("Loadout didn't update", e.message, true)));
});

/* Sample data for opening index.html in a plain browser (python -m http.server in app/). */
const mockLib = { versions: ["2027", "2026"], version: "2027", folders: [
  { id: "f1", name: "AE scripts", path: "D:\\Work\\AE scripts", kind: "ae", items: [
    { id: "a", name: "Deep Blur", version: "2.1", kind: "plugin", status: "different", where: "Plug-ins\\DeepBlur", ours: true, file: "DeepBlur_2.1.zip", admin: true },
    { id: "b", name: "Layer Renamer", kind: "panel", status: "none", switchable: true, file: "LayerRenamer.jsx" },
    { id: "c", name: "Light sweep", kind: "preset", status: "installed", where: "User Presets", ours: true, file: "Light sweep.ffx" }] },
  { id: "f2", name: "Brushes", path: "D:\\Work\\Brushes", kind: "copy", dest: "D:\\Apps\\Brushes", items: [
    { id: "d", name: "Ink set", kind: "copy", status: "none", file: "Ink set" }] }] };
const mockSt = { piecemaker: ["installed", "1.4.1", "1.4.1"], rendergever: ["update", "1.2.0", "1.2.1"], tiktalk: ["installed", "2.1.0", "2.1.0"] };
async function mock(cmd, x) {
  const cat = (await (await fetch("../catalog.json")).json()).tools; cat.forEach(t => mockSt[t.id] = mockSt[t.id] || ["none", null, t.version]);
  const st = () => Object.fromEntries(Object.entries(mockSt).map(([k, v]) => [k, { status: v[0], installed: v[0] !== "none", installedVersion: v[1], latestVersion: v[2] }]));
  if (cmd === "init") return { version: "dev", user: "Preview", tools: cat, states: st(), shortcut: false };
  if (cmd === "states") return st();
  if (cmd === "lib") return mockLib;
  if (cmd === "lib-install" || cmd === "lib-remove") { await sleep(900); const i = mockLib.folders.flatMap(f => f.items).find(i => i.id === x.item); i.status = cmd === "lib-install" ? "installed" : "none"; i.ours = cmd === "lib-install"; i.where = "Plug-ins"; return { text: "Restart After Effects to load it", lib: mockLib }; }
  if (cmd === "pick-folder") return "D:\\Work\\New folder";
  if (cmd === "folder-add") { mockLib.folders.push({ id: "n" + Date.now(), name: "New folder", path: x.path, kind: x.kind, dest: x.dest, items: [] }); return mockLib; }
  if (cmd === "folder-forget") { mockLib.folders = mockLib.folders.filter(f => f.id !== x.folder); return mockLib; }
  if (cmd === "install" || cmd === "uninstall") {
    for (const l of ["Copying files to your account...", "Registering...", "Done."]) { await sleep(600); onLog.forEach(f => f(x.tool, l)); }
    const s = mockSt[x.tool]; if (cmd === "install") { s[0] = "installed"; s[1] = s[2]; } else { s[0] = "none"; s[1] = null; }
    return { error: null, state: st()[x.tool] };
  }
  return true;
}

/* ---------------- state ---------------- */
let tools = [], states = {}, sel = null;
const working = new Set();
const byId = id => tools.find(t => t.id === id);

function info(t) {
  const s = states[t.id] || {};
  if (working.has(t.id)) return { cls: "on", text: "EQUIPPING", act: "busy" };
  switch (s.status) {
    case "installed": case "newer": return { cls: "on", text: "EQUIPPED", act: t.launch ? "launch" : "done", on: true };
    case "update": return { cls: "upd", text: "UPDATE READY", act: "update", on: true };
    default: return { cls: "", text: "NOT EQUIPPED", act: "install" };
  }
}
const counts = () => {
  let eq = 0, up = 0;
  tools.forEach(t => { const i = info(t); if (i.on || i.act === "busy") eq++; if (i.act === "update") up++; });
  return { eq, up, todo: up };
};

/* ---------------- filters ---------------- */
const CATS = { all: "All", ae: "After Effects", pr: "Premiere", music: "Music", win: "Windows" };
let cat = "all";
const shown = () => tools.filter(t => cat === "all" || (t.cat || []).includes(cat));
function renderFilters() {
  $("#filters").innerHTML = Object.entries(CATS).map(([k, n]) => {
    const c = k === "all" ? tools.length : tools.filter(t => (t.cat || []).includes(k)).length;
    return c ? `<button role="radio" aria-checked="${k === cat}" class="${k === cat ? "on" : ""}" data-cat="${k}">${n} ${c}</button>` : "";
  }).join("");
}
$("#toFolders").addEventListener("click", () => $("#lib").scrollIntoView({ behavior: "smooth" }));
$("#filters").addEventListener("click", e => {
  const b = e.target.closest("[data-cat]"); if (!b) return;
  cat = b.dataset.cat; renderFilters(); renderGrid();
  if (!shown().some(t => t.id === sel)) select(shown()[0].id);
});

/* ---------------- render: slots ---------------- */
function renderGrid() {
  $("#grid").innerHTML = shown().map((t, i) => `
    <button class="slot" data-id="${t.id}" style="animation-delay:${Math.min(.5 + i * .05, 1)}s" aria-label="${esc(t.name)}">
      <span class="br a"></span><span class="br b"></span><span class="scan"></span>
      <div class="slot-top"><span>SLOT ${String(tools.indexOf(t) + 1).padStart(2, "0")}<em class="newtag">NEW</em></span><span>${esc(t.kind)}</span></div>
      <div class="glyph">${svg(t.glyph)}</div>
      <div class="sname">${esc(t.name)}</div>
      <div class="stag">${esc(t.tagline)}</div>
      <div class="sstat"><span class="st"><i></i><span></span></span>${badges(t.apps)}</div>
      <span class="sbar"></span>
    </button>`).join("");
  tools.forEach(t => paintSlot(t.id));
  // after the entrance animation, drop it so state changes don't replay it
  setTimeout(() => $$(".slot").forEach(s => { s.style.animation = "none"; s.style.opacity = 1; }), 1400);
}

function paintSlot(id) {
  const el = $(`.slot[data-id="${id}"]`); if (!el) return;
  const t = byId(id), i = info(t);
  el.classList.toggle("on", !!i.on);
  el.classList.toggle("sel", sel === id);
  el.classList.toggle("working", i.act === "busy");
  const st = el.querySelector(".sstat");
  st.className = "sstat " + i.cls;
  st.querySelector(".st > span").textContent = i.text;
  el.classList.toggle("fresh", i.act === "install");
}

function renderHud() {
  const c = counts(), meter = $("#meter");
  $("#eqN").textContent = c.eq; $("#eqT").textContent = tools.length; $("#upN").textContent = c.up;
  if (meter.children.length !== tools.length) meter.innerHTML = tools.map(() => "<i></i>").join("");
  [...meter.children].forEach((seg, k) => {
    const on = k < c.eq;
    if (on && !seg.classList.contains("on")) { seg.classList.remove("pop"); void seg.offsetWidth; seg.classList.add("pop"); }
    seg.classList.toggle("on", on);
  });
  const b = $("#equipAll"), busy = working.size > 0;
  b.hidden = c.eq === 0; b.disabled = c.todo === 0 && !busy;
  b.classList.toggle("working", busy);
  b.classList.toggle("equipped", c.todo === 0 && !busy);
  b.classList.toggle("lime", c.todo > 0 || busy);
  $("#equipAllText").textContent = busy ? "WORKING…" : c.todo === 0 ? "✓ ALL UP TO DATE" : `UPDATE ALL (${c.todo}) ▸`;
}

/* ---------------- render: inspector ---------------- */
function renderInspect(swap) {
  const t = byId(sel); if (!t) return;
  const i = info(t), s = states[t.id] || {}, n = tools.indexOf(t) + 1;
  const ver = s.status === "update"
    ? `<b>v${esc(s.installedVersion || "?")}</b> → <span class="upd">v${esc(s.latestVersion)}</span>`
    : s.installedVersion ? `INSTALLED <b>v${esc(s.installedVersion)}</b>` : s.latestVersion ? `LATEST <b>v${esc(s.latestVersion)}</b>` : "";
  let main;
  switch (i.act) {
    case "install": main = `<button class="btn lime cut ins-main" data-act="install"><span class="fillbar"></span><span class="t">EQUIP ▸</span></button>`; break;
    case "update": main = `<button class="btn amberbtn cut ins-main" data-act="install"><span class="fillbar"></span><span class="t">UPDATE ▸</span></button>`; break;
    case "busy": main = `<button class="btn lime cut ins-main working"><span class="fillbar"></span><span class="t">EQUIPPING…</span></button>`; break;
    case "launch": main = `<button class="btn equipped cut ins-main" data-act="launch"><span class="t">✓ EQUIPPED · LAUNCH ▸</span></button>`; break;
    case "done": main = `<button class="btn equipped cut ins-main" disabled style="opacity:1"><span class="t">✓ EQUIPPED</span></button>`; break;
    default: main = `<button class="btn ghost ins-main" disabled><span class="t">NOT AVAILABLE</span></button>`;
  }
  const term = $("#term"), keepLog = term && term.classList.contains("on") && term.dataset.id === t.id ? term.innerHTML : "";
  $("#inspect").innerHTML = `<div class="ins-body">
    <div class="ins-k">INSPECT · SLOT ${String(n).padStart(2, "0")}</div>
    <div class="ins-art stage" id="stage" title="Watch the demo">
      <span class="watch">▶ WATCH DEMO</span>
    </div>
    <div class="ins-apps">${badges(t.apps)}<div class="ins-meta">${esc(t.kind)} · ${esc(t.app.toUpperCase())}</div></div>
    <h2 class="ins-name">${esc(t.name)}${i.on ? `<span class="stamp ${i.act === "update" ? "amb" : ""} ${swap === "stamp" ? "go" : ""}">${i.act === "update" ? "UPDATE" : "EQUIPPED"}</span>` : ""}</h2>
    <div class="ins-ver">${ver}</div>
    <p class="ins-desc">${esc(t.description)}</p>
    <div class="ins-h">PERKS</div>
    <div class="perks">${t.features.map(f => `<div class="perk">${esc(f)}</div>`).join("")}</div>
    <div class="ins-h">HOW TO USE</div>
    <div class="steps">${t.howto.map((h, k) => `<div class="step"><b>0${k + 1}</b>${esc(h)}</div>`).join("")}</div>
    ${t.needs ? `<div class="needs">${esc(t.needs)}</div>` : ""}
    </div><div class="ins-foot">
    ${main}
    <div class="term ${keepLog ? "on" : ""}" id="term" data-id="${t.id}">${keepLog}</div>
    <div class="ins-row">
      <button class="btn ghost" data-act="page">GITHUB PAGE</button>
      ${s.installed && i.act !== "busy" ? `<button class="btn ghost danger" data-act="uninstall">UNEQUIP</button>` : ""}
    </div></div>`;
  mountDemo($("#stage"), t.id);
}

function select(id) {
  if (sel === id) return;
  const prev = sel; sel = id;
  if (prev) paintSlot(prev);
  paintSlot(id); renderInspect(true);
}

/* ---------------- actions ---------------- */
async function run(id, action) {
  if (working.has(id)) return false;
  const t = byId(id);
  working.add(id); paintSlot(id); renderHud(); if (sel === id) renderInspect();
  const term = $("#term");
  if (sel === id && term) { term.innerHTML = ""; term.classList.add("on"); term.dataset.id = id; }
  let ok = false, msg = "";
  try {
    const r = await call(action, { tool: id });
    states[id] = r.state;
    ok = action === "install" ? r.state.installed && r.state.status !== "update" : !r.state.installed;
    if (!ok) msg = r.error || "It didn't finish. Close the tool's app and try again.";
  } catch (e) { msg = e.message; }
  working.delete(id);
  paintSlot(id); renderHud();
  if (sel === id) renderInspect(ok && action === "install" ? "stamp" : false);
  const slot = $(`.slot[data-id="${id}"]`);
  if (ok && action === "install") {
    if (slot) { slot.classList.remove("flash"); void slot.offsetWidth; slot.classList.add("flash"); }
    toast(`${t.name} equipped`, t.restart ? `Restart ${t.restart} to load it` : "Ready on your account");
  } else if (ok) toast(`${t.name} unequipped`, "Equip it again any time");
  else {
    const b = sel === id ? $(".ins-main") : slot;
    if (b) { b.classList.add("shake"); setTimeout(() => b.classList.remove("shake"), 450); }
    toast(`${t.name} failed`, msg, true);
  }
  return ok;
}

async function updateAll() {
  for (const t of tools.filter(x => info(x).act === "update")) {
    select(t.id);
    const slot = $(`.slot[data-id="${t.id}"]`); if (slot) slot.scrollIntoView({ behavior: "smooth", block: "nearest" });
    await run(t.id, "install");
    await sleep(300);
  }
}

onLog.push((id, line) => {
  const term = $("#term");
  if (!term || sel !== id) return;
  term.classList.add("on");
  const d = document.createElement("div"); d.textContent = line; term.appendChild(d);
  term.scrollTop = term.scrollHeight;
});

/* ---------------- events ---------------- */
document.addEventListener("click", e => {
  const w = e.target.closest("[data-win]"); if (w) { call(w.dataset.win); if (w.dataset.win === "max") document.body.classList.toggle("maxed"); return; }
  if (e.target.closest("#stage") && sel) { openTheater(sel); return; }
  const a = e.target.closest("[data-act]");
  if (a && sel) {
    const act = a.dataset.act;
    if (act === "install") run(sel, "install");
    else if (act === "uninstall") {
      if (!a.dataset.armed) { a.dataset.armed = 1; a.textContent = "CONFIRM?"; setTimeout(() => { if (a.isConnected) { delete a.dataset.armed; a.textContent = "UNEQUIP"; } }, 3000); }
      else run(sel, "uninstall");
    }
    else if (act === "launch") { call("launch", { tool: sel }); toast(`Launching ${byId(sel).name}`, ""); }
    else if (act === "page") call("page", { tool: sel });
    return;
  }
  const slot = e.target.closest(".slot"); if (slot) select(slot.dataset.id);
});
document.addEventListener("keydown", e => {
  if (!["ArrowRight", "ArrowLeft", "ArrowDown", "ArrowUp"].includes(e.key) || !tools.length) return;
  if (e.target.closest(".sheet, .lib, .filters")) return;
  const list = shown(), k = list.findIndex(t => t.id === sel), d = e.key === "ArrowRight" || e.key === "ArrowDown" ? 1 : -1;
  const next = list[(k + d + list.length) % list.length];
  select(next.id); $(`.slot[data-id="${next.id}"]`).focus({ preventScroll: false });
  e.preventDefault();
});
$("#equipAll").addEventListener("click", updateAll);
let installed = false, autostart = false;
$("#pin").addEventListener("click", async () => {
  if (!installed) { if (await call("shortcut")) { pinned(); toast("Pinned", "Search \"Loadout\" in Start any time"); } return; }
  autostart = await call("autostart", { on: !autostart }); pinned();
  toast(autostart ? "Starts with Windows" : "Won't start with Windows", autostart ? "Quietly in the tray, checking for tool updates" : "Open it from the Start menu when you need it");
});
function pinned() {
  if (installed) { $("#pinText").textContent = autostart ? "✓ STARTS WITH WINDOWS" : "START WITH WINDOWS"; $("#pin").classList.toggle("on", autostart); }
  else { $("#pinText").textContent = "✓ IN START MENU"; $("#pin").classList.add("on"); }
}

$$(".drag").forEach(el => {
  el.addEventListener("mousedown", e => { if (e.button === 0 && e.detail === 1) call("drag"); });
  el.addEventListener("dblclick", () => { call("max"); document.body.classList.toggle("maxed"); });
});
$$(".edge").forEach(el => el.addEventListener("mousedown", e => { if (e.button === 0) call("resize", { edge: +el.dataset.edge }); }));

function toast(title, sub, err, onClick) {
  const el = document.createElement("div");
  el.className = "toast" + (err ? " err" : "") + (onClick ? " click" : "");
  if (onClick) el.addEventListener("click", () => { onClick(); el.remove(); });
  el.innerHTML = `${err ? CROSS : CHECK}<div><b>${esc(title)}</b>${sub ? `<small>${esc(sub)}</small>` : ""}</div>`;
  $("#toasts").appendChild(el);
  setTimeout(() => { el.classList.add("out"); setTimeout(() => el.remove(), 350); }, err ? 6500 : 3800);
}

/* ---------------- my folders ---------------- */
let lib = null, libVer = null, libBusy = null; const libAs = {};
try { libVer = localStorage.getItem("loadout.ae"); } catch (e) { }
const KINDS = { plugin: "PLUG-IN", installer: "INSTALLER", panel: "PANEL", script: "SCRIPT", preset: "PRESET", copy: "FILES", other: "FILE" };
const GOES = { plugin: "Plug-ins", panel: "Scripts\\ScriptUI Panels", script: "Scripts", preset: "User Presets" };

const libItem = id => lib.folders.flatMap(f => f.items).find(i => i.id === id);

async function loadLib() {
  if (libBusy) return;
  try { const l = await call("lib", { version: libVer }); if (!libBusy) { lib = l; libVer = l.version; renderLib(); } }
  catch (e) { if (!lib) $("#libRows").innerHTML = `<div class="fold-none">${esc(e.message)}</div>`; }
}
function libRow(i, f) {
  const kind = i.switchable && libAs[i.id] || i.kind, on = i.status === "installed", busy = libBusy === i.id;
  const line = i.note || (on ? `In ${i.where}` : i.status === "different" ? `A different version is in ${i.where || "After Effects"}` : i.status === "noae" ? "After Effects isn't on this PC"
    : kind === "copy" ? `Goes to ${f.dest}` : kind === "installer" ? "Has its own installer, Loadout starts it for you" : `Goes to ${GOES[kind]}${i.admin ? ", Windows asks for admin" : ""}`);
  const btn = busy ? `<button class="btn lime working" disabled><span class="fillbar"></span><span class="t">${kind === "installer" ? "RUNNING…" : "WORKING…"}</span></button>`
    : i.status === "other" ? `<button class="btn ghost" data-lib="show">SHOW FILE</button>` : i.status === "noae" ? ""
    : on ? (i.ours ? `<button class="btn ghost danger" data-lib="remove">REMOVE</button>` : "") + `<span class="lib-ok">✓ INSTALLED</span>`
    : `${i.ours ? `<button class="btn ghost danger" data-lib="remove">REMOVE</button>` : ""}<button class="btn ${i.status === "different" ? "amberbtn" : "lime"}" data-lib="install">${i.status === "different" ? "REPLACE" : kind === "installer" ? "RUN INSTALLER" : "INSTALL"}</button>`;
  return `<div class="lib-row ${on ? "on" : ""}" data-item="${esc(i.id)}"><span class="lib-k k-${kind}">${KINDS[kind]}</span>
    <div class="lib-t"><b title="${esc(i.file)}">${esc(i.name)}${i.version ? `<em>${esc(i.version)}</em>` : ""}</b><small>${esc(line)}${i.switchable && !busy ? `<button data-lib="switch">${kind === "panel" ? "Install as a script" : "Install as a panel"}</button>` : ""}</small></div>
    <div class="lib-b">${btn}</div></div>`;
}
function renderLib() {
  const ae = lib.folders.some(f => f.kind === "ae");
  $("#libVers").innerHTML = ae && lib.versions.length > 1 ? lib.versions.map(v => `<button role="radio" aria-checked="${v === lib.version}" class="${v === lib.version ? "on" : ""}" data-lib-ver="${esc(v)}">AE ${esc(v)}</button>`).join("") : "";
  $("#libRows").innerHTML = lib.folders.map(f => `<div class="fold" data-folder="${esc(f.id)}">
    <div class="fold-head"><div class="fold-t"><b>${esc(f.name)}</b><small>${esc(f.path)}${f.kind === "copy" ? ` → ${esc(f.dest)}` : " → After Effects"}</small></div>
      <button class="btn ghost" data-lib="open">OPEN</button><button class="btn ghost danger" data-lib="forget">TAKE OFF LIST</button></div>
    ${f.error ? `<div class="fold-none">${esc(f.error)}</div>` : f.items.length ? f.items.map(i => libRow(i, f)).join("") : `<div class="fold-none">${f.kind === "ae" ? "No After Effects files in it yet. Drop in an .aex, .jsx, .jsxbin, .ffx or a zip." : "It's empty. Anything you put in it shows up here."}</div>`}
  </div>`).join("") || `<div class="fold-none">No folders yet. Add one and its files show up here, ready to install.</div>`;
}

/* ---------------- add a folder ---------------- */
let sheetDone = null;
function ask(path) {
  $("#sheetPath").textContent = path; $("#sheet").classList.add("on"); $("#sheet").setAttribute("aria-hidden", "false"); $(".choice").focus();
  return new Promise(r => sheetDone = r);
}
function closeSheet(kind) { if (!sheetDone) return; $("#sheet").classList.remove("on"); $("#sheet").setAttribute("aria-hidden", "true"); const f = sheetDone; sheetDone = null; f(kind); }
$("#sheet").addEventListener("click", e => { const b = e.target.closest("[data-kind]"); if (b) closeSheet(b.dataset.kind); else if (e.target.id === "sheet") closeSheet("cancel"); });
document.addEventListener("keydown", e => { if (e.key === "Escape") closeSheet("cancel"); });
async function addFolder() {
  try {
    const path = await call("pick-folder", { title: "Pick the folder with your files" }); if (!path) return;
    const kind = await ask(path); if (kind === "cancel") return;
    let dest = null;
    if (kind === "copy" && !(dest = await call("pick-folder", { title: "Where should the files go?" }))) return;
    lib = await call("folder-add", { path, kind, dest, version: libVer }); renderLib(); toast("Folder added", path);
  } catch (e) { toast("Folder not added", e.message, true); }
}
async function libRun(id, cmd) {
  if (libBusy || working.size) { toast("One at a time", "Another install is still running", true); return; }
  const it = libItem(id);
  libBusy = id; renderLib();
  try {
    const r = await call(cmd, { item: id, version: lib.version, as: libAs[id] });
    lib = r.lib; toast(it.name + (cmd === "lib-remove" ? " removed" : it.kind === "installer" ? "" : " installed"), r.text);
  } catch (e) { toast(`${it.name}: nothing changed`, e.message, true); }
  libBusy = null; renderLib();
}
$("#lib").addEventListener("click", e => {
  const v = e.target.closest("[data-lib-ver]");
  if (v) { libVer = v.dataset.libVer; try { localStorage.setItem("loadout.ae", libVer); } catch (x) { } loadLib(); return; }
  const b = e.target.closest("[data-lib]"); if (!b) return;
  const row = b.closest(".lib-row"), id = row && row.dataset.item, act = b.dataset.lib, fold = b.closest(".fold");
  if (act === "add") addFolder();
  else if (act === "forget") call("folder-forget", { folder: fold.dataset.folder, version: libVer }).then(l => { lib = l; renderLib(); toast("Taken off the list", "Your files and what you installed stay where they are"); }, x => toast("Nothing changed", x.message, true));
  else if (act === "open") call("lib-open", { folder: fold.dataset.folder }).catch(x => toast("Can't open it", x.message, true)); else if (act === "show") call("lib-open", { item: id });
  else if (act === "switch") { const i = libItem(id); libAs[id] = (libAs[id] || i.kind) === "panel" ? "script" : "panel"; renderLib(); }
  else libRun(id, "lib-" + act);
});

/* ---------------- demo theater ---------------- */
function openTheater(id) {
  const t = byId(id), fr = $("#tframe");
  fr.querySelectorAll(".scene").forEach(s => s.remove());
  const k = Math.min(1.6, (innerWidth - 120) / 640, (innerHeight - 170) / 360);
  fr.style.width = 640 * k + "px"; fr.style.height = 360 * k + "px";
  $("#ttitle").textContent = t.name;
  mountDemo(fr, id, { width: 640 * k });
  fr.classList.remove("paused");
  $("#theater").classList.add("on"); $("#theater").setAttribute("aria-hidden", "false");
}
function closeTheater() { $("#theater").classList.remove("on"); $("#theater").setAttribute("aria-hidden", "true"); }
$("#tclose").addEventListener("click", e => { e.stopPropagation(); closeTheater(); });
$("#theater").addEventListener("click", e => { if (e.target.id === "theater") closeTheater(); });
$("#tframe").addEventListener("click", e => { e.stopPropagation(); $("#tframe").classList.toggle("paused"); });
document.addEventListener("keydown", e => { if (e.key === "Escape") closeTheater(); });

/* ---------------- themes ---------------- */
function setTheme(name, animate, save) {
  if (animate) { document.body.classList.add("swap"); setTimeout(() => document.body.classList.remove("swap"), 500); }
  document.documentElement.dataset.theme = name;
  $$("[data-theme-pick]").forEach(b => b.classList.toggle("on", b.dataset.themePick === name));
  if (save) try { localStorage.setItem("loadout.theme.v2", name); } catch (e) { }
}
$$("[data-theme-pick]").forEach(b => b.addEventListener("click", () => setTheme(b.dataset.themePick, true, true)));
setTheme((() => { try { return localStorage.getItem("loadout.theme.v2"); } catch (e) { return null; } })() || "bone");

/* ---------------- boot ---------------- */
(async () => {
  try {
    const d = await call("init");
    tools = d.tools; states = d.states;
    $("#user").textContent = (d.user || "there").toUpperCase();
    $("#ver").textContent = `MICKEY PERRY · v${d.version}`;
    installed = !!d.installed; autostart = !!d.autostart;
    if (installed || d.shortcut) pinned();
    sel = (byId(d.select) || tools.find(t => ["install", "update"].includes(info(t).act)) || tools[0]).id;
    renderFilters(); renderGrid(); renderHud(); renderInspect(true); loadLib();
    // preview hooks: #theme=ice&sel=warp&demo=1&t=3.2 (used for screenshots)
    const q = new URLSearchParams(location.hash.slice(1));
    if (q.get("theme")) setTheme(q.get("theme"));
    if (q.get("sel") && byId(q.get("sel"))) select(q.get("sel"));
    if (q.get("demo")) openTheater(sel);
    if (q.get("t")) setTimeout(() => document.querySelectorAll(".scene *").forEach(el => { el.style.animationDelay = `calc(${-q.get("t")}s + ${getComputedStyle(el).animationDelay})`; el.style.animationPlayState = "paused"; }), 50);
    addEventListener("focus", async () => {
      loadLib();
      if (working.size) return;
      try { states = await call("states"); tools.forEach(t => paintSlot(t.id)); renderHud(); renderInspect(); } catch (e) { }
    });
  } catch (e) {
    $("#grid").innerHTML = `<div class="slot" style="opacity:1"><div class="sname">Can't read the tool list</div><div class="stag">${esc(e.message)}</div></div>`;
  }
})();
