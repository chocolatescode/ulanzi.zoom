// Ulanzi Studio plugin: sterowanie Zoomem przez Windows UI Automation (helper ZoomBridge.exe).
// Bez skrótów klawiszowych — okno Zoom nie musi być aktywne. Ikony przycisków pokazują stan spotkania.
const { spawn } = require("child_process");
const fs = require("fs");
const path = require("path");
const readline = require("readline");
const WebSocket = require("ws");

const UUID = "com.ulanzi.ulanzistudio.zoomctl";
const [address = "127.0.0.1", port = "3906"] = process.argv.slice(2);
const ROOT = path.join(__dirname, "..");
const LOG = path.join(ROOT, "plugin.log");
const HELPER = path.join(ROOT, "helper", "ZoomBridge.exe");
// Stan przychodzi z helpera (tryb "watch": zmiany wysyłane same, ~0,3 s). Odpytywanie tylko jako zabezpieczenie.
const SAFETY_POLL_MS = 15000;

function log(msg) {
  try {
    if (fs.existsSync(LOG) && fs.statSync(LOG).size > 512 * 1024) fs.renameSync(LOG, LOG + ".old");
    fs.appendFileSync(LOG, `${new Date().toISOString()} ${msg}\n`);
  } catch {}
}

// ---------- ikony ----------
const iconCache = new Map();
function icon(name) {
  if (!iconCache.has(name)) {
    try { iconCache.set(name, "data:image/png;base64," + fs.readFileSync(path.join(ROOT, "images", "keys", name + ".png")).toString("base64")); }
    catch (e) { log(`brak ikony ${name}: ${e.message}`); iconCache.set(name, null); }
  }
  return iconCache.get(name);
}

// ---------- akcje ----------
// cmd(settings) -> polecenie dla helpera; img(state, settings, entry) -> nazwa ikony
const inMeeting = (s) => s && s.meeting;
const ACTIONS = {
  mic: {
    cmd: (o) => ({ toggle: "mute_toggle", mute: "mute", unmute: "unmute" }[o.mode] || "mute_toggle"),
    img: (s) => !inMeeting(s) || !s.audio ? "mic_idle" : s.audio === "muted" ? "mic_muted" : s.audio === "none" ? "mic_none" : "mic_on",
  },
  cam: {
    cmd: (o) => ({ toggle: "video_toggle", on: "video_on", off: "video_off" }[o.mode] || "video_toggle"),
    img: (s) => !inMeeting(s) || !s.video ? "cam_idle" : s.video === "off" ? "cam_off" : "cam_on",
  },
  share: {
    cmd: (o) => `share_toggle ${parseInt(o.screen, 10) || 0}`,
    img: (s) => !inMeeting(s) ? "share_idle" : s.sharing ? "share_on" : "share_off",
  },
  // Poza spotkaniem ten sam przycisk rozpoczyna nowe spotkanie.
  leave: {
    cmd: (o) => (!inMeeting(lastState) ? "start" : o.mode === "end_all" ? "end_all" : "leave"),
    img: (s, o) => (!inMeeting(s) ? "start" : o.mode === "end_all" ? "end_all" : "leave"),
  },
  hand: {
    cmd: () => "hand_toggle",
    // Podczas udostępniania Zoom nie pokazuje przycisku ręki — zostawiamy ostatni znany stan.
    img: (s, o, e) => !inMeeting(s) ? "hand_idle" : s.hand === true ? "hand_up" : s.hand === false ? "hand_down" : e.lastImg || "hand_down",
  },
  react: {
    cmd: (o) => `react ${parseInt(o.reaction, 10) || 5}`,
    img: (s, o) => `react_${parseInt(o.reaction, 10) || 5}`,
  },
  muteall: { cmd: () => "mute_all", img: () => "mute_all" },
  record: {
    cmd: () => "record_toggle",
    img: (s) => !inMeeting(s) ? "rec_idle" : s.recording ? "rec_on" : "rec_off",
  },
  participants: { cmd: () => "participants", img: () => "participants" },
  chat: { cmd: () => "chat", img: () => "chat" },
  fullscreen: { cmd: () => "fullscreen", img: (s) => (inMeeting(s) && s.fullscreen ? "full_on" : "full_off") },
  view: {
    cmd: (o) => ({ toggle: "view_toggle", gallery: "view_gallery", speaker: "view_speaker" }[o.mode] || "view_toggle"),
    img: (s, o, e) => {
      if (!inMeeting(s)) return "view_idle";
      if (o.mode === "gallery") return "view_gallery";
      if (o.mode === "speaker") return "view_speaker";
      return s.view === "gallery" ? "view_gallery" : s.view === "speaker" ? "view_speaker" : e.lastImg || "view_idle";
    },
  },
  show: { cmd: () => "show", img: () => "show" },
  custom: {
    cmd: (o) => (o.pattern ? `click ${o.pattern}` : null),
    img: () => "custom",
    text: (o) => o.label || "",
  },
};
const STATEFUL = new Set(["mic", "cam", "share", "hand", "record", "fullscreen", "view", "leave"]);
const actionOf = (uuid) => String(uuid || "").split(".").pop();

