/* STARFORGE Mapper — the map editor of STARFORGE.
 * Maps are real map objects: every tile is a stack of prefabs (a BM type path + the variables set on that
 * instance, DM literals), exactly what a .dmm holds, saved as .sfmap (see Tools/sfmap.py). Machines, consoles,
 * buttons and doors are linked the way BM links them: shared values of id / id_tag / *_tag / network /
 * electrochromatic_id / shuttle_id, which the Link tool sets and the links layer draws.
 */
(function () {
'use strict';

const C = window.SF_CATALOG || { sheets: [], sprites: [], types: {}, areas: {}, smooth: [], variants: {}, dirOrder: [2, 1, 4, 8, 6, 10, 5, 9] };
const DIRI = {}; C.dirOrder.forEach((d, i) => DIRI[d] = i);
const DIRN = { NORTH: 1, SOUTH: 2, EAST: 4, WEST: 8, NORTHEAST: 5, NORTHWEST: 9, SOUTHEAST: 6, SOUTHWEST: 10 };
const SPACE = '/turf/open/space/basic', NOAREA = '/area/space';
const CH = 16;                      // tiles per chunk side
const $ = id => document.getElementById(id);

// ------------------------------------------------------------------ catalog sheets
let sheetsLoaded = 0;
const sheets = C.sheets.map(src => {
  const im = new Image();
  im.onload = () => { sheetsLoaded++; invalidateAll(); refreshList(); };
  im.src = 'catalog/' + src;
  return im;
});

// ------------------------------------------------------------------ the map model
let M = null;               // {name, width, height, source, prefabs: [{type, vars}], tiles: [[pid, ...]]}
let pkey = new Map();
let pinfoCache = [];
let dirty = false;

function keyOf(type, vars) {
  const ks = Object.keys(vars).sort();
  return type + '\u0001' + ks.map(k => k + '=' + vars[k]).join('\u0002');
}
function intern(type, vars) {
  vars = vars || {};
  const k = keyOf(type, vars);
  let id = pkey.get(k);
  if (id === undefined) {
    id = M.prefabs.length;
    M.prefabs.push({ type, vars: Object.assign({}, vars) });
    pkey.set(k, id);
  }
  return id;
}

function loadSfmap(o) {
  if (o.format !== 'starforge-map') throw new Error('это не карта STARFORGE (.sfmap)');
  M = { name: o.name || 'map', width: o.width, height: o.height, source: o.source || '', prefabs: [], tiles: new Array(o.width * o.height) };
  pkey = new Map(); pinfoCache = [];
  const remap = o.prefabs.map(p => intern(p.type, p.vars || {}));
  const stacks = o.stacks.map(s => s.map(i => remap[i]));
  for (let i = 0; i < M.tiles.length; i++) M.tiles[i] = stacks[o.grid[i]].slice();
  afterLoad();
}

function newMap(name, w, h) {
  M = { name, width: w, height: h, source: '', prefabs: [], tiles: new Array(w * h) };
  pkey = new Map(); pinfoCache = [];
  const t = intern(SPACE, {}), a = intern(NOAREA, {});
  for (let i = 0; i < w * h; i++) M.tiles[i] = [t, a];
  afterLoad();
}

function toSfmap() {
  const used = new Map(), prefabs = [], skey = new Map(), stacks = [], grid = new Array(M.tiles.length);
  for (let i = 0; i < M.tiles.length; i++) {
    const st = M.tiles[i].map(p => {
      if (!used.has(p)) { used.set(p, prefabs.length); prefabs.push(M.prefabs[p]); }
      return used.get(p);
    });
    const k = st.join(',');
    if (!skey.has(k)) { skey.set(k, stacks.length); stacks.push(st); }
    grid[i] = skey.get(k);
  }
  return { format: 'starforge-map', version: 1, name: M.name, width: M.width, height: M.height, source: M.source, prefabs, stacks, grid };
}

function sfmapText(o) {
  const L = [];
  L.push('{"format": "starforge-map", "version": 1, "name": ' + JSON.stringify(o.name) + ', "width": ' + o.width + ', "height": ' + o.height + ', "source": ' + JSON.stringify(o.source || '') + ',');
  L.push('"prefabs": [\n' + o.prefabs.map(p => JSON.stringify({ type: p.type, vars: p.vars })).join(',\n') + '],');
  L.push('"stacks": [\n' + o.stacks.map(s => JSON.stringify(s)).join(',\n') + '],');
  const rows = [];
  for (let y = 0; y < o.height; y++) rows.push(o.grid.slice(y * o.width, (y + 1) * o.width).join(','));
  L.push('"grid": [\n' + rows.join(',\n') + ']}');
  return L.join('\n') + '\n';
}

// ---- .dmm (TGM and classic) in and out, the same reading as Tools/sfmap.py
function splitTop(s, sep) {
  const parts = []; let depth = 0, cur = '', q = null;
  for (const ch of s) {
    if (q) { cur += ch; if (ch === q) q = null; continue; }
    if (ch === '"' || ch === "'") q = ch;
    else if ('({['.includes(ch)) depth++;
    else if (')}]'.includes(ch)) depth--;
    if (ch === sep && depth === 0) { parts.push(cur); cur = ''; } else cur += ch;
  }
  parts.push(cur);
  return parts;
}

const ADULT = /(lewd|arous|aphro|crocin|succubus|incubus|lusty|dildo|buttplug|bdsm|vore|\/obj\/belly|genital|breast|penis|vibrator|fleshlight|chastity|condom|kink|bondage|fetish|nsfw|semen|cum)/i;
function parseDmm(text, name) {
  text = text.replace(/\r\n/g, '\n');
  const gridAt = text.search(/\n\(1,1,1\)/);
  if (gridAt < 0) throw new Error('в файле нет сетки (1,1,1)');
  const header = text.slice(0, gridAt), grid = text.slice(gridAt);
  const keys = {};
  const re = /^"(\w+)" = \(([\s\S]*?)\)\n(?="|\n|$)/gm;
  let m;
  while ((m = re.exec(header + '\n'))) {
    const objs = [];
    for (let item of splitTop(m[2].replace(/\n/g, ' '), ',')) {
      item = item.trim();
      if (!item) continue;
      const b = item.indexOf('{');
      const tp = (b < 0 ? item : item.slice(0, b)).trim();
      const vars = {};
      if (b >= 0) for (const part of splitTop(item.slice(b + 1, item.lastIndexOf('}')), ';')) {
        const e = part.indexOf('=');
        if (e >= 0) vars[part.slice(0, e).trim()] = part.slice(e + 1).trim();
      }
      if (!ADULT.test(tp)) objs.push([tp, vars]);
    }
    keys[m[1]] = objs;
  }
  const kl = Object.keys(keys)[0].length;
  const cols = {};
  const gre = /\((\d+),(\d+),1\) = \{"\n([\s\S]*?)\n"\}/g;
  let blocks = [];
  while ((m = gre.exec(grid))) blocks.push([+m[1], +m[2], m[3].split('\n').map(r => r.trim())]);
  let w, h;
  if (blocks.length === 1 && blocks[0][2][0].length > kl) {        // classic: one block, rows of keys
    const rows = blocks[0][2];
    h = rows.length; w = rows[0].length / kl;
    for (let x = 1; x <= w; x++) cols[x] = rows.map(r => r.substr((x - 1) * kl, kl));
  } else {
    for (const [x, , rows] of blocks) cols[x] = rows.map(r => r.slice(0, kl));
    w = Math.max(...Object.keys(cols).map(Number)); h = cols[1].length;
  }
  const prefabs = [], pk = new Map(), stacks = [], sk = new Map(), keyStack = {};
  for (const k in keys) {
    const st = keys[k].map(([t, v]) => {
      const kk = keyOf(t, v);
      if (!pk.has(kk)) { pk.set(kk, prefabs.length); prefabs.push({ type: t, vars: v }); }
      return pk.get(kk);
    });
    const s = st.join(',');
    if (!sk.has(s)) { sk.set(s, stacks.length); stacks.push(st); }
    keyStack[k] = sk.get(s);
  }
  const g = new Array(w * h).fill(0);
  for (let x = 1; x <= w; x++) cols[x].forEach((k, i) => { g[(x - 1) + (h - 1 - i) * w] = keyStack[k] || 0; });
  return { format: 'starforge-map', version: 1, name, width: w, height: h, source: name + '.dmm', prefabs, stacks, grid: g };
}

const KEYCHARS = 'abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ';
function toDmm() {
  const o = toSfmap(), w = o.width, h = o.height;
  const used = [...new Set(o.grid)].sort((a, b) => a - b);
  let n = 1; while (Math.pow(52, n) < used.length) n++;
  const kname = new Map();
  used.forEach((s, i) => { let k = '', v = i; for (let j = 0; j < n; j++) { k = KEYCHARS[v % 52] + k; v = Math.floor(v / 52); } kname.set(s, k); });
  const out = ['//MAP CONVERTED BY dmm2tgm.py THIS HEADER COMMENT PREVENTS RECONVERSION, DO NOT REMOVE'];
  const objText = p => {
    const ks = Object.keys(p.vars || {});
    if (!ks.length) return p.type;
    return p.type + '{\n' + ks.map(k => '\t' + k + ' = ' + p.vars[k]).join(';\n') + '\n\t}';
  };
  for (const s of used) out.push('"' + kname.get(s) + '" = (\n' + o.stacks[s].map(p => objText(o.prefabs[p])).join(',\n') + ')');
  out.push('');
  for (let x = 0; x < w; x++) {
    const col = [];
    for (let y = h - 1; y >= 0; y--) col.push(kname.get(o.grid[x + y * w]));
    out.push('(' + (x + 1) + ',1,1) = {"\n' + col.join('\n') + '\n"}');
  }
  return out.join('\n') + '\n';
}

// ------------------------------------------------------------------ what a prefab is
const LINK_FAM = { id: 'tag', id_tag: 'tag', network: 'net', electrochromatic_id: 'ec', shuttle_id: 'shuttle', frequency: 'freq', freq: 'freq' };
const LINK_COLORS = { tag: '#ffb35a', net: '#5ab0ff', ec: '#c08bff', shuttle: '#7ef0c6', freq: '#ff6b7a' };
const LINK_NAMES = { tag: 'id / tag', net: 'сеть камер', ec: 'электрохром', shuttle: 'шаттл', freq: 'частота' };
function linkFam(k) {
  if (LINK_FAM[k]) return LINK_FAM[k];
  if (k.endsWith('_tag') && k !== 'c_tag' && k !== 'gpstag') return 'tag';
  return null;
}
function linkValues(raw) {
  if (raw == null) return [];
  raw = String(raw).trim();
  if (!raw || raw === 'null' || raw === '""' || raw === '0') return [];
  if (raw.startsWith('list(')) { const out = []; raw.replace(/"([^"]*)"/g, (_, v) => { out.push(v); return ''; }); return out; }
  return [raw.replace(/^"(.*)"$/, '$1')];
}
const CONTROLLER = /button|computer|switch|controller|door_timer|lever|console|embedded|airlock_sensor|keycard|sensor/;

function catOf(t) {
  if (t.startsWith('/area')) return 'area';
  if (t.startsWith('/turf')) return 'turf';
  if (t.startsWith('/obj/machinery/atmospherics/pipe') || t.startsWith('/obj/structure/cable') || t.startsWith('/obj/structure/disposalpipe')) return 'under';
  if (t.startsWith('/obj/effect/turf_decal') || t.startsWith('/obj/effect/decal')) return 'decal';
  if (/^\/obj\/(effect\/(landmark|mapping_helpers|spawner|baseturf_helper)|docking_port|machinery\/navbeacon)/.test(t)) return 'helper';
  if (t.startsWith('/obj/machinery')) return 'machine';
  if (t.startsWith('/mob')) return 'mob';
  return 'obj';
}
function numLit(raw, def) {
  if (raw == null) return def;
  const v = parseFloat(String(raw));
  return isNaN(v) ? def : v;
}
function dirOf(raw) {
  if (raw == null) return 2;
  raw = String(raw).trim();
  return /^\d+$/.test(raw) ? +raw : (DIRN[raw] || 2);
}

function pinfo(pid) {
  let i = pinfoCache[pid];
  if (i) return i;
  const p = M.prefabs[pid], t = C.types[p.type], v = p.vars;
  i = { type: p.type, t, cat: catOf(p.type), layer: 3, s: -1, px: 0, py: 0, sm: undefined, g: undefined, wall: false, big: false, links: [], name: '' };
  if (p.type.startsWith('/area')) {
    const a = C.areas[p.type];
    i.name = a ? a.n : p.type.split('/').pop(); i.color = a ? a.c : '#888'; i.layer = 0;
  } else if (t) {
    i.name = t.n; i.layer = numLit(v.layer, t.l);
    if (p.type.startsWith('/turf')) i.layer = Math.min(i.layer, 2);
    const vk = (v.icon || v.icon_state || v.dir || v.color || v.alpha) ?
      [p.type, v.icon || '', v.icon_state || '', v.dir || '', v.color || '', v.alpha || ''].join('|') : null;
    if (vk && C.variants[vk] !== undefined) i.s = C.variants[vk];
    else if (Array.isArray(t.s)) { const d = DIRI[dirOf(v.dir)]; i.s = t.s[d] !== undefined ? t.s[d] : t.s[0]; }
    else i.s = t.s;
    if (t.sm !== undefined && !v.icon_state) { i.sm = t.sm; i.g = t.g; }
    i.wall = p.type.startsWith('/turf/closed/wall') || p.type.startsWith('/obj/structure/falsewall');
    i.px = numLit(v.pixel_x, t.o ? t.o[0] : 0); i.py = numLit(v.pixel_y, t.o ? t.o[1] : 0);
    const lv = Object.assign({}, t.lv || {});
    for (const k in v) if (linkFam(k)) lv[k] = v[k];
    for (const k in lv) {
      const f = linkFam(k);
      if (!f || (f === 'freq' && !(k in v))) continue;
      for (const val of linkValues(lv[k])) i.links.push([f, val, k]);
    }
  } else {
    i.name = p.type.split('/').pop() + ' (нет в BM)'; i.missing = true;
  }
  if (i.s >= 0) { const s = C.sprites[i.s]; i.big = s[3] > 32 || s[4] > 32; }
  if (i.px || i.py) i.big = true;
  pinfoCache[pid] = i;
  return i;
}

// ------------------------------------------------------------------ tiles
const W = () => M.width, H = () => M.height;
function idx(x, y) { return x + y * M.width; }
function inMap(x, y) { return x >= 0 && y >= 0 && x < M.width && y < M.height; }
function turfIdx(st) { for (let k = st.length - 1; k >= 0; k--) if (M.prefabs[st[k]].type.startsWith('/turf')) return k; return -1; }
function areaIdx(st) { for (let k = st.length - 1; k >= 0; k--) if (M.prefabs[st[k]].type.startsWith('/area')) return k; return -1; }
function areaOf(x, y) { const st = M.tiles[idx(x, y)]; const k = areaIdx(st); return k < 0 ? null : st[k]; }
function groupsAt(x, y) {
  if (!inMap(x, y)) return null;
  let g = null;
  for (const p of M.tiles[idx(x, y)]) {
    const i = pinfo(p);
    if (i.g) (g || (g = new Set())).add(i.g);
    if (i.wall) { (g || (g = new Set())).add('wall'); g.add('window'); }
  }
  return g;
}

// ---- undo
let op = null;
const undoStack = [], redoStack = [];
function begin() { op = new Map(); }
function setTile(i, st) {
  if (!op) begin();
  if (!op.has(i)) op.set(i, M.tiles[i]);
  M.tiles[i] = st;
  invalidateTile(i % M.width, Math.floor(i / M.width));
  dirty = true; linksDirty = true;
}
function commit() {
  if (op && op.size) {
    const e = []; op.forEach((before, i) => e.push([i, before, M.tiles[i]]));
    undoStack.push(e); if (undoStack.length > 200) undoStack.shift();
    redoStack.length = 0;
  }
  op = null;
  updateCell();
}
function undo(redo) {
  const from = redo ? redoStack : undoStack, to = redo ? undoStack : redoStack;
  const e = from.pop(); if (!e) return;
  for (const [i, before, after] of e) { M.tiles[i] = redo ? after : before; invalidateTile(i % M.width, Math.floor(i / M.width)); }
  to.push(e); dirty = true; linksDirty = true; selObj = null; updateCell();
  toast(redo ? 'Повтор' : 'Отмена');
}

// ---- the edits
function placeAt(x, y, br, force) {
  if (!inMap(x, y) || !br) return;
  const i = idx(x, y), st = M.tiles[i].slice(), pid = intern(br.type, br.vars);
  if (br.type.startsWith('/area')) {
    const k = areaIdx(st); if (k >= 0) { if (st[k] === pid) return; st[k] = pid; } else st.push(pid);
  } else if (br.type.startsWith('/turf')) {
    const k = turfIdx(st);
    if (k >= 0) { if (st[k] === pid) return; st[k] = pid; } else { const a = areaIdx(st); st.splice(a < 0 ? st.length : a, 0, pid); }
  } else {
    if (!force && st.includes(pid)) return;
    let k = turfIdx(st); if (k < 0) k = areaIdx(st); if (k < 0) k = st.length;
    st.splice(k, 0, pid);
  }
  setTile(i, st);
}
function topObject(x, y, includeTurf) {
  const st = M.tiles[idx(x, y)];
  let best = -1, bl = -1e9;
  for (let k = 0; k < st.length; k++) {
    const inf = pinfo(st[k]);
    if (inf.cat === 'area' || !layers[inf.cat]) continue;
    if (inf.cat === 'turf' && !includeTurf) continue;
    if (inf.layer >= bl) { bl = inf.layer; best = k; }
  }
  return best;
}
function eraseAt(x, y, all) {
  if (!inMap(x, y)) return;
  const i = idx(x, y);
  let st = M.tiles[i].slice();
  if (all) st = st.filter(p => { const c = pinfo(p).cat; return c === 'turf' || c === 'area' || !layers[c]; });
  else {
    const k = topObject(x, y, false);
    if (k >= 0) st.splice(k, 1);
    else { const t = turfIdx(st); if (t >= 0 && layers.turf && M.prefabs[st[t]].type !== SPACE) st[t] = intern(SPACE, {}); }
  }
  if (st.join() !== M.tiles[i].join()) setTile(i, st);
}

// ------------------------------------------------------------------ view
const view = $('view'), cv = $('cv'), ctx = cv.getContext('2d');
const cam = { x: 0, y: 0, z: 1 };       // world pixels (32 per tile, y down from the top row) at the canvas' top left
const layers = { turf: true, decal: true, under: true, machine: true, obj: true, mob: true, helper: true, area: false, links: true, grid: false };
const LAYER_NAMES = { turf: 'Пол/стены', decal: 'Декали', under: 'Трубы/кабели', machine: 'Машины', obj: 'Объекты', mob: 'Мобы', helper: 'Хелперы', area: 'Зоны', links: 'Связи', grid: 'Сетка' };
let chunks = new Map(), needDraw = true;

let lastViewW = 0, lastViewH = 0;
function resize() {
  // keep the world point at the middle of the view where it was: a resize (or the window laid out late) must not push
  // the map off screen, where clicks with any tool would land on nothing
  const w = view.clientWidth, h = view.clientHeight;
  if (M && lastViewW > 0 && lastViewH > 0) {
    cam.x += (lastViewW - w) / 2 / cam.z;
    cam.y += (lastViewH - h) / 2 / cam.z;
  }
  lastViewW = w; lastViewH = h;
  cv.width = w * devicePixelRatio; cv.height = h * devicePixelRatio;
  cv.style.width = w + 'px'; cv.style.height = h + 'px';
  if (M && mapOffScreen()) fitView();
  needDraw = true;
}
/** The map is (almost) all outside the view: nothing under the pointer to work on. */
function mapOffScreen() {
  const a = tileScreen(0, M.height - 1), b = tileScreen(M.width, -1);
  const w = view.clientWidth, h = view.clientHeight;
  // a = the map's top-left on screen, b = its bottom-right; the part shown against what could be shown
  const vx = Math.max(0, Math.min(b[0], w) - Math.max(a[0], 0)), vy = Math.max(0, Math.min(b[1], h) - Math.max(a[1], 0));
  const could = Math.min(b[0] - a[0], w) * Math.min(b[1] - a[1], h);
  return could <= 0 || vx * vy < could * 0.6;
}
function invalidateAll() { chunks = new Map(); needDraw = true; }
function invalidateTile(x, y) {
  for (let cy = Math.floor((y - 1) / CH); cy <= Math.floor((y + 3) / CH); cy++)
    for (let cx = Math.floor((x - 1) / CH); cx <= Math.floor((x + 3) / CH); cx++)
      for (const lod of [0, 1]) { const c = chunks.get(lod + ':' + cx + ':' + cy); if (c) c.dirty = true; }
  needDraw = true;
}

function drawSprite(g, sid, dx, dy, ts) {
  const s = C.sprites[sid]; if (!s) return;
  const im = sheets[s[0]]; if (!im || !im.complete || !im.naturalWidth) return;
  const k = ts / 32;
  g.drawImage(im, s[1], s[2], s[3], s[4], dx, dy - (s[4] - 32) * k, s[3] * k, s[4] * k);
}

const CORN = [[[0, 1], [-1, 0], [-1, 1], 0, 0], [[0, 1], [1, 0], [1, 1], 1, 0], [[0, -1], [-1, 0], [-1, -1], 0, 1], [[0, -1], [1, 0], [1, -1], 1, 1]];
function drawSmooth(g, inf, x, y, dx, dy, ts) {
  const pcs = C.smooth[inf.sm];
  const con = (ddx, ddy) => { const gs = groupsAt(x + ddx, y + ddy); return !!(gs && gs.has(inf.g)); };
  for (let c = 0; c < 4; c++) {
    const [v, h, d] = CORN[c];
    const cv_ = con(v[0], v[1]), ch_ = con(h[0], h[1]);
    const suf = cv_ && ch_ ? (con(d[0], d[1]) ? 4 : 3) : cv_ ? 1 : ch_ ? 2 : 0;
    const sid = pcs[c * 5 + suf];
    if (sid >= 0) drawSprite(g, sid, dx, dy, ts);
  }
}

const CAT_COLORS = { machine: '#5ab0ff', obj: '#ffb35a', helper: '#7ef0c6', mob: '#ff6b7a', under: '#999', decal: '#666', turf: '#444' };
function renderChunk(cx, cy, lod) {
  const ts = lod ? 8 : 32;
  const c = document.createElement('canvas'); c.width = c.height = CH * ts;
  const g = c.getContext('2d'); g.imageSmoothingEnabled = false;
  const x0 = cx * CH, y0 = cy * CH, items = [];
  for (let y = y0 - 3; y <= y0 + CH; y++) for (let x = x0 - 3; x <= x0 + CH; x++) {
    if (!inMap(x, y)) continue;
    const inside = x >= x0 && x < x0 + CH && y >= y0 && y < y0 + CH;
    const st = M.tiles[idx(x, y)];
    for (let k = 0; k < st.length; k++) {
      const inf = pinfo(st[k]);
      if (inf.cat === 'area' || !layers[inf.cat]) continue;
      if (!inside && !inf.big) continue;
      items.push([inf.layer, -y, x, k, inf]);
    }
  }
  items.sort((a, b) => a[0] - b[0] || a[1] - b[1] || a[2] - b[2] || a[3] - b[3]);
  for (const [, ny, x, , inf] of items) {
    const y = -ny, dx = (x - x0) * ts + inf.px * ts / 32, dy = (y0 + CH - 1 - y) * ts - inf.py * ts / 32;
    if (inf.sm !== undefined) drawSmooth(g, inf, x, y, dx, dy, ts);
    else if (inf.s >= 0) drawSprite(g, inf.s, dx, dy, ts);
    else if (lod === 0 && inf.cat !== 'turf') {
      g.strokeStyle = CAT_COLORS[inf.cat] || '#fff'; g.lineWidth = 2; g.strokeRect(dx + 8, dy + 8, 16, 16);
      g.fillStyle = g.strokeStyle; g.font = '10px sans-serif'; g.fillText((inf.name || '?')[0], dx + 13, dy + 20);
    }
  }
  if (layers.area) {
    for (let y = y0; y < y0 + CH; y++) for (let x = x0; x < x0 + CH; x++) {
      if (!inMap(x, y)) continue;
      const a = areaOf(x, y); if (a == null) continue;
      const inf = pinfo(a), dx = (x - x0) * ts, dy = (y0 + CH - 1 - y) * ts;
      g.globalAlpha = 0.33; g.fillStyle = inf.color; g.fillRect(dx, dy, ts, ts); g.globalAlpha = 1;
      if (lod === 0) {
        g.fillStyle = inf.color;
        if (!inMap(x, y + 1) || areaOf(x, y + 1) !== a) g.fillRect(dx, dy, ts, 2);
        if (!inMap(x, y - 1) || areaOf(x, y - 1) !== a) g.fillRect(dx, dy + ts - 2, ts, 2);
        if (!inMap(x - 1, y) || areaOf(x - 1, y) !== a) g.fillRect(dx, dy, 2, ts);
        if (!inMap(x + 1, y) || areaOf(x + 1, y) !== a) g.fillRect(dx + ts - 2, dy, 2, ts);
      }
    }
  }
  return c;
}

// screen <-> tile
function toTile(sx, sy) {
  const wx = cam.x + sx / cam.z, wy = cam.y + sy / cam.z;
  return [Math.floor(wx / 32), M.height - 1 - Math.floor(wy / 32)];
}
function tileScreen(x, y) { return [(x * 32 - cam.x) * cam.z, ((M.height - 1 - y) * 32 - cam.y) * cam.z]; }

function draw() {
  needDraw = false;
  if (!M) return;
  const dpr = devicePixelRatio, w = cv.width / dpr, h = cv.height / dpr;
  ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
  ctx.imageSmoothingEnabled = false;
  ctx.fillStyle = '#05070a'; ctx.fillRect(0, 0, w, h);
  const lod = cam.z < 0.4 ? 1 : 0, ts = lod ? 8 : 32;
  const tx0 = Math.floor(cam.x / 32), tx1 = Math.floor((cam.x + w / cam.z) / 32);
  const ty1 = M.height - 1 - Math.floor(cam.y / 32), ty0 = M.height - 1 - Math.floor((cam.y + h / cam.z) / 32);
  let budget = 14;
  for (let cy = Math.max(0, Math.floor(ty0 / CH)); cy <= Math.min(Math.floor((M.height - 1) / CH), Math.floor(ty1 / CH)); cy++)
    for (let cx = Math.max(0, Math.floor(tx0 / CH)); cx <= Math.min(Math.floor((M.width - 1) / CH), Math.floor(tx1 / CH)); cx++) {
      const key = lod + ':' + cx + ':' + cy;
      let c = chunks.get(key);
      if (!c || c.dirty) {
        if (budget-- <= 0) { needDraw = true; if (!c) continue; }
        else { c = { cv: renderChunk(cx, cy, lod), dirty: false }; chunks.set(key, c); }
      }
      const [sx, sy] = tileScreen(cx * CH, cy * CH + CH - 1);
      ctx.drawImage(c.cv, sx, sy, CH * 32 * cam.z, CH * 32 * cam.z);
    }
  if (chunks.size > 420) {                       // keep memory in check: drop chunks of the other level of detail
    for (const k of [...chunks.keys()]) if (!k.startsWith(lod + ':')) chunks.delete(k);
  }
  // map border
  ctx.strokeStyle = '#263142'; ctx.lineWidth = 1;
  const [bx, by] = tileScreen(0, M.height - 1);
  ctx.strokeRect(bx, by, M.width * 32 * cam.z, M.height * 32 * cam.z);
  if (layers.grid && cam.z >= 0.5) {
    ctx.strokeStyle = 'rgba(255,255,255,.07)'; ctx.beginPath();
    for (let x = Math.max(0, tx0); x <= Math.min(M.width, tx1 + 1); x++) { const [sx] = tileScreen(x, 0); ctx.moveTo(sx + .5, 0); ctx.lineTo(sx + .5, h); }
    for (let y = Math.max(0, ty0); y <= Math.min(M.height, ty1 + 1); y++) { const [, sy] = tileScreen(0, y - 1); ctx.moveTo(0, sy + .5); ctx.lineTo(w, sy + .5); }
    ctx.stroke();
  }
  drawLinks();
  drawOverlay();
}

function rectScreen(x0, y0, x1, y1) {
  const ax = Math.min(x0, x1), bx = Math.max(x0, x1), ay = Math.min(y0, y1), by = Math.max(y0, y1);
  const [sx, sy] = tileScreen(ax, by);
  return [sx, sy, (bx - ax + 1) * 32 * cam.z, (by - ay + 1) * 32 * cam.z];
}

function drawOverlay() {
  const z = cam.z, T = 32 * z;
  if (selRect) { const r = rectScreen(...selRect); ctx.fillStyle = 'rgba(90,176,255,.12)'; ctx.fillRect(...r); ctx.strokeStyle = '#5ab0ff'; ctx.setLineDash([6, 4]); ctx.strokeRect(...r); ctx.setLineDash([]); }
  if (selCell) { const [sx, sy] = tileScreen(...selCell); ctx.strokeStyle = '#7ef0c6'; ctx.lineWidth = 2; ctx.strokeRect(sx + 1, sy + 1, T - 2, T - 2); ctx.lineWidth = 1; }
  if (drag && drag.kind === 'fill') {
    const r = rectScreen(drag.x0, drag.y0, hover[0], hover[1]);
    ctx.fillStyle = 'rgba(126,240,198,.15)'; ctx.fillRect(...r); ctx.strokeStyle = '#7ef0c6'; ctx.strokeRect(...r);
  }
  if (drag && drag.kind === 'select') { const r = rectScreen(drag.x0, drag.y0, hover[0], hover[1]); ctx.strokeStyle = '#5ab0ff'; ctx.setLineDash([6, 4]); ctx.strokeRect(...r); ctx.setLineDash([]); }
  if (linkSrc) {
    const [sx, sy] = tileScreen(linkSrc.x, linkSrc.y);
    ctx.strokeStyle = '#ffb35a'; ctx.lineWidth = 2; ctx.strokeRect(sx, sy, T, T);
    if (hover) { const [hx, hy] = tileScreen(...hover); ctx.setLineDash([5, 5]); ctx.beginPath(); ctx.moveTo(sx + T / 2, sy + T / 2); ctx.lineTo(hx + T / 2, hy + T / 2); ctx.stroke(); ctx.setLineDash([]); }
    ctx.lineWidth = 1;
  }
  if (!hover || !inMap(...hover)) return;
  const [hx, hy] = tileScreen(...hover);
  if (paste) {
    ctx.globalAlpha = .55;
    for (let dy = 0; dy < paste.h; dy++) for (let dx = 0; dx < paste.w; dx++) {
      const x = hover[0] + dx, y = hover[1] - dy; if (!inMap(x, y)) continue;
      const [sx, sy] = tileScreen(x, y);
      for (const p of paste.stacks[dy * paste.w + dx]) { const inf = pinfo(p); if (inf.cat !== 'area' && inf.s >= 0 && inf.sm === undefined) drawSprite(ctx, inf.s, sx + inf.px * z, sy - inf.py * z, T); }
    }
    ctx.globalAlpha = 1;
    ctx.strokeStyle = '#7ef0c6'; ctx.strokeRect(hx, hy, paste.w * T, paste.h * T);
    return;
  }
  if ((tool === 'place' || tool === 'fill') && brush && !drag) {
    const pid = intern(brush.type, brush.vars), inf = pinfo(pid);
    ctx.globalAlpha = .6;
    if (inf.s >= 0) drawSprite(ctx, inf.s, hx + inf.px * z, hy - inf.py * z, T);
    else if (inf.sm !== undefined) drawSprite(ctx, C.smooth[inf.sm][0], hx, hy, T);
    ctx.globalAlpha = 1;
  }
  ctx.strokeStyle = tool === 'erase' ? '#ff6b7a' : 'rgba(255,255,255,.6)';
  ctx.strokeRect(hx + .5, hy + .5, T - 1, T - 1);
}

// ------------------------------------------------------------------ links
let linksDirty = true, linkGroups = new Map();
function rebuildLinks() {
  linkGroups = new Map();
  for (let i = 0; i < M.tiles.length; i++) {
    const st = M.tiles[i];
    for (let k = 0; k < st.length; k++) {
      const inf = pinfo(st[k]);
      for (const [f, v, key] of inf.links) {
        const gk = f + '\u0000' + v;
        let g = linkGroups.get(gk); if (!g) { g = []; linkGroups.set(gk, g); }
        g.push({ x: i % M.width, y: Math.floor(i / M.width), pid: st[k], key });
      }
    }
  }
  linksDirty = false;
}
function hubOf(g) { return g.find(m => CONTROLLER.test(M.prefabs[m.pid].type)) || g[0]; }
function drawLinks() {
  if (!layers.links) return;
  if (linksDirty) rebuildLinks();
  const T = 32 * cam.z, selKeys = new Set();
  if (selObj) { const inf = pinfo(M.tiles[idx(selObj.x, selObj.y)][selObj.k]); for (const [f, v] of inf.links) selKeys.add(f + '\u0000' + v); }
  ctx.lineWidth = 1.5;
  linkGroups.forEach((g, gk) => {
    const sel = selKeys.has(gk);
    if (g.length < 2 || (g.length > 60 && !sel)) return;
    const f = gk.split('\u0000')[0];
    if (f === 'net' && !sel) return;                       // camera networks: shown for the selected object only
    const hub = hubOf(g);
    const [hx, hy] = tileScreen(hub.x, hub.y);
    ctx.strokeStyle = LINK_COLORS[f]; ctx.globalAlpha = sel ? 1 : .55; ctx.lineWidth = sel ? 2.5 : 1.5;
    ctx.beginPath();
    for (const m of g) { if (m === hub) continue; const [sx, sy] = tileScreen(m.x, m.y); ctx.moveTo(hx + T / 2, hy + T / 2); ctx.lineTo(sx + T / 2, sy + T / 2); }
    ctx.stroke();
    ctx.fillStyle = LINK_COLORS[f];
    for (const m of g) { const [sx, sy] = tileScreen(m.x, m.y); ctx.fillRect(sx + T / 2 - 3, sy + T / 2 - 3, 6, 6); }
  });
  ctx.globalAlpha = 1; ctx.lineWidth = 1;
}

// the Link tool: the target takes the source's value (a new one is made when the source has none)
function linkKeyFor(pid, fam) {
  const p = M.prefabs[pid], t = C.types[p.type] || {};
  const keys = Object.keys(Object.assign({}, t.lv || {}, p.vars)).filter(k => linkFam(k) === fam);
  if (keys.length) return keys[0];
  if (fam === 'tag') return /embedded_controller|airlock_sensor|air_sensor/.test(p.type) ? 'id_tag' : 'id';
  return { net: 'network', ec: 'electrochromatic_id', shuttle: 'shuttle_id', freq: 'frequency' }[fam];
}
function doLink(src, dst) {
  const sp = M.tiles[idx(src.x, src.y)][src.k], dp = M.tiles[idx(dst.x, dst.y)][dst.k];
  const si = pinfo(sp);
  let fam, val;
  if (si.links.length) { [fam, val] = si.links[0]; }
  else {
    fam = 'tag'; let n = 1; if (linksDirty) rebuildLinks();
    while (linkGroups.has('tag\u0000link' + n)) n++;
    val = 'link' + n;
    replacePrefab(src, Object.assign({}, M.prefabs[sp].vars, { [linkKeyFor(sp, 'tag')]: '"' + val + '"' }));
  }
  const key = linkKeyFor(dp, fam);
  const lit = fam === 'net' ? 'list("' + val + '")' : (/^-?\d+(\.\d+)?$/.test(val) ? val : '"' + val + '"');
  replacePrefab(dst, Object.assign({}, M.prefabs[dp].vars, { [key]: lit }));
  commit();
  toast('Связано: ' + pinfo(sp).name + ' → ' + pinfo(M.tiles[idx(dst.x, dst.y)][dst.k]).name + ' (' + key + ' = ' + lit + ')');
}
function replacePrefab(ref, vars, everywhere) {
  const i = idx(ref.x, ref.y), old = M.tiles[i][ref.k], np = intern(M.prefabs[old].type, vars);
  if (np === old) return;
  if (everywhere) {
    for (let j = 0; j < M.tiles.length; j++) if (M.tiles[j].includes(old)) setTile(j, M.tiles[j].map(p => p === old ? np : p));
  } else { const st = M.tiles[i].slice(); st[ref.k] = np; setTile(i, st); }
}

// ------------------------------------------------------------------ input
let tool = 'place', brush = null, areaBrush = null, brushDir = 2;
let hover = null, drag = null, panning = null, spaceDown = false;
let selCell = null, selObj = null, selRect = null, clip = null, paste = null, linkSrc = null;

function setTool(t) {
  tool = t; paste = null; linkSrc = null;
  document.querySelectorAll('.tool').forEach(b => b.classList.toggle('on', b.dataset.tool === t));
  if (t === 'area' && !layers.area) { layers.area = true; buildLayers(); invalidateAll(); }
  status(); needDraw = true;
}
function setBrush(type, vars) {
  brush = { type, vars: Object.assign({}, vars || {}) };
  if (vars && vars.dir) brushDir = dirOf(vars.dir);
  buildBrush();
  if (type.startsWith('/area')) { areaBrush = brush; setTool('area'); }
  else if (tool !== 'fill' && tool !== 'place') setTool('place');
  needDraw = true;
}
function rotateBrush(back) {
  if (!brush) return;
  const ring = [2, 8, 1, 4], i = ring.indexOf(brushDir);
  brushDir = ring[((i < 0 ? 0 : i) + (back ? 3 : 1)) % 4];
  brush.vars = Object.assign({}, brush.vars);
  if (brushDir === 2 && !(C.types[brush.type] && Array.isArray(C.types[brush.type].s))) delete brush.vars.dir; else brush.vars.dir = String(brushDir);
  buildBrush(); needDraw = true;
}

view.addEventListener('contextmenu', e => e.preventDefault());
view.addEventListener('mousedown', e => {
  if (!M) return;
  const r = view.getBoundingClientRect(), sx = e.clientX - r.left, sy = e.clientY - r.top;
  if (e.button === 1 || e.button === 2 || spaceDown) { panning = { sx, sy, cx: cam.x, cy: cam.y }; return; }
  const [x, y] = toTile(sx, sy);
  if (!inMap(x, y)) return;
  if (paste) { doPaste(x, y); if (!e.shiftKey) paste = null; return; }
  switch (tool) {
    case 'place': if (!brush) { toast('Выберите объект слева'); return; } begin(); placeAt(x, y, brush, e.ctrlKey); drag = { kind: 'stroke', last: [x, y] }; break;
    case 'area': if (!areaBrush) { toast('Выберите зону во вкладке «Зоны»'); return; } begin(); placeAt(x, y, areaBrush); drag = { kind: 'astroke', last: [x, y] }; break;
    case 'erase': begin(); eraseAt(x, y, e.shiftKey); drag = { kind: 'erase', last: [x, y], all: e.shiftKey }; break;
    case 'fill': if (!brush) { toast('Выберите объект слева'); return; } drag = { kind: 'fill', x0: x, y0: y, hollow: e.shiftKey }; break;
    case 'select': drag = { kind: 'select', x0: x, y0: y }; break;
    case 'pick': pickAt(x, y, e.altKey); break;
    case 'link': linkClick(x, y); break;
  }
  needDraw = true;
});
function line(a, b, f) {
  let [x0, y0] = a; const [x1, y1] = b, dx = Math.abs(x1 - x0), dy = -Math.abs(y1 - y0), sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1;
  let err = dx + dy;
  for (;;) { f(x0, y0); if (x0 === x1 && y0 === y1) break; const e2 = 2 * err; if (e2 >= dy) { err += dy; x0 += sx; } if (e2 <= dx) { err += dx; y0 += sy; } }
}
window.addEventListener('mousemove', e => {
  if (!M) return;
  const r = view.getBoundingClientRect(), sx = e.clientX - r.left, sy = e.clientY - r.top;
  if (panning) { cam.x = panning.cx - (sx - panning.sx) / cam.z; cam.y = panning.cy - (sy - panning.sy) / cam.z; needDraw = true; return; }
  const t = toTile(sx, sy);
  if (!hover || t[0] !== hover[0] || t[1] !== hover[1]) {
    hover = t; needDraw = true; status();
    if (drag && drag.last) {
      line(drag.last, t, (x, y) => {
        if (drag.kind === 'stroke') placeAt(x, y, brush);
        else if (drag.kind === 'astroke') placeAt(x, y, areaBrush);
        else if (drag.kind === 'erase') eraseAt(x, y, drag.all);
      });
      drag.last = t;
    }
  }
});
window.addEventListener('mouseup', e => {
  if (panning) { panning = null; return; }
  if (!drag || !M) return;
  const d = drag; drag = null;
  if (d.kind === 'fill' && hover) {
    begin();
    const ax = Math.min(d.x0, hover[0]), bx = Math.max(d.x0, hover[0]), ay = Math.min(d.y0, hover[1]), by = Math.max(d.y0, hover[1]);
    for (let y = ay; y <= by; y++) for (let x = ax; x <= bx; x++)
      if (!d.hollow || x === ax || x === bx || y === ay || y === by) placeAt(x, y, brush);
    commit();
  } else if (d.kind === 'select' && hover) {
    if (d.x0 === hover[0] && d.y0 === hover[1]) { selRect = null; selectCell(d.x0, d.y0); }
    else { selRect = [d.x0, d.y0, hover[0], hover[1]].map((v, i) => i % 2 ? Math.max(0, Math.min(M.height - 1, v)) : Math.max(0, Math.min(M.width - 1, v))); selCell = null; selObj = null; updateCell(); toast('Выделено: Ctrl+C — копировать, Del — очистить'); }
  } else commit();
  needDraw = true;
});
view.addEventListener('wheel', e => {
  if (!M) return;
  e.preventDefault();
  const r = view.getBoundingClientRect(), sx = e.clientX - r.left, sy = e.clientY - r.top;
  const wx = cam.x + sx / cam.z, wy = cam.y + sy / cam.z;
  cam.z = Math.max(0.06, Math.min(4, cam.z * (e.deltaY < 0 ? 1.18 : 1 / 1.18)));
  cam.x = wx - sx / cam.z; cam.y = wy - sy / cam.z;
  needDraw = true; status();
}, { passive: false });

window.addEventListener('keydown', e => {
  if (e.target.tagName === 'INPUT' || e.target.tagName === 'TEXTAREA' || e.target.tagName === 'SELECT') return;
  const k = e.key.toLowerCase();
  if (e.ctrlKey && k === 'z') { e.preventDefault(); undo(e.shiftKey); return; }
  if (e.ctrlKey && k === 'y') { e.preventDefault(); undo(true); return; }
  if (e.ctrlKey && k === 's') { e.preventDefault(); saveSfmap(); return; }
  if (e.ctrlKey && k === 'c') { copySel(); return; }
  if (e.ctrlKey && k === 'v') { if (clip) { paste = clip; toast('Вставка: щёлкните место (левый верхний угол), Esc — отмена'); needDraw = true; } return; }
  if (e.code === 'Space') { spaceDown = true; return; }
  const tools = { '1': 'place', '2': 'fill', '3': 'erase', '4': 'pick', '5': 'select', '6': 'area', '7': 'link' };
  if (tools[e.key]) { setTool(tools[e.key]); return; }
  if (k === 'r') { rotateBrush(e.shiftKey); return; }
  if (k === 'g') { layers.grid = !layers.grid; buildLayers(); needDraw = true; return; }
  if (e.key === 'Escape') { paste = null; linkSrc = null; selRect = null; drag = null; needDraw = true; return; }
  if (e.key === 'Delete') {
    if (selRect) clearSel(e.shiftKey);
    else if (selObj) deleteSelObj();
  }
});
window.addEventListener('keyup', e => { if (e.code === 'Space') spaceDown = false; });

function pickAt(x, y, area) {
  const st = M.tiles[idx(x, y)];
  let k = area ? areaIdx(st) : topObject(x, y, true);
  if (k < 0) return;
  const p = M.prefabs[st[k]];
  setBrush(p.type, p.vars);
  toast('В кисти: ' + pinfo(st[k]).name);
}
function linkClick(x, y) {
  const k = topLinkable(x, y);
  if (k < 0) { toast('Здесь нет объекта'); return; }
  if (!linkSrc) { linkSrc = { x, y, k }; toast('Источник: ' + pinfo(M.tiles[idx(x, y)][k]).name + '. Теперь щёлкните цель.'); return; }
  if (linkSrc.x === x && linkSrc.y === y) { linkSrc = null; return; }
  begin(); doLink(linkSrc, { x, y, k }); linkSrc = null; needDraw = true;
}
function topLinkable(x, y) {
  const st = M.tiles[idx(x, y)];
  let best = -1, bl = -1e9;
  for (let k = 0; k < st.length; k++) {
    const inf = pinfo(st[k]);
    if (inf.cat === 'area' || inf.cat === 'turf' || inf.cat === 'decal' || inf.cat === 'under') continue;
    const score = inf.layer + (inf.links.length ? 100 : 0) + (inf.cat === 'machine' ? 50 : 0);
    if (score >= bl) { bl = score; best = k; }
  }
  return best;
}

function copySel() {
  if (!selRect) { toast('Сначала выделите область инструментом «Выбор»'); return; }
  const [ax, bx] = [Math.min(selRect[0], selRect[2]), Math.max(selRect[0], selRect[2])], [ay, by] = [Math.min(selRect[1], selRect[3]), Math.max(selRect[1], selRect[3])];
  const w = bx - ax + 1, h = by - ay + 1, stacks = [];
  for (let dy = 0; dy < h; dy++) for (let dx = 0; dx < w; dx++) stacks.push(M.tiles[idx(ax + dx, by - dy)].filter(p => pinfo(p).cat !== 'area'));
  clip = { w, h, stacks }; toast('Скопировано ' + w + '×' + h + '. Ctrl+V — вставить');
}
function doPaste(x, y) {
  begin();
  for (let dy = 0; dy < paste.h; dy++) for (let dx = 0; dx < paste.w; dx++) {
    const tx = x + dx, ty = y - dy; if (!inMap(tx, ty)) continue;
    const st = M.tiles[idx(tx, ty)], a = areaIdx(st);
    setTile(idx(tx, ty), paste.stacks[dy * paste.w + dx].concat(a >= 0 ? [st[a]] : []));
  }
  commit(); toast('Вставлено');
}
function clearSel(turfsToo) {
  begin();
  const [ax, bx] = [Math.min(selRect[0], selRect[2]), Math.max(selRect[0], selRect[2])], [ay, by] = [Math.min(selRect[1], selRect[3]), Math.max(selRect[1], selRect[3])];
  const sp = intern(SPACE, {});
  for (let y = ay; y <= by; y++) for (let x = ax; x <= bx; x++) {
    const st = M.tiles[idx(x, y)];
    const keep = st.filter(p => { const c = pinfo(p).cat; return c === 'area' || (c === 'turf' && !turfsToo); });
    if (turfsToo) keep.unshift(sp);
    setTile(idx(x, y), keep);
  }
  commit(); toast(turfsToo ? 'Область очищена до космоса' : 'Объекты в области удалены');
}

// ------------------------------------------------------------------ the right panel
function iconHtml(sid, size) {
  size = size || 32;
  if (sid == null || sid < 0 || !C.sprites[sid]) return '<div class="ico" style="width:' + size + 'px;height:' + size + 'px"></div>';
  const s = C.sprites[sid], k = size / Math.max(s[3], s[4]);
  return '<div class="ico" style="width:' + size + 'px;height:' + size + 'px;background-image:url(catalog/' + C.sheets[s[0]] +
    ');background-size:' + (2048 * k) + 'px;background-position:' + (-s[1] * k + (size - s[3] * k) / 2) + 'px ' + (-s[2] * k + (size - s[4] * k) / 2) + 'px"></div>';
}
function typeSprite(t) {
  const e = C.types[t]; if (!e) return -1;
  if (Array.isArray(e.s)) return e.s[0];
  if (e.s >= 0) return e.s;
  return e.sm !== undefined ? C.smooth[e.sm][4] : -1;
}
function prefabSprite(pid) { const i = pinfo(pid); return i.s >= 0 ? i.s : (i.sm !== undefined ? C.smooth[i.sm][4] : -1); }
const esc = s => String(s).replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));

function buildBrush() {
  const el = $('brush');
  if (!brush) { el.innerHTML = '<span class="muted">Не выбрано. Выберите объект слева или пипеткой (4).</span>'; return; }
  const pid = intern(brush.type, brush.vars);
  el.innerHTML = iconHtml(prefabSprite(pid), 48) + '<div><div>' + esc(pinfo(pid).name) + '</div><div class="pt muted">' + esc(brush.type) +
    '</div><div class="muted" style="font-size:11px">напр.: ' + ({ 1: 'север', 2: 'юг', 4: 'восток', 8: 'запад' }[brushDir] || brushDir) + ' — <kbd>R</kbd> повернуть</div></div>';
}
function buildLayers() {
  const el = $('layers'); el.innerHTML = '';
  for (const k in LAYER_NAMES) {
    const b = document.createElement('button'); b.className = 'btn small' + (layers[k] ? ' on' : ''); b.textContent = LAYER_NAMES[k];
    b.onclick = () => { layers[k] = !layers[k]; buildLayers(); if (k !== 'links' && k !== 'grid') invalidateAll(); needDraw = true; };
    el.appendChild(b);
  }
}
function selectCell(x, y) { selCell = [x, y]; selObj = null; const k = topObject(x, y, false); if (k >= 0) selObj = { x, y, k }; updateCell(); needDraw = true; }
function updateCell() {
  const el = $('cell');
  if (!M || !selCell) { $('objSect').style.display = 'none'; return; }
  const [x, y] = selCell, st = M.tiles[idx(x, y)];
  if (selObj && (selObj.x !== x || selObj.y !== y || selObj.k >= st.length)) selObj = null;
  let h = '<div class="muted" style="margin-bottom:4px">x ' + (x + 1) + ', y ' + (y + 1) + '</div><div class="stack">';
  const order = st.map((p, k) => [p, k]).sort((a, b) => pinfo(b[0]).layer - pinfo(a[0]).layer || b[1] - a[1]);
  for (const [p, k] of order) {
    const inf = pinfo(p);
    h += '<div class="row' + (selObj && selObj.k === k ? ' on' : '') + '" data-k="' + k + '">' +
      (inf.cat === 'area' ? '<div class="swatch" style="background:' + inf.color + '"></div>' : iconHtml(prefabSprite(p), 24)) +
      '<div style="min-width:0"><div class="nm">' + esc(inf.name) + (inf.links.length ? ' <span class="chip">⛓</span>' : '') + '</div><div class="pt">' + esc(inf.type) + '</div></div></div>';
  }
  el.innerHTML = h + '</div>';
  el.querySelectorAll('.row').forEach(r => r.onclick = () => { selObj = { x, y, k: +r.dataset.k }; updateCell(); needDraw = true; });
  updateObj();
}
function updateObj() {
  const sect = $('objSect'), el = $('obj');
  if (!selObj) { sect.style.display = 'none'; return; }
  sect.style.display = '';
  const { x, y, k } = selObj, st = M.tiles[idx(x, y)], pid = st[k], p = M.prefabs[pid], inf = pinfo(pid);
  const isObj = inf.cat !== 'area' && inf.cat !== 'turf';
  let h = '<div class="brush" style="margin-bottom:6px">' + (inf.cat === 'area' ? '<div class="swatch" style="width:32px;height:32px;background:' + inf.color + '"></div>' : iconHtml(prefabSprite(pid), 48)) +
    '<div style="min-width:0"><div>' + esc(inf.name) + '</div><div class="pt">' + esc(p.type) + '</div>' + (inf.missing ? '<div style="color:var(--bad)">Тип не найден в BM</div>' : '') + '</div></div>';
  h += '<div style="display:flex;gap:4px;flex-wrap:wrap;margin-bottom:6px">';
  if (isObj) h += '<button class="btn small" id="oUp" title="Выше в стопке">▲</button><button class="btn small" id="oDn" title="Ниже в стопке">▼</button>' +
    '<button class="btn small" data-dir="1">↑ С</button><button class="btn small" data-dir="4">→ В</button><button class="btn small" data-dir="2">↓ Ю</button><button class="btn small" data-dir="8">← З</button>';
  h += '<button class="btn small" id="oBrush">В кисть</button>';
  if (isObj) h += '<button class="btn small" id="oDup">Копия</button><button class="btn small" id="oDel" style="color:var(--bad)">Удалить</button>';
  h += '</div><label class="muted" style="font-size:12px"><input type="checkbox" id="oAll"> менять у всех таких же на карте (' + countPid(pid) + ')</label>';
  h += '<table class="vars" style="margin-top:6px">';
  for (const key in p.vars) h += '<tr><td>' + esc(key) + '</td><td><input data-var="' + esc(key) + '" value="' + esc(p.vars[key]) + '"></td></tr>';
  const lv = inf.t && inf.t.lv ? inf.t.lv : {};
  for (const key in lv) if (!(key in p.vars)) h += '<tr><td class="muted">' + esc(key) + '</td><td><input data-var="' + esc(key) + '" placeholder="' + esc(lv[key]) + '"></td></tr>';
  h += '<tr><td><input id="nvName" placeholder="переменная"></td><td><input id="nvVal" placeholder="значение, напр. &quot;text&quot; или 5"></td></tr></table>';
  h += '<div class="muted" style="font-size:11px;margin:4px 0 8px">Значения — как в DM: строки в кавычках, числа, list(...), пустое поле удаляет переменную. Enter — применить.</div>';
  if (inf.links.length) {
    if (linksDirty) rebuildLinks();
    h += '<h3 style="margin:8px 0 4px;font-size:11px;color:var(--dim);letter-spacing:.1em">СВЯЗИ</h3><div class="links">';
    for (const [f, v, key] of inf.links) {
      const g = linkGroups.get(f + '\u0000' + v) || [];
      h += '<div class="muted" style="margin-top:4px"><span class="chip" style="border-color:' + LINK_COLORS[f] + '">' + LINK_NAMES[f] + '</span>' + esc(key) + ' = ' + esc(v) + ' · ' + (g.length - 1) + ' связ.</div>';
      for (const m of g.slice(0, 40)) {
        if (m.x === x && m.y === y && m.pid === pid) continue;
        h += '<div class="row" data-jx="' + m.x + '" data-jy="' + m.y + '">' + iconHtml(prefabSprite(m.pid), 20) + '<span class="nm">' + esc(pinfo(m.pid).name) + '</span><span class="pt">' + (m.x + 1) + ',' + (m.y + 1) + '</span></div>';
      }
    }
    h += '</div>';
  }
  el.innerHTML = h;
  const all = () => $('oAll').checked;
  el.querySelectorAll('input[data-var]').forEach(inp => inp.addEventListener('keydown', e => {
    if (e.key !== 'Enter') return;
    const vars = Object.assign({}, p.vars), key = inp.dataset.var, val = inp.value.trim();
    if (val === '') delete vars[key]; else vars[key] = val;
    begin(); replacePrefab(selObj, vars, all()); commit(); invalidateAll();
  }));
  $('nvVal').addEventListener('keydown', e => {
    if (e.key !== 'Enter') return;
    const n = $('nvName').value.trim(), v = $('nvVal').value.trim();
    if (!/^\w+$/.test(n) || !v) { toast('Нужны имя переменной и значение'); return; }
    begin(); replacePrefab(selObj, Object.assign({}, p.vars, { [n]: v }), all()); commit(); invalidateAll();
  });
  el.querySelectorAll('[data-dir]').forEach(b => b.onclick = () => { begin(); replacePrefab(selObj, Object.assign({}, p.vars, { dir: b.dataset.dir }), all()); commit(); });
  el.querySelectorAll('[data-jx]').forEach(r => r.onclick = () => { const jx = +r.dataset.jx, jy = +r.dataset.jy; centerOn(jx, jy); selectCell(jx, jy); });
  const mv = d => {
    const s = st.slice(), j = k + d;
    if (j < 0 || j >= s.length || pinfo(s[j]).cat === 'turf' || pinfo(s[j]).cat === 'area') return;
    [s[k], s[j]] = [s[j], s[k]]; begin(); setTile(idx(x, y), s); selObj.k = j; commit();
  };
  if ($('oUp')) { $('oUp').onclick = () => mv(-1); $('oDn').onclick = () => mv(1); }
  $('oBrush').onclick = () => setBrush(p.type, p.vars);
  if ($('oDup')) $('oDup').onclick = () => { const s = st.slice(); s.splice(k, 0, pid); begin(); setTile(idx(x, y), s); commit(); };
  if ($('oDel')) $('oDel').onclick = deleteSelObj;
}
function deleteSelObj() {
  if (!selObj) return;
  const st = M.tiles[idx(selObj.x, selObj.y)].slice(), c = pinfo(st[selObj.k]).cat;
  if (c === 'turf' || c === 'area') return;
  st.splice(selObj.k, 1); begin(); setTile(idx(selObj.x, selObj.y), st); selObj = null; commit();
}
function countPid(pid) { let n = 0; for (const st of M.tiles) for (const p of st) if (p === pid) n++; return n; }
function centerOn(x, y) {
  cam.z = Math.max(cam.z, 1);
  cam.x = x * 32 + 16 - view.clientWidth / 2 / cam.z; cam.y = (M.height - 1 - y) * 32 + 16 - view.clientHeight / 2 / cam.z;
  needDraw = true;
}

// ------------------------------------------------------------------ the left panel: a virtual list
let tab = 'types', rows = [], expanded = new Set(['/obj', '/turf']), listSel = null;
const ROWH = 36, listEl = $('list');
const tree = new Map();       // path -> sorted children
(function buildTree() {
  const add = (parent, child) => { let s = tree.get(parent); if (!s) { s = new Set(); tree.set(parent, s); } s.add(child); };
  const seen = new Set();
  for (const t in C.types) {
    let p = t;
    while (p && !seen.has(p)) { seen.add(p); const k = p.lastIndexOf('/'); const par = k <= 0 ? '' : p.slice(0, k); add(par, p); p = par; }
  }
  tree.forEach((s, k) => tree.set(k, [...s].sort()));
})();
function computeRows() {
  const q = $('search').value.trim().toLowerCase();
  rows = [];
  if (tab === 'areas') {
    for (const a in C.areas) if (!q || a.toLowerCase().includes(q) || C.areas[a].n.toLowerCase().includes(q)) rows.push({ path: a, area: true, depth: 0 });
    rows.sort((a, b) => a.path < b.path ? -1 : 1);
  } else if (tab === 'used') {
    const cnt = new Map();
    for (const st of M ? M.tiles : []) for (const p of st) cnt.set(p, (cnt.get(p) || 0) + 1);
    const byType = new Map();
    cnt.forEach((n, p) => { const t = M.prefabs[p].type; byType.set(t, (byType.get(t) || 0) + n); });
    [...byType].sort((a, b) => b[1] - a[1]).forEach(([t, n]) => { if (!q || t.toLowerCase().includes(q)) rows.push({ path: t, count: n, depth: 0, area: t.startsWith('/area') }); });
  } else if (q) {
    for (const t in C.types) { const e = C.types[t]; if (t.toLowerCase().includes(q) || e.n.toLowerCase().includes(q)) { rows.push({ path: t, depth: 0 }); if (rows.length > 3000) break; } }
    rows.sort((a, b) => a.path.length - b.path.length || (a.path < b.path ? -1 : 1));
  } else {
    const walk = (p, d) => { for (const c of tree.get(p) || []) { const kids = tree.has(c); rows.push({ path: c, depth: d, kids }); if (kids && expanded.has(c)) walk(c, d + 1); } };
    walk('', 0);
  }
  listEl.scrollTop = Math.min(listEl.scrollTop, rows.length * ROWH);
  refreshList();
}
function refreshList() {
  const top = listEl.scrollTop, hgt = listEl.clientHeight;
  const i0 = Math.max(0, Math.floor(top / ROWH) - 5), i1 = Math.min(rows.length, Math.ceil((top + hgt) / ROWH) + 5);
  let h = '<div style="height:' + (rows.length * ROWH) + 'px;position:relative">';
  for (let i = i0; i < i1; i++) {
    const r = rows[i], e = C.types[r.path], a = C.areas[r.path];
    const name = a ? a.n : e ? e.n : r.path.split('/').pop();
    const label = tab === 'types' && !$('search').value.trim() ? r.path.split('/').pop() : name;
    const ico = r.area ? '<div class="swatch" style="background:' + (a ? a.c : '#888') + '"></div>' : iconHtml(typeSprite(r.path));
    h += '<div class="row' + (listSel === r.path ? ' on' : '') + '" data-i="' + i + '" style="position:absolute;left:0;right:0;top:' + (i * ROWH) + 'px;height:' + ROWH + 'px;padding-left:' + (8 + r.depth * 14) + 'px">' +
      '<span class="tw">' + (r.kids ? (expanded.has(r.path) ? '▾' : '▸') : '') + '</span>' + ico +
      '<div style="min-width:0"><div class="nm">' + esc(label) + (r.count ? ' <span class="muted">×' + r.count + '</span>' : '') + '</div><div class="pt">' + esc(tab === 'types' && !$('search').value.trim() ? (e ? e.n : '') : r.path) + '</div></div></div>';
  }
  listEl.innerHTML = h + '</div>';
}
listEl.addEventListener('scroll', refreshList);
listEl.addEventListener('click', e => {
  const row = e.target.closest('.row'); if (!row) return;
  const r = rows[+row.dataset.i];
  if (r.kids && (e.target.classList.contains('tw') || !C.types[r.path])) { expanded.has(r.path) ? expanded.delete(r.path) : expanded.add(r.path); computeRows(); return; }
  if (r.area || C.types[r.path]) { listSel = r.path; setBrush(r.path, {}); refreshList(); }
});
listEl.addEventListener('dblclick', e => {
  const row = e.target.closest('.row'); if (!row) return;
  const r = rows[+row.dataset.i];
  if (r.kids) { expanded.has(r.path) ? expanded.delete(r.path) : expanded.add(r.path); computeRows(); }
});
$('search').addEventListener('input', computeRows);
document.querySelectorAll('.tabs div').forEach(t => t.onclick = () => {
  tab = t.dataset.tab; document.querySelectorAll('.tabs div').forEach(x => x.classList.toggle('on', x === t)); computeRows();
});

// ------------------------------------------------------------------ files, maps, checks
function download(name, text) {
  const a = document.createElement('a');
  a.href = URL.createObjectURL(new Blob([text], { type: 'application/octet-stream' }));
  a.download = name; document.body.appendChild(a); a.click();
  setTimeout(() => { URL.revokeObjectURL(a.href); a.remove(); }, 1000);
}
function saveSfmap() { if (!M) return; download(M.name + '.sfmap', sfmapText(toSfmap())); dirty = false; toast('Сохранено: ' + M.name + '.sfmap'); autosave(true); }
function exportDmm() { if (!M) return; download(M.name + '.dmm', toDmm()); toast('Экспортировано: ' + M.name + '.dmm'); }

function afterLoad() {
  undoStack.length = 0; redoStack.length = 0; selCell = selObj = selRect = null; linksDirty = true; dirty = false;
  invalidateAll(); fitView(); status(); updateCell(); if (tab === 'used') computeRows();
}
function fitView() {
  // frame the part of the map that is not empty space
  let x0 = M.width, y0 = M.height, x1 = 0, y1 = 0;
  for (let y = 0; y < M.height; y++) for (let x = 0; x < M.width; x++) {
    const st = M.tiles[idx(x, y)];
    if (st.some(p => { const t = M.prefabs[p].type; return !(t.startsWith('/turf/open/space') || t.startsWith('/area')); })) { x0 = Math.min(x0, x); x1 = Math.max(x1, x); y0 = Math.min(y0, y); y1 = Math.max(y1, y); }
  }
  if (x0 > x1) { x0 = 0; y0 = 0; x1 = M.width - 1; y1 = M.height - 1; }
  const w = view.clientWidth, h = view.clientHeight;
  cam.z = Math.max(0.06, Math.min(2, Math.min(w / ((x1 - x0 + 3) * 32), h / ((y1 - y0 + 3) * 32))));
  cam.x = (x0 + x1 + 1) / 2 * 32 - w / 2 / cam.z; cam.y = (M.height - (y0 + y1 + 1) / 2) * 32 - h / 2 / cam.z;
  needDraw = true;
}
function openText(name, text) {
  try {
    if (/\.dmm$/i.test(name)) loadSfmap(parseDmm(text, name.replace(/\.dmm$/i, '')));
    else loadSfmap(JSON.parse(text));
    toast('Открыто: ' + name);
  } catch (err) { toast('Не удалось открыть: ' + err.message); }
}
$('file').addEventListener('change', e => {
  const f = e.target.files[0]; if (!f) return;
  const r = new FileReader(); r.onload = () => openText(f.name, r.result); r.readAsText(f, 'utf-8');
  e.target.value = '';
});
function confirmLose() { return !dirty || confirm('Несохранённые изменения пропадут. Продолжить?'); }
$('bOpen').onclick = () => { if (confirmLose()) $('file').click(); };
$('bSave').onclick = saveSfmap;
$('bDmm').onclick = exportDmm;
$('bUndo').onclick = () => undo(false);
$('bRedo').onclick = () => undo(true);
document.querySelectorAll('.tool').forEach(b => b.onclick = () => setTool(b.dataset.tool));

const MAPS = window.SF_MAPS || {};
function buildMapPick() {
  const sel = $('mapPick');
  let h = '<option value="">— карты —</option>';
  for (const n in MAPS) h += '<option value="m:' + esc(n) + '">' + esc(n) + '</option>';
  try { const a = JSON.parse(localStorage.getItem('sfmapper.autosave.meta') || 'null'); if (a) h += '<option value="auto">⟲ автосохранение: ' + esc(a.name) + ' (' + esc(a.time) + ')</option>'; } catch (e) { }
  sel.innerHTML = h;
}
$('mapPick').onchange = e => {
  const v = e.target.value; e.target.value = '';
  if (!v || !confirmLose()) return;
  if (v === 'auto') { try { loadSfmap(JSON.parse(localStorage.getItem('sfmapper.autosave'))); toast('Восстановлено автосохранение'); } catch (err) { toast('Автосохранение повреждено'); } return; }
  loadSfmap(MAPS[v.slice(2)]); toast('Открыта карта ' + v.slice(2));
};
function autosave(force) {
  if (!M || (!dirty && !force)) return;
  try {
    localStorage.setItem('sfmapper.autosave', JSON.stringify(toSfmap()));
    localStorage.setItem('sfmapper.autosave.meta', JSON.stringify({ name: M.name, time: new Date().toLocaleString() }));
  } catch (e) { }
}
setInterval(() => autosave(false), 60000);

function modal(html, bind) {
  $('modalBox').innerHTML = html; $('modal').classList.add('on');
  const close = () => $('modal').classList.remove('on');
  $('modal').onclick = e => { if (e.target === $('modal')) close(); };
  if (bind) bind(close);
}
$('bNew').onclick = () => modal('<h2>Новая карта</h2><div class="fld">Имя <input id="nmN" value="NewStation"></div><div class="fld">Ширина <input id="nmW" type="number" value="100" min="10" max="1000"> Высота <input id="nmH" type="number" value="100" min="10" max="1000"></div>' +
  '<div class="muted">Пустой космос (/turf/open/space/basic, /area/space).</div><div style="margin-top:12px;text-align:right"><button class="btn" id="nmOk">Создать</button></div>', close => {
  $('nmOk').onclick = () => {
    if (!confirmLose()) return;
    const n = $('nmN').value.trim().replace(/[^\w\-]/g, '_') || 'map', w = Math.max(10, Math.min(1000, +$('nmW').value)), h = Math.max(10, Math.min(1000, +$('nmH').value));
    newMap(n, w, h); close();
  };
});
$('bHelp').onclick = () => modal('<h2>Справка</h2>' +
  '<p><b>Формат .sfmap</b> — карта из настоящих объектов: каждая клетка — стопка префабов (тип BM + переменные экземпляра в синтаксисе DM). Экспорт в .dmm и обратно без потерь; игра собирает станцию из .sfmap командой <code>python -E Tools/build_map.py &lt;карта.sfmap&gt;</code>.</p>' +
  '<p><kbd>1</kbd> кисть · <kbd>2</kbd> заливка (Shift — контур) · <kbd>3</kbd> ластик (Shift — все объекты) · <kbd>4</kbd> пипетка (Alt — зона) · <kbd>5</kbd> выбор · <kbd>6</kbd> зоны · <kbd>7</kbd> связи</p>' +
  '<p><kbd>R</kbd>/<kbd>Shift+R</kbd> повернуть кисть · <kbd>Ctrl+Z</kbd>/<kbd>Ctrl+Y</kbd> · <kbd>Ctrl+C</kbd>/<kbd>Ctrl+V</kbd> область · <kbd>Del</kbd> удалить (Shift — до космоса) · <kbd>G</kbd> сетка · <kbd>Ctrl+S</kbd> сохранить · <kbd>Esc</kbd> отмена</p>' +
  '<p>Перемещение — правая/средняя кнопка или пробел + мышь, колесо — масштаб. Ctrl+клик кистью — поставить второй такой же объект в клетку.</p>' +
  '<p><b>Связи</b> (как в BM): кнопки и гермоставни/конвейеры — <code>id</code>; контроллеры шлюзов — <code>id_tag</code> и <code>*_tag</code>; камеры и консоли — <code>network</code>; электрохромные окна — <code>electrochromatic_id</code>; шаттлы — <code>shuttle_id</code>. Инструмент «Связь»: щёлкните источник (кнопку, консоль), затем цель — цель получит то же значение. Выбранный объект показывает все свои связи.</p>');
$('bCheck').onclick = () => {
  if (!M) return;
  if (linksDirty) rebuildLinks();
  const P = [];
  for (let i = 0; i < M.tiles.length; i++) {
    const st = M.tiles[i], x = i % M.width, y = Math.floor(i / M.width);
    if (turfIdx(st) < 0) P.push([x, y, 'нет пола/турфа']);
    if (areaIdx(st) < 0) P.push([x, y, 'нет зоны']);
    const seen = new Set();
    for (const p of st) {
      const inf = pinfo(p);
      if (inf.missing) P.push([x, y, 'тип не найден в BM: ' + inf.type]);
      if (/\/obj\/machinery\/door\/(airlock|poddoor)/.test(inf.type)) { if (seen.has('door')) P.push([x, y, 'две двери в одной клетке']); seen.add('door'); }
      if (/\/obj\/structure\/grille$/.test(inf.type) && seen.has('grille')) P.push([x, y, 'две решётки в клетке']);
      if (/\/obj\/structure\/grille$/.test(inf.type)) seen.add('grille');
    }
  }
  linkGroups.forEach((g, gk) => {
    const [f, v] = gk.split('\u0000');
    if (f === 'tag' && g.length === 1 && /button|door_timer|conveyor_switch|embedded_controller/.test(M.prefabs[g[0].pid].type))
      P.push([g[0].x, g[0].y, pinfo(g[0].pid).name + ': ' + g[0].key + ' = ' + v + ' ни с чем не связан']);
  });
  let h = '<h2>Проверка карты</h2>' + (P.length ? '<div class="muted">' + P.length + ' замечаний</div>' : '<div>Замечаний нет.</div>') + '<div class="problems">';
  P.slice(0, 400).forEach((p, i) => h += '<div class="row" data-i="' + i + '"><span class="pt">' + (p[0] + 1) + ',' + (p[1] + 1) + '</span> ' + esc(p[2]) + '</div>');
  modal(h + '</div>', close => document.querySelectorAll('.problems .row').forEach(r => r.onclick = () => { const p = P[+r.dataset.i]; close(); centerOn(p[0], p[1]); selectCell(p[0], p[1]); }));
};

// ------------------------------------------------------------------ status, toast, loop
let toastT = 0;
function toast(t) { const el = $('toast'); el.textContent = t; el.classList.add('on'); clearTimeout(toastT); toastT = setTimeout(() => el.classList.remove('on'), 2600); }
function status() {
  if (!M) return;
  $('sMap').innerHTML = '<b>' + esc(M.name) + '</b> ' + M.width + '×' + M.height + (dirty ? ' •' : '');
  if (hover && inMap(...hover)) {
    $('sPos').textContent = 'x ' + (hover[0] + 1) + ', y ' + (hover[1] + 1);
    const a = areaOf(...hover); $('sArea').textContent = a != null ? pinfo(a).name : '';
  }
  $('sZoom').textContent = Math.round(cam.z * 100) + '%';
  $('sInfo').textContent = { place: 'Кисть', fill: 'Заливка', erase: 'Ластик', pick: 'Пипетка', select: 'Выбор', area: 'Зоны' + (areaBrush ? ': ' + pinfo(intern(areaBrush.type, {})).name : ''), link: 'Связь' + (linkSrc ? ' — выберите цель' : ' — выберите источник') }[tool];
}
function loop() { if (needDraw) { draw(); status(); } requestAnimationFrame(loop); }

window.addEventListener('resize', () => { resize(); refreshList(); });
window.addEventListener('beforeunload', e => { if (dirty) { autosave(true); e.preventDefault(); e.returnValue = ''; } });
resize(); buildLayers(); buildBrush(); buildMapPick(); setTool('place');
if (!window.SF_CATALOG) toast('Нет каталога: запустите MapEditor.bat (он строит catalog/ из BlueMoon)');
const first = Object.keys(MAPS)[0];
if (first) loadSfmap(MAPS[first]); else newMap('NewStation', 100, 100);
computeRows();
loop();
window.SFMapper = { get map() { return M; }, toSfmap, toDmm, parseDmm, loadSfmap, pinfo, setTool, setBrush, placeAt, commit, begin, undo, centerOn, selectCell, layers, cam, rebuildLinks, get linkGroups() { return linkGroups; } };
})();
