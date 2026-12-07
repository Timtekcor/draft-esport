/** Match layer v2: MR12 + OT MR3, CS2 economy, buys, tilt and timeouts, familiarity, AI policies. */
import { rules, type PlayerCard, type StaffCard } from "@draft/data";
import { buildTeam } from "../index.js";
import { Rng } from "../rng.js";
import { DEFAULT_CT_POS, type CtPos } from "./map.js";
import { playRound, V2, type DecisionPolicy, type RoundOutcome, type V2Params } from "./round.js";
import type { BuyCall, CtSetup, Decision, MatchState, PlayerState, RoundPlan, Side, TCall, TeamSetup, Weapon } from "./types.js";

export const ECO = {
  start: 800, otStart: 12500, cap: 16000, winElim: 3250, winBomb: 3500, plantBonus: 800,
  lossBase: 1400, lossStep: 500, lossMax: 3400,
  kill: { pistol: 300, smg: 600, rifle: 300, awp: 100 } as Record<Weapon, number>,
  price: { rifleT: 2700, rifleCT: 3000, awp: 4750, smg: 1250, armor: 1000, kevlar: 650, kit: 400, util: 300, pistol: 0 },
};
export const FULL_BUY = 3900, FORCE_BUY = 2000;
const other = (s: Side): Side => (s === "A" ? "B" : "A");

export interface TeamIn { name: string; players: PlayerCard[]; staff?: StaffCard[]; ctPos?: CtPos[]; tendencyA?: number }

export function makeSetup(t: TeamIn): TeamSetup {
  const st = buildTeam({ name: t.name, players: t.players, staff: t.staff });
  return { name: t.name, players: t.players, baseR: st.baseR, ctPos: t.ctPos ?? [...DEFAULT_CT_POS], mental: st.mental, teamChem: st.teamChem, rating: st.rating, tendencyA: t.tendencyA ?? 0.5 };
}

const fresh = (money: number): PlayerState => ({ money, weapon: "pistol", armor: false, kit: false, alive: true, kills: 0, deaths: 0, savedWeapon: null, util: 0 });

export function newMatch(seed: number, A: TeamSetup, B: TeamSetup, P: V2Params = V2): MatchState {
  const rng = new Rng(seed ^ 0x5eed);
  void A; void B;
  return {
    seed, round: 1, score: { A: 0, B: 0 }, ctSide: rng.next() < 0.5 ? "A" : "B",
    players: { A: Array.from({ length: 5 }, () => fresh(ECO.start)), B: Array.from({ length: 5 }, () => fresh(ECO.start)) },
    lossStreak: { A: 1, B: 1 }, timeouts: { A: 2, B: 2 }, tilt: { A: 0, B: 0 }, boost: { A: 0, B: 0 },
    familiarity: { A: {}, B: {} }, history: [], form: { A: rng.gauss(0, P.formSd), B: rng.gauss(0, P.formSd) }, over: false, overtime: 0,
  };
}

export const isPistolRound = (s: MatchState) => s.round === 1 || s.round === 13;
export const teamMoney = (s: MatchState, side: Side) => s.players[side].reduce((a, p) => a + p.money, 0);
export const lossBonus = (streak: number) => Math.min(ECO.lossMax, ECO.lossBase + ECO.lossStep * Math.max(0, streak - 1));

/** Advice shown in the client and used by the AI. */
export function recommendBuy(s: MatchState, side: Side): BuyCall {
  if (isPistolRound(s)) return "full";
  const ps = s.players[side];
  const avg = teamMoney(s, side) / 5;
  const armed = ps.filter((p) => p.savedWeapon === "rifle" || p.savedWeapon === "awp").length;
  if (avg >= FULL_BUY || (avg >= FULL_BUY - 1200 && armed >= 2)) return "full";
  const next = avg + lossBonus(s.lossStreak[side] + 1);
  const matchPoint = Math.max(s.score.A, s.score.B) >= 12 + 3 * s.overtime;
  if (avg >= FORCE_BUY && (next < FULL_BUY || matchPoint || s.lossStreak[side] >= 4)) return "force";
  return "eco";
}