// ---------- helper ZoomBridge.exe ----------
let helper = null, helperRl = null, nextId = 1, restartDelay = 1000;
const pending = new Map(); // id -> {resolve, timer}

function startHelper() {
  if (!fs.existsSync(HELPER)) { log(`brak helpera: ${HELPER}`); return; }
  helper = spawn(HELPER, [], { windowsHide: true, stdio: ["pipe", "pipe", "ignore"] });
  log(`helper start pid=${helper.pid}`);
  helperRl = readline.createInterface({ input: helper.stdout });
  helperRl.on("line", (line) => {
    const sp = line.indexOf(" ");
    const id = Number(line.slice(0, sp));
    if (id === 0) { // stan wypchnięty przez helpera
      try { setState(JSON.parse(line.slice(sp + 1))); } catch {}
      return;
    }
    const p = pending.get(id);
    if (!p) return;
    pending.delete(id); clearTimeout(p.timer);
    try { p.resolve(JSON.parse(line.slice(sp + 1))); } catch { p.resolve({ ok: false, err: "zła odpowiedź" }); }
    restartDelay = 1000;
  });
  helper.on("exit", (code) => {
    log(`helper zakończony (${code}), restart za ${restartDelay} ms`);
    for (const p of pending.values()) { clearTimeout(p.timer); p.resolve({ ok: false, err: "helper zakończony" }); }
    pending.clear(); helper = null;
    setTimeout(startHelper, restartDelay); restartDelay = Math.min(restartDelay * 2, 30000);
  });
  helper.on("error", (e) => log(`helper błąd: ${e.message}`));
  ask("watch").then((r) => log(`watch: ${JSON.stringify(r)}`));
}

function ask(line, timeoutMs = 15000) {
  return new Promise((resolve) => {
    if (!helper || !helper.stdin.writable) return resolve({ ok: false, err: "helper nie działa" });
    const id = nextId++;
    const timer = setTimeout(() => { pending.delete(id); resolve({ ok: false, err: "brak odpowiedzi" }); }, timeoutMs);
    pending.set(id, { resolve, timer });
    helper.stdin.write(`${id} ${line}\n`);
  });
}

// ---------- przyciski ----------
const keys = new Map(); // context -> { uuid, key, actionid, action, opts, active, lastImg }
const ctxOf = (d) => `${d.uuid}___${d.key}___${d.actionid}`;
let lastState = null;

function parseOpts(param) {
  const p = param && typeof param === "object" ? param : {};
  const o = {};
  for (const k of ["mode", "screen", "reaction", "pattern", "label"]) if (p[k] !== undefined && p[k] !== null) o[k] = String(p[k]);
  return o;
}

