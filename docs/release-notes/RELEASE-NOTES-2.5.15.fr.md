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

### Compatibilité

Les fonctionnalités existantes de NextPVR sont préservées.

Aucune mise à jour automatique de production.
Aucune configuration personnelle n'est incluse.
