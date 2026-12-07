/** Citadelle v2: original map built on the classic 3-lane grammar of tactical shooters.
 *  Coordinates in a 0..100 square, north = CT spawn, south = T spawn. Names are generic callouts. */
export type Pt = [number, number];
export type NodeId =
  | "tSpawn" | "tOutside" | "longDoors" | "aLong" | "aSite" | "tMid" | "mid" | "short" | "connector"
  | "upperTun" | "tunnels" | "bEntrance" | "bSite" | "ctSpawn" | "aRamp" | "bBack";

export const NODES: Record<NodeId, { p: Pt; label: string }> = {
  tSpawn: { p: [50, 91], label: "Spawn T" },
  tOutside: { p: [24, 82], label: "Extérieur long" },
  longDoors: { p: [14, 64], label: "Portes long" },
  aLong: { p: [14, 40], label: "Long A" },
  aSite: { p: [26, 20], label: "Site A" },
  aRamp: { p: [36, 30], label: "Rampe A" },
  tMid: { p: [50, 72], label: "Haut mid" },
  mid: { p: [50, 52], label: "Mid" },
  short: { p: [38, 40], label: "Court A" },
  connector: { p: [62, 38], label: "Connecteur" },
  upperTun: { p: [78, 80], label: "Tunnels haut" },
  tunnels: { p: [86, 60], label: "Tunnels" },
  bEntrance: { p: [80, 42], label: "Entrée B" },
  bSite: { p: [76, 22], label: "Site B" },
  bBack: { p: [88, 14], label: "Fond B" },
  ctSpawn: { p: [52, 9], label: "Spawn CT" },
};

/** Walkable corridors drawn on the radar (polylines with a width). */
export const CORRIDORS: { path: NodeId[]; w: number }[] = [
  { path: ["tSpawn", "tOutside", "longDoors", "aLong", "aSite"], w: 9 },
  { path: ["tSpawn", "tMid", "mid", "short", "aRamp", "aSite"], w: 8 },
  { path: ["mid", "connector", "bSite"], w: 6 },
  { path: ["tSpawn", "upperTun", "tunnels", "bEntrance", "bSite"], w: 8 },
  { path: ["aSite", "ctSpawn", "bSite"], w: 9 },
  { path: ["ctSpawn", "mid"], w: 6 },
  { path: ["bSite", "bBack"], w: 7 },
];

export const SITES = {
  A: { rect: [12, 10, 26, 18] as [number, number, number, number], plant: [20, 14, 12, 10] as [number, number, number, number], boxes: [[16, 12, 4, 4], [29, 21, 4, 3], [22, 24, 3, 3]] as [number, number, number, number][] },
  B: { rect: [66, 10, 26, 20] as [number, number, number, number], plant: [70, 14, 12, 10] as [number, number, number, number], boxes: [[72, 16, 4, 4], [84, 22, 3, 4], [68, 26, 4, 3]] as [number, number, number, number][] },
};

export type Lane = "long" | "short" | "connector" | "tunnels";
/** T routes: lane -> path ending on a site, and where the CT hold on that lane meets them. */
export const LANES: Record<Lane, { path: NodeId[]; site: "A" | "B"; contact: NodeId; travel: number }> = {
  long: { path: ["tSpawn", "tOutside", "longDoors", "aLong", "aSite"], site: "A", contact: "aLong", travel: 22 },
  short: { path: ["tSpawn", "tMid", "mid", "short", "aSite"], site: "A", contact: "short", travel: 20 },
  connector: { path: ["tSpawn", "tMid", "mid", "connector", "bSite"], site: "B", contact: "connector", travel: 21 },
  tunnels: { path: ["tSpawn", "upperTun", "tunnels", "bEntrance", "bSite"], site: "B", contact: "bEntrance", travel: 20 },
};

export type CtPos = "aAnchor" | "aLong" | "mid" | "bAnchor" | "bEntrance";
export const CT_POS: Record<CtPos, { node: NodeId; label: string; lanes: Lane[]; site: "A" | "B" | "mid"; longRange: boolean }> = {
  aAnchor: { node: "aSite", label: "Ancre A", lanes: [], site: "A", longRange: false },
  aLong: { node: "aLong", label: "Long A", lanes: ["long"], site: "A", longRange: true },
  mid: { node: "mid", label: "Mid", lanes: ["short", "connector"], site: "mid", longRange: true },
  bAnchor: { node: "bSite", label: "Ancre B", lanes: [], site: "B", longRange: false },
  bEntrance: { node: "bEntrance", label: "Entrée B", lanes: ["tunnels"], site: "B", longRange: false },
};
export const CT_ORDER: CtPos[] = ["aLong", "aAnchor", "mid", "bEntrance", "bAnchor"];
/** Seconds for a CT to rotate from one area to another. */
export const ROTATE_TIME = { sameSite: 4, fromMid: 9, crossSite: 15 };

/** Natural CT positions per role: playing elsewhere costs a small hold malus. */
export const NATURAL_POS: Record<string, CtPos[]> = {
  Entry: ["aLong", "bEntrance"],
  AWPer: ["aLong", "mid"],
  Support: ["aAnchor", "bAnchor"],
  Lurker: ["mid", "bEntrance"],
  IGL: ["aAnchor", "bAnchor", "mid"],
};
export const DEFAULT_CT_POS: CtPos[] = ["bEntrance", "aLong", "bAnchor", "mid", "aAnchor"]; // in ROLES order

// sqrt rather than Math.hypot: same bits in JavaScript and C# (Unity port parity)
export const dist = (a: Pt, b: Pt) => { const dx = a[0] - b[0], dy = a[1] - b[1]; return Math.sqrt(dx * dx + dy * dy); };
const ADJ = new Map<NodeId, { to: NodeId; d: number }[]>();
for (const c of CORRIDORS) for (let i = 1; i < c.path.length; i++) {
  const a = c.path[i - 1]!, b = c.path[i]!, d = dist(NODES[a].p, NODES[b].p);
  if (!ADJ.has(a)) ADJ.set(a, []);
  if (!ADJ.has(b)) ADJ.set(b, []);
  ADJ.get(a)!.push({ to: b, d }); ADJ.get(b)!.push({ to: a, d });
}
const ROUTES = new Map<string, NodeId[]>();
/** Shortest walkable route between two callouts (Dijkstra on 16 nodes, memoised). */
export function route(from: NodeId, to: NodeId): NodeId[] {
  const key = from + ">" + to;
  const hit = ROUTES.get(key);
  if (hit) return hit;
  const best = new Map<NodeId, number>([[from, 0]]), prev = new Map<NodeId, NodeId>();
  const open: NodeId[] = [from];
  while (open.length) {
    open.sort((x, y) => best.get(x)! - best.get(y)!);
    const u = open.shift()!;
    if (u === to) break;
    for (const e of ADJ.get(u) ?? []) {
      const nd = best.get(u)! + e.d;
      if (nd < (best.get(e.to) ?? Infinity)) { best.set(e.to, nd); prev.set(e.to, u); open.push(e.to); }
    }
  }
  const out: NodeId[] = [to];
  while (out[0] !== from) { const p = prev.get(out[0]!); if (!p) break; out.unshift(p); }
  ROUTES.set(key, out);
  return out;
}
export const routeLen = (r: NodeId[]) => r.reduce((a, n, i) => (i ? a + dist(NODES[r[i - 1]!].p, NODES[n].p) : 0), 0);
export const siteNode = (s: "A" | "B"): NodeId => (s === "A" ? "aSite" : "bSite");
