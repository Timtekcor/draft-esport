import { useEffect, useMemo, useRef, useState } from "react";
import { Rng, v2 } from "@draft/sim";
import { MapView, CT_COLOR, T_COLOR } from "./MapView";
import type { Opponent } from "./game";

type Ev = v2.RoundEvent;
type Side = v2.Side;

const CALL_HELP: Record<v2.TCall, string> = {
  execA: "Entry et AWP par le long, Support et IGL par le court, le lurker attend aux tunnels.",
  execB: "Quatre joueurs par les tunnels, le lurker par le connecteur.",
  splitA: "Deux par le long, trois par le court : on prend A en tenaille.",
  rushB: "Les cinq foncent aux tunnels dès le début. Fort en eco, risqué contre un setup agressif.",
  default: "On s'étale pour prendre des infos, puis vous choisissez le site à 1:10.",
  fakeAtoB: "Grenades et bruit sur A pour faire tourner les CT, puis frappe à B.",
};
const SETUP_HELP: Record<v2.CtSetup, string> = {
  standard: "Vos postes du plan tactique, 2 joueurs par site et un au mid.",
  stackA: "Le joueur de l'entrée B renforce A. B ne garde qu'une ancre.",
  stackB: "Le joueur du long A renforce B. A ne garde que l'ancre et le mid.",
  aggressive: "Long et mid poussent tôt pour prendre une info ou un kill. Dangereux contre un rush.",
};
const BUY_HELP: Record<v2.BuyCall, string> = { full: "Fusils, AWP, gilets, kits et grenades.", force: "SMG et gilets : on tente le coup.", eco: "Pistolets, on garde l'argent pour le round suivant." };
const REASON: Record<v2.RoundOutcome["reason"], string> = { "élimination": "élimination", bombe: "la bombe a explosé", "défuse": "bombe désamorcée", temps: "temps écoulé" };
const fmt = (s: number) => `${Math.floor(Math.max(0, s) / 60)}:${String(Math.floor(Math.max(0, s) % 60)).padStart(2, "0")}`;
const isDecision = (v: Ev | v2.Decision): v is v2.Decision => "options" in v;

export interface MatchSummary { won: boolean; score: Record<Side, number>; kills: number[]; deaths: number[]; calls: Record<string, { w: number; n: number }>; setups: Record<string, { w: number; n: number }>; overtime: number }

