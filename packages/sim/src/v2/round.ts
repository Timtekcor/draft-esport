/** ClutchDeck round engine v2: a spatial, timed CS-like round.
 *  Deterministic generator: yields timed events and, when a team must choose, a Decision.
 *  The caller answers decisions with gen.next(answer). Same seed + same answers = same round. */
import type { Rng } from "../rng.js";
import { CT_POS, LANES, NATURAL_POS, NODES, SITES, route, routeLen, siteNode, type CtPos, type Lane, type NodeId, type Pt } from "./map.js";
import type { CtSetup, Decision, MatchState, PlayerState, RoundEvent, RoundPlan, Side, TCall, TeamSetup, Weapon } from "./types.js";

export interface V2Params {
  scale: number; skill: number; hold: number; offPos: number; awpLong: number; util: number; utilK: number; famK: number; ctUtil: number;
  num: number; trade: number; duo: number; postPlant: number; flank: number; clutchK: number; surprise: number;
  formSd: number; tSpeed: number; ctSpeed: number; tilt: number; boost: number; gs: number; site: number;
}
export const V2: V2Params = {
  scale: 9, skill: 54, hold: 5.5, offPos: 2, awpLong: 3, util: 2, utilK: 0.06, famK: 0.7, ctUtil: 2,
  num: 1.2, trade: 3, duo: 1.5, postPlant: 4, flank: 3, clutchK: 0.12, surprise: 2,
  formSd: 1.5, tSpeed: 4.4, ctSpeed: 5.2, tilt: 0.8, boost: 1.5, gs: 0.04, site: 5,
};

const W: Record<Weapon, number> = { pistol: 0, smg: 2.5, rifle: 5, awp: 5.5 };
export const ROUND_TIME = 115, BOMB_TIME = 40, PLANT_TIME = 3.5;

export interface RoundOutcome {
  winner: Side; reason: "élimination" | "bombe" | "défuse" | "temps";
  planted: boolean; site: "A" | "B" | null; duration: number;
  saved: Record<Side, number[]>; kills: { killer: Side; idx: number; weapon: Weapon }[];
}

export interface DecisionPolicy { (d: Decision, ctx: { state: MatchState; teams: Record<Side, TeamSetup>; rng: Rng; seenA: number; seenB: number }): string }

export interface RoundCtx {
  state: MatchState;
  teams: Record<Side, TeamSetup>;
  plan: RoundPlan;
  rng: Rng;
  /** sides answered by the caller (yield); the others use `policy` */
  interactive: Record<Side, boolean>;
  policy: DecisionPolicy;
  P?: V2Params;
}

interface Group { members: number[]; lane: Lane | null; from: NodeId; start: number; pace: number; kind: "exec" | "lurk" | "info" | "fake"; site: "A" | "B" }

/** Lane assignment by T call, indexes in ROLES order: 0 Entry, 1 AWPer, 2 Support, 3 Lurker, 4 IGL. */
export function tGroups(call: TCall): Group[] {
  const g = (members: number[], lane: Lane, start: number, kind: Group["kind"], pace = 1): Group =>
    ({ members, lane, from: LANES[lane].path[1]!, start, pace, kind, site: LANES[lane].site });
  switch (call) {
    case "execA": return [g([0, 1], "long", 20, "exec"), g([2, 4], "short", 22, "exec"), g([3], "tunnels", 26, "lurk", 0.8)];
    case "execB": return [g([0, 1, 2, 4], "tunnels", 20, "exec"), g([3], "connector", 24, "exec")];
    case "splitA": return [g([0, 3], "long", 24, "exec"), g([1, 2, 4], "short", 24, "exec")];
    case "rushB": return [g([0, 1, 2, 3, 4], "tunnels", 2, "exec", 1.3)];
    case "default": return [g([1, 3], "long", 18, "info"), g([2], "short", 18, "info"), g([4], "connector", 18, "info"), g([0], "tunnels", 18, "info")];
    case "fakeAtoB": return [g([3], "long", 14, "fake"), g([0, 1, 2, 4], "tunnels", 40, "exec")];
  }
}

/** CT positions after applying the round setup to the club's position chart. */
export function ctPositions(base: CtPos[], setup: CtSetup): CtPos[] {
  const pos = [...base];
  const swap = (from: CtPos, to: CtPos) => { const i = pos.indexOf(from); if (i >= 0) pos[i] = to; };
  if (setup === "stackA") swap("bEntrance", "aAnchor");
  if (setup === "stackB") swap("aLong", "bAnchor");
  return pos;
}