function upsert(d, param) {
  const ctx = ctxOf(d);
  const e = keys.get(ctx) || { uuid: d.uuid, key: d.key, actionid: d.actionid, action: actionOf(d.uuid), opts: {}, active: true, lastImg: null };
  if (param !== undefined) e.opts = parseOpts(param);
  keys.set(ctx, e);
  return e;
}

function draw(e, force = false) {
  const a = ACTIONS[e.action];
  if (!a || !e.active || !ws || ws.readyState !== WebSocket.OPEN) return;
  const name = a.img(lastState, e.opts, e);
  const text = a.text ? a.text(e.opts) : "";
  const sig = name + "|" + text;
  if (!force && sig === e.lastSig) return;
  const data = icon(name);
  if (!data) return;
  e.lastImg = name; e.lastSig = sig;
  ws.send(JSON.stringify({
    cmd: "state", uuid: UUID, key: "", actionid: "",
    param: { statelist: [{ uuid: e.uuid, key: e.key, actionid: e.actionid, type: 1, data, textData: text, showtext: !!text }] },
  }));
}
const drawAll = (force) => { for (const e of keys.values()) draw(e, force); };

function alertKey(e) {
  if (!ws || ws.readyState !== WebSocket.OPEN) return;
  ws.send(JSON.stringify({ cmd: "showAlert", uuid: e.uuid, key: e.key, actionid: e.actionid }));
}

// ---------- stan ----------
// Po naciśnięciu trzymamy przewidywaną wartość pola, aż Zoom ją potwierdzi albo minie czas —
// inaczej odczyt sprzed zmiany (Zoom przełącza nagrywanie/udostępnianie 1–3 s) cofałby ikonę na chwilę.
const holds = new Map(); // pole -> { value, until }
const HOLD_MS = { recording: 8000, sharing: 8000, view: 4000 };
const FIELD = { mic: "audio", cam: "video", hand: "hand", record: "recording", share: "sharing", fullscreen: "fullscreen", view: "view" };

function applyHolds(s) {
  const now = Date.now();
  for (const [field, h] of holds) {
    if (now > h.until || s[field] === h.value) holds.delete(field); // potwierdzone lub wygasło
    else s[field] = h.value;
  }
  return s;
}

function setState(s, fromHelper = true) {
  if (!s || !s.ok) return;
  s = applyHolds({ ...s });
  const strip = (o) => JSON.stringify(o, (k, v) => (k === "ms" ? undefined : v));
  const changed = strip(s) !== strip(lastState);
  lastState = s;
  if (changed) drawAll();
}

// Natychmiastowa zmiana ikony po naciśnięciu (helper potwierdza lub poprawia stan chwilę później).
function predict(e) {
  const s = lastState && lastState.meeting ? { ...lastState } : null;
  if (!s) return;
  const o = e.opts;
  switch (e.action) {
    case "mic":
      if (s.audio === "none") return;
      s.audio = o.mode === "mute" ? "muted" : o.mode === "unmute" ? "unmuted" : s.audio === "muted" ? "unmuted" : "muted"; break;
    case "cam": s.video = o.mode === "on" ? "on" : o.mode === "off" ? "off" : s.video === "off" ? "on" : "off"; break;
    case "hand": if (s.hand === null || s.hand === undefined) return; s.hand = !s.hand; break;
    case "record": s.recording = !s.recording; break;
    case "fullscreen": s.fullscreen = !s.fullscreen; break;
    case "share":
      if (s.sharing) s.sharing = false; else if ((parseInt(o.screen, 10) || 0) > 0) s.sharing = true; else return;
      break;
    case "view":
      if (o.mode === "gallery" || o.mode === "speaker") s.view = o.mode;
      else if (s.view === "gallery" || s.view === "speaker") s.view = s.view === "gallery" ? "speaker" : "gallery";
      else return;
      break;
    default: return;
  }
  // (przewidywanie nie zmienia stanu spotkania)
  const field = FIELD[e.action];
  if (field) {
    const ms = HOLD_MS[field] || 2500;
    holds.set(field, { value: s[field], until: Date.now() + ms });
    setTimeout(() => poll(false), ms + 300); // po wygaśnięciu uzgodnij z rzeczywistym stanem
  }
  setState(s, false);
}

