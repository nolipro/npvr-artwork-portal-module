# Artwork Portal 2.5.3 - Notes de version

## Nouvelles fonctionnalités et améliorations

- Ajout d'un mode **Automatique (toutes sources)** dans la recherche d'artworks en ligne.
- Agrégation des plugins de métadonnées NextPVR (TheTVDB, TVmaze), de TMDB, de TVmaze et des vignettes des guides TV (Gracenote, TVTV.ca, Grille TV).
- Regroupement des résultats par source et filtrage par type d'artwork (poster, fanart, landscape, banner).
- Exclusion des vignettes d'épisodes des suggestions de posters : TVTV.ca, Gracenote et la Grille TV ne proposent plus de photos de casting ou de scènes comme affiches de série. Seules les images de type poster du guide peuvent remplir un emplacement poster.
- Passage des miniatures TheTVDB `_t` et des portraits moyens TVmaze aux images originales.
- Ajout d'un endpoint authentifié pour les options d'artwork NextPVR et d'un proxy d'aperçu limité à une liste blanche d'hôtes.
- Traduction des nouveaux libellés de recherche automatique en français et en anglais.
- Mise à jour des versions du module et de l'installateur vers 2.5.3.

## Validation

- Compilation Release .NET 10 réussie.
- 90 tests automatisés réussis.
- Recherche automatique, filtrage des guides et endpoints d'aperçu validés dans un environnement Docker isolé avec une copie de la configuration NextPVR.
- Environnement de production laissé intact pendant la préparation.

## Distribution

La release fournit trois assets téléchargeables :

- `ArtworkPortal-2.5.3.zip` : le module .NET et sa documentation ;
- `NextPVR.ArtworkPortal.dll` : l'assembly du module seul ;
- `NextPVR.ArtworkPortal.deps.json` : le manifeste des dépendances du module.

Les scripts Gracenote sont distribués avec l'image Docker dans
`/opt/gracenote/`.

Une mise à jour de la DLL seule ne remplace pas les scripts Gracenote
déjà présents dans une image Docker. `NextPVRServer.deps.json` doit être
patché par `PortalInstaller` (ou l'image Docker) lors d'une installation
manuelle du module.

## Précautions

- Sauvegarder la configuration avant toute mise à niveau.
- Préserver les caches et guides EPG existants.
- Tester la nouvelle image dans un environnement isolé.
- Ne pas remplacer la production sans validation.
- Les tests locaux ne remplacent pas une acquisition réelle complète.
