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

## Slice 0.4 : boucle Ultimate Team (`Game/Meta`, `Game/UI`)

- `Meta/MyClub.cs` : club du joueur (cartes, cinq de départ, staff, crédits, saison contre les 7 autres clubs), sauvegarde JSON dans `persistentDataPath/club.json`.
- `Meta/Packs.cs` : packs Départ, Bronze (750), Argent (2 500), Or (7 500), doublons revendus.
- `UI/Ui.cs` : kit uGUI en code (canvas 1920x1080, panneaux arrondis, boutons, tweens). `UI/CardView.cs` : cartes FUT. `UI/Portraits.cs` : portraits rendus depuis les modèles 3D.
- `UI/Meta.cs` : écrans accueil, hub, boutique, ouverture de packs avec walkout, équipe (chimie), collection, classement.
- Match : mode temps forts (accéléré au calme, ralenti sur les kills, touche H), passer le round, temps mort (1 par mi-temps).
- Carte : ville autour de la zone jouable, fenêtres, lampes, auvents (`art/citadelle/build_citadelle.py`), textures procédurales (`ProcTex.cs`), bâtiments masqués quand ils cachent l'action (`WorldMap.UpdateOcclusion`).
- Banc de compilation du conteneur : UnityEngine + UnityEngine.UI 2020.3 de NuGet, avec des façades de modules générées.

`-autoplay` : crée un club de test (sans toucher la sauvegarde), ouvre le pack de départ puis un pack Or avec walkout, passe par l'équipe et le hub, joue un match court et finit sur l'écran de récompense.

Test souris : `ClutchDeck.exe -uitest` crée un club jetable (jamais sauvegardé), clique sur la tuile PACKS du hub avec une souris virtuelle de l'Input System et écrit `UITEST OK` dans `Player.log` (`uitest.png` à côté de l'exe).

Effets : fumées, flammes, anneaux d'équipe, flash et explosion passent par `Shaders/SoftFx.shader` (sprites procéduraux transparents, mélange fixe : aucune variante perdue au build).