// ---------- odświeżanie stanu ----------
let polling = false;
async function poll(full = false) {
  if (polling) return;
  const need = [...keys.values()].some((e) => e.active && STATEFUL.has(e.action));
  if (!need && !full) return;
  polling = true;
  try {
    setState(await ask(full ? "state full" : "state"));
  } finally { polling = false; }
}

let busy = Promise.resolve();
function run(e) {
  const a = ACTIONS[e.action];
  if (!a) return;
  const cmd = a.cmd(e.opts);
  if (!cmd) { alertKey(e); return; }
  predict(e);
  // Kolejka: kolejne naciśnięcia wykonują się po kolei.
  busy = busy.then(async () => {
    const r = await ask(`do ${cmd}`, cmd === "start" ? 20000 : 15000);
    log(`${cmd} -> ${JSON.stringify(r).slice(0, 300)}`);
    // Błąd => cofnij przewidywaną ikonę; sukces => krótko potem uzgodnij stan (na wypadek pominiętej zmiany).
    if (!r.ok) { holds.delete(FIELD[e.action]); alertKey(e); poll(true); }
    else setTimeout(() => poll(false), 3000);
  });
}

// ---------- połączenie z Ulanzi Studio ----------
let ws;
function connect() {
  ws = new WebSocket(`ws://${address}:${port}`);

  ws.on("open", () => {
    log(`connected ws://${address}:${port}`);
    ws.send(JSON.stringify({ code: 0, cmd: "connected", uuid: UUID }));
  });

  ws.on("message", (raw) => {
    let d;
    try { d = JSON.parse(raw.toString()); } catch { return; }
    if (!d || (d.code !== undefined && d.cmdType !== "REQUEST")) return;

    // Główny serwis musi odpowiedzieć hostowi na każde polecenie.
    ws.send(JSON.stringify({ cmd: d.cmd, uuid: d.uuid, key: d.key, actionid: d.actionid, code: 0, ...d }));

    if (["add", "setactive", "clear"].includes(d.cmd)) log(`host ${d.cmd} ${actionOf(d.uuid)} key=${d.key} active=${d.active}`);
    try {
      switch (d.cmd) {
        case "add":
        case "paramfromapp":
        case "paramfromplugin":
          draw(upsert(d, d.param), true);
          break;
        case "setactive": {
          const e = upsert(d);
          e.active = d.active === undefined ? true : d.active === true || d.active === "true" || d.active === 1;
          if (e.active) draw(e, true);
          break;
        }
        case "run": {
          const known = keys.get(ctxOf(d));
          const hasParam = d.param && typeof d.param === "object" && Object.keys(d.param).length > 0;
          const e = known && !hasParam ? known : upsert(d, hasParam ? d.param : undefined);
          run(e);
          break;
        }
        case "clear":
          for (const p of Array.isArray(d.param) ? d.param : []) keys.delete(ctxOf(p));
          break;
      }
    } catch (e) {
      log(`error handling ${d.cmd}: ${e.stack || e.message}`);
    }
  });

  ws.on("close", () => { log("disconnected"); setTimeout(connect, 3000); });
  ws.on("error", (e) => log(`ws error: ${e.message}`));
}

log(`start, args: ${process.argv.slice(2).join(" ")}`);
startHelper();
connect();
setInterval(() => poll(false), SAFETY_POLL_MS);
process.on("exit", () => { try { helper && helper.kill(); } catch {} });
