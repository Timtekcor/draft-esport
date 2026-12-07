# Personnages réalistes (slice 0.4 perso)

Corps humains **MakeHuman** (assets système CC0) construits par l'extension Blender **MPFB2**, posés sur le squelette du jeu (Quaternius, animations Universal Animation Library CC0). Tenues d'équipe et équipement originaux, faits par script. Aucune référence Valve, aucun logo, aucun écusson réel.

## Chaîne (tout en ligne de commande, Blender 5.3)
1. `install_mpfb.py` : installe l'extension MPFB2 2.0.18 (zip officiel extensions.blender.org, SHA-256 vérifié) et l'active.
   Les assets MakeHuman utilisés vont dans le dossier de données utilisateur de MPFB (`…/extensions/.user/user_default/mpfb/data`).
2. `build_character_real.py -- corsaires|sentinelles` : corps MakeHuman (proxy jeu `male_muscle_13290`, yeux low-poly, combinaison `male_worksuit01`, chaussures `shoes01`, peau MakeHuman), mis en pose de repos du jeu, articulations du squelette recalées sur le corps, couleurs d'équipe, équipement, fusion `CHR_<Camp>`, AO cuite. Garde la version précédente en `<camp>_stylise.blend/.fbx`.
3. `build_anims.py -- <camp>` (déjà existant) : recalcule les 8 animations d'arme et l'os `weapon_r` pour les nouvelles proportions, exporte le FBX.
4. `render_qa_real.py -- <camp>` : rendus de contrôle (face, 3/4, profil, dos, gros plan, course, accroupi, fusil, mort).
5. `export_char_textures.py -- <camp> <dossier Unity Characters>` : écrit les textures à côté du FBX pour l'import Unity.

Les FBX et textures de personnages ne sont pas versionnés (dossier `Resources/ClutchDeck/Characters`).

## Licences
- Assets MakeHuman : CC0 1.0, en-tête « explicitly released as CC0 in september 2020 » vérifié dans chaque fichier gardé
  (proxy male_muscle_13290, skins young_caucasian_male, young_african_male, middleage_asian_male, middleage_caucasian_male, yeux,
  sourcils 001/002, cils 01, cheveux short02/short04, vêtements male_worksuit01 et shoes01). Source : files.makehumancommunity.org,
  `makehuman_system_assets_cc0.zip` (267,7 Mo, téléchargé le 2026-12-07 puis supprimé après extraction de 44 Mo).
- MPFB2 : extension GPL-3.0 (outil seulement, rien de son code n'est livré dans le jeu ; les personnages produits restent CC0).
- Squelette et animations : Quaternius, CC0 1.0.

## Budget
~31 k triangles par personnage, 5 matériaux (peau, yeux, tenue, chaussures, équipement), 4 influences max par sommet.
