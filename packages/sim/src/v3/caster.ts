/** French esport caster for engine v3. A play-by-play voice (« Max ») calls the action as it happens and an
 *  analyst (« Léa ») explains the professional reasoning in the quiet moments, like a real broadcast duo.
 *  Feed it the round's events in order; it returns timed lines. Deterministic for a given seed. */
import type { PlayerCard } from "@draft/data";
import { Rng } from "../rng.js";
import type { Ev3, Side } from "./sim.js";
import { CT_SETUPS, T_STRATS } from "./strats.js";

export type Speaker = "cast" | "analyste";
export interface CastLine { t: number; who: Speaker; text: string; hype: 0 | 1 | 2 | 3 }
export interface CastContext {
  teams: Record<Side, { name: string; players: PlayerCard[] }>;
  ctSide: Side; round: number; score: Record<Side, number>; tStrat: string; ctSetup: string;
  ecoT?: boolean; ecoCT?: boolean; matchPoint?: Side | null; seed: number;
}

const WEAPON: Record<string, string> = { rifle: "au fusil", awp: "à l'AWP", smg: "à la SMG", pistol: "au pistolet" };
const AT: Record<string, string> = {
  "Spawn T": "au spawn T", "Extérieur long": "à l'extérieur du long", "Long A": "dans le long", "Fosse": "dans la fosse", "Site A": "sur le site A",
  "Rampe A": "sur la rampe", "Court A": "au court", "Haut mid": "en haut du mid", "Mid": "au mid", "Mid CT": "au mid côté CT", "Allée CT": "dans l'allée CT",
  "Spawn CT": "au spawn CT", "Connecteur": "au connecteur", "Site B": "sur le site B", "Tunnels haut": "dans les tunnels du haut", "Tunnels": "dans les tunnels", "Portes B": "aux portes B",
};
const at = (area: string) => AT[area] ?? "";

export class Caster {
  private rng: Rng; private lines: CastLine[] = []; private lastT = -9; private lastAnalyst = -20;
  private alive: Record<Side, boolean[]>; private kills: Record<string, number> = {}; private firstBlood = false;
  private execCalled = false; private planted = false; private plantT = 0; private clutchSaid = false; private T: Side; private C: Side;
  private utilBurst: { t: number; n: number } = { t: -9, n: 0 };

  constructor(private ctx: CastContext) {
    this.rng = new Rng(ctx.seed ^ 0x5eed);
    this.C = ctx.ctSide; this.T = ctx.ctSide === "A" ? "B" : "A";
    this.alive = { A: [true, true, true, true, true], B: [true, true, true, true, true] };
  }

  private pick<T>(xs: readonly T[]): T { return xs[Math.floor(this.rng.next() * xs.length)]!; }
  private nick(side: Side, idx: number) { return this.ctx.teams[side].players[idx]?.pseudo ?? `J${idx + 1}`; }
  private team(side: Side) { return this.ctx.teams[side].name; }
  private n(side: Side) { return this.alive[side].filter(Boolean).length; }
  private say(t: number, who: Speaker, text: string, hype: CastLine["hype"] = 1, force = false) {
    // the analyst only speaks in her own rhythm (one idea every 8 s); the caster never stacks two calls in 2 s unless it is big
    if (who === "analyste") { if (!force && t - this.lastAnalyst < 8) return; this.lastAnalyst = t; }
    else { if (!force && t - this.lastT < (hype >= 2 ? 0.6 : 2.2)) return; this.lastT = t; }
    this.lines.push({ t: Math.round(t * 100) / 100, who, text, hype });
  }

  /** Lines said before the round starts (buy phase). */
  intro(): CastLine[] {
    const { round, score } = this.ctx;
    const T = this.T, C = this.C;
    const lead = score[T] === score[C] ? `égalité ${score[T]} partout` : score[T] > score[C] ? `${this.team(T)} mène ${score[T]} à ${score[C]}` : `${this.team(C)} mène ${score[C]} à ${score[T]}`;
    this.say(-12, "cast", `Round ${round}, ${lead}. ${this.team(T)} en attaque, ${this.team(C)} en défense.`, 1, true);
    if (this.ctx.matchPoint) this.say(-9, "cast", `Balle de match pour ${this.team(this.ctx.matchPoint)} !`, 2, true);
    if (this.ctx.ecoT) this.say(-6, "analyste", this.pick([`${this.team(T)} n'achète que des pistolets. Il faudra jouer serré, rester groupés et chercher les trades.`, `Round éco côté ${this.team(T)}. Avec des pistolets, la seule chance c'est la surprise et le nombre.`]), 0, true);
    else if (this.ctx.ecoCT) this.say(-6, "analyste", `${this.team(C)} est à court d'argent et joue avec des pistolets : c'est le moment d'exécuter proprement.`, 0, true);
    else this.say(-6, "analyste", this.pick(["Achat complet des deux côtés : fusils, gilets et toute la panoplie d'utilitaires.", "Tout le monde a les moyens ce round-ci, on va voir de vraies exécutions."]), 0, true);
    return this.flush();
  }

