/** Design targets of engine v3 (slice 0.3): rounds must look and score like professional Counter-Strike. */
import { players, ROLES, type PlayerCard } from "@draft/data";
import { Rng } from "../rng.js";
import { playRound3, P3D, type Decision3, type Loadout, type P3, type Team3, type Outcome3, type Ev3 } from "./sim.js";
import { CT_SETUPS, DEFAULT_CT_POS, T_STRATS } from "./strats.js";

export interface Criterion3 { id: string; label: string; value: number; min: number; max: number; ok: boolean }

const tier = (ovr: number): PlayerCard[] => ROLES.map((r) => players.find((p) => p.role === r && p.ovr === ovr)!);
export const team3 = (name: string, rating = 75): Team3 => ({ name, players: tier(72), baseR: [rating, rating, rating, rating, rating], ctPos: [...DEFAULT_CT_POS], mental: 0 });
export const fullBuy = (): Loadout[] => [0, 1, 2, 3, 4].map((i) => ({ weapon: i === 1 ? "awp" : "rifle", armor: true, kit: i >= 3, smoke: 1, flash: 2, molly: 1 }));
export const ecoBuy = (): Loadout[] => [0, 1, 2, 3, 4].map(() => ({ weapon: "pistol", armor: false, kit: false, smoke: 0, flash: 1, molly: 0 }));
const randomPolicy = (d: Decision3, r: Rng) => d.options[Math.floor(r.next() * d.options.length)]!;

export interface RoundStats { o: Outcome3; firstKill: number; util: number; trades: number; kills: number; frames: number }

export function runRound3(strat: string, setup: string, seed: number, opt: { ratingT?: number; ratingC?: number; eco?: boolean; P?: P3 } = {}): RoundStats {
  const g = playRound3({
    teams: { A: team3("A", opt.ratingT ?? 75), B: team3("B", opt.ratingC ?? 75) }, ctSide: "B", tStrat: strat, ctSetup: setup,
    loadout: { A: opt.eco ? ecoBuy() : fullBuy(), B: fullBuy() }, form: { A: 0, B: 0 }, tilt: { A: 0, B: 0 }, boost: { A: 0, B: 0 },
    rng: new Rng(seed), interactive: { A: false, B: false }, policy: randomPolicy, P: opt.P,
  });
  let firstKill = -1, util = 0, trades = 0, kills = 0, frames = 0;
  let r = g.next();
  while (!r.done) {
    const e = r.value as Ev3;
    if (e.type === "kill") { kills++; if (firstKill < 0) firstKill = e.t; if (e.trade) trades++; }
    else if (e.type === "util") util++;
    else if (e.type === "frame") frames++;
    r = g.next();
  }
  return { o: r.value, firstKill, util, trades, kills, frames };
}

export function runCriteriaV3(N = 40, P: P3 = P3D): Criterion3[] {
  const out: Criterion3[] = [];
  const add = (id: string, label: string, value: number, min: number, max: number) => out.push({ id, label, value, min, max, ok: value >= min && value <= max });
  const full = T_STRATS.filter((s) => !s.eco), eco = T_STRATS.filter((s) => s.eco);
  let n = 0, tw = 0, planted = 0, plantWin = 0, dur = 0, fk = 0, fkN = 0, util = 0, kills = 0, trades = 0, timeouts = 0, maxDur = 0;
  let worst = 1, best = 0;
  for (const s of full) {
    let sw = 0, sn = 0;
    for (const c of CT_SETUPS) for (let i = 0; i < N; i++) {
      const st = runRound3(s.id, c.id, 7919 * i + 31 * s.id.length + c.id.length, { P });
      n++; sn++;
      if (st.o.winner === "A") { tw++; sw++; }
      if (st.o.planted) { planted++; if (st.o.winner === "A") plantWin++; }
      dur += st.o.duration; maxDur = Math.max(maxDur, st.o.duration);
      if (st.firstKill >= 0) { fk += st.firstKill; fkN++; }
      util += st.util; kills += st.kills; trades += st.trades;
      if (st.o.reason === "temps") timeouts++;
    }
    worst = Math.min(worst, sw / sn); best = Math.max(best, sw / sn);
  }
  add("V1", "Victoire T, achats complets", tw / n, 0.4, 0.55);
  add("V2", "Stratégie T la plus faible (contre tous les setups)", worst, 0.25, 0.5);
  add("V3", "Stratégie T la plus forte", best, 0.5, 0.72);
  add("V4", "Conversion après pose (victoire T si posée)", plantWin / Math.max(1, planted), 0.55, 0.85);
  add("V5", "Taux de pose", planted / n, 0.45, 0.75);
  add("V6", "Durée moyenne d'un round (s)", dur / n, 55, 95);
  add("V7", "Premier kill moyen (s)", fk / Math.max(1, fkN), 15, 55);
  add("V8", "Kills par round", kills / n, 6, 8.5);
  add("V9", "Part des kills en trade", trades / Math.max(1, kills), 0.15, 0.45);
  add("V10", "Utilitaires lancés par round (achats complets)", util / n, 3, 10);
  add("V11", "Rounds au temps", timeouts / n, 0, 0.1);
  add("V12", "Round le plus long (s, borne 155)", maxDur, 60, 155);
  let ew = 0, en = 0;
  for (const s of eco) for (const c of CT_SETUPS) for (let i = 0; i < N; i++) { en++; if (runRound3(s.id, c.id, 104729 * i + c.id.length, { eco: true, P }).o.winner === "A") ew++; }
  add("V13", "Victoire T en éco contre achat complet", ew / en, 0.01, 0.15);
  let sw = 0, sn = 0;
  for (let i = 0; i < N * 3; i++) {
    const s = full[i % full.length]!, c = CT_SETUPS[i % CT_SETUPS.length]!;
    sn += 2;
    if (runRound3(s.id, c.id, 15485863 + i, { ratingT: 81, P }).o.winner === "A") sw++;
    if (runRound3(s.id, c.id, 32452843 + i, { ratingC: 81, P }).o.winner === "B") sw++;
  }
  add("V14", "Équipe plus forte (+6) gagne le round", sw / sn, 0.58, 0.8);
  return out;
}
