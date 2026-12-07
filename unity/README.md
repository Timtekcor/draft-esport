# ClutchDeck sous Unity

Stack décidée le 7 décembre 2026 : **Unity 6 (6000.6.7f1)** pour le jeu, **Tripo** pour générer la 3D, **Blender** pour la retoucher.

## Ce qui est porté

| Partie | État | Où |
|---|---|---|
| Données (40 joueurs, staff, chimie) | Porté, généré depuis `packages/data` | `ClutchDeck/Assets/ClutchDeck/Sim/GameData.cs` |
| Chimie et notes d'équipe | Porté | `Sim/Core.cs`, `Sim/Match.cs` (`MakeSetup`) |
| Carte Citadelle et itinéraires | Porté | `Sim/MapData.cs` |
| Moteur de round v2 (achats, grenades, contacts, pose, retake, décisions) | Porté | `Sim/Round.cs` |
| Match (MR12, prolongations, économie CS2, temps morts, IA) | Porté | `Sim/Match.cs` |
| Écrans (club, packs, plan tactique, match) | À faire | sprint suivant |
| Vue 3D de Citadelle, personnages | À faire | pipeline Tripo puis Blender |

`ClutchDeck.Sim` est une assembly C# pure (`noEngineReferences`) : elle tourne dans Unity et hors Unity.

## Vérifier sans Unity

```bash
pnpm exec tsx tools/parity-dump.ts 60 unity/sim-tests/parity.json
dotnet run -c Release --project unity/sim-tests -- parity unity/sim-tests/parity.json   # 120/120 matchs identiques au moteur TypeScript
dotnet run -c Release --project unity/sim-tests -- criteria 1000                        # critères d'équilibrage sur le moteur C#
```

La version TypeScript (`packages/sim/src/v2`) reste la référence : on équilibre en TypeScript, puis la parité garantit que Unity joue exactement les mêmes matchs.

## Utiliser le moteur depuis Unity

```csharp
var me = Match.MakeSetup("Mon club", players, staff, ctPos);
var state = Match.NewMatch(seed);
var plan = new RoundPlan { TCall = TCall.execA, CtSetup = CtSetup.standard, Buy = new[] { BuyCall.full, BuyCall.full } };
Match.ApplyBuy(state, Side.A, plan.Buy[0]); Match.ApplyBuy(state, Side.B, plan.Buy[1]);
var round = new RoundRunner(state, new[] { me, opp }, plan, rng, new[] { true, false }, Match.AiDecision);
var it = round.Run();
while (it.MoveNext()) {
    if (it.Current is Decision d) { /* montrer le choix, puis */ round.Answer = "rotate"; }
    else { var e = (RoundEvent)it.Current; /* animer l'événement à e.T */ }
}
Match.ApplyOutcome(state, plan, round.Outcome);
```