export function Match({ me, opp, seed, hasAnalyst, onDone }: { me: v2.TeamSetup; opp: Opponent; seed: number; hasAnalyst: boolean; onDone: (s: MatchSummary) => void }) {
  const teams = useMemo(() => ({ A: me, B: opp.setup }), [me, opp]);
  const S = useRef<v2.MatchState>(v2.newMatch(seed, teams.A, teams.B));
  const rng = useRef(new Rng(seed));
  const adv = useRef(new Rng(seed ^ 0xabc));
  const gen = useRef<Generator<Ev | v2.Decision, v2.RoundOutcome, string | undefined> | null>(null);
  const plan = useRef<v2.RoundPlan | null>(null);
  const stats = useRef({ kills: [0, 0, 0, 0, 0], deaths: [0, 0, 0, 0, 0], killsB: [0, 0, 0, 0, 0], calls: {} as MatchSummary["calls"], setups: {} as MatchSummary["setups"] });

  const [, force] = useState(0);
  const rerender = () => force((x) => x + 1);
  const [phase, setPhase] = useState<"pre" | "live" | "post" | "end">("pre");
  const [events, setEvents] = useState<Ev[]>([]);
  const [t, setT] = useState(0);
  const [pending, setPending] = useState<v2.Decision | null>(null);
  const [outcome, setOutcome] = useState<v2.RoundOutcome | null>(null);
  const [speed, setSpeed] = useState(4);
  const [auto, setAuto] = useState(false);
  const [intel, setIntel] = useState(hasAnalyst);
  const [countdown, setCountdown] = useState(0);
  const [prevMoney, setPrevMoney] = useState(0);
  const s = S.current;
  const C = s.ctSide, iAmCT = C === "A";
  const [call, setCall] = useState<v2.TCall>("execA");
  const [setup, setSetup] = useState<v2.CtSetup>("standard");
  const [buy, setBuy] = useState<v2.BuyCall>(() => v2.recommendBuy(s, "A"));

  // ---- round flow
  const pump = (answer?: string) => {
    const g = gen.current!;
    const add: Ev[] = [];
    let r = g.next(answer);
    let dec: v2.Decision | null = null;
    while (!r.done) {
      const v = r.value;
      if (isDecision(v)) { dec = v; break; }
      add.push(v);
      r = g.next();
    }
    setEvents((e) => [...e, ...add].sort((a, b) => a.t - b.t));
    setPending(dec);
    if (r.done) setOutcome(r.value);
  };

  const startRound = (choice?: { call: v2.TCall; setup: v2.CtSetup; buy: v2.BuyCall }) => {
    const ai = v2.aiPlan(s, teams, rng.current, { A: "smart", B: "smart" });
    const mine = choice ?? { call, setup, buy };
    const p: v2.RoundPlan = {
      tCall: iAmCT ? ai.tCall : mine.call,
      ctSetup: iAmCT ? mine.setup : ai.ctSetup,
      buy: { A: v2.isPistolRound(s) ? "full" : mine.buy, B: ai.buy.B },
    };
    plan.current = p;
    setPrevMoney(v2.teamMoney(s, "A"));
    v2.applyBuy(s, "A", p.buy.A); v2.applyBuy(s, "B", p.buy.B);
    gen.current = v2.playRound({ state: s, teams, plan: p, rng: rng.current, interactive: { A: true, B: false }, policy: v2.aiDecision });
    setEvents([]); setT(0); setOutcome(null); setPending(null);
    setPhase("live");
    pump();
  };

  const suggest = (d: v2.Decision) => v2.aiDecision(d, { state: s, teams, rng: adv.current, seenA: 0, seenB: 0 });
  const answer = (a: string) => { setCountdown(0); pump(a); };

  // ---- playback clock
  const endT = outcome ? Math.max(outcome.duration, events.at(-1)?.t ?? 0) + 1.2 : Infinity;
  const stopAt = pending ? pending.t : endT;
  useEffect(() => {
    if (phase !== "live") return;
    let raf = 0, last = performance.now();
    const step = (now: number) => {
      const dt = Math.min(0.1, (now - last) / 1000); last = now;
      setT((x) => Math.min(stopAt, x + dt * speed));
      raf = requestAnimationFrame(step);
    };
    raf = requestAnimationFrame(step);
    return () => cancelAnimationFrame(raf);
  }, [phase, stopAt, speed]);

  // decision reached
  useEffect(() => {
    if (phase !== "live" || !pending || t < pending.t) return;
    if (auto) { answer(suggest(pending)); return; }
    setCountdown(10);
  }, [phase, pending, t >= (pending?.t ?? Infinity), auto]); // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => {
    if (!countdown || !pending) return;
    const id = setTimeout(() => (countdown <= 1 ? answer(suggest(pending)) : setCountdown(countdown - 1)), 1000);
    return () => clearTimeout(id);
  }, [countdown]); // eslint-disable-line react-hooks/exhaustive-deps

  // round over
  useEffect(() => {
    if (phase !== "live" || !outcome || t < endT) return;
    const p = plan.current!;
    const st = stats.current;
    for (const e of events) if (e.type === "kill") {
      if (e.killer.team === "A") st.kills[e.killer.idx]!++; else st.killsB[e.killer.idx]!++;
      if (e.victim.team === "A") st.deaths[e.victim.idx]!++;
    }
    const won = outcome.winner === "A";
    const key = iAmCT ? p.ctSetup : p.tCall;
    const bucket = iAmCT ? st.setups : st.calls;
    bucket[key] = { w: (bucket[key]?.w ?? 0) + (won ? 1 : 0), n: (bucket[key]?.n ?? 0) + 1 };
    v2.applyOutcome(s, p, outcome);
    setBuy(v2.recommendBuy(s, "A"));
    setPhase(s.over ? "end" : "post");
  }, [phase, outcome, t >= endT]); // eslint-disable-line react-hooks/exhaustive-deps

  useEffect(() => {
    if (phase === "post" && auto) { const id = setTimeout(() => autoNext(), 1400); return () => clearTimeout(id); }
  }, [phase, auto]); // eslint-disable-line react-hooks/exhaustive-deps

  const autoNext = () => {
    const ai = v2.aiPlan(s, teams, adv.current, { A: "smart", B: "smart" });
    startRound({ call: ai.tCall, setup: ai.ctSetup, buy: v2.recommendBuy(s, "A") });
  };
  useEffect(() => { if (phase === "pre" && auto) autoNext(); }, [phase, auto]); // eslint-disable-line react-hooks/exhaustive-deps

  const finish = () => {
    const st = stats.current;
    onDone({ won: s.score.A > s.score.B, score: { ...s.score }, kills: st.kills, deaths: st.deaths, calls: st.calls, setups: st.setups, overtime: s.overtime });
  };

  // ---- derived view data
  const shown = events.filter((e) => e.t <= t);
  const plantEv = shown.find((e) => e.type === "plant");
  const clock = plantEv ? v2.BOMB_TIME - (t - plantEv.t) : v2.ROUND_TIME - t;
  const feed = shown.filter((e): e is Extract<Ev, { type: "kill" }> => e.type === "kill").slice(-5);
  const infos = shown.filter((e): e is Extract<Ev, { type: "info" }> => e.type === "info").slice(-2);
  const dead = new Set(shown.filter((e): e is Extract<Ev, { type: "kill" }> => e.type === "kill").map((e) => `${e.victim.team}${e.victim.idx}`));
  const name = (team: Side, i: number) => teams[team].players[i]!.pseudo;
  const labels = { A: me.players.map((p) => p.pseudo), B: opp.setup.players.map((p) => p.pseudo) };
  const sideTag = (team: Side) => <span className={`side ${C === team ? "ct" : "t"}`}>{C === team ? "CT" : "T"}</span>;
  const tend = v2.tendencies(s, "B");
  const roundNo = Math.min(s.round, s.history.length + 1);

  return (
    <main className="match">
      <section className="scorebar">
        <div className="sb-team">{sideTag("A")}<b>{me.name}</b><small>{v2.teamMoney(s, "A").toLocaleString("fr-FR")} $ · temps morts {s.timeouts.A}</small></div>
        <div className="sb-score"><b>{s.score.A}</b><span>{phase === "live" ? (plantEv ? `Bombe ${fmt(clock)}` : fmt(clock)) : `Round ${roundNo}`}{s.overtime ? ` · prolongation ${s.overtime}` : ""}</span><b>{s.score.B}</b></div>
        <div className="sb-team right"><b>{opp.name}</b>{sideTag("B")}<small>{v2.teamMoney(s, "B").toLocaleString("fr-FR")} $ · {opp.style}</small></div>
      </section>

      <div className="match-grid">
        <div className="radar-wrap">
          <MapView events={shown} t={t} ctSide={C} labels={labels} />
          <ul className="feed" aria-live="polite">{feed.map((k, i) => (
            <li key={i}><b style={{ color: k.killer.team === C ? CT_COLOR : T_COLOR }}>{name(k.killer.team, k.killer.idx)}</b> <i>{v2.WEAPON_LABEL[k.weapon]}{k.trade ? " · trade" : ""}</i> <b style={{ color: k.victim.team === C ? CT_COLOR : T_COLOR }}>{name(k.victim.team, k.victim.idx)}</b></li>))}</ul>
          {phase === "live" && infos.length > 0 && <div className="infos">{infos.map((e, i) => <span key={i}>{e.text}</span>)}</div>}
          {phase === "live" && pending && t >= pending.t && !auto && (
            <div className="decision" role="dialog" aria-label="Décision">
              <p>{pending.prompt}</p>
              <div className="decision-btns">{pending.options.map((o) => (
                <button key={o} className={o === suggest(pending) ? "primary" : ""} onClick={() => answer(o)}>{({ rotate: "Rotation", hold: "Tenir les positions", save: "Sauver", play: "Jouer le round", A: "Site A", B: "Site B" } as Record<string, string>)[o]}</button>))}</div>
              <small>Sans réponse, l'IGL choisit dans {countdown} s</small>
            </div>
          )}
        </div>

        <aside className="side-panel">
          {(["A", "B"] as Side[]).map((team) => (
            <table key={team} className="roster-live"><caption>{teams[team].name}</caption><tbody>
              {teams[team].players.map((p, i) => {
                const st = s.players[team][i]!;
                return <tr key={p.id} className={phase === "live" && dead.has(`${team}${i}`) ? "dead" : ""}>
                  <td><span className="dot" style={{ background: team === C ? CT_COLOR : T_COLOR }}>{i + 1}</span>{p.pseudo}</td>
                  <td>{v2.WEAPON_LABEL[st.weapon]}{st.armor ? " · gilet" : ""}{st.kit ? " · kit" : ""}</td>
                  <td>{team === "A" ? `${st.money} $` : ""}</td></tr>;
              })}</tbody></table>))}
          <div className="controls">
            {[2, 4, 8].map((x) => <button key={x} className={speed === x ? "on" : ""} onClick={() => setSpeed(x)}>×{x}</button>)}
            <button className={auto ? "on" : ""} onClick={() => setAuto(!auto)} title="L'IGL prend toutes les décisions à votre place">IGL auto</button>
          </div>
        </aside>
      </div>

      {phase === "pre" && !auto && (
        <section className="pre-round">
          <h2>Round {s.round} · vous êtes {iAmCT ? "CT" : "T"}{v2.isPistolRound(s) ? " · round pistolet" : ""}</h2>
          {iAmCT ? (
            <fieldset><legend>Setup défensif</legend><div className="choice-grid">
              {(Object.keys(v2.CT_SETUPS) as v2.CtSetup[]).map((k) => <button key={k} className={setup === k ? "on" : ""} onClick={() => setSetup(k)}><b>{v2.CT_SETUPS[k]}</b><small>{SETUP_HELP[k]}</small></button>)}
            </div></fieldset>
          ) : (
            <fieldset><legend>Call de l'IGL</legend><div className="choice-grid">
              {(Object.keys(v2.T_CALLS) as v2.TCall[]).map((k) => <button key={k} className={call === k ? "on" : ""} onClick={() => setCall(k)}><b>{v2.T_CALLS[k]} <span className="fam" title="Familiarité : chaque répétition améliore les grenades, mais l'adversaire vous lit">{"●".repeat(s.familiarity.A[k] ?? 0)}{"○".repeat(3 - (s.familiarity.A[k] ?? 0))}</span></b><small>{CALL_HELP[k]}</small></button>)}
            </div></fieldset>
          )}
          {!v2.isPistolRound(s) && (
            <fieldset><legend>Achats · {v2.teamMoney(s, "A").toLocaleString("fr-FR")} $ dans l'équipe, recommandé : {v2.BUYS[v2.recommendBuy(s, "A")]}</legend><div className="choice-grid three">
              {(Object.keys(v2.BUYS) as v2.BuyCall[]).map((k) => <button key={k} className={buy === k ? "on" : ""} onClick={() => setBuy(k)}><b>{v2.BUYS[k]}</b><small>{BUY_HELP[k]}</small></button>)}
            </div></fieldset>
          )}
          <div className="intel">
            {intel ? (
              <p><b>Rapport d'analyste.</b> {tend.tRounds ? `En T, ${opp.name} a attaqué A ${Math.round(tend.aShare * 100)} % du temps (${tend.tRounds} rounds)${tend.lastCalls.length ? `, derniers calls : ${tend.lastCalls.map((c) => v2.T_CALLS[c]).join(", ")}` : ""}.` : `Pas encore de round T adverse ; on les dit : ${opp.style}.`} {tend.ctRounds ? `En CT, stack A ${Math.round(tend.stackA * 100)} %, stack B ${Math.round(tend.stackB * 100)} %.` : ""}</p>
            ) : <p>Sans analyste dans le staff, les tendances adverses ne sont visibles qu'après un temps mort.</p>}
            <p>Vos rounds précédents : {s.history.slice(-4).map((h) => `${h.winner === "A" ? "✓" : "✗"} ${h.ctSide === "A" ? v2.CT_SETUPS[h.ctSetup] : v2.T_CALLS[h.tCall]}`).join(" · ") || "aucun"}{s.tilt.A > 0 ? ` · moral en baisse (${s.tilt.A})` : ""}</p>
          </div>
          <div className="pre-actions">
            <button disabled={s.timeouts.A === 0} onClick={() => { v2.callTimeout(s, "A"); setIntel(true); rerender(); }}>Temps mort ({s.timeouts.A}) : moral remis à zéro, bonus 2 rounds, rapport d'analyste</button>
            <button className="primary" onClick={() => startRound()}>Lancer le round</button>
          </div>
        </section>
      )}

      {phase === "post" && outcome && plan.current && (
        <section className={`post-round ${outcome.winner === "A" ? "win" : "loss"}`}>
          <h2>{outcome.winner === "A" ? "Round gagné" : "Round perdu"} · {REASON[outcome.reason]}</h2>
          <p>{iAmCT ? `Ils ont joué : ${v2.T_CALLS[plan.current.tCall]}. Votre setup : ${v2.CT_SETUPS[plan.current.ctSetup]}.` : `Votre call : ${v2.T_CALLS[plan.current.tCall]}. Leur setup : ${v2.CT_SETUPS[plan.current.ctSetup]}.`} Achats adverses : {v2.BUYS[plan.current.buy.B]}.</p>
          <p>Argent de l'équipe : {v2.teamMoney(s, "A").toLocaleString("fr-FR")} $ ({v2.teamMoney(s, "A") - prevMoney >= 0 ? "+" : ""}{(v2.teamMoney(s, "A") - prevMoney).toLocaleString("fr-FR")} $ sur le round){s.round === 13 && s.overtime === 0 ? " · mi-temps, on change de camp" : ""}</p>
          <button className="primary" onClick={() => setPhase("pre")}>Round suivant</button>
        </section>
      )}
      {phase === "end" && (
        <section className="post-round">
          <h2>Fin du match · {s.score.A} – {s.score.B}</h2>
          <button className="primary" onClick={finish}>Voir le bilan</button>
        </section>
      )}
    </main>
  );
}