  feed(e: Ev3): CastLine[] {
    const T = this.T, C = this.C;
    switch (e.type) {
      case "call": {
        if (e.tag === "strat") {
          const s = T_STRATS.find((x) => x.id === this.ctx.tStrat);
          if (s?.callAt !== undefined) this.say(2, "analyste", "Ils partent sur un default : prise de contrôle de la carte, l'IGL décidera plus tard du site selon les infos.", 0, true);
          else if (s?.id === "rushB" || s?.id === "contactA") this.say(2, "analyste", s.id === "rushB" ? "Tout le monde court vers les tunnels : c'est un rush, pas de temps à perdre." : "Ils avancent au pas, sans bruit : on cherche le contact pour trader.", 0, true);
          else this.say(2, "analyste", this.pick(["Placement calme côté attaque, ils attendent leur moment.", "Pas de précipitation en attaque, ils récoltent des infos avant de s'engager."]), 0, true);
        } else if (e.tag === "setup") {
          const s = CT_SETUPS.find((x) => x.id === this.ctx.ctSetup);
          if (s && s.id !== "standard") this.say(6, "analyste", `En défense, ${this.team(C)} joue « ${s.label} ». ${s.desc}`, 0, true);
        } else if (e.tag === "call") this.say(e.t, "cast", `${e.text} ! ${this.team(T)} se regroupe pour l'exécution.`, 2);
        else if (e.tag === "rotate") this.say(e.t, "cast", this.pick([`${this.team(C)} lit l'attaque et fait tourner ses joueurs !`, `Rotation ! Les défenseurs ont senti le coup.`]), 1);
        else if (e.tag === "hold") this.say(e.t, "analyste", "Les défenseurs restent en place : ils ne veulent pas tomber dans une feinte.", 0);
        else if (e.tag === "late") this.say(e.t, "cast", "Le temps file ! Les attaquants doivent y aller maintenant.", 2);
        else if (e.tag === "defusing") this.say(e.t, "cast", this.pick(["Il touche la bombe !", "Le désamorçage commence !"]), 3);
        else if (e.tag === "save") this.say(e.t, "analyste", e.team === C ? "Ils sauvent les armes : perdre le round, mais garder l'économie pour le suivant." : "Le dernier attaquant se replie pour garder son fusil.", 0);
        break;
      }
      case "util": {
        if (e.team !== T) break;
        if (e.t - this.utilBurst.t < 3) this.utilBurst.n++; else this.utilBurst = { t: e.t, n: 1 };
        if (this.utilBurst.n === 3 && !this.execCalled) {
          this.execCalled = true;
          const s = T_STRATS.find((x) => x.id === this.ctx.tStrat);
          this.say(e.t, "cast", `Les fumées tombent… c'est l'exécution !`, 2);
          if (s) this.say(e.t + 3, "analyste", s.desc, 0);
        }
        break;
      }
      case "kill": {
        const kSide = e.killer.team, vSide = e.victim.team;
        this.alive[vSide][e.victim.idx] = false;
        const key = `${kSide}${e.killer.idx}`; this.kills[key] = (this.kills[key] ?? 0) + 1;
        const k = this.nick(kSide, e.killer.idx), v = this.nick(vSide, e.victim.idx), w = WEAPON[e.weapon] ?? "";
        const nk = this.kills[key]!;
        if (nk === 5) { this.say(e.t, "cast", `ACE ! ${k} les a tous éliminés ! Incroyable !`, 3, true); break; }
        if (nk === 4) { this.say(e.t, "cast", `Quatre ! ${k} est en feu !`, 3, true); break; }
        if (nk === 3) { this.say(e.t, "cast", `Et de trois pour ${k} !`, 3, true); break; }
        if (nk === 2 && this.firstBlood && !e.trade) { this.say(e.t, "cast", this.pick([`Doublé pour ${k} ! ${v} tombe à son tour.`, `${k} enchaîne, ${v} est le deuxième !`]), 2, true); this.situation(e.t); break; }
        if (!this.firstBlood) {
          this.firstBlood = true;
          this.say(e.t, "cast", this.pick([`Premier sang ! ${k} élimine ${v} ${w} ${at(e.through)}.`, `${k} ouvre le round : ${v} tombe ${at(e.through)}.`]), 2, true);
          if (kSide === C) this.say(e.t + 2.5, "analyste", "Une ouverture côté défense, c'est énorme : l'attaque joue maintenant à quatre contre cinq.", 0);
          else this.say(e.t + 2.5, "analyste", "L'attaque prend l'avantage numérique : un défenseur en moins, c'est un site plus facile.", 0);
        } else if (e.trade) this.say(e.t, "cast", this.pick([`${k} trade immédiatement !`, `Échange ! ${k} venge son coéquipier.`]), 2, true);
        else if (e.flashed) this.say(e.t, "cast", `${v} est aveuglé, ${k} en profite !`, 2, true);
        else if (e.weapon === "awp") this.say(e.t, "cast", this.pick([`Coup de sniper de ${k} ! ${v} ne l'a pas vu venir.`, `L'AWP de ${k} claque, ${v} au tapis ${at(e.through)}.`]), 2, true);
        else this.say(e.t, "cast", this.pick([`${k} sur ${v}, ${at(e.through)}.`, `${k} élimine ${v} ${at(e.through)}.`, `${v} tombe face à ${k}.`]), 1, true);
        this.situation(e.t);
        break;
      }
      case "plant": {
        this.planted = true; this.plantT = e.t;
        const left = this.n(T), right = this.n(C);
        this.say(e.t, "cast", `La bombe est posée sur ${e.site} ! ${left} contre ${right}, 40 secondes au compteur.`, 2, true);
        this.say(e.t + 3, "analyste", left >= right ? "Les attaquants se replacent pour surveiller la bombe : chaque angle compte maintenant." : "Ils ont posé, mais en infériorité : il faudra défendre la bombe à distance.", 0);
        break;
      }
      case "defuse": {
        const left = this.plantT + 40 - e.t;
        this.say(e.t, "cast", left < 3 ? `Désamorcée sur le fil, il restait ${left.toFixed(1)} seconde${left >= 2 ? "s" : ""} !` : e.kit ? "Désamorcée avec le kit ! Les défenseurs sauvent le round !" : "Désamorcée sans kit, les défenseurs reprennent le site !", 3, true);
        break;
      }
      case "end": {
        const who = this.team(e.winner);
        const txt = e.reason === "bombe" ? `Boum ! La bombe explose, round pour ${who}.` : e.reason === "temps" ? `Le temps est écoulé, ${who} tient le round.` : e.reason === "défuse" ? `Round pour ${who}.` : `${who} remporte le round par élimination.`;
        this.say(e.t + 0.5, "cast", txt, 2, true);
        break;
      }
      default: break;
    }
    return this.flush();
  }

  private situation(t: number) {
    const T = this.T, C = this.C, nt = this.n(T), nc = this.n(C);
    if (this.clutchSaid) return;
    for (const s of [T, C] as const) {
      const me = this.n(s), them = this.n(s === T ? C : T);
      if (me === 1 && them >= 1) {
        const idx = this.alive[s].findIndex(Boolean);
        this.clutchSaid = true;
        this.say(t + 1.2, "cast", `${this.nick(s, idx)} se retrouve seul contre ${them}… c'est un 1 contre ${them} !`, 2, true);
        if (them >= 2) this.say(t + 4, "analyste", "En clutch, il faut isoler les duels un par un et jouer avec le bruit et le temps.", 0);
        return;
      }
    }
    if (!this.planted && nt + nc <= 7 && t - this.lastAnalyst > 10) this.say(t + 2, "analyste", `On est à ${nt} contre ${nc}. ${nt > nc ? "L'attaque a l'avantage, elle doit poser vite." : nt < nc ? "La défense est en contrôle, elle peut attendre." : "Tout est encore possible."}`, 0);
  }

  private flush(): CastLine[] { return this.lines.splice(0); }
}
