# Artwork Portal 2.5.2 - Notes de version

## Corrections et améliorations

- Amélioration du filtrage Gracenote selon les chaînes configurées.
- Ajout d'un catalogue Gracenote de 64 chaînes avec tri numérique naturel.
- Amélioration de la sélection manuelle et de sa persistance.
- Conservation des réglages indépendants de Gracenote et TVTV.ca.
- Renforcement de la validation XMLTV avant publication.
- Amélioration de l'acquisition et du traitement Gracenote.
- Traduction des erreurs de sélection vide en français et en anglais.
- Mise à jour des versions du module et de l'installateur vers 2.5.2.

## Validation

- Compilation Release .NET 10 réussie.
- 87 tests automatisés réussis.
- Messages français et anglais validés dans Docker isolé.
- Sélections Gracenote conservées après refus d'une sélection vide.

## Distribution

Le ZIP de la release contient le module .NET et sa documentation.
Les scripts Gracenote sont distribués avec l'image Docker dans
`/opt/gracenote/`.

Une mise à jour de la DLL seule ne remplace pas les scripts Gracenote
déjà présents dans une image Docker.

## Précautions

- Sauvegarder la configuration avant toute mise à niveau.
- Préserver les caches et guides EPG existants.
- Tester la nouvelle image dans un environnement isolé.
- Ne pas remplacer la production sans validation.
- Les tests locaux ne remplacent pas une acquisition Gracenote réelle complète.
