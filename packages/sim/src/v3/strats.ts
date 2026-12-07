/** Strategy library v3: real professional Counter-Strike patterns (round phases, defaults, executes with
 *  smokes and flashes, splits, fakes, contact plays, CT setups, rotations, retakes) applied to Citadelle.
 *  Roles by index: 0 Entry, 1 AWPer, 2 Support (bomb carrier), 3 Lurker, 4 IGL. */
import type { Vec } from "./geo.js";

export const SPOT = {
  tSpawn: [50, 91], outsideLong: [28, 84], longDoorsT: [20, 69], longMid: [17, 52], longTop: [16, 31],
  topMid: [50, 81], midT: [50, 64], midDoorsT: [50, 49], midCTT: [50, 38], shortT: [41, 41], rampBottom: [37.5, 36],
  connT: [60, 36], upperTun: [72, 86], lowerTun: [85, 62], tunStage: [82, 51], bDoorsT: [85, 42],
  // CT
  ctSpawn: [52, 9], aLongAWP: [17, 30], aPit: [8, 38], aAnchor: [26, 11], aRampHold: [37.5, 23], aCT: [40, 12],
  midAWP: [50, 21], midCT: [52, 33], midPush: [50, 43], longPush: [17, 57],
  bDoorsClose: [86, 30], bBack: [89, 11], bAnchor: [78, 21], bConnHold: [74, 29], bCT: [66, 12],
  aGather: [44, 10], bGather: [62, 12],
  // targets
  plantA: [26, 18], plantA2: [24, 20], plantB: [76, 19], plantB2: [79, 22],
} satisfies Record<string, Vec>;
export type SpotId = keyof typeof SPOT;

/** One player's script. `exec` steps wait for the team's execute signal (+ delay). */
export type Step =
  | { k: "go"; to: SpotId | Vec; walk?: boolean }
  | { k: "hold"; face: SpotId | Vec; until?: number; sig?: string; delay?: number }
  | { k: "throw"; u: "smoke" | "flash" | "molly"; at: Vec; sig?: string; delay?: number }
  | { k: "plant" };

export interface TStrat {
  id: string; label: string; site: "A" | "B"; exec: number | null; desc: string;
  /** one script per role index */
  plans: Step[][];
  /** default rounds: the IGL chooses the site at this time */
  callAt?: number;
  eco?: boolean;
}

const go = (to: SpotId | Vec, walk = false): Step => ({ k: "go", to, walk });
const hold = (face: SpotId | Vec, sig?: string, delay = 0, until?: number): Step => ({ k: "hold", face, sig, delay, until });
const smoke = (at: Vec, delay = 0, sig = "exec"): Step => ({ k: "throw", u: "smoke", at, sig, delay });
const flash = (at: Vec, delay = 0, sig = "exec"): Step => ({ k: "throw", u: "flash", at, sig, delay });
const molly = (at: Vec, delay = 0, sig = "exec"): Step => ({ k: "throw", u: "molly", at, sig, delay });
const plant: Step = { k: "plant" };

export const U = {
  smokeCTA: [40, 13] as Vec, smokeRampTop: [37, 26] as Vec, smokeMidCT: [50, 27] as Vec, smokeMidDoors: [50, 42] as Vec,
  mollyDefaultA: [26, 11] as Vec, smokeLongCorner: [16, 37] as Vec, flashLongTop: [17, 24] as Vec, flashRamp: [37, 25] as Vec, flashLongDoors: [16, 60] as Vec,
  smokeCTB: [66, 12] as Vec, smokeConnB: [64, 31] as Vec, mollyBack: [88, 12] as Vec, mollyClose: [86, 29] as Vec, flashDoorsB: [85, 30] as Vec,
};

/** Routes from the staging spots onto each site. */
const LONG_IN: Step[] = [go("longMid"), go("longTop"), go("plantA2")];
const SHORT_IN: Step[] = [go("shortT"), go("rampBottom"), go("plantA")];
const TUN_IN: Step[] = [go("bDoorsT"), go("plantB2")];
const CONN_IN: Step[] = [go("connT"), go("plantB")];

