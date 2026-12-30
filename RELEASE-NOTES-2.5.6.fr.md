# Artwork Portal 2.5.6 - Notes de version

## Corrections et améliorations

- TVTV.ca propose désormais le même pied de page à trois boutons que Gracenote dans le panneau EPG intégré et la fenêtre du portail : **Enregistrer et télécharger**, **Actualiser le guide** et **Télécharger XMLTV**.
- L'endpoint d'actualisation manuelle accepte TVTV.ca (`POST /api/epg/refresh?source=tvtv`) avec les mêmes contrôles d'activation et de configuration que Gracenote.
- Ajout de `scripts/update-stack.sh` pour les mises à jour Docker Compose en un clic : `update-portal`, `update-nextpvr`, `update-all`, `check` et `install` guidé.
- Le script détecte la pile active via les labels Docker Compose, sauvegarde le fichier Compose et la configuration, conserve `/config`, volumes, réglages et secrets, et vérifie le module chargé après redémarrage.
- Mise à jour des versions du module et de l'installateur vers 2.5.6 et des versions de cache des ressources.

## Validation

- Compilation Release .NET 10 réussie.
- 92 tests automatisés .NET réussis.
- Tests de syntaxe des scripts EPG, de validation XMLTV et Retry-After réussis.
- Testé dans un environnement Docker isolé.

## Distribution

La release fournit trois assets téléchargeables :

- `ArtworkPortal-2.5.6.zip` : le module .NET, son manifeste de dépendances, la documentation et `scripts/update-stack.sh` ;
- `NextPVR.ArtworkPortal.dll` : l'assembly du module seul ;
- `NextPVR.ArtworkPortal.deps.json` : le manifeste des dépendances du module.

Les scripts Gracenote sont distribués avec l'image Docker dans
`/opt/gracenote/`.

## Précautions

- Sauvegarder la configuration avant toute mise à niveau.
- Préserver les caches et guides EPG existants.
- Tester la nouvelle image dans un environnement isolé.
- Ne pas remplacer la production sans validation.
- Les tests locaux ne remplacent pas une acquisition réelle complète.