/** Applies a buy to each player: rifles, AWP for the AWPer, armor, kit for CT, utility. Rich players drop for poor ones. */
export function applyBuy(s: MatchState, side: Side, call: BuyCall) {
  const ct = s.ctSide === side;
  const ps = s.players[side];
  const pistol = isPistolRound(s);
  ps.forEach((p) => { p.alive = true; p.kit = false; p.util = 0; });
  if (pistol) {
    ps.forEach((p, i) => { p.weapon = "pistol"; p.armor = i % 2 === 0 || !ct; p.money -= p.armor ? ECO.price.kevlar : 0; p.util = p.armor ? 0 : 2; p.money -= p.util * 100; p.savedWeapon = null; });
    return;
  }
  for (let i = 0; i < 5; i++) {
    const p = ps[i]!;
    const saved = p.savedWeapon;
    p.savedWeapon = null;
    if (call === "eco") { p.weapon = saved ?? "pistol"; p.armor = false; continue; }
    const wantAwp = i === 1 && call === "full";
    const gunCost = saved ? 0 : wantAwp ? ECO.price.awp : call === "full" ? (ct ? ECO.price.rifleCT : ECO.price.rifleT) : ECO.price.smg;
    let cost = gunCost + (call === "full" ? ECO.price.armor : ECO.price.kevlar);
    const kit = ct && call === "full" && (i === 2 || i === 4);
    if (kit) cost += ECO.price.kit;
    const util = call === "full" ? 3 : 1;
    cost += util * ECO.price.util;
    if (p.money < cost) {
      const donor = [...ps].filter((d) => d !== p).sort((a, b) => b.money - a.money)[0]!;
      const need = cost - p.money;
      if (donor.money - need >= (call === "full" ? FULL_BUY - 400 : 0)) { donor.money -= need; p.money += need; }
    }
    if (p.money >= cost) {
      p.money -= cost;
      p.weapon = saved ?? (wantAwp ? "awp" : call === "full" ? "rifle" : "smg");
      p.armor = true; p.kit = kit; p.util = util;
    } else if (p.money >= ECO.price.kevlar) {
      p.money -= ECO.price.kevlar; p.weapon = saved ?? "pistol"; p.armor = true;
    } else { p.weapon = saved ?? "pistol"; p.armor = false; }
  }
}

/** Economy, score, sides, OT, tilt and history after a round. */
export function applyOutcome(s: MatchState, plan: RoundPlan, o: RoundOutcome) {
  const C = s.ctSide, T = other(C), W = o.winner, L = other(W);
  for (const k of o.kills) s.players[k.killer][k.idx]!.money += ECO.kill[k.weapon];
  const winMoney = o.reason === "bombe" || o.reason === "défuse" ? ECO.winBomb : ECO.winElim;
  s.players[W].forEach((p) => (p.money += winMoney));
  const lb = lossBonus(s.lossStreak[L] + 1);
  s.players[L].forEach((p, i) => {
    const tSavedOnTime = L === T && o.reason === "temps" && o.saved[T].includes(i);
    p.money += tSavedOnTime ? 0 : lb + (L === T && o.planted ? ECO.plantBonus : 0);
  });
  s.lossStreak[L] = Math.min(5, s.lossStreak[L] + 1);
  s.lossStreak[W] = Math.max(0, s.lossStreak[W] - 1);
  for (const side of ["A", "B"] as Side[]) {
    s.players[side].forEach((p, i) => {
      p.money = Math.min(ECO.cap, p.money);
      p.savedWeapon = o.saved[side].includes(i) && (p.weapon === "rifle" || p.weapon === "awp" || p.weapon === "smg") ? p.weapon : null;
    });
    if (s.boost[side] > 0) s.boost[side]--;
  }
  s.tilt[W] = Math.max(0, s.tilt[W] - 1);
  s.tilt[L] = s.lossStreak[L] >= 3 ? Math.min(3, s.tilt[L] + 1) : s.tilt[L];
  s.score[W]++;
  const fam = s.familiarity[T];
  fam[plan.tCall] = Math.min(3, (fam[plan.tCall] ?? 0) + 1);
  s.history.push({ round: s.round, tCall: plan.tCall, ctSetup: plan.ctSetup, tSite: o.site, winner: W, reason: o.reason, ctSide: C });
  s.round++;

  const reg = 12;
  if (s.overtime === 0) {
    if (s.score[W] >= 13) { s.over = true; return; }
    if (s.round === reg + 1) swap(s, ECO.start);
    if (s.score.A === 12 && s.score.B === 12) { s.overtime = 1; swap(s, ECO.otStart, false); }
  } else {
    const base = 12 + 3 * (s.overtime - 1);
    if (s.score[W] >= base + 4) { s.over = true; return; }
    const played = s.round - 1 - 24 - 6 * (s.overtime - 1);
    if (s.score.A === base + 3 && s.score.B === base + 3) { s.overtime++; swap(s, ECO.otStart, false); }
    else if (played === 3) swap(s, ECO.otStart);
  }
}
function swap(s: MatchState, money: number, changeSide = true) {
  if (changeSide) s.ctSide = other(s.ctSide);
  for (const side of ["A", "B"] as Side[]) s.players[side] = Array.from({ length: 5 }, () => fresh(money));
  s.lossStreak = { A: 1, B: 1 };
}