export const T_STRATS: TStrat[] = [
  {
    id: "execA", label: "Exécution A (long + court)", site: "A", exec: 46,
    desc: "Contrôle des portes du long, fumée sur le mid pour traverser au court, puis fumée CT, molotov sur le coin par défaut et flashs au-dessus du long et de la rampe. Tout le monde entre dans les mêmes secondes.",
    plans: [
      [go("outsideLong"), go("longDoorsT", true), hold("longTop", "exec", 0.6), flash(U.flashLongTop, -0.4), ...LONG_IN],
      [go("topMid"), hold("midDoorsT", "exec", -14), go("outsideLong"), go("longDoorsT", true), smoke(U.smokeLongCorner, -3), hold("longTop", "exec", 2.4), ...LONG_IN],
      [go("outsideLong"), go("longDoorsT", true), hold("longTop", "exec", 1.4), smoke(U.smokeCTA, -2), go("longMid"), go("longTop"), go("plantA"), plant],
      [go("topMid"), hold("midDoorsT", "exec", -9), go("midDoorsT"), go("shortT"), hold("rampBottom", "exec", 0.8), molly(U.mollyDefaultA, -1), ...SHORT_IN],
      [go("topMid"), smoke(U.smokeMidCT, -13), hold("midDoorsT", "exec", -9), go("midDoorsT"), go("shortT"), hold("rampBottom", "exec", 1.6), flash(U.flashRamp, 0.2), ...SHORT_IN],
    ],
  },
  {
    id: "execB", label: "Exécution B lente", site: "B", exec: 47,
    desc: "Les tunnels sont pris en marchant pour rester silencieux. Fumées CT et connecteur, molotovs sur le fond et le coin des portes, flash au-dessus des portes. Le lurker tient le mid pour couper les rotations.",
    plans: [
      [go("upperTun"), go("lowerTun", true), go("tunStage", true), hold("bDoorsClose", "exec", 0.6), flash(U.flashDoorsB, -0.3), ...TUN_IN],
      [go("upperTun"), go("lowerTun", true), go("tunStage", true), hold("bDoorsClose", "exec", 1.6), molly(U.mollyClose, -1.2), ...TUN_IN],
      [go("upperTun"), go("lowerTun", true), hold("bDoorsT", "exec", 1.2), smoke(U.smokeCTB, -2.2), go("bDoorsT"), go("plantB"), plant],
      [go("topMid"), go("midT", true), hold("midDoorsT", "exec", 6), go("midDoorsT"), go("connT"), go("plantB")],
      [go("upperTun"), go("lowerTun", true), hold("bDoorsT", "exec", 2.2), smoke(U.smokeConnB, -2.4), molly(U.mollyBack, -0.6), ...TUN_IN],
    ],
  },
  {
    id: "rushB", label: "Rush B", site: "B", exec: 14, eco: true,
    desc: "Les cinq courent aux tunnels sans s'arrêter. Deux flashs au-dessus des portes à l'arrivée, l'entry passe en premier, les autres à une seconde d'écart pour le trade.",
    plans: [
      [go("upperTun"), go("lowerTun"), go("tunStage"), hold("bDoorsClose", "exec", 0.1), flash(U.flashDoorsB, -0.6), ...TUN_IN],
      [go("upperTun"), go("lowerTun"), go("tunStage"), hold("bDoorsClose", "exec", 0.5), ...TUN_IN],
      [go("upperTun"), go("lowerTun"), go("tunStage"), hold("bDoorsClose", "exec", 0.9), smoke(U.smokeCTB, -1), go("bDoorsT"), go("plantB"), plant],
      [go("upperTun"), go("lowerTun"), go("tunStage"), hold("bDoorsClose", "exec", 1.2), ...TUN_IN],
      [go("upperTun"), go("lowerTun"), go("tunStage"), hold("bDoorsClose", "exec", 0.3), flash(U.flashDoorsB, -0.3), ...TUN_IN],
    ],
  },
  {
    id: "splitA", label: "Split A (long + mid)", site: "A", exec: 52,
    desc: "Deux joueurs par le long, trois par le mid et le court. La fumée mid permet de traverser, l'arrivée est synchronisée pour prendre l'ancre en tenaille.",
    plans: [
      [go("outsideLong"), go("longDoorsT", true), hold("longTop", "exec", 0.4), flash(U.flashLongTop, -0.4), ...LONG_IN],
      [go("topMid"), hold("midDoorsT", "exec", -10), go("midDoorsT"), go("shortT"), hold("rampBottom", "exec", 1.8), ...SHORT_IN],
      [go("topMid"), hold("midDoorsT", "exec", -10), go("midDoorsT"), go("shortT"), hold("rampBottom", "exec", 1.0), smoke(U.smokeCTA, -1.5), go("rampBottom"), go("plantA"), plant],
      [go("outsideLong"), go("longDoorsT", true), smoke(U.smokeLongCorner, -3), hold("longTop", "exec", 1.4), ...LONG_IN],
      [go("topMid"), smoke(U.smokeMidCT, -14), hold("midDoorsT", "exec", -10), go("midDoorsT"), go("shortT"), hold("rampBottom", "exec", 0.2), flash(U.flashRamp, -0.3), ...SHORT_IN],
    ],
  },
  {
    id: "default", label: "Default 1-3-1, appel à 1:05", site: "A", exec: null, callAt: 50,
    desc: "Prise de contrôle de la carte : portes du long avec flash, AWP sur le haut mid, lurker silencieux dans les tunnels. L'IGL lit les infos et appelle le site.",
    plans: [
      [go("outsideLong"), go("longDoorsT", true), flash(U.flashLongDoors, 0, "start"), hold("longTop", "exec", 0.6)],
      [go("topMid"), hold("midDoorsT", "exec", 0)],
      [go("outsideLong"), go("longDoorsT", true), hold("longTop", "exec", 1.4)],
      [go("upperTun", true), go("lowerTun", true), hold("bDoorsT", "exec", 0)],
      [go("topMid"), hold("midDoorsT", "exec", 0)],
    ],
  },
  {
    id: "fakeAtoB", label: "Feinte A, frappe B", site: "B", exec: 50,
    desc: "Deux joueurs font du bruit au long et lancent fumée, flash et molotov vers A pour attirer les rotations. Les trois autres attendent en silence aux tunnels puis frappent B.",
    plans: [
      [go("outsideLong"), go("longDoorsT"), go("longMid"), smoke([17, 27], 0, "fake"), flash(U.flashLongTop, 1, "fake"), hold("longTop", "exec", 30)],
      [go("upperTun", true), go("lowerTun", true), go("tunStage", true), hold("bDoorsClose", "exec", 1.2), ...TUN_IN],
      [go("upperTun", true), go("lowerTun", true), hold("bDoorsT", "exec", 1.8), smoke(U.smokeCTB, -2), go("bDoorsT"), go("plantB"), plant],
      [go("outsideLong"), go("longDoorsT"), go("longMid"), molly([18, 30], 0.5, "fake"), hold("longTop", "exec", 30)],
      [go("upperTun", true), go("lowerTun", true), hold("bDoorsT", "exec", 0.4), flash(U.flashDoorsB, -0.3), smoke(U.smokeConnB, -2.5), ...TUN_IN],
    ],
  },
  {
    id: "contactA", label: "Contact play A (silencieux)", site: "A", exec: 40, eco: true,
    desc: "Pour les rounds pauvres : on marche dans le long sans utilitaire jusqu'au premier contact, puis on trade en paire.",
    plans: [
      [go("outsideLong", true), go("longDoorsT", true), hold("longTop", "exec", -14 + 0), go("longMid", true), hold("longTop", "exec", 0), ...LONG_IN],
      [go("outsideLong", true), go("longDoorsT", true), hold("longTop", "exec", -14 + 0.6), go("longMid", true), hold("longTop", "exec", 1.0), ...LONG_IN],
      [go("outsideLong", true), go("longDoorsT", true), hold("longTop", "exec", -14 + 1.2), go("longMid", true), hold("longTop", "exec", 1.8), go("longTop"), go("plantA"), plant],
      [go("outsideLong", true), go("longDoorsT", true), hold("longTop", "exec", -14 + 1.8), go("longMid", true), hold("longTop", "exec", 2.6), ...LONG_IN],
      [go("topMid", true), hold("midDoorsT", "exec", 0)],
    ],
  },
];

