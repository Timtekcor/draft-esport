/** Round engine v3: continuous movement on the Citadelle grid at 8 ticks per second.
 *  Players follow strategy scripts, hold angles, throw real utility (smokes block sight, flashes blind,
 *  molotovs push players out), see each other through line of sight and fight with reaction and aim times.
 *  Deterministic generator: yields timed events, frames and decisions; answers come back through next(). */
import type { PlayerCard } from "@draft/data";
import type { Rng } from "../rng.js";
import { dist, inRect, losStatic, PLANT, segBlockedBy, steer, walkDist, type Vec, areaOf } from "./geo.js";
import { CT_POS, CT_SETUPS, SPOT, T_STRATS, type CtPosId, type SpotId, type Step, type TStrat } from "./strats.js";

export type Side = "A" | "B";
export type Weapon = "pistol" | "smg" | "rifle" | "awp";
export const WEAPON_LABEL: Record<Weapon, string> = { pistol: "Pistolet", smg: "SMG", rifle: "Fusil", awp: "AWP" };
/** CS2 movement speeds (units/s) converted to map units (1 = 40 units). Walking (shift) = 52 %. */
const SPEED: Record<Weapon, number> = { pistol: 240 / 40, smg: 235 / 40, rifle: 215 / 40, awp: 200 / 40 };
const RANGE: Record<Weapon, number> = { pistol: 34, smg: 40, rifle: 58, awp: 90 };

export interface P3 {
  dt: number; baseReact: number; reflexK: number; unawareK: number; movingK: number; holdK: number; flashBlind: number;
  ttk: Record<Weapon, number>; aimK: number; skillK: number; noise: number; armorPistol: number; armorSmg: number;
  smokeR: number; smokeT: number; mollyR: number; mollyT: number; flashR: number; clutchK: number; tiltK: number; boostK: number; tradeK: number;
}
export const P3D: P3 = {
  dt: 0.125, baseReact: 0.2, reflexK: 0.004, unawareK: 0.3, movingK: 0.04, holdK: 0, flashBlind: 2.2,
  ttk: { rifle: 0.3, awp: 0.12, smg: 0.4, pistol: 0.32 }, aimK: 0.012, skillK: 0.031, noise: 0.35, armorPistol: 1.3, armorSmg: 1.15,
  smokeR: 3.6, smokeT: 18, mollyR: 3, mollyT: 7, flashR: 22, clutchK: 0.006, tiltK: 0.012, boostK: 0.03, tradeK: 0.12,
};
export const ROUND_TIME = 115, BOMB_TIME = 40, PLANT_TIME = 3.2;

export interface Loadout { weapon: Weapon; armor: boolean; kit: boolean; smoke: number; flash: number; molly: number }
export interface Team3 { name: string; players: PlayerCard[]; baseR: number[]; ctPos: CtPosId[]; mental: number }
export interface RoundInput {
  teams: Record<Side, Team3>; ctSide: Side; tStrat: string; ctSetup: string;
  loadout: Record<Side, Loadout[]>; form: Record<Side, number>; tilt: Record<Side, number>; boost: Record<Side, number>;
  rng: Rng; interactive: Record<Side, boolean>; policy: (d: Decision3, rng: Rng) => string; P?: P3;
}

export type Ev3 =
  | { t: number; type: "frame"; p: number[] } // per player: x, y, fx, fy, alive(0/1), team A then B
  | { t: number; type: "kill"; killer: { team: Side; idx: number }; victim: { team: Side; idx: number }; weapon: Weapon; at: Vec; from: Vec; trade: boolean; flashed: boolean; through: string }
  | { t: number; type: "util"; kind: "smoke" | "flash" | "molly"; from: Vec; at: Vec; land: number; team: Side; by: number; blinded: number }
  | { t: number; type: "plant"; site: "A" | "B"; at: Vec; by: number }
  | { t: number; type: "defuse"; by: number; kit: boolean }
  | { t: number; type: "call"; team: Side; text: string; tag: string }
  | { t: number; type: "spot"; team: Side; idx: number; area: string }
  | { t: number; type: "end"; winner: Side; reason: Reason3 };
