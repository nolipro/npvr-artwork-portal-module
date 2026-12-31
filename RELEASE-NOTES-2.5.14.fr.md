# Artwork Portal 2.5.14

## Correction de compatibilité de l'outil de mise à jour

Cette version corrective résout le problème de détection
de version dans `scripts/update-stack.sh` après la centralisation.

### Corrections

- Résolution de la version effective du module avec MSBuild.
- Suppression des valeurs littérales `$(ArtworkPortalVersion)` dans les tags Docker.
- Validation de la version à trois composants.
- Conservation des procédures Docker Compose existantes.
- Fonctionnalités et paramètres 2.5.13 inchangés.

### Validation

- Compilation .NET 10 Release réussie.
- 102 tests automatisés .NET réussis.
- Vérificateur de version réussi.
- Simulation de l'outil confirmant la version et le tag Docker corrects.
- Conservation possible de l'image NextPVR avec `--no-pull`.

### Compatibilité

Cette version conserve les fonctionnalités introduites en 2.5.13.

Aucune mise à jour automatique de production.
Aucune configuration personnelle n'est incluse.