/** CT setups. Positions come from the club's chart, the setup can move people. Each position has a hold spot and an angle. */
export type CtPosId = "aAnchor" | "aLong" | "mid" | "bAnchor" | "bEntrance";
export const CT_POS: Record<CtPosId, { spot: SpotId; face: SpotId; site: "A" | "B" | "mid"; label: string; rotateA: SpotId; rotateB: SpotId }> = {
  aLong: { spot: "aLongAWP", face: "longDoorsT", site: "A", label: "Long A", rotateA: "aLongAWP", rotateB: "bConnHold" },
  aAnchor: { spot: "aAnchor", face: "rampBottom", site: "A", label: "Ancre A", rotateA: "aAnchor", rotateB: "bCT" },
  mid: { spot: "midAWP", face: "midDoorsT", site: "mid", label: "Mid", rotateA: "aRampHold", rotateB: "bConnHold" },
  bEntrance: { spot: "bDoorsClose", face: "bDoorsT", site: "B", label: "Portes B", rotateA: "aCT", rotateB: "bDoorsClose" },
  bAnchor: { spot: "bBack", face: "bDoorsT", site: "B", label: "Fond B", rotateA: "aCT", rotateB: "bBack" },
};
export const CT_ORDER: CtPosId[] = ["aLong", "aAnchor", "mid", "bEntrance", "bAnchor"];
export const NATURAL: Record<string, CtPosId[]> = { Entry: ["aLong", "bEntrance"], AWPer: ["aLong", "mid"], Support: ["aAnchor", "bAnchor"], Lurker: ["mid", "bEntrance"], IGL: ["aAnchor", "bAnchor", "mid"] };
export const DEFAULT_CT_POS: CtPosId[] = ["bEntrance", "aLong", "bAnchor", "mid", "aAnchor"];

