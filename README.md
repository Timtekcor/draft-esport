# ClutchDeck (anciennement Draft eSport)

Jeu de collection et de management esport tactique : packs de cartes joueurs et staff, chimie, matchs simulés round par round.

## Structure

| Dossier | Rôle |
| --- | --- |
| `packages/data` | Contenu du jeu (cartes, règles, paramètres) validé par schémas Zod |
| `packages/club` | Règles du club : chimie, note d'équipe, staff |
| `packages/sim` | Moteur de match déterministe (graine), journal des rounds, critères de design |
| `apps/web` | Client (vertical slice) |
| `tools/` | Scripts : `validate-sim.ts` rejoue les critères du jalon Concept |

## Commandes

```bash
pnpm install
pnpm typecheck      # TypeScript strict
pnpm test           # tests unitaires + critères rapides
pnpm validate:sim   # 8 critères × 10 000 matchs, échoue si un critère sort de sa cible
pnpm dev            # client web
```