export type Reason3 = "élimination" | "bombe" | "défuse" | "temps";
export type Decision3 =
  | { kind: "site"; team: Side; t: number; prompt: string; options: ["A", "B"]; seenA: number; seenB: number }
  | { kind: "rotate"; team: Side; t: number; site: "A" | "B"; seen: number; prompt: string; options: ["rotate", "hold"] }
  | { kind: "save"; team: Side; t: number; prompt: string; options: ["save", "play"] };
export interface Outcome3 { winner: Side; reason: Reason3; planted: boolean; site: "A" | "B" | null; duration: number; alive: Record<Side, number[]>; kills: { killer: Side; idx: number; weapon: Weapon }[] }

interface Agent {
  team: Side; idx: number; card: PlayerCard; pos: Vec; face: Vec; alive: boolean; lo: Loadout;
  plan: Step[]; step: number; walking: boolean; moving: boolean;
  target: Agent | null; readyAt: number; flashedUntil: number; alertAt: Vec | null; alertUntil: number; lastFight: number;
  bomb: boolean; acting: { kind: "plant" | "defuse"; until: number } | null; mode: string; lastKill: number;
}
interface Util { kind: "smoke" | "flash" | "molly"; at: Vec; land: number; end: number; team: Side }

const other = (s: Side): Side => (s === "A" ? "B" : "A");
const sp = (s: SpotId | Vec): Vec => (typeof s === "string" ? SPOT[s] as Vec : s);
const norm = (v: Vec): Vec => { const l = Math.sqrt(v[0] * v[0] + v[1] * v[1]); return l > 1e-9 ? [v[0] / l, v[1] / l] : [0, 1]; };
const r2 = (x: number) => Math.round(x * 100) / 100;

