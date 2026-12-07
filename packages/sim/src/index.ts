import { rules, type PlayerCard, type Role, type SimParams, type StaffCard } from "@draft/data";
import { evaluateRoster } from "@draft/club";
import { Rng } from "./rng.js";
export { Rng };
export { runCriteria, type Criterion } from "./criteria.js";

export type Side = "A" | "B";
export type Buy = "pistol" | "full" | "force" | "eco";

export interface SimTeam {
  name: string;
  players: PlayerCard[];
  slots: Role[];
  /** per-player duel rating before match form */
  baseR: number[];
  mental: number;
  teamChem: number;
  rating: number;
}

export interface TeamInput { name: string; players: PlayerCard[]; slots?: readonly Role[]; staff?: StaffCard[]; chemOverride?: 0 | 1 | 2 | 3 }

export function buildTeam(t: TeamInput, P: SimParams = rules.sim): SimTeam {
  const slots = [...(t.slots ?? rules.roles)];
  const staff = t.staff ?? [];
  const ev = evaluateRoster(t.players, slots, staff);
  const chem = ev.slots.map((s) => (t.chemOverride ?? s.chem));
  const coach = staff.filter((s) => s.type === "Coach").reduce((a, s) => a + s.bonus, 0);
  const analyst = staff.filter((s) => s.type === "Analyste").reduce((a, s) => a + s.bonus, 0);
  const mental = staff.filter((s) => s.type === "Mental").reduce((a, s) => a + s.bonus, 0);
  const igl = [...t.players].sort((a, b) => (b.LEADERSHIP + (b.role === "IGL" ? 50 : 0)) - (a.LEADERSHIP + (a.role === "IGL" ? 50 : 0)))[0]!;
  const sup = [...t.players].sort((a, b) => b.UTILITY - a.UTILITY)[0]!;
  const teamBonus = (igl.LEADERSHIP - 70) * P.lead_k + (sup.UTILITY - 70) * P.util_k + coach * 0.6 + analyst * 0.5;
  const baseR = ev.slots.map((s, i) => s.slotOvr + rules.chemEffect[String(chem[i]) as "0"] + teamBonus);
  return { name: t.name, players: t.players, slots, baseR, mental, teamChem: chem.reduce<number>((a, c) => a + c, 0), rating: ev.avgSlotOvr };
}

export interface KillEvent { killer: { side: Side; idx: number }; victim: { side: Side; idx: number }; clutch: boolean }
export interface RoundEvent {
  n: number; ctSide: Side; buyA: Buy; buyB: Buy; kills: KillEvent[]; winner: Side;
  scoreA: number; scoreB: number; moneyA: number; moneyB: number; overtime: boolean;
}
export interface MatchResult { scoreA: number; scoreB: number; winner: Side; overtimes: number; rounds: RoundEvent[]; formA: number; formB: number }

function buy(money: number, pistol: boolean, ot: boolean, P: SimParams): { pen: number; money: number; kind: Buy } {
  if (pistol) return { pen: 0, money: money - 650, kind: "pistol" };
  if (ot || money >= P.full) return { pen: 0, money: money - P.full, kind: "full" };
  if (money >= P.force) return { pen: P.force_pen, money: money - P.force, kind: "force" };
  return { pen: P.eco_pen, money, kind: "eco" };
}

