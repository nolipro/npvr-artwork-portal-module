# Artwork Portal 2.5.15

## Badges EPG et recherche automatique d'images

Cette version améliore l'affichage du guide TV natif NextPVR
et consolide la recherche automatique d'images multisources.

### Nouveautés

- Badge **LIVE** complémentaire basé sur la catégorie XMLTV `Live`,
  uniquement lorsque l'indicateur natif est absent.
- Badges **Saison/Épisode** dans la grille TV.
- Actualisation automatique des badges lors de la navigation.
- Présentation harmonisée avec le thème sombre de NextPVR.
- Conservation des indicateurs natifs LIVE et PREM.
- Aucun badge personnalisé « Nouveau » afin d'éviter la surcharge.

### Recherche Artwork

- Intégration de l'historique de recherche automatique multisources.
- Sources : métadonnées NextPVR, TMDB, TVmaze et vignettes du guide.
- Préservation de la classification des images TMS.
- Conservation des traductions françaises et anglaises.

### Validation

- Compilation .NET 10 réussie.
- 103 tests automatisés réussis.
- Validation visuelle dans un environnement Docker isolé.
- Vérification des badges et de la navigation dans le guide.

### Mises à jour du guide local et des artworks du guide

- Les noms de fichiers importés du guide local sont conservés et assainis, affichés dans l’état et utilisés pour le téléchargement XMLTV.
- Les sources automatiques fichier/HTTPS dérivent un nom de guide sûr sans exposer le chemin enregistré ni les jetons d’URL.
- Les chaînes du guide local sont listées, sélectionnables et associables comme pour TVTV.ca et Gracenote, avec inscription automatique de la source XMLTV dans NextPVR.
- Les vignettes du guide sont classées selon leur orientation réelle : images verticales uniquement pour Affiche, horizontales uniquement pour Paysage/Fanart.
- Les affiches verticales du guide restent prioritaires dans la recherche automatique d’artworks tout en conservant toutes les autres sources.
- Les suffixes de films TMS comme `_MV01249005` sont normalisés pour la correspondance des artworks du guide.

### Validation mise à jour

- 105 tests automatisés .NET réussis.
- 7 tests JavaScript réussis.

### Compatibilité

Les fonctionnalités existantes de NextPVR sont préservées.

Aucune mise à jour automatique de production.
Aucune configuration personnelle n'est incluse.