const other = (s: Side): Side => (s === "A" ? "B" : "A");
const lerp = (a: Pt, b: Pt, k: number): Pt => [a[0] + (b[0] - a[0]) * k, a[1] + (b[1] - a[1]) * k];

export function* playRound(ctx: RoundCtx): Generator<RoundEvent | Decision, RoundOutcome, string | undefined> {
  const { state, teams, plan, rng } = ctx;
  const P = ctx.P ?? V2;
  const C = state.ctSide, T = other(C);
  const ps: Record<Side, PlayerState[]> = state.players;
  const alive: Record<Side, Set<number>> = { A: new Set([0, 1, 2, 3, 4]), B: new Set([0, 1, 2, 3, 4]) };
  const node: Record<Side, NodeId[]> = { A: Array(5).fill("tSpawn"), B: Array(5).fill("tSpawn") };
  const buf: RoundEvent[] = [];
  const kills: RoundOutcome["kills"] = [];
  const fam = Math.min(3, state.familiarity[T][plan.tCall] ?? 0);
  let seen = { A: 0, B: 0 }; // T players seen by CT per site
  let tNow = 0;

  const emit = (e: RoundEvent) => buf.push(e);
  function* flush(): Generator<RoundEvent, void, unknown> {
    buf.sort((a, b) => a.t - b.t);
    for (const e of buf.splice(0)) yield e;
  }
  const move = (side: Side, idx: number, to: NodeId, t: number, speed: number): number => {
    const r = route(node[side][idx]!, to);
    const t1 = t + routeLen(r) / speed;
    if (r.length > 1) emit({ t, type: "move", team: side, idx, path: r.map((n) => NODES[n].p), t1 });
    node[side][idx] = to;
    return t1;
  };

  // ---- ratings
  const R = (side: Side, i: number) => teams[side].baseR[i]! + state.form[side] - Math.max(0, state.tilt[side]) * P.tilt + (state.boost[side] > 0 ? P.boost : 0);
  const gear = (side: Side, i: number, vs: PlayerState) => {
    const p = ps[side][i]!;
    let m = W[p.weapon] + (p.armor ? 0 : -2.5);
    if (p.weapon === "pistol" && vs.armor) m -= 1;
    return m;
  };
  const duos = (side: Side, i: number, group: number[]) => {
    const me = teams[side].players[i]!;
    return group.some((j) => j !== i && alive[side].has(j) && teams[side].players[j]!.team === me.team);
  };
  const clutch = (side: Side, i: number) => {
    if (alive[side].size !== 1 || alive[other(side)].size < 2) return 0;
    return (teams[side].players[i]!.CLUTCH - 70) * P.clutchK + teams[side].mental;
  };

  interface FightOpt { at: NodeId; t0: number; tBonus?: number; cBonus?: number; cHold?: boolean; longRange?: boolean; firstT?: number }
  /** Sequential duels between two groups until one is wiped. Returns end time. */
  function fight(tg: number[], cg: number[], o: FightOpt): number {
    let t = o.t0;
    let lastDeath: Side | null = null, lastT = -9;
    const tl = tg.filter((i) => alive[T].has(i)), cl = cg.filter((i) => alive[C].has(i));
    let first = true;
    while (tl.length && cl.length) {
      const ti = first && o.firstT !== undefined && tl.includes(o.firstT) ? o.firstT
        : rng.pickWeighted(tl, tl.map((i) => (i === 0 && tl.length >= 3 ? 2.5 : 1)));
      const ci = rng.pickWeighted(cl, cl.map(() => 1));
      const skill = R(T, ti) - R(C, ci);
      let rt = gear(T, ti, ps[C][ci]!) + (o.tBonus ?? 0) + clutch(T, ti);
      let rc = gear(C, ci, ps[T][ti]!) + (o.cBonus ?? 0) + clutch(C, ci);
      if (o.cHold) {
        const pos = cPos[ci]!;
        const natural = NATURAL_POS[teams[C].players[ci]!.role]!.includes(pos);
        rc += P.hold + (teams[C].players[ci]!.GAMESENSE - 70) * P.gs - (natural ? 0 : P.offPos);
        if (o.longRange && ps[C][ci]!.weapon === "awp") rc += P.awpLong;
      }
      rt += (tl.length - cl.length) * P.num;
      if (lastDeath === T && t - lastT < 4) rt += P.trade;
      if (lastDeath === C && t - lastT < 4) rc += P.trade;
      if (duos(T, ti, tl)) rt += P.duo * 0.5;
      if (duos(C, ci, cl)) rc += P.duo * 0.5;
      t += 0.6 + rng.next() * 2.4;
      const trade = lastDeath !== null && t - lastT < 4;
      const tWins = rng.next() < 1 / (1 + Math.exp(-(skill / P.skill + (rt - rc) / P.scale)));
      const [ks, ki, vs, vi]: [Side, number, Side, number] = tWins ? [T, ti, C, ci] : [C, ci, T, ti];
      alive[vs].delete(vi);
      (vs === T ? tl : cl).splice((vs === T ? tl : cl).indexOf(vi), 1);
      ps[vs][vi]!.alive = false; ps[vs][vi]!.deaths++; ps[ks][ki]!.kills++;
      kills.push({ killer: ks, idx: ki, weapon: ps[ks][ki]!.weapon });
      emit({ t, type: "kill", killer: { team: ks, idx: ki }, victim: { team: vs, idx: vi }, weapon: ps[ks][ki]!.weapon, at: o.at, trade: trade && lastDeath === ks });
      lastDeath = vs; lastT = t; first = false;
    }
    tNow = Math.max(tNow, t);
    return t;
  }
  const done = () => alive[T].size === 0 || alive[C].size === 0;
  const utilBonus = (g: number[]) => {
    const live = g.filter((i) => alive[T].has(i));
    const u = live.reduce((a, i) => a + ps[T][i]!.util, 0);
    if (u < 2 || !live.length) return 0;
    for (const i of live) ps[T][i]!.util = Math.max(0, ps[T][i]!.util - 1);
    const best = Math.max(...live.map((i) => teams[T].players[i]!.UTILITY));
    return P.util + (best - 70) * P.utilK + fam * P.famK;
  };
  const util = (kind: "smoke" | "flash" | "molly", n: NodeId, t: number, team: Side, toward?: NodeId) => {
    const p = toward ? lerp(NODES[n].p, NODES[toward].p, 0.35) : NODES[n].p;
    emit({ t, type: "util", kind, at: [p[0] + (rng.next() - 0.5) * 3, p[1] + (rng.next() - 0.5) * 3], team });
  };

  // ---- setup: CT take positions
  const cPos = ctPositions(teams[C].ctPos, plan.ctSetup);
  const posNode = (i: number) => CT_POS[cPos[i]!].node;
  const avail: number[] = Array(5).fill(0); // time each CT is at node[C][i]
  for (let i = 0; i < 5; i++) { node[C][i] = "ctSpawn"; avail[i] = move(C, i, posNode(i), 0.5 + rng.next(), P.ctSpeed); }
  const rotated: boolean[] = Array(5).fill(false);
  const holders = (lane: Lane, t: number) => [0, 1, 2, 3, 4].filter((i) => alive[C].has(i) && !rotated[i] && CT_POS[cPos[i]!].lanes.includes(lane) && node[C][i] === posNode(i) && avail[i]! <= t + 3);

  // ---- T stage
  const groups = tGroups(plan.tCall);
  for (const g of groups) for (const i of g.members) move(T, i, g.from, 0.5 + rng.next(), P.tSpeed);

  const decided: Partial<Record<"A" | "B", boolean>> = {};
  function* ask(d: Decision): Generator<RoundEvent | Decision, string, string | undefined> {
    yield* flush();
    if (ctx.interactive[d.team]) {
      const a = yield d;
      return a && (d.options as readonly string[]).includes(a) ? a : d.options[0]!;
    }
    return ctx.policy(d, { state, teams, rng, seenA: seen.A, seenB: seen.B });
  }
  /** CT may rotate toward a site once per site. */
  function* rotateCheck(site: "A" | "B", t: number, n: number, text: string): Generator<RoundEvent | Decision, void, string | undefined> {
    if (decided[site] || done()) return;
    decided[site] = true;
    seen[site] += n;
    const a = yield* ask({ kind: "rotate", team: C, t, site, seen: seen[site], prompt: text, options: ["rotate", "hold"] });
    if (a !== "rotate") { emit({ t, type: "info", text: "Les CT gardent leurs positions" }); return; }
    const away = [0, 1, 2, 3, 4].filter((i) => alive[C].has(i) && CT_POS[cPos[i]!].site !== site && node[C][i] !== siteNode(site));
    const otherAnchor = away.find((i) => CT_POS[cPos[i]!].lanes.length === 0 && CT_POS[cPos[i]!].site !== "mid");
    for (const i of away) {
      if (i === otherAnchor && away.length > 1) continue;
      rotated[i] = true;
      avail[i] = move(C, i, siteNode(site), t + 2, P.ctSpeed);
    }
    emit({ t, type: "info", text: `Rotation CT vers ${site}` });
  }

  // ---- phase 1: aggressive CT info plays
  if (plan.ctSetup === "aggressive") {
    for (const [pos, lanes, at] of [["aLong", ["long"], "longDoors"], ["mid", ["short", "connector"], "tMid"]] as const) {
      const i = cPos.indexOf(pos);
      if (i < 0 || !alive[C].has(i)) continue;
      const tg = groups.filter((g) => g.lane && (lanes as readonly Lane[]).includes(g.lane)).flatMap((g) => g.members).filter((j) => alive[T].has(j));
      const t0 = 9 + rng.next() * 4;
      move(C, i, at, avail[i]!, P.ctSpeed);
      if (tg.length && rng.next() < 0.75) {
        const rushing = plan.tCall === "rushB";
        fight([tg[0]!], [i], { at, t0: t0 + 2, cBonus: rushing ? -P.surprise : P.surprise });
        if (alive[C].has(i)) { seen[LANES[(lanes as readonly Lane[])[0]!].site] += tg.length; emit({ t: t0 + 3, type: "info", text: `Info : ${tg.length} T vus vers ${NODES[at].label}` }); }
      }
      if (alive[C].has(i)) avail[i] = move(C, i, posNode(i), t0 + 4, P.ctSpeed);
      if (done()) break;
    }
  }

  // ---- phase 2: default spread and site decision
  let execGroups = groups.filter((g) => g.kind === "exec");
  const lurkers = groups.filter((g) => g.kind === "lurk" || g.kind === "fake");
  if (plan.tCall === "default" && !done()) {
    const cs: Record<"A" | "B", number> = { A: 0, B: 0 };
    for (const g of groups) {
      const ta = g.start + routeLen(route(g.from, LANES[g.lane!].contact)) / P.tSpeed + rng.next() * 6;
      const h = holders(g.lane!, ta);
      cs[g.site] += h.length;
      if (h.length && rng.next() < 0.5) {
        for (const i of g.members) move(T, i, LANES[g.lane!].contact, g.start, P.tSpeed);
        fight(g.members.slice(0, 1), h.slice(0, 1), { at: LANES[g.lane!].contact, t0: ta, cHold: true, longRange: CT_POS[cPos[h[0]!]!].longRange });
        if (done()) break;
      }
    }
    if (!done()) {
      const tDec = 48;
      const a = yield* ask({ kind: "site", team: T, t: tDec, prompt: `Default : CT repérés ${cs.A} à A, ${cs.B} à B. Quel site attaquer ?`, options: ["A", "B"] });
      const site = a as "A" | "B";
      const lanesOf = (s: "A" | "B"): Lane[] => (s === "A" ? ["long", "short"] : ["tunnels", "connector"]);
      execGroups = [];
      for (const g of groups) {
        const live = g.members.filter((i) => alive[T].has(i));
        if (!live.length) continue;
        const lane = lanesOf(site).includes(g.lane!) ? g.lane! : lanesOf(site)[g.lane === "connector" || g.lane === "short" ? 1 : 0]!;
        execGroups.push({ members: live, lane, from: g.from, start: tDec + 3, pace: 1, kind: "exec", site });
      }
    }
  }
  const tSite: "A" | "B" = execGroups[0]?.site ?? "A";

  // ---- phase 3: fake noise
  for (const g of lurkers.filter((x) => x.kind === "fake")) {
    if (done()) break;
    const n = LANES[g.lane!].contact;
    util("smoke", n, 22, T, siteNode(g.site)); util("flash", n, 23, T); util("molly", n, 24, T, siteNode(g.site));
    for (const i of g.members) move(T, i, LANES[g.lane!].path[2]!, 15, P.tSpeed);
    yield* rotateCheck(g.site, 25, 3, `Grenades et bruit sur ${NODES[n].label} : plusieurs T entendus. Rotation vers ${g.site} ?`);
  }

  // ---- phase 4: lane contacts in time order
  type Arr = { g: Group; t: number; live: number[] };
  const arrivals: Arr[] = [];
  const contacts = [...execGroups, ...lurkers.filter((x) => x.kind === "lurk")]
    .map((g) => ({ g, t: g.start + routeLen(route(g.from, LANES[g.lane!].contact)) / (P.tSpeed * g.pace) }))
    .sort((a, b) => a.t - b.t);
  let flankers: number[] = [];
  for (const { g, t } of contacts) {
    if (done()) break;
    const live = g.members.filter((i) => alive[T].has(i));
    if (!live.length) continue;
    const contact = LANES[g.lane!].contact;
    for (const i of live) move(T, i, contact, g.start, P.tSpeed * g.pace);
    const h = holders(g.lane!, t);
    if (g.kind === "lurk") {
      if (!h.length) { flankers = live; emit({ t, type: "info", text: `Le lurker passe ${NODES[contact].label} sans contact` }); continue; }
      const end = fight(live, h.slice(0, 1), { at: contact, t0: t + 1, cHold: true });
      if (alive[C].size && live.some((i) => alive[T].has(i))) { flankers = live.filter((i) => alive[T].has(i)); }
      if (end && !done()) yield* rotateCheck(LANES[g.lane!].site, end, 1, `Contact du lurker à ${NODES[contact].label}. Rotation vers ${LANES[g.lane!].site} ?`);
      continue;
    }
    let tb = 0;
    if (g.kind === "exec") {
      tb = utilBonus(live);
      if (tb > 0) { util("smoke", contact, t - 2, T, siteNode(g.site)); util("flash", contact, t - 0.5, T, siteNode(g.site)); }
    }
    let end = t;
    if (h.length) {
      if (h.some((i) => ps[C][i]!.util > 0) && rng.next() < 0.6) util("molly", contact, t - 1, C, "tSpawn");
      const ctu = h.some((i) => ps[C][i]!.util > 0) ? P.ctUtil : 0;
      end = fight(live, h, { at: contact, t0: t, tBonus: tb, cBonus: ctu, cHold: true, longRange: h.some((i) => CT_POS[cPos[i]!].longRange), firstT: live[0] });
    }
    if (done()) break;
    const surv = live.filter((i) => alive[T].has(i));
    if (h.length || g.site !== tSite || surv.length >= 2) yield* rotateCheck(g.site, end, live.length, `Contact ${NODES[contact].label} : ${live.length} T ${h.length ? "engagés" : "passent"}. Rotation vers ${g.site} ?`);
    if (!surv.length) continue;
    const siteT = end + routeLen(route(contact, siteNode(g.site))) / P.tSpeed;
    for (const i of surv) move(T, i, siteNode(g.site), end + 0.5, P.tSpeed);
    arrivals.push({ g, t: siteT, live: surv });
  }

  let planted = false, tPlant = 0;
  const finish = (winner: Side, reason: RoundOutcome["reason"], t: number): RoundOutcome => {
    emit({ t, type: "end", winner, reason });
    const saved: Record<Side, number[]> = { A: [...alive.A], B: [...alive.B] };
    return { winner, reason, planted, site: execGroups.length ? tSite : null, duration: Math.min(ROUND_TIME + BOMB_TIME, t), saved, kills };
  };
  const finishIfDone = (t: number): RoundOutcome | null => {
    if (!alive[T].size) return planted ? null : finish(C, "élimination", t);
    if (!alive[C].size) return finish(T, "élimination", t);
    return null;
  };
  {
    const r = finishIfDone(tNow + 0.5);
    if (r) { yield* flush(); return r; }
  }

  // ---- phase 5: site take
  const site = tSite, sn = siteNode(site);
  const live = arrivals.flatMap((a) => a.live).filter((i) => alive[T].has(i));
  if (!live.length) {
    // execute died; remaining Ts (lurker) play a late clutch
    const rest = [...alive[T]];
    const t0 = Math.max(tNow + 6, 70);
    if (rest.length === 1 && alive[C].size >= 3) {
      const a = yield* ask({ kind: "save", team: T, t: t0 - 2, prompt: `1 contre ${alive[C].size} sans la bombe posée. Sauver l'arme ?`, options: ["save", "play"] });
      if (a === "save") { emit({ t: t0, type: "info", text: "Le dernier T sauve son arme" }); { const o = finish(C, "temps", ROUND_TIME); yield* flush(); return o; } }
    }
    for (const i of [...alive[C]]) move(C, i, node[T][rest[0]!]!, t0 - 4, P.ctSpeed);
    fight(rest, [...alive[C]], { at: node[T][rest[0]!]!, t0, tBonus: P.flank });
    const r = finishIfDone(tNow + 0.5) ?? finish(C, "temps", ROUND_TIME);
    yield* flush(); return r;
  }
  const ts = Math.max(...arrivals.map((a) => a.t));
  if (ts > ROUND_TIME - PLANT_TIME) { { const o = finish(C, "temps", ROUND_TIME); yield* flush(); return o; } }
  const defenders = [...alive[C]].filter((i) => (node[C][i] === sn && avail[i]! <= ts + 1) || (CT_POS[cPos[i]!].site === site && !rotated[i]));
  for (const i of defenders) if (node[C][i] !== sn) avail[i] = move(C, i, sn, ts - 3, P.ctSpeed);
  if (defenders.length) {
    const tb = utilBonus(live);
    if (tb > 0) { util("smoke", sn, ts - 2, T, "ctSpawn"); util("flash", sn, ts - 1, T); }
    fight(live, defenders, { at: sn, t0: ts, tBonus: tb, cBonus: P.site, cHold: true });
  } else emit({ t: ts, type: "info", text: `Site ${site} pris sans combat` });
  {
    const r = finishIfDone(tNow + 0.5);
    if (r) { yield* flush(); return r; }
  }
  if (live.every((i) => !alive[T].has(i))) {
    // executing group wiped on site, the flanking lurker is alone
    const rest = [...alive[T]];
    const t0 = tNow + 6;
    if (rest.length === 1 && alive[C].size >= 3) {
      const a = yield* ask({ kind: "save", team: T, t: t0 - 2, prompt: `1 contre ${alive[C].size}, site perdu. Sauver l'arme ?`, options: ["save", "play"] });
      if (a === "save") { { const o = finish(C, "temps", ROUND_TIME); yield* flush(); return o; } }
    }
    fight(rest, [...alive[C]], { at: sn, t0, tBonus: P.flank });
    const r = finishIfDone(tNow + 0.5) ?? finish(C, "temps", ROUND_TIME);
    yield* flush(); return r;
  }

  // ---- phase 6: plant and retake
  tPlant = tNow + PLANT_TIME;
  planted = true;
  const box = SITES[site].plant;
  emit({ t: tPlant, type: "plant", site, at: [box[0] + box[2] / 2 + (rng.next() - 0.5) * 6, box[1] + box[3] / 2 + (rng.next() - 0.5) * 4] });
  const retakers = [...alive[C]];
  let arrive = 0;
  for (const i of retakers) {
    if (node[C][i] === sn) arrive = Math.max(arrive, avail[i]!);
    else arrive = Math.max(arrive, move(C, i, sn, Math.max(tPlant, Math.min(avail[i]!, tPlant)) + 0.5, P.ctSpeed));
  }
  const tAlive = alive[T].size;
  if (retakers.length + 2 <= tAlive || (retakers.length === 1 && tAlive >= 3)) {
    const a = yield* ask({ kind: "save", team: C, t: tPlant + 1, prompt: `Bombe posée à ${site}, ${retakers.length} contre ${tAlive}. Sauver les armes ?`, options: ["save", "play"] });
    if (a === "save") {
      emit({ t: tPlant + 2, type: "info", text: "Les CT sauvent leurs armes" });
      const o = finish(T, "bombe", tPlant + BOMB_TIME);
      yield* flush();
      return o;
    }
  }
  const tRetake = Math.max(arrive, tPlant + 4);
  if (tRetake >= tPlant + BOMB_TIME - 5) { { const o = finish(T, "bombe", tPlant + BOMB_TIME); yield* flush(); return o; } }
  if (retakers.some((i) => ps[C][i]!.util > 0)) { util("smoke", sn, tRetake - 1.5, C, "tSpawn"); util("flash", sn, tRetake - 0.5, C); }
  const all = [...alive[T]];
  const flankBonus = flankers.some((i) => alive[T].has(i)) ? 1 : 0;
  fight(all, retakers, { at: sn, t0: tRetake, tBonus: P.postPlant + flankBonus * P.flank * 0.5 });
  if (alive[T].size) { { const o = finish(T, "élimination", tNow + 0.5); yield* flush(); return o; } }
  const kit = [...alive[C]].some((i) => ps[C][i]!.kit);
  const defuseEnd = tNow + 1 + (kit ? 5 : 10);
  if (defuseEnd <= tPlant + BOMB_TIME) {
    emit({ t: defuseEnd, type: "defuse" });
    const o = finish(C, "défuse", defuseEnd);
    yield* flush();
    return o;
  }
  emit({ t: tNow + 1, type: "info", text: "Pas le temps de désamorcer" });
  const o = finish(T, "bombe", tPlant + BOMB_TIME);
  yield* flush();
  return o;
}