export function simulateMatch(A: SimTeam, B: SimTeam, seed: number, P: SimParams = rules.sim): MatchResult {
  const rng = new Rng(seed);
  const formA = rng.gauss(0, P.form_sd), formB = rng.gauss(0, P.form_sd);
  const rA = A.baseR.map((x) => x + formA), rB = B.baseR.map((x) => x + formB);
  let sA = 0, sB = 0, n = 0;
  const rounds: RoundEvent[] = [];

  const pick = (team: SimTeam, alive: number[]) =>
    rng.pickWeighted(alive, alive.map((i) => (team.slots[i] === "Entry" && alive.length >= 4 ? P.entry_first : 1)));

  function playRound(eqA: number, eqB: number, aIsCT: boolean) {
    const aliveA = [0, 1, 2, 3, 4], aliveB = [0, 1, 2, 3, 4];
    const kills: KillEvent[] = [];
    let kA = 0, kB = 0;
    while (aliveA.length && aliveB.length) {
      const i = pick(A, aliveA), j = pick(B, aliveB);
      let ra = rA[i]! - eqA, rb = rB[j]! - eqB;
      const clutchA = aliveA.length === 1 && aliveB.length > 1, clutchB = aliveB.length === 1 && aliveA.length > 1;
      if (clutchA) ra += (A.players[i]!.CLUTCH - 70) * P.clutch_k + A.mental;
      if (clutchB) rb += (B.players[j]!.CLUTCH - 70) * P.clutch_k + B.mental;
      ra += aIsCT ? P.ct_adv : -P.ct_adv;
      const pa = 1 / (1 + Math.exp(-(ra - rb) / P.scale));
      if (rng.next() < pa) { aliveB.splice(aliveB.indexOf(j), 1); kA++; kills.push({ killer: { side: "A", idx: i }, victim: { side: "B", idx: j }, clutch: clutchA }); }
      else { aliveA.splice(aliveA.indexOf(i), 1); kB++; kills.push({ killer: { side: "B", idx: j }, victim: { side: "A", idx: i }, clutch: clutchB }); }
    }
    return { win: aliveA.length > 0, kA, kB, kills };
  }

  function half(nRounds: number, startMoney: number, aCT: boolean, target: number, ot: boolean) {
    let mA = startMoney, mB = startMoney, lsA = 0, lsB = 0;
    for (let k = 0; k < nRounds; k++) {
      const pistol = k === 0 && !ot;
      const bA = buy(mA, pistol, ot, P), bB = buy(mB, pistol, ot, P);
      mA = bA.money; mB = bB.money;
      const r = playRound(bA.pen, bB.pen, aCT);
      if (r.win) { sA++; mA += 3250; lsA = 0; lsB++; mB += 1400 + 500 * Math.min(lsB - 1, 4); }
      else { sB++; mB += 3250; lsB = 0; lsA++; mA += 1400 + 500 * Math.min(lsA - 1, 4); }
      mA = Math.min(16000, mA + 300 * r.kA); mB = Math.min(16000, mB + 300 * r.kB);
      rounds.push({ n: ++n, ctSide: aCT ? "A" : "B", buyA: bA.kind, buyB: bB.kind, kills: r.kills, winner: r.win ? "A" : "B", scoreA: sA, scoreB: sB, moneyA: mA, moneyB: mB, overtime: ot });
      if (sA >= target || sB >= target) return;
    }
  }

  const aCT = rng.next() < 0.5;
  half(12, 800, aCT, 13, false);
  half(12, 800, !aCT, 13, false);
  let overtimes = 0;
  while (sA === sB) {
    overtimes++;
    const base = sA;
    half(3, 10000, aCT, base + 4, true);
    if (Math.max(sA, sB) < base + 4) half(3, 10000, !aCT, base + 4, true);
  }
  return { scoreA: sA, scoreB: sB, winner: sA > sB ? "A" : "B", overtimes, rounds, formA, formB };
}

export interface SeriesStats { winRateA: number; avgRounds: number; overtimeRate: number; blowoutRate: number; scores: Map<string, number> }

export function simulateSeries(A: SimTeam, B: SimTeam, n: number, seed = 1, P: SimParams = rules.sim): SeriesStats {
  let wins = 0, rounds = 0, ots = 0, blow = 0;
  const scores = new Map<string, number>();
  for (let k = 0; k < n; k++) {
    const m = simulateMatch(A, B, (seed * 1_000_003 + k) >>> 0, P);
    if (m.winner === "A") wins++;
    rounds += m.scoreA + m.scoreB;
    if (m.overtimes) ots++;
    if (Math.min(m.scoreA, m.scoreB) <= 3) blow++;
    const key = `${Math.max(m.scoreA, m.scoreB)}-${Math.min(m.scoreA, m.scoreB)}`;
    scores.set(key, (scores.get(key) ?? 0) + 1);
  }
  return { winRateA: wins / n, avgRounds: rounds / n, overtimeRate: ots / n, blowoutRate: blow / n, scores };
}
export * as v2 from "./v2/index.js";
export * as v3 from "./v3/index.js";
