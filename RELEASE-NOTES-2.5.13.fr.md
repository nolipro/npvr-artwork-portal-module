# Artwork Portal 2.5.13

## Retrait sécurisé des sources EPG locales

Cette version permet de retirer une source locale
JSON/XML/XMLTV configurée sans supprimer les fichiers physiques.

### Nouveautés

- Ajout du bouton **Retirer la source** dans Artwork Portal.
- Ajout de la même fonction dans le panneau EPG intégré à NextPVR.
- Ajout de confirmations bilingues.
- Nouvelle route API protégée : `epg/local/remove`.
- Effacement du mode, du chemin et de la planification automatique.
- Conservation des fichiers XMLTV et des associations de chaînes.
- Paramètres TVTV.ca et Gracenote préservés.

### Sécurité

- Authentification et protection CSRF obligatoires.
- Respect du mode lecture seule.
- Retrait refusé pendant une importation XMLTV active.
- Protection contre les anciennes configurations d'importation.
- Aucune suppression des fichiers sources ou XMLTV générés.

### Validation

- Compilation .NET 10 Release réussie.
- 102 tests automatisés .NET réussis.
- Validation de la syntaxe JavaScript réussie.
- Conservation des fichiers XMLTV vérifiée.
- Protection contre les importations concurrentes vérifiée.

### Compatibilité

Les paramètres existants TVTV.ca, Gracenote et EPG local
restent compatibles. Aucun déploiement automatique en production.

Aucune configuration personnelle n'est incluse.