export function* playRound3(inp: RoundInput): Generator<Ev3 | Decision3, Outcome3, string | undefined> {
  const P = inp.P ?? P3D;
  const { rng, teams } = inp;
  const C = inp.ctSide, T = other(C);
  const strat: TStrat = T_STRATS.find((s) => s.id === inp.tStrat) ?? T_STRATS[0]!;
  const setup = CT_SETUPS.find((s) => s.id === inp.ctSetup) ?? CT_SETUPS[0]!;
  const out: Ev3[] = [];
  const emit = (e: Ev3) => out.push(e);
  const kills: Outcome3["kills"] = [];
  const utils: Util[] = [];
  const sig: Record<Side, Record<string, number>> = { A: { start: 0 }, B: { start: 0 } };
  if (strat.exec !== null) sig[T].exec = strat.exec;
  if (strat.id === "fakeAtoB") sig[T].fake = 24;
  let site: "A" | "B" = strat.site;
  let now = 0, planted = false, tPlant = 0, bombPos: Vec | null = null, bombDropped: Vec | null = null;
  const decided = { A: false, B: false, call: false, saveT: false, saveC: false };
  const spotted: Record<"A" | "B", Map<number, number>> = { A: new Map(), B: new Map() }; // T idx -> last time seen near site
  const rotTo: { site: "A" | "B" | null } = { site: null };

  // ---- agents
  const ctPos = [...teams[C].ctPos];
  const mk = (team: Side, i: number, plan: Step[], pos: Vec): Agent => ({
    team, idx: i, card: teams[team].players[i]!, pos: [pos[0] + (i - 2) * 1.2, pos[1]], face: [0, team === C ? 1 : -1], alive: true, lo: inp.loadout[team][i]!,
    plan, step: 0, walking: false, moving: false, target: null, readyAt: 0, flashedUntil: 0, alertAt: null, alertUntil: 0, lastFight: -9,
    bomb: false, acting: null, mode: "script", lastKill: -99,
  });
  const tAg = [0, 1, 2, 3, 4].map((i) => mk(T, i, strat.plans[i]!.map((s) => ({ ...s })), SPOT.tSpawn as Vec));
  tAg[2]!.bomb = true;
  const ctPlan = (i: number): Step[] => {
    const pid = ctPos[i]!;
    const mv = setup.moves[pid];
    const base = mv ?? CT_POS[pid];
    const push = setup.push?.[pid];
    const steps: Step[] = [];
    if (push) {
      steps.push({ k: "go", to: push.to });
      if (push.util) steps.push({ k: "throw", u: "flash", at: push.util, sig: "start", delay: 0 });
      steps.push({ k: "hold", face: (base as { face: SpotId }).face, until: push.until });
    }
    steps.push({ k: "go", to: (base as { spot: SpotId }).spot });
    steps.push({ k: "hold", face: (base as { face: SpotId }).face, sig: "never" });
    return steps;
  };
  const cAg = [0, 1, 2, 3, 4].map((i) => mk(C, i, ctPlan(i), SPOT.ctSpawn as Vec));
  const siteOfCt = (i: number): "A" | "B" | "mid" => (setup.moves[ctPos[i]!]?.site ?? CT_POS[ctPos[i]!].site);
  const all = [...(T === "A" ? tAg : cAg), ...(T === "A" ? cAg : tAg)];
  const team = (s: Side) => (s === T ? tAg : cAg);
  const aliveOf = (s: Side) => team(s).filter((a) => a.alive);

  // ---- ratings
  const R = (a: Agent) => {
    let r = teams[a.team].baseR[a.idx]! + inp.form[a.team] - Math.max(0, inp.tilt[a.team]) * P.tiltK * 60 + (inp.boost[a.team] > 0 ? P.boostK * 50 : 0);
    if (aliveOf(a.team).length === 1 && aliveOf(other(a.team)).length >= 2) r += (a.card.CLUTCH - 70) * P.clutchK * 20 + teams[a.team].mental;
    return r;
  };

  // ---- vision
  const smokeBlocks = (a: Vec, b: Vec) => utils.some((u) => u.kind === "smoke" && u.land <= now && u.end > now && segBlockedBy(a, b, u.at, P.smokeR));
  const sees = (a: Agent, b: Agent) => {
    const d = dist(a.pos, b.pos);
    if (d > RANGE[a.lo.weapon]) return false;
    return losStatic(a.pos, b.pos) && !smokeBlocks(a.pos, b.pos);
  };
  const facing = (a: Agent, p: Vec) => { const v = norm([p[0] - a.pos[0], p[1] - a.pos[1]]); return v[0] * a.face[0] + v[1] * a.face[1]; };

  const reactTime = (a: Agent, e: Agent) => {
    let r = P.baseReact + (85 - a.card.REFLEX) * P.reflexK;
    const aware = facing(a, e.pos) > 0.5 || (a.alertUntil > now && a.alertAt !== null && dist(a.alertAt, e.pos) < 8) || now - a.lastFight < 2;
    if (!aware) r += P.unawareK;
    if (a.moving) r += P.movingK; else if (aware) r -= P.holdK;
    if (now - a.lastFight < 3 && a.alertAt && dist(a.alertAt, e.pos) < 6) r -= P.tradeK;
    r *= Math.exp(-(R(a) - 75) * P.skillK * 0.5); // better players also react faster
    return Math.max(0.08, r);
  };
  const killTime = (a: Agent, e: Agent) => {
    const w = a.lo.weapon;
    let k = P.ttk[w];
    if (e.lo.armor) k *= w === "pistol" ? P.armorPistol : w === "smg" ? P.armorSmg : 1;
    k *= 1 + (78 - a.card.AIM) * P.aimK;
    const d = dist(a.pos, e.pos);
    k *= 1 + d * (w === "awp" ? 0 : w === "rifle" ? 0.002 : w === "smg" ? 0.006 : 0.009);
    k *= Math.exp(-(R(a) - 75) * P.skillK);
    k *= Math.exp(rng.gauss(0, P.noise * (w === "pistol" ? 1.9 : w === "smg" ? 1.3 : 1))); // pistols: one-tap headshots or whiffs
    return k;
  };

  const frame = () => {
    const p: number[] = [];
    for (const a of all) p.push(r2(a.pos[0]), r2(a.pos[1]), r2(a.face[0]), r2(a.face[1]), a.alive ? 1 : 0);
    emit({ t: r2(now), type: "frame", p });
  };
  function* flush(): Generator<Ev3, void, unknown> { for (const e of out.splice(0)) yield e; }
  function* ask(d: Decision3): Generator<Ev3 | Decision3, string, string | undefined> {
    yield* flush();
    if (inp.interactive[d.team]) { const a = yield d; return a && (d.options as readonly string[]).includes(a) ? a : d.options[0]!; }
    return inp.policy(d, rng);
  }

  // ---- actions
  const throwUtil = (a: Agent, kind: "smoke" | "flash" | "molly", at: Vec) => {
    if (a.lo[kind] <= 0) return;
    a.lo[kind]--;
    const flight = 0.7 + dist(a.pos, at) * 0.025;
    const land = now + flight + (kind === "smoke" ? 0.8 : 0);
    const u: Util = { kind, at, land, end: land + (kind === "smoke" ? P.smokeT : kind === "molly" ? P.mollyT : 0.1), team: a.team };
    utils.push(u);
    let blinded = 0;
    if (kind === "flash") pendingFlashes.push(u);
    emit({ t: r2(now), type: "util", kind, from: [r2(a.pos[0]), r2(a.pos[1])], at, land: r2(land), team: a.team, by: a.idx, blinded });
  };
  const pendingFlashes: Util[] = [];
  const popFlashes = () => {
    for (let i = pendingFlashes.length - 1; i >= 0; i--) {
      const u = pendingFlashes[i]!;
      if (u.land > now) continue;
      pendingFlashes.splice(i, 1);
      for (const a of all) {
        if (!a.alive || a.team === u.team) continue;
        const d = dist(a.pos, u.at);
        if (d > P.flashR || !losStatic(a.pos, u.at) || smokeBlocks(a.pos, u.at)) continue;
        const f = facing(a, u.at);
        const dur = P.flashBlind * (f > 0.3 ? 1 : 0.35) * (1 - d / (P.flashR * 1.6));
        if (dur > 0.3) a.flashedUntil = Math.max(a.flashedUntil, now + dur);
      }
    }
  };
  const inMolly = (p: Vec, team: Side) => utils.some((u) => u.kind === "molly" && u.team !== team && u.land <= now && u.end > now && dist(p, u.at) < P.mollyR);
  const sigTime = (s: Side, name: string | undefined, delay = 0) => (name === undefined ? 0 : name in sig[s] ? sig[s][name]! + delay : Infinity);

  const moveToward = (a: Agent, to: Vec, walk: boolean) => {
    const target = steer(a.pos, to);
    const v: Vec = [target[0] - a.pos[0], target[1] - a.pos[1]];
    const d = Math.sqrt(v[0] * v[0] + v[1] * v[1]);
    const step = SPEED[a.lo.weapon] * (walk ? 0.52 : 1) * P.dt;
    a.moving = true; a.walking = walk;
    if (d < 1e-6) return true;
    a.face = norm(v);
    if (d <= step) { a.pos = [target[0], target[1]]; return dist(a.pos, to) < 0.6; }
    const nx = a.pos[0] + (v[0] / d) * step, ny = a.pos[1] + (v[1] / d) * step;
    if (inMolly([nx, ny], a.team) && !inMolly(a.pos, a.team)) { a.moving = false; return false; } // wait for the fire to burn out
    a.pos = [nx, ny];
    return dist(a.pos, to) < 0.6;
  };

  const runScript = (a: Agent) => {
    a.moving = false;
    for (let guard = 0; guard < 4 && a.step < a.plan.length; guard++) {
      const s = a.plan[a.step]!;
      if (s.k === "go") {
        if (moveToward(a, sp(s.to), !!s.walk)) a.step++;
        return;
      }
      if (s.k === "hold") {
        a.face = norm([sp(s.face)[0] - a.pos[0], sp(s.face)[1] - a.pos[1]]);
        const until = Math.min(s.until ?? Infinity, s.sig === undefined && s.until !== undefined ? Infinity : sigTime(a.team, s.sig, s.delay ?? 0)); // a timed hold (CT push) waits for its clock
        if (now >= until) { a.step++; continue; }
        // utility scheduled before the end of the hold is thrown from the hold spot
        for (let j = a.step + 1; j < a.plan.length && a.plan[j]!.k === "throw";) {
          const th = a.plan[j] as Extract<Step, { k: "throw" }>;
          if (now >= sigTime(a.team, th.sig, th.delay ?? 0)) { throwUtil(a, th.u, th.at); a.plan.splice(j, 1); } else j++;
        }
        return;
      }
      if (s.k === "throw") {
        if (now < sigTime(a.team, s.sig, s.delay ?? 0)) return;
        throwUtil(a, s.u, s.at);
        a.step++;
        continue;
      }
      if (s.k === "plant") {
        if (a.bomb && inRect(a.pos, PLANT[site])) { a.acting = { kind: "plant", until: now + PLANT_TIME }; a.step++; }
        else if (a.bomb) a.plan.splice(a.step, 0, { k: "go", to: site === "A" ? "plantA" : "plantB" });
        else a.step++;
        return;
      }
    }
  };

  // ---- team brains
  const setPlan = (a: Agent, plan: Step[], mode: string) => { a.plan = plan; a.step = 0; a.mode = mode; };
  const postPlantSpots: Record<"A" | "B", [SpotId | Vec, SpotId | Vec][]> = {
    A: [[[16, 29], "aCT"], [[37.5, 31], "aCT"], [[17, 14], "aCT"], [[33, 26], "plantA"], [[14, 36], "longTop"]],
    B: [[[88, 12], "bCT"], [[85, 33], "bCT"], [[70, 30], "connT"], [[80, 26], "bCT"], [[85, 42], "bDoorsT"]],
  };
  const toPostPlant = () => {
    aliveOf(T).forEach((a, k) => { const [spot, face] = postPlantSpots[site][k % 5]!; setPlan(a, [{ k: "go", to: spot }, { k: "hold", face, sig: "never" }], "postplant"); });
  };
  const toRetake = () => {
    const g: SpotId = site === "A" ? "aGather" : "bGather";
    for (const a of aliveOf(C)) setPlan(a, [{ k: "go", to: g }, { k: "hold", face: site === "A" ? "plantA" : "plantB", sig: "retake" }, { k: "go", to: bombPos! }], "retake");
  };
  const rotate = (s: "A" | "B") => {
    rotTo.site = s;
    aliveOf(C).forEach((a) => {
      const pid = ctPos[a.idx]!;
      if (siteOfCt(a.idx) === s) return;
      const anchors = aliveOf(C).filter((b) => siteOfCt(b.idx) !== s && siteOfCt(b.idx) !== "mid");
      if (siteOfCt(a.idx) !== "mid" && anchors.length === 1) return; // the last player of the other site stays
      const to = s === "A" ? CT_POS[pid].rotateA : CT_POS[pid].rotateB;
      setPlan(a, [{ k: "go", to }, { k: "hold", face: s === "A" ? "plantA" : "plantB", sig: "never" }], "rotate");
    });
  };

  const end = (winner: Side, reason: Reason3, t: number): Outcome3 => {
    frame();
    emit({ t: r2(t), type: "end", winner, reason });
    return { winner, reason, planted, site: planted ? site : null, duration: r2(t), alive: { A: team("A").filter((a) => a.alive).map((a) => a.idx), B: team("B").filter((a) => a.alive).map((a) => a.idx) }, kills };
  };

  emit({ t: 0, type: "call", team: T, text: strat.label, tag: "strat" });
  emit({ t: 0, type: "call", team: C, text: setup.label, tag: "setup" });
  let nextFrame = 0;
  let outcome: Outcome3 | null = null;

  while (!outcome) {
    now = r2(now + P.dt);
    popFlashes();

    // scripted movement / actions
    for (const a of all) {
      if (!a.alive) continue;
      if (a.acting) {
        a.moving = false;
        if (now >= a.acting.until) {
          if (a.acting.kind === "plant") {
            planted = true; tPlant = now; bombPos = [a.pos[0], a.pos[1]]; a.bomb = false;
            emit({ t: r2(now), type: "plant", site, at: [r2(a.pos[0]), r2(a.pos[1])], by: a.idx });
            toPostPlant(); toRetake(); sig[C].retake = now + 4;
          } else {
            emit({ t: r2(now), type: "defuse", by: a.idx, kit: a.lo.kit });
            outcome = end(C, "défuse", now);
          }
          a.acting = null;
        }
        continue;
      }
      // riflers stop to shoot; pistol and SMG players on the attack keep running to close the distance
      const closing = a.target && a.team === T && (a.lo.weapon === "pistol" || a.lo.weapon === "smg") && dist(a.pos, a.target.pos) > 18;
      if (a.target && !closing) { a.moving = false; continue; }
      if (inMolly(a.pos, a.team)) { // step out of the fire, back the way you came
        const back: Vec = a.team === C ? (siteOfCt(a.idx) === "B" ? SPOT.bCT as Vec : SPOT.aCT as Vec) : SPOT.tSpawn as Vec;
        moveToward(a, back, false); continue;
      }
      runScript(a);
    }
    if (outcome) break;

    // bomb carrier and dropped bomb
    if (!planted && !tAg.some((a) => a.alive && a.bomb) && aliveOf(T).length) {
      if (!bombDropped) { const dead = tAg.find((a) => a.bomb); bombDropped = dead ? [dead.pos[0], dead.pos[1]] : null; if (dead) dead.bomb = false; }
      if (bombDropped) {
        const picker = aliveOf(T).sort((x, y) => dist(x.pos, bombDropped!) - dist(y.pos, bombDropped!))[0]!;
        if (dist(picker.pos, bombDropped) < 1) { picker.bomb = true; bombDropped = null; setPlan(picker, [{ k: "go", to: site === "A" ? "plantA" : "plantB" }, { k: "plant" }], "carrier"); }
        else if (picker.mode !== "fetch") setPlan(picker, [{ k: "go", to: bombDropped }], "fetch");
      }
    }
    // late round: everyone goes for the plant
    if (!planted && now > ROUND_TIME - 22 && sig[T].late === undefined) {
      sig[T].late = now;
      for (const a of aliveOf(T)) setPlan(a, a.bomb ? [{ k: "go", to: site === "A" ? "plantA" : "plantB" }, { k: "plant" }] : [{ k: "go", to: site === "A" ? "plantA2" : "plantB2" }, { k: "hold", face: site === "A" ? "aCT" : "bCT", sig: "never" }], "late");
      emit({ t: r2(now), type: "call", team: T, text: `Fin de round : tout le monde sur ${site}`, tag: "late" });
    }
    // CT defuse when no T can contest
    if (planted && !outcome) {
      for (const a of aliveOf(C)) {
        if (a.acting || !bombPos || dist(a.pos, bombPos) > 1.2) continue;
        const contested = aliveOf(T).some((t) => sees(t, a));
        if (!contested) { a.acting = { kind: "defuse", until: now + (a.lo.kit ? 5 : 10) }; emit({ t: r2(now), type: "call", team: C, text: "Désamorçage en cours", tag: "defusing" });
          // the defuse is heard: every T swings on the bomb
          for (const t of aliveOf(T)) if (t.mode !== "contest" && t.mode !== "save") setPlan(t, [{ k: "go", to: bombPos }, { k: "hold", face: bombPos, sig: "never" }], "contest");
        }
      }
      // interrupted defuse
      for (const a of aliveOf(C)) if (a.acting?.kind === "defuse" && aliveOf(T).some((t) => sees(t, a)) && a.target) a.acting = null;
    }

    // vision, information, targets
    for (const a of all) {
      if (!a.alive) continue;
      if (a.target && (!a.target.alive || !sees(a, a.target))) { a.target = null; }
      if (a.target) continue;
      const vis = all.filter((e) => e.alive && e.team !== a.team && sees(a, e));
      if (!vis.length) continue;
      vis.sort((x, y) => dist(a.pos, x.pos) - dist(a.pos, y.pos));
      const e = vis[0]!;
      a.target = e;
      a.readyAt = Math.max(now, a.flashedUntil) + reactTime(a, e) + killTime(a, e);
      a.lastFight = now;
      if (a.team === C) {
        const area = areaOf(e.pos);
        const z = ["Long A", "Fosse", "Site A", "Rampe A", "Court A"].includes(area) ? "A" : ["Tunnels", "Portes B", "Site B", "Connecteur"].includes(area) ? "B" : null;
        if (z) { spotted[z].set(e.idx, now); }
        emit({ t: r2(now), type: "spot", team: e.team, idx: e.idx, area });
      }
    }
    // hearing: running Ts near a CT
    for (const t of aliveOf(T)) {
      if (!t.moving || t.walking) continue;
      const area = areaOf(t.pos);
      const z = ["Long A", "Fosse", "Rampe A", "Court A"].includes(area) ? "A" : ["Tunnels", "Portes B", "Connecteur"].includes(area) ? "B" : null;
      if (z && aliveOf(C).some((c) => dist(c.pos, t.pos) < 24)) spotted[z].set(t.idx, now);
    }
    // fake utility counts as noise for the CTs
    for (const u of utils) if (u.team === T && u.land <= now && u.land > now - P.dt) {
      const z = u.at[0] < 45 ? "A" : u.at[0] > 55 ? "B" : null;
      if (z) spotted[z].set(10 + utils.indexOf(u), now);
    }

    // shots
    const ready = all.filter((a) => a.alive && a.target && a.readyAt <= now).sort((x, y) => x.readyAt - y.readyAt || (x.team < y.team ? -1 : 1) || x.idx - y.idx);
    for (const a of ready) {
      const v = a.target!;
      if (!a.alive || !v.alive) continue;
      v.alive = false; v.target = null; v.acting = null;
      const trade = now - v.lastKill < 4; // the victim had just taken a kill: this one is a trade
      a.lastKill = now;
      kills.push({ killer: a.team, idx: a.idx, weapon: a.lo.weapon });
      emit({ t: r2(a.readyAt), type: "kill", killer: { team: a.team, idx: a.idx }, victim: { team: v.team, idx: v.idx }, weapon: a.lo.weapon, at: [r2(v.pos[0]), r2(v.pos[1])], from: [r2(a.pos[0]), r2(a.pos[1])], trade, flashed: v.flashedUntil > now, through: areaOf(v.pos) });
      a.target = null;
      // gunshot: enemies nearby turn toward it, teammates of the victim are ready to trade
      for (const o of all) if (o.alive && o.team !== a.team && dist(o.pos, a.pos) < 45) { o.alertAt = [a.pos[0], a.pos[1]]; o.alertUntil = now + 3; o.lastFight = now; }
    }

    // round end
    if (!outcome) {
      if (!aliveOf(T).length && !planted) outcome = end(C, "élimination", now);
      else if (!aliveOf(C).length) outcome = end(T, "élimination", now);
      else if (!aliveOf(T).length && planted && !aliveOf(C).some((a) => a.acting?.kind === "defuse")) {
        // nobody contests: send the closest CT to defuse
        const c = aliveOf(C).sort((x, y) => dist(x.pos, bombPos!) - dist(y.pos, bombPos!))[0]!;
        if (c.mode !== "defuser") setPlan(c, [{ k: "go", to: bombPos! }, { k: "hold", face: bombPos!, sig: "never" }], "defuser");
      }
      if (!outcome && planted && now >= tPlant + BOMB_TIME) outcome = end(T, "bombe", tPlant + BOMB_TIME);
      if (!outcome && !planted && now >= ROUND_TIME) outcome = end(C, "temps", ROUND_TIME);
    }
    if (outcome) break;

    if (now >= nextFrame) { frame(); nextFrame = now + 0.25; }

    // ---- decisions
    if (strat.callAt !== undefined && !decided.call && now >= strat.callAt) {
      decided.call = true;
      const sA = aliveOf(C).filter((c) => siteOfCt(c.idx) === "A" && c.mode === "script").length;
      const sB = aliveOf(C).filter((c) => siteOfCt(c.idx) === "B" && c.mode === "script").length;
      const a = yield* ask({ kind: "site", team: T, t: r2(now), prompt: `Default : ${sA} CT repérés côté A, ${sB} côté B. Quel site attaquer ?`, options: ["A", "B"], seenA: sA, seenB: sB });
      site = a as "A" | "B";
      const exec = r2(now + 6);
      sig[T].exec = exec;
      emit({ t: r2(now), type: "call", team: T, text: `L'IGL appelle ${site}`, tag: "call" });
      // regroup on the chosen site from the current positions
      const ord = aliveOf(T);
      ord.forEach((a, k) => {
        const plan: Step[] = site === "A"
          ? (dist(a.pos, SPOT.longDoorsT as Vec) < dist(a.pos, SPOT.midDoorsT as Vec)
            ? [{ k: "go", to: "longDoorsT" }, { k: "hold", face: "longTop", sig: "exec", delay: k * 0.8 }, ...(a.lo.flash ? [{ k: "throw", u: "flash", at: [17, 24], sig: "exec", delay: k * 0.8 - 0.3 } as Step] : []), { k: "go", to: "longTop" }, { k: "go", to: k % 2 ? "plantA" : "plantA2" }]
            : [...(a.lo.smoke && k === 1 ? [{ k: "throw", u: "smoke", at: [50, 27], sig: "exec", delay: -6 } as Step] : []), { k: "go", to: "midDoorsT" }, { k: "go", to: "shortT" }, { k: "hold", face: "rampBottom", sig: "exec", delay: k * 0.8 }, ...(a.lo.smoke ? [{ k: "throw", u: "smoke", at: [40, 13], sig: "exec", delay: -1 } as Step] : []), { k: "go", to: "rampBottom" }, { k: "go", to: k % 2 ? "plantA" : "plantA2" }])
          : (dist(a.pos, SPOT.bDoorsT as Vec) < 30 || a.pos[0] > 55
            ? [{ k: "go", to: "bDoorsT" }, { k: "hold", face: "bDoorsClose", sig: "exec", delay: k * 0.8 }, ...(a.lo.flash ? [{ k: "throw", u: "flash", at: [85, 30], sig: "exec", delay: k * 0.8 - 0.3 } as Step] : []), { k: "go", to: k % 2 ? "plantB" : "plantB2" }]
            : [{ k: "go", to: "midDoorsT" }, { k: "go", to: "connT" }, { k: "hold", face: "bConnHold", sig: "exec", delay: k * 0.8 }, ...(a.lo.smoke ? [{ k: "throw", u: "smoke", at: [66, 12], sig: "exec", delay: -1 } as Step] : []), { k: "go", to: k % 2 ? "plantB" : "plantB2" }]);
        if (a.bomb) plan.push({ k: "plant" });
        setPlan(a, plan, "exec");
      });
    }
    if (!planted && !rotTo.site) {
      for (const z of ["A", "B"] as const) {
        if (decided[z]) continue;
        const recent = [...spotted[z].values()].filter((t) => now - t < 6).length;
        if (recent >= 2) {
          decided[z] = true;
          const a = yield* ask({ kind: "rotate", team: C, t: r2(now), site: z, seen: recent, prompt: `${recent} contacts côté ${z} (vus, entendus ou grenades). Faire tourner vers ${z} ?`, options: ["rotate", "hold"] });
          if (a === "rotate") { rotate(z); emit({ t: r2(now), type: "call", team: C, text: `Rotation vers ${z}`, tag: "rotate" }); }
          else emit({ t: r2(now), type: "call", team: C, text: "On tient les positions", tag: "hold" });
          break;
        }
      }
    }
    if (planted && !decided.saveC) {
      const nc = aliveOf(C).length, nt = aliveOf(T).length;
      const left = tPlant + BOMB_TIME - now;
      if ((nc + 2 <= nt) || (nc === 1 && nt >= 3) || (left < 12 && !aliveOf(C).some((a) => a.lo.kit) && nt >= 1 && nc <= nt)) {
        decided.saveC = true;
        const a = yield* ask({ kind: "save", team: C, t: r2(now), prompt: `Bombe posée, ${nc} contre ${nt}, ${Math.max(0, Math.round(left))} s restantes. Sauver les armes ?`, options: ["save", "play"] });
        if (a === "save") {
          for (const c of aliveOf(C)) setPlan(c, [{ k: "go", to: "ctSpawn" }, { k: "hold", face: "ctSpawn", sig: "never" }], "save");
          emit({ t: r2(now), type: "call", team: C, text: "Les CT sauvent leurs armes", tag: "save" });
        }
      }
    }
    if (!planted && !decided.saveT && aliveOf(T).length === 1 && aliveOf(C).length >= 3 && now > 40) {
      decided.saveT = true;
      const a = yield* ask({ kind: "save", team: T, t: r2(now), prompt: `1 contre ${aliveOf(C).length} sans la bombe posée. Sauver l'arme ?`, options: ["save", "play"] });
      if (a === "save") {
        const last = aliveOf(T)[0]!;
        setPlan(last, [{ k: "go", to: "tSpawn" }, { k: "hold", face: "tSpawn", sig: "never" }], "save");
        sig[T].late = now; // no late push
        emit({ t: r2(now), type: "call", team: T, text: "Le dernier T sauve son arme", tag: "save" });
      }
    }
    yield* flush();
  }
  yield* flush();
  return outcome;
}
