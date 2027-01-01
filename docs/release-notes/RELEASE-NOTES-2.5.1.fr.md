# Artwork Portal 2.5.1 - Notes de version

## Corrections et améliorations

- Fiabilisation des chemins d'exécution Gracenote.
- Délai configurable entre les requêtes Gracenote.
- Gestion des réponses HTTP 429 et de l'en-tête Retry-After.
- Amélioration de la progression de l'acquisition EPG.
- Vérification des archives GZIP par CRC32 et ISIZE.
- Reconstruction du cache par seriesId avec sélection déterministe.
- Conservation des fichiers invalides pendant la reconstruction de l'index.
- Renforcement des contrôles XMLTV avant publication.
- Mise à jour des versions du module et de l'installateur.

## Validation

- Compilation .NET 10 réussie.
- 84 tests automatisés réussis.
- 7 tests Retry-After réussis.
- Tests XMLTV d'acceptation et de refus réussis.
- 5 tests GZIP réussis.
- Reconstruction du cache et sélection déterministe validées.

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
- Ne pas remplacer directement une installation de production sans validation.
- Les tests locaux ne remplacent pas une acquisition Gracenote réelle complète.
