# ClutchDeck : assets CC0

Toutes les ressources de ce dossier viennent de **Poly Haven** (https://polyhaven.com), sous licence **CC0 1.0** (domaine public : usage commercial libre, attribution non obligatoire mais faite ici).
Téléchargées le 2026-12-07, résolution 2K, avec l'accord de Tim (plafond 400 Mo). Total : 68,4 Mo. Détail octet par octet : `sizes.csv`.

## Textures PBR (couleur, normale OpenGL, rugosité, occlusion), JPG 2K

| Asset Poly Haven | Usage dans ClutchDeck | Taille | Auteurs |
|---|---|---|---|
| beige_wall_001 | enduit des murs (`plaster`) | 2,1 Mo | Dimitrios Savva, Rico Cilliers |
| clay_plaster | enduit des bâtiments (`building`) | 7,1 Mo | Amal Kumar |
| cobblestone_large_01 | pavés des rues et sols | 9,7 Mo | Rob Tuytel |
| brick_pavement_02 | sols des sites A et B | 12,5 Mo | Charlotte Baglioni |
| castle_brick_07 | pierre des tunnels | 9,5 Mo | Rob Tuytel |
| concrete_floor_02 | béton, bordures, sol | 7,0 Mo | Rob Tuytel |
| brown_planks_07 | bois, caisses, cadres | 5,2 Mo | Rob Tuytel |
| clay_roof_tiles_02 | tuiles des toits | 9,9 Mo | Amal Kumar |

## Ciel HDRI

| Asset Poly Haven | Usage | Taille | Auteurs |
|---|---|---|---|
| kloofendal_48d_partly_cloudy_puresky (2K .hdr) | ciel, lumière ambiante, reflets ; soleil à 47,9° d'élévation | 5,2 Mo | Greg Zaal, Jarod Guest |

Le jeu copie la couleur, la normale et un masque calculé (occlusion + lissé = 1 - rugosité) dans `Assets/ClutchDeck/Resources/ClutchDeck/Surfaces/`, et le ciel dans `Resources/ClutchDeck/Sky/`.
Sans ce dossier, le jeu retombe sur les textures procédurales (`ProcTex`).
