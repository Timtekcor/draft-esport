/** Citadelle v3: a walkable grid with walls, chokepoints, cover and sightlines.
 *  1 map unit = 40 game units (a CS-scale map is about 4 000 units across). North (y=0) = CT spawn. */
export type Vec = [number, number];
export const W = 100, H = 100;
export const GU = 40; // game units per map unit

type Rect = [number, number, number, number]; // x, y, w, h

/** Walkable areas. Names are generic callouts; the layout is original. */
export const AREAS: { name: string; r: Rect }[] = [
  { name: "Spawn T", r: [38, 86, 24, 10] },
  { name: "Extérieur long", r: [14, 80, 28, 10] },
  { name: "Long A", r: [11, 26, 10, 54] },
  { name: "Fosse", r: [6, 34, 5, 10] },
  { name: "Site A", r: [12, 8, 30, 20] },
  { name: "Rampe A", r: [34, 28, 7, 10] },
  { name: "Court A", r: [32, 38, 16, 6] },
  { name: "Haut mid", r: [45, 76, 10, 10] },
  { name: "Mid", r: [45, 46, 10, 30] },
  { name: "Mid CT", r: [44, 30, 12, 16] },
  { name: "Allée CT", r: [46, 16, 8, 14] },
  { name: "Spawn CT", r: [38, 4, 28, 12] },
  { name: "Connecteur", r: [55, 32, 13, 8] },
  { name: "Site B", r: [64, 8, 28, 26] },
  { name: "Tunnels haut", r: [58, 82, 32, 8] },
  { name: "Tunnels", r: [80, 44, 10, 46] },
  { name: "Portes B", r: [80, 32, 10, 12] },
];
/** Walls carved back out of the areas to make chokepoints (doors). */
export const WALLS: Rect[] = [
  [11, 63, 4, 3], [18, 63, 3, 3], // long doors: gap x 15..18
  [44, 45, 3, 2], [53, 45, 3, 2], // mid doors: gap x 47..53
  [80, 36, 2, 2], [88, 36, 2, 2], // B doors: gap x 82..88
  [80, 46, 6, 2], [83, 54, 7, 3], [80, 70, 6, 3], // tunnels zig-zag: no sightline from B doors to the tunnel exit
  [60, 32, 2, 5], // connector pillar: no sightline from short A across to site B
];
/** Cover: blocks movement and sight (boxes, pillars). */
export const BOXES: Rect[] = [
  [18, 12, 4, 4], [30, 20, 4, 3], [23, 22, 3, 3], // site A
  [72, 16, 4, 4], [84, 22, 3, 4], [68, 26, 4, 3], // site B
  [11, 48, 2, 3], // long, pillar on the west wall
  [47, 60, 6, 2], // mid crates
  [46, 83, 8, 2], [47, 17, 6, 2], // spawn cover: no spawn-to-spawn sightline down mid
];
export const PLANT: Record<"A" | "B", Rect> = { A: [20, 14, 12, 10], B: [70, 14, 12, 10] };

const open = new Uint8Array(W * H);
for (const a of AREAS) fill(a.r, 1);
for (const w of WALLS) fill(w, 0);
for (const b of BOXES) fill(b, 0);
function fill(r: Rect, v: number) {
  for (let y = r[1]; y < r[1] + r[3]; y++) for (let x = r[0]; x < r[0] + r[2]; x++) if (x >= 0 && y >= 0 && x < W && y < H) open[y * W + x] = v;
}
export const isOpen = (x: number, y: number) => x >= 0 && y >= 0 && x < W && y < H && open[Math.floor(y) * W + Math.floor(x)] === 1;
export const openGrid = () => open;

export const dist = (a: Vec, b: Vec) => { const dx = a[0] - b[0], dy = a[1] - b[1]; return Math.sqrt(dx * dx + dy * dy); };
export function inRect(p: Vec, r: Rect) { return p[0] >= r[0] && p[0] < r[0] + r[2] && p[1] >= r[1] && p[1] < r[1] + r[3]; }
export function areaOf(p: Vec): string {
  for (const a of AREAS) if (inRect(p, a.r)) return a.name;
  return "";
}