/** Time-out: resets tilt, small boost for 2 rounds. */
export function callTimeout(s: MatchState, side: Side): boolean {
  if (s.timeouts[side] <= 0) return false;
  s.timeouts[side]--; s.tilt[side] = 0; s.boost[side] = 2;
  return true;
}

/** Opponent tendencies as an analyst would report them. */
export function tendencies(s: MatchState, side: Side) {
  const tr = s.history.filter((h) => h.ctSide !== side);
  const ctr = s.history.filter((h) => h.ctSide === side);
  const aShare = tr.length ? tr.filter((h) => h.tSite === "A").length / tr.length : 0.5;
  const stackA = ctr.length ? ctr.filter((h) => h.ctSetup === "stackA").length / ctr.length : 0;
  const stackB = ctr.length ? ctr.filter((h) => h.ctSetup === "stackB").length / ctr.length : 0;
  const lastCalls = tr.slice(-3).map((h) => h.tCall);
  return { tRounds: tr.length, aShare, ctRounds: ctr.length, stackA, stackB, lastCalls };
}

// ---------------- AI ----------------
export type AiLevel = "random" | "smart";
const T_CALLS: TCall[] = ["execA", "execB", "splitA", "rushB", "default", "fakeAtoB"];
const siteOf: Record<TCall, "A" | "B"> = { execA: "A", splitA: "A", execB: "B", rushB: "B", default: "A", fakeAtoB: "B" };

export function aiTCall(s: MatchState, side: Side, team: TeamSetup, rng: Rng, level: AiLevel = "smart"): TCall {
  if (level === "random") return T_CALLS[Math.floor(rng.next() * T_CALLS.length)]!;
  const opp = tendencies(s, other(side));
  const eco = recommendBuy(s, side) === "eco" && !isPistolRound(s);
  const last = s.history.filter((h) => h.ctSide !== side).slice(-2).map((h) => h.tCall);
  const w = T_CALLS.map((c) => {
    let x = 1;
    const site = siteOf[c];
    x *= site === "A" ? 0.6 + team.tendencyA : 1.6 - team.tendencyA;
    if (opp.ctRounds >= 3) x *= site === "A" ? 1 + 2 * (opp.stackB - opp.stackA) + 0.0 : 1 + 2 * (opp.stackA - opp.stackB);
    if (c === "default" && c !== "default") x *= 1;
    if (eco) x *= c === "rushB" ? 2.5 : c === "default" ? 0.4 : 1;
    if (last.includes(c)) x *= 0.45;
    if (c === "fakeAtoB" && opp.ctRounds >= 3 && opp.stackA > 0.3) x *= 1.6;
    return Math.max(0.05, x);
  });
  return rng.pickWeighted(T_CALLS, w);
}

