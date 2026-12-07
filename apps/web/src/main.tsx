import { StrictMode, useEffect, useMemo, useState } from "react";
import { createRoot } from "react-dom/client";
import { ROLES, playerById, staffById, staff as ALL_STAFF, players as ALL_PLAYERS, type PlayerCard, type Role } from "@draft/data";
import { evaluateRoster } from "@draft/club";
import type { MatchResult, SimTeam } from "@draft/sim";
import { Card, StaffChip } from "./Card";
import { Radar } from "./Radar";
import * as G from "./game";
import "./styles.css";

type View = { k: "club" } | { k: "pick"; slot: number } | { k: "staff"; type: "Coach" | "Analyste" | "Mental" } | { k: "pack"; cards: G.PackCard[]; sold: number; idx: number }
  | { k: "pre" } | { k: "match"; me: SimTeam; opp: SimTeam; result: MatchResult } | { k: "result"; me: SimTeam; opp: SimTeam; result: MatchResult; gold: boolean } | { k: "charte" };

function App() {
  const [club, setClub] = useState<G.Club | null>(() => G.load());
  const [view, setView] = useState<View>(() => (location.hash === "#charte" ? { k: "charte" } : { k: "club" }));
  useEffect(() => { if (club) G.save(club); }, [club]);
  useEffect(() => { const f = () => setView(location.hash === "#charte" ? { k: "charte" } : { k: "club" }); addEventListener("hashchange", f); return () => removeEventListener("hashchange", f); }, []);

  if (view.k === "charte") return <Charte />;
  if (!club) return <Onboarding onCreate={(name) => setClub(G.newClub(name))} />;
  const ev = G.evaluate(club);

  const openPack = (kind: G.PackKind) => {
    if (club.credits < G.PACKS[kind].price) return;
    const { club: c, result, sold } = G.addCards({ ...club, credits: club.credits - G.PACKS[kind].price }, G.rollPack(kind));
    setClub(c); setView({ k: "pack", cards: result, sold, idx: 0 });
  };

  return (
    <div className="app">
      <header className="top">
        <button className="brand" onClick={() => setView({ k: "club" })}>Draft <span>eSport</span></button>
        <div className="wallet" title="Crédits gagnés en jouant">{club.credits.toLocaleString("fr-FR")} <small>crédits</small></div>
      </header>
      {view.k === "club" && ev && (
        <main className="club">
          <section className="club-head">
            <div><h1>{club.name}</h1><p>{club.wins} victoires · {club.losses} défaites</p></div>
            <div className="metrics">
              <div><small>Note</small><b>{ev.avgSlotOvr.toFixed(1)}</b></div>
              <div><small>Chimie</small><b>{ev.teamChem}<i>/15</i></b><meter min={0} max={15} value={ev.teamChem} /></div>
              <div><small>Note effective</small><b>{ev.effectiveRating.toFixed(1)}</b></div>
            </div>
          </section>
          <section className="pitch" aria-label="Titulaires">
            {ev.slots.map((s, i) => (
              <div className="slot" key={i}>
                <span className="slot-role">{ROLES[i]}</span>
                <Card card={s.player} onClick={() => setView({ k: "pick", slot: i })} note={`${"●".repeat(s.chem)}${"○".repeat(3 - s.chem)}${s.rolePenalty ? ` · ${s.rolePenalty}` : ""}`} />
              </div>
            ))}
          </section>
          <section className="staff-row" aria-label="Staff">
            {(["Coach", "Analyste", "Mental"] as const).map((t) => <StaffChip key={t} s={club.staff[t] ? staffById.get(club.staff[t]!) : undefined} empty={t === "Mental" ? "Préparateur mental" : t} onClick={() => setView({ k: "staff", type: t })} />)}
          </section>
          <section className="actions">
            <button className="primary" onClick={() => setView({ k: "pre" })}>Jouer · Squad Battles</button>
            <button onClick={() => openPack("bronze")} disabled={club.credits < 750}>Pack Bronze · 750</button>
            <button onClick={() => openPack("or")} disabled={club.credits < 7500}>Pack Or · 7 500</button>
          </section>
          <footer className="foot"><a href="#charte">Charte graphique</a> · <button className="link" onClick={() => { G.reset(); setClub(null); }}>Recommencer</button> · Prototype de pré-production : joueurs, équipes et cartes fictifs.</footer>
        </main>
      )}
      {view.k === "pick" && <Picker club={club} slot={view.slot} onPick={(id) => { const roster = [...club.roster]; const other = roster.indexOf(id); if (other >= 0) roster[other] = roster[view.slot]!; roster[view.slot] = id; setClub({ ...club, roster }); setView({ k: "club" }); }} onBack={() => setView({ k: "club" })} />}
      {view.k === "staff" && (
        <main className="picker"><h2>{view.type}</h2><div className="staff-row wrap">
          {ALL_STAFF.filter((s) => s.type === view.type && club.owned[s.id]).map((s) => <StaffChip key={s.id} s={s} onClick={() => { setClub({ ...club, staff: { ...club.staff, [view.type]: s.id } }); setView({ k: "club" }); }} />)}
          {!ALL_STAFF.some((s) => s.type === view.type && club.owned[s.id]) && <p className="empty-note">Aucune carte {view.type.toLowerCase()} pour l'instant. Les packs Staff arrivent en production.</p>}
        </div><button onClick={() => setView({ k: "club" })}>Retour</button></main>
      )}
      {view.k === "pack" && <PackReveal v={view} onNext={() => view.idx < view.cards.length - 1 ? setView({ ...view, idx: view.idx + 1 }) : setView({ k: "club" })} />}
      {view.k === "pre" && <PreMatch club={club} onPlay={(opp) => { const seed = crypto.getRandomValues(new Uint32Array(1))[0]!; const { me, result } = G.playMatch(club, opp, seed); setView({ k: "match", me, opp, result }); }} onBack={() => setView({ k: "club" })} />}
      {view.k === "match" && <Radar me={view.me} opp={view.opp} result={view.result} onDone={() => {
        const won = view.result.winner === "A";
        let c: G.Club = { ...club, credits: club.credits + (won ? G.REWARD.win : G.REWARD.loss), matches: club.matches + 1, wins: club.wins + (won ? 1 : 0), losses: club.losses + (won ? 0 : 1) };
        let gold = false;
        if (won && !c.firstGoldClaimed) { gold = true; c = { ...c, firstGoldClaimed: true }; }
        setClub(c); setView({ k: "result", me: view.me, opp: view.opp, result: view.result, gold });
      }} />}
      {view.k === "result" && <Result v={view} onGold={() => { const { club: c, result, sold } = G.addCards(club, G.rollPack("or", G.weakestRole(club))); setClub(c); setView({ k: "pack", cards: result, sold, idx: 0 }); }} onBack={() => setView({ k: "club" })} />}
    </div>
  );
}

function Onboarding({ onCreate }: { onCreate: (n: string) => void }) {
  const [name, setName] = useState("");
  return (
    <main className="onboard">
      <h1>Montez votre club.</h1>
      <p>Draft eSport est un jeu de collection et de management d'esport tactique. Composez 5 joueurs, trouvez la chimie, puis regardez le match se jouer round par round.</p>
      <form onSubmit={(e) => { e.preventDefault(); onCreate(name.trim() || "Mon club"); }}>
        <label htmlFor="cn">Nom du club</label>
        <input id="cn" value={name} maxLength={20} onChange={(e) => setName(e.target.value)} placeholder="Mon club" />
        <button className="primary">Ouvrir le pack de départ</button>
      </form>
      <div className="fan">{[ALL_PLAYERS[35]!, ALL_PLAYERS[7]!, ALL_PLAYERS[20]!].map((c) => <Card key={c.id} card={c} />)}</div>
    </main>
  );
}

function Picker({ club, slot, onPick, onBack }: { club: G.Club; slot: number; onPick: (id: string) => void; onBack: () => void }) {
  const role = ROLES[slot]!;
  const cur = G.rosterCards(club) as PlayerCard[];
  const options = useMemo(() => Object.keys(club.owned).filter((id) => id.startsWith("J")).map((id) => playerById.get(id)!).map((p) => {
    const trial = [...cur]; const j = trial.findIndex((c) => c.id === p.id); if (j >= 0) trial[j] = cur[slot]!; trial[slot] = p;
    const ev = evaluateRoster(trial, ROLES, G.staffCards(club));
    return { p, ev, fit: p.role === role ? 0 : p.role2 === role ? 1 : 2 };
  }).sort((a, b) => a.fit - b.fit || b.ev.effectiveRating - a.ev.effectiveRating), [club, slot]); // eslint-disable-line react-hooks/exhaustive-deps
  return (
    <main className="picker">
      <h2>Poste {role}</h2><p>Classé par adaptation au poste puis par note effective d'équipe obtenue.</p>
      <div className="grid">{options.map(({ p, ev, fit }) => <Card key={p.id} card={p} size="s" dim={fit === 2} onClick={() => onPick(p.id)} note={`Équipe ${ev.effectiveRating.toFixed(1)} · chimie ${ev.teamChem}`} />)}</div>
      <button onClick={onBack}>Retour</button>
    </main>
  );
}

function PackReveal({ v, onNext }: { v: Extract<View, { k: "pack" }>; onNext: () => void }) {
  const { card, duplicate } = v.cards[v.idx]!;
  const [stage, setStage] = useState(0);
  useEffect(() => { setStage(0); const t1 = setTimeout(() => setStage(1), card.rarity === "Or" ? 900 : 300); const t2 = setTimeout(() => setStage(2), card.rarity === "Or" ? 1800 : 600); return () => { clearTimeout(t1); clearTimeout(t2); }; }, [v.idx]); // eslint-disable-line react-hooks/exhaustive-deps
  return (
    <main className={`pack r-${card.rarity}`} onClick={() => stage === 2 && onNext()}>
      <p className="pack-count">Carte {v.idx + 1} sur {v.cards.length}</p>
      {stage === 0 && <div className="flare" aria-label={`Rareté ${card.rarity}`} />}
      {stage === 1 && <div className="hints"><span>{card.nation}</span><span>{card.role}</span><span>{card.team}</span></div>}
      {stage === 2 && <><Card card={card} size="l" />{duplicate && <p className="dup">Doublon revendu : +{G.QUICK_SELL[card.rarity]} crédits</p>}</>}
      <button className="primary" disabled={stage < 2} onClick={(e) => { e.stopPropagation(); onNext(); }}>{v.idx < v.cards.length - 1 ? "Carte suivante" : "Retour au club"}</button>
    </main>
  );
}

function PreMatch({ club, onPlay, onBack }: { club: G.Club; onPlay: (opp: SimTeam) => void; onBack: () => void }) {
  const ev = G.evaluate(club)!;
  const seed = useMemo(() => club.matches * 7919 + 13, [club.matches]);
  const opps = G.DIFFICULTIES.map((d) => ({ d, o: G.aiOpponent(Math.round(ev.avgSlotOvr) + d.delta, seed + d.delta) }));
  return (
    <main className="picker">
      <h2>Squad Battles · Citadelle</h2>
      <p>Votre note effective : <b>{ev.effectiveRating.toFixed(1)}</b>. Choisissez un adversaire IA ; victoire {G.REWARD.win} crédits, défaite {G.REWARD.loss}.</p>
      <div className="opps">{opps.map(({ d, o }) => (
        <button key={d.id} className="opp" onClick={() => onPlay(o.team)}>
          <small>{d.label}</small><b>{o.name}</b><span>Note {o.ovr.toFixed(1)} · chimie {o.team.teamChem}</span>
        </button>))}</div>
      <p className="empty-note">Veto, stratégies et temps morts : décrits dans le GDD, ajoutés au moteur en production.</p>
      <button onClick={onBack}>Retour</button>
    </main>
  );
}

function Result({ v, onGold, onBack }: { v: Extract<View, { k: "result" }>; onGold: () => void; onBack: () => void }) {
  const won = v.result.winner === "A";
  const m = G.mvp(v.me, v.result, "A");
  return (
    <main className="result">
      <p className={`verdict ${won ? "win" : "loss"}`}>{won ? "Victoire" : "Défaite"}</p>
      <h1>{v.result.scoreA} – {v.result.scoreB}</h1>
      <p>{v.me.name} contre {v.opp.name}{v.result.overtimes ? ` · ${v.result.overtimes} prolongation(s)` : ""}</p>
      <p className="explain">{G.explain(v.me, v.opp, won)}</p>
      <table><thead><tr><th>Joueur</th><th>Poste</th><th>Kills</th><th>Morts</th></tr></thead>
        <tbody>{v.me.players.map((p, i) => <tr key={p.id} className={p.id === m.player.id ? "mvp" : ""}><td>{p.pseudo}{p.id === m.player.id ? " · MVP" : ""}</td><td>{ROLES[i] as Role}</td><td>{m.kills[i]}</td><td>{m.deaths[i]}</td></tr>)}</tbody></table>
      <p>+{won ? G.REWARD.win : G.REWARD.loss} crédits</p>
      {v.gold ? <button className="primary" onClick={onGold}>Première victoire : ouvrir votre pack Or offert</button> : <button className="primary" onClick={onBack}>Retour au club</button>}
    </main>
  );
}

function Charte() {
  const ex = ["Bronze", "Argent", "Or"].map((r) => ALL_PLAYERS.filter((p) => p.rarity === r).sort((a, b) => b.ovr - a.ovr)[0]!);
  return (
    <main className="charte">
      <h1>Charte graphique v0.1</h1>
      <p>Idée : la retransmission d'un tournoi. Fond béton clair ou nuit d'arène, deux couleurs de camp tirées du jeu tactique (bleu CT, ocre T), cartes comme des objets précieux dont la matière dit la rareté.</p>
      <h2>Couleurs</h2>
      <div className="swatches">{[["Béton", "var(--bg)"], ["Encre", "var(--ink)"], ["Bleu CT", "#2f7de1"], ["Ocre T", "#e0a030"], ["Bronze", "#a8673a"], ["Argent", "#aeb8c2"], ["Or", "#d9a520"]].map(([n, c]) => <div key={n}><i style={{ background: c }} /><span>{n}</span></div>)}</div>
      <h2>Typographie</h2>
      <p className="type-a">Rajdhani 700 — titres, notes, scores</p><p className="type-b">Inter 400 à 600 — texte, statistiques, interface</p>
      <h2>Cartes par rareté</h2>
      <div className="fan">{ex.map((c) => <Card key={c.id} card={c} size="l" />)}</div>
      <h2>Principes</h2>
      <ul><li>La note et le rôle se lisent en premier, le pseudo ensuite.</li><li>La couleur de camp n'apparaît que pendant un match.</li><li>Une seule animation forte : la révélation de carte en pack.</li><li>Joueurs, équipes et cartes de jeu sont fictifs ; aucun élément de Valve.</li></ul>
      <a href="#" className="primary-link">Retour au jeu</a>
    </main>
  );
}

createRoot(document.getElementById("root")!).render(<StrictMode><App /></StrictMode>);