export interface CtSetup { id: string; label: string; desc: string; moves: Partial<Record<CtPosId, { spot: SpotId; face: SpotId; site: "A" | "B" | "mid" }>>; push?: Partial<Record<CtPosId, { to: SpotId; until: number; util?: Vec }>> }
export const CT_SETUPS: CtSetup[] = [
  { id: "standard", label: "Standard 2-1-2", desc: "Deux joueurs par site, un AWP au mid. Les rotations passent par le spawn CT.", moves: {} },
  { id: "aggroLong", label: "Agressif : prise d'info au long et au mid", desc: "Le joueur du long pousse vers les portes avec une flash, le mid avance jusqu'aux portes du mid, puis ils reculent à 0:25.", moves: {}, push: { aLong: { to: "longPush", until: 24, util: [16, 66] }, mid: { to: "midPush", until: 22 } } },
  { id: "stackA", label: "Stack A (3 sur A)", desc: "Le joueur des portes B renforce la rampe A ; B ne garde que le fond.", moves: { bEntrance: { spot: "aRampHold", face: "rampBottom", site: "A" } } },
  { id: "stackB", label: "Stack B (3 sur B)", desc: "Le joueur du long renforce B côté connecteur ; A ne garde que l'ancre et le mid.", moves: { aLong: { spot: "bConnHold", face: "connT", site: "B" } } },
  { id: "retakeA", label: "Céder A, reprendre en retake", desc: "Une seule info passive à A, tout le reste joue mid et B ; si A tombe, retake à trois avec utilitaires.", moves: { aAnchor: { spot: "aCT", face: "plantA", site: "A" }, aLong: { spot: "midCT", face: "midDoorsT", site: "mid" } } },
];
