# Artwork Portal 2.4.0 RC1 - Notes de version

## Nouveautés
- Smart Artwork Search : recherche de séries et films via TVmaze (sans clé) et TMDB (facultatif).
- Recherche par titre nettoyé, sélection d'affiches et d'images de fond, aperçu et confirmation avant remplacement.
- Passerelle C# pour respecter la Content Security Policy `connect-src self`.
- Galerie limitée et tri TMDB par langue et résolution.
- Fermeture des panneaux avec × ou Échap.
- Configuration du jeton TMDB via Docker ou interface Web protégée par un code administrateur indépendant.
- Assistant bilingue de première configuration avec exemples génériques Mac, Linux et Windows et boutons Copier.

## Sécurité
- Ne jamais publier `.env`, `config.xml`, `npvr.db3`, jetons ou codes administrateur.
- La configuration Web reste désactivée par défaut. L'activation exige `PORTAL_ALLOW_TMDB_WEB_CONFIG=1` et `PORTAL_TMDB_ADMIN_KEY`.
- Ce code indépendant n'est pas un rôle administrateur natif NextPVR.

## Avant publication stable
- Tester les droits, CSRF, stockage des secrets, erreurs HTTP et régressions.
- Ajouter le logo TMDB approuvé dans la section Crédits/À propos, conformément à ses règles d'attribution.
- Vérifier les numéros de version affichés dans l'ensemble du module et la documentation d'installation.
- Valider les images Docker et une installation vierge.

Attribution : This product uses the TMDB API but is not endorsed or certified by TMDB.