const losCache = new Map<number, boolean>();
/** Static line of sight (walls and boxes), sampled every 0.4 units, cached per cell pair. */
export function losStatic(a: Vec, b: Vec): boolean {
  const ca = Math.floor(a[1]) * W + Math.floor(a[0]), cb = Math.floor(b[1]) * W + Math.floor(b[0]);
  const key = ca < cb ? ca * 10007 + cb : cb * 10007 + ca;
  const hit = losCache.get(key);
  if (hit !== undefined) return hit;
  const ax = Math.floor(a[0]) + 0.5, ay = Math.floor(a[1]) + 0.5, bx = Math.floor(b[0]) + 0.5, by = Math.floor(b[1]) + 0.5;
  const d = Math.sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay));
  const n = Math.ceil(d / 0.4);
  let ok = true;
  for (let i = 1; i < n; i++) {
    const x = ax + ((bx - ax) * i) / n, y = ay + ((by - ay) * i) / n;
    if (!isOpen(x, y)) { ok = false; break; }
  }
  losCache.set(key, ok);
  return ok;
}
/** Does the segment a-b cross a smoke of radius r centred on c? */
export function segBlockedBy(a: Vec, b: Vec, c: Vec, r: number): boolean {
  const dx = b[0] - a[0], dy = b[1] - a[1];
  const l2 = dx * dx + dy * dy;
  let t = l2 > 0 ? ((c[0] - a[0]) * dx + (c[1] - a[1]) * dy) / l2 : 0;
  t = Math.max(0, Math.min(1, t));
  const px = a[0] + dx * t - c[0], py = a[1] + dy * t - c[1];
  return px * px + py * py < r * r;
}

const fields = new Map<number, Float64Array>();
const SQ2 = Math.sqrt(2);
/** Walking distance from every cell to a target cell (Dijkstra, 8 neighbours, no corner cutting). */
export function field(target: Vec): Float64Array {
  const tc = Math.floor(target[1]) * W + Math.floor(target[0]);
  const hit = fields.get(tc);
  if (hit) return hit;
  const d = new Float64Array(W * H).fill(Infinity);
  d[tc] = 0;
  // bucketed queue (costs are small multiples): simple binary heap
  const heap: number[] = [tc];
  const push = (c: number) => { heap.push(c); let i = heap.length - 1; while (i > 0) { const p = (i - 1) >> 1; if (d[heap[p]!]! <= d[heap[i]!]!) break; [heap[p], heap[i]] = [heap[i]!, heap[p]!]; i = p; } };
  const pop = () => { const top = heap[0]!; const last = heap.pop()!; if (heap.length) { heap[0] = last; let i = 0; for (;;) { const l = 2 * i + 1, r = l + 1; let m = i; if (l < heap.length && d[heap[l]!]! < d[heap[m]!]!) m = l; if (r < heap.length && d[heap[r]!]! < d[heap[m]!]!) m = r; if (m === i) break; [heap[m], heap[i]] = [heap[i]!, heap[m]!]; i = m; } } return top; };
  const seen = new Uint8Array(W * H);
  while (heap.length) {
    const c = pop();
    if (seen[c]) continue;
    seen[c] = 1;
    const x = c % W, y = (c - x) / W;
    for (let oy = -1; oy <= 1; oy++) for (let ox = -1; ox <= 1; ox++) {
      if (!ox && !oy) continue;
      const nx = x + ox, ny = y + oy;
      if (nx < 0 || ny < 0 || nx >= W || ny >= H) continue;
      const n = ny * W + nx;
      if (!open[n]) continue;
      if (ox && oy && (!open[y * W + nx] || !open[ny * W + x])) continue;
      const nd = d[c]! + (ox && oy ? SQ2 : 1);
      if (nd < d[n]!) { d[n] = nd; push(n); }
    }
  }
  fields.set(tc, d);
  return d;
}
export const walkDist = (from: Vec, to: Vec) => field(to)[Math.floor(from[1]) * W + Math.floor(from[0])]!;

/** Next point to walk toward: follow the distance field downhill, then take the farthest cell still in clear sight (string pulling). */
export function steer(pos: Vec, to: Vec): Vec {
  const f = field(to);
  let c = Math.floor(pos[1]) * W + Math.floor(pos[0]);
  if (!Number.isFinite(f[c]!)) return to;
  let best: Vec = to;
  for (let k = 0; k < 14; k++) {
    if (f[c] === 0) return to;
    const x = c % W, y = (c - x) / W;
    let nb = c;
    for (let oy = -1; oy <= 1; oy++) for (let ox = -1; ox <= 1; ox++) {
      const nx = x + ox, ny = y + oy;
      if (nx < 0 || ny < 0 || nx >= W || ny >= H) continue;
      const n = ny * W + nx;
      if (f[n]! < f[nb]!) nb = n;
    }
    if (nb === c) break;
    c = nb;
    const p: Vec = [(c % W) + 0.5, Math.floor(c / W) + 0.5];
    if (k === 0 || losStatic(pos, p)) best = p; else break;
  }
  return f[c] === 0 && losStatic(pos, to) ? to : best;
}