export function aiCtSetup(s: MatchState, side: Side, rng: Rng, level: AiLevel = "smart"): CtSetup {
  const all: CtSetup[] = ["standard", "stackA", "stackB", "aggressive"];
  if (level === "random") return all[Math.floor(rng.next() * 4)]!;
  const opp = tendencies(s, other(side));
  if (opp.tRounds >= 3) {
    if (opp.aShare >= 0.65 && rng.next() < 0.7) return "stackA";
    if (opp.aShare <= 0.35 && rng.next() < 0.7) return "stackB";
  }
  const r = rng.next();
  return r < 0.6 ? "standard" : r < 0.78 ? "aggressive" : r < 0.89 ? "stackA" : "stackB";
}

export const aiDecision: DecisionPolicy = (d: Decision, c) => {
  const r = c.rng.next();
  if (d.kind === "rotate") return d.seen >= 3 ? (r < 0.75 ? "rotate" : "hold") : d.seen === 2 ? (r < 0.35 ? "rotate" : "hold") : r < 0.1 ? "rotate" : "hold";
  if (d.kind === "site") {
    const m = /(\d+) à A, (\d+) à B/.exec(d.prompt);
    const a = Number(m?.[1] ?? 1), b = Number(m?.[2] ?? 1);
    return a < b ? (r < 0.8 ? "A" : "B") : a > b ? (r < 0.8 ? "B" : "A") : r < 0.5 ? "A" : "B";
  }
  return r < 0.65 ? "save" : "play";
};
export const randomDecision: DecisionPolicy = (d, c) => d.options[Math.floor(c.rng.next() * d.options.length)]!;

export interface PlayOpts { level?: Record<Side, AiLevel>; P?: V2Params; policy?: DecisionPolicy; forceT?: Partial<Record<Side, TCall>> }

/** Plan a round for both AI teams. */
export function aiPlan(s: MatchState, teams: Record<Side, TeamSetup>, rng: Rng, level: Record<Side, AiLevel>): RoundPlan {
  const C = s.ctSide, T = other(C);
  for (const side of ["A", "B"] as Side[]) if (level[side] === "smart" && s.lossStreak[side] >= 4 && s.tilt[side] >= 2) callTimeout(s, side);
  return {
    tCall: aiTCall(s, T, teams[T], rng, level[T]),
    ctSetup: aiCtSetup(s, C, rng, level[C]),
    buy: { A: recommendBuy(s, "A"), B: recommendBuy(s, "B") },
  };
}

/** Headless full match (both sides AI). */
export function playMatchV2(A: TeamSetup, B: TeamSetup, seed: number, o: PlayOpts = {}) {
  const level = o.level ?? { A: "smart", B: "smart" };
  const s = newMatch(seed, A, B, o.P);
  const teams = { A, B };
  const rng = new Rng(seed);
  const rounds: { plan: RoundPlan; out: RoundOutcome; ctSide: Side }[] = [];
  while (!s.over && s.round < 80) {
    const plan = aiPlan(s, teams, rng, level);
    for (const side of ["A", "B"] as Side[]) if (level[side] === "random" && !isPistolRound(s)) plan.buy[side] = (["full", "force", "eco"] as const)[Math.floor(rng.next() * 3)]!;
    applyBuy(s, "A", plan.buy.A); applyBuy(s, "B", plan.buy.B);
    const ctSide = s.ctSide;
    const g = playRound({ state: s, teams, plan, rng, interactive: { A: false, B: false }, policy: o.policy ?? ((d, c) => (level[d.team] === "random" ? randomDecision : aiDecision)(d, c)), P: o.P });
    let r = g.next();
    while (!r.done) r = g.next();
    rounds.push({ plan, out: r.value, ctSide });
    applyOutcome(s, plan, r.value);
  }
  return { state: s, rounds, winner: (s.score.A > s.score.B ? "A" : "B") as Side };
}

export const ROLES_ORDER = rules.roles;
