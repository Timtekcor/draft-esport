/** Design targets of engine v2 (slice 0.2). Each criterion runs N headless matches or rounds. */
import { players, ROLES, ATTRIBUTES, type PlayerCard } from "@draft/data";
import { Rng } from "../rng.js";
import { applyBuy, aiDecision, makeSetup, newMatch, playMatchV2 } from "./match.js";
import { playRound, V2, type V2Params } from "./round.js";
import type { BuyCall, CtSetup, Side, TCall } from "./types.js";

export interface Criterion2 { id: string; label: string; value: number; min: number; max: number; ok: boolean }

const tier = (ovr: number) => ROLES.map((r) => players.find((p) => p.role === r && p.ovr === ovr)!);
const shift = (ps: PlayerCard[], d: number): PlayerCard[] =>
  ps.map((p) => { const q = { ...p, ovr: p.ovr + d }; for (const a of ATTRIBUTES) q[a] = p[a] + d; return q; });

/** Plays isolated rounds with a forced plan (A is T). Returns T win rate. */
export function roundLab(tCall: TCall, ctSetup: CtSetup, n: number, seed: number, buyT: BuyCall = "full", buyC: BuyCall = "full", P: V2Params = V2) {
  const base = tier(72);
  const A = makeSetup({ name: "A", players: base }), B = makeSetup({ name: "B", players: base });
  let tw = 0;
  const rng = new Rng(seed);
  for (let k = 0; k < n; k++) {
    const s = newMatch(seed + k, A, B, P);
    s.round = 3; s.ctSide = "B"; s.form = { A: 0, B: 0 };
    s.players.A.forEach((p) => (p.money = 6000)); s.players.B.forEach((p) => (p.money = 6000));
    const plan = { tCall, ctSetup, buy: { A: buyT, B: buyC } };
    applyBuy(s, "A", buyT); applyBuy(s, "B", buyC);
    const g = playRound({ state: s, teams: { A, B }, plan, rng, interactive: { A: false, B: false }, policy: aiDecision, P });
    let r = g.next();
    while (!r.done) r = g.next();
    if (r.value.winner === "A") tw++;
  }
  return tw / n;
}

export function runCriteriaV2(N = 2000, P: V2Params = V2): Criterion2[] {
  const out: Criterion2[] = [];
  const add = (id: string, label: string, value: number, min: number, max: number) => out.push({ id, label, value, min, max, ok: value >= min && value <= max });
  const base = tier(72);
  const B = makeSetup({ name: "B", players: base });
  const A = makeSetup({ name: "A", players: base });
  let ctW = 0, rounds = 0, tWins = 0, tWinsPlant = 0, dur = 0, planted = 0, retakeWin = 0, ot = 0, tot = 0, blow = 0;
  for (let k = 0; k < N; k++) {
    const m = playMatchV2(A, B, 1000 + k, { P });
    tot += m.rounds.length;
    if (m.state.overtime > 0) ot++;
    if (Math.min(m.state.score.A, m.state.score.B) <= 3) blow++;
    for (const r of m.rounds) {
      rounds++; dur += r.out.duration;
      const ctWon = r.out.winner === r.ctSide;
      if (ctWon) ctW++; else { tWins++; if (r.out.planted) tWinsPlant++; }
      if (r.out.planted) { planted++; if (ctWon) retakeWin++; }
    }
  }
  add("R1", "Rounds gagnés par les CT (égalité)", ctW / rounds, 0.48, 0.57);
  add("R2", "Rounds T gagnés avec bombe posée", tWinsPlant / Math.max(1, tWins), 0.55, 1);
  add("R3", "Durée moyenne d'un round (s)", dur / rounds, 55, 100);
  add("R4", "Retakes réussis après pose", retakeWin / Math.max(1, planted), 0.15, 0.4);
  add("M1", "Rounds par match (égalité)", tot / N, 19, 23);
  add("M2", "Taux de prolongations", ot / N, 0.04, 0.15);
  add("M3", "Scores écrasants (≤3 rounds perdus)", blow / N, 0.02, 0.15);
  const win = (X: ReturnType<typeof makeSetup>, Y: ReturnType<typeof makeSetup>, seed: number, level?: Record<Side, "smart" | "random">) => {
    let w = 0;
    for (let k = 0; k < N; k++) if (playMatchV2(X, Y, seed + k, { P, level }).winner === "A") w++;
    return w / N;
  };
  add("M4", "Victoires roster +5", win(makeSetup({ name: "A", players: shift(base, 5) }), B, 5000), 0.65, 0.8);
  add("M5", "Victoires outsider -10", 1 - win(makeSetup({ name: "A", players: shift(base, 10) }), B, 9000), 0.06, 0.25);
  add("D1", "IA tactique contre IA au hasard", win(A, B, 13000, { A: "smart", B: "random" }), 0.6, 0.93);
  const n = N * 2;
  const into = roundLab("execA", "stackA", n, 21, "full", "full", P), away = roundLab("execA", "stackB", n, 22, "full", "full", P);
  add("D2", "Exécution A dans un stack A (T gagne)", into, 0.2, 0.45);
  add("D3", "Exécution A quand le stack est à B (T gagne)", away, 0.5, 0.8);
  add("D3b", "Écart : lire le stack adverse change le round", away - into, 0.2, 0.45);
  add("D4", "Full-buy contre eco (T full gagne)", roundLab("execB", "standard", n, 23, "full", "eco", P), 0.8, 0.97);
  add("D5", "Rush B dans un setup agressif (T gagne)", roundLab("rushB", "aggressive", n, 24, "full", "full", P), 0.45, 0.75);
  return out;
}
