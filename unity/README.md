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

## Slice 0.3 : match 3D commenté (`Assets/ClutchDeck/Game`)

Le jeu se construit au lancement (`Game.Boot`), la scène `Scenes/Match.unity` est vide.

- `Game.cs` : déroulé du match (menu, achats et stratégie, round en direct, fin de round), moteur v3 tiré en avance de 4 s, décisions de l'IGL qui mettent le jeu en pause.
- `MatchFlow.cs` : équipes (joueurs fictifs de `GameData`), score MR12 ou MR6, économie CS2 simplifiée, IA des appels.
- `Actor.cs` : personnage (Corsaires en attaque, Sentinelles en défense), arme sur l'os `weapon_r`, animations par Playables.
- `WorldMap.cs` : carte Citadelle issue de Blender (`Resources/ClutchDeck/Map/citadelle.fbx`), calée sur la grille du moteur par les repères `SPOT_*`. Sans FBX, carte procédurale.
- `Fx.cs` : tirs, grenades, fumées, molotovs, flash, bombe.
- `BroadcastCam.cs` : caméra réalisateur (contact T/CT le plus proche, événements, bombe), vue carte, suivi de joueur.
- `Hud.cs` : HUD de diffusion IMGUI (score, radar, kill feed, équipes, sous-titres Max et Léa, appels, panneaux).
- `PostFx.cs` et `Shaders/CharacterAO.shader` : rendu URP (tonemapping ACES, bloom, vignette, AO des personnages).
- `Editor/ClutchDeckBuild.cs` : `Setup` (URP, matériaux modèles, scène) et `Build` (exe Windows) en batchmode.
- `Editor/ClutchDeckImport.cs` : réglages d'import des FBX (personnages en Generic avec boucles, armes et carte sans animation).

Assets à copier depuis `clutchdeck-assets` (ignorés par git) : `Resources/ClutchDeck/Characters/{corsaires,sentinelles}.fbx` + textures, `Resources/ClutchDeck/Weapons/*.fbx` + `TEX_Palette_Weapons.png`.

Test automatique : `ClutchDeck.exe -autoplay` joue un match court en spectateur à x4, enregistre des captures dans `autoplay/` à côté de l'exe et écrit `AUTOPLAY DONE` dans `Player.log`.

- Captures par événement : menu, panneau d'achat (rounds 1 et 2), gros plan d'un joueur, premiers combats, fumées, molotovs, bombe posée, fins de round, fin de match. Le jeu repasse à x1 le temps que la caméra se cale.
- En autoplay, chaque équipe a au moins 5 000 $ hors rounds pistolet (fusils, AWP et grenades visibles dans les captures).
- Garde-fou : l'état est écrit dans `Player.log` toutes les 5 s ; au-delà de 7 min, `AUTOPLAY TIMEOUT` et sortie en erreur.
- Le jeu tourne aussi sans le focus (`runInBackground`), sinon Windows le met en pause pendant le test.

Banc de rendu (sans lancer le jeu) : `Unity.exe -batchmode -quit -projectPath <ClutchDeck> -executeMethod ClutchDeck.Game.Editor.ClutchDeckDiag.Render -out lookdev.png -view front|close|side|top` rend les deux équipes dans 6 poses avec leurs armes (`-litonly` : sans le shader AO).

Pièges connus (corrigés) : le FBX personnage regarde -Z dans Unity (modèle tourné de 180° dans `Actor`) ; le maillage n'est pas lisible dans le build (ne pas tester `colors32`) ; un renderer URP créé par script n'a pas de `PostProcessData` (assigné dans `SetupPipeline`).
