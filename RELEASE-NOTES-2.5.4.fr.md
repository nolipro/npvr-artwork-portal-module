# Artwork Portal 2.5.4 - Notes de version

## Corrections et améliorations

- Le panneau EPG intégré à NextPVR affiche désormais la même barre de progression indéterminée que la fenêtre EPG du portail pendant un téléchargement du guide Gracenote.
- Le message d'état continue d'afficher la phase d'acquisition Gracenote en cours.
- TVTV.ca conserve sa barre de progression chiffrée et ses compteurs d'étapes.
- Les versions de cache de la feuille de style et du script du panneau EPG intégré ont été actualisées.
- Mise à jour des versions du module et de l'installateur vers 2.5.4.

## Validation

- Compilation Release .NET 10 réussie.
- 90 tests automatisés réussis.
- Gestion de la progression indéterminée du panneau intégré et de la fenêtre du portail couverte par les tests.
- Environnement de production laissé intact pendant la préparation.

## Distribution

La release fournit trois assets téléchargeables :

- `ArtworkPortal-2.5.4.zip` : le module .NET et sa documentation ;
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
