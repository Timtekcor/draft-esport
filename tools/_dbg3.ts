import { players, ROLES } from "../packages/data/src/index.js";
import { Rng } from "../packages/sim/src/rng.js";
import { playRound3, type Loadout, type Team3, type Decision3 } from "../packages/sim/src/v3/sim.js";
import { DEFAULT_CT_POS } from "../packages/sim/src/v3/strats.js";
const tier = (ovr: number) => ROLES.map((r) => players.find((p) => p.role === r && p.ovr === ovr)!);
const mkTeam = (name: string): Team3 => ({ name, players: tier(72), baseR: [75, 75, 75, 75, 75], ctPos: [...DEFAULT_CT_POS], mental: 0 });
const full = (): Loadout[] => [0, 1, 2, 3, 4].map((i) => ({ weapon: i === 1 ? "awp" : "rifle", armor: true, kit: i >= 3, smoke: 1, flash: 2, molly: 1 }));
const strat = process.argv[2] ?? "execA", setup = process.argv[3] ?? "standard", seed = Number(process.argv[4] ?? 1);
const g = playRound3({ teams: { A: mkTeam("A"), B: mkTeam("B") }, ctSide: "B", tStrat: strat, ctSetup: setup,
  loadout: { A: process.argv[5] === "eco" ? [0,1,2,3,4].map(() => ({ weapon: "pistol" as const, armor: false, kit: false, smoke: 0, flash: 1, molly: 0 })) : full(), B: full() }, form: { A: 0, B: 0 }, tilt: { A: 0, B: 0 }, boost: { A: 0, B: 0 },
  rng: new Rng(seed), interactive: { A: false, B: false }, policy: (d: Decision3) => d.options[0]! });
let r = g.next(); let lastFrame: any = null;
while (!r.done) { const e: any = r.value; if (e.type === "frame") { lastFrame = e; } else if (e.type !== "spot") console.log(JSON.stringify(e)); if (e.type === "kill" && lastFrame) console.log("   frame", lastFrame.p.join(",")); r = g.next(); }
console.log(r.value);
