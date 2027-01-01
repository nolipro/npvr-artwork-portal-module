# Artwork Portal 2.4.1 - Notes de version

## Nouveautés

- **Smart Artwork Search** : recherche TVmaze (sans clé) ou TMDB en option depuis la fiche d’une
  œuvre, aperçu des affiches, fanarts, paysages et bannières, puis ajout ou remplacement de
  l’artwork après confirmation manuelle.
- **Configuration TMDB depuis le navigateur** : confirmez le mot de passe administrateur NextPVR
  dans **Rechercher en ligne → Configurer TMDB**, collez le jeton d’accès en lecture à l’API TMDB
  puis cliquez sur **Tester et enregistrer**. Aucune modification de `.env`, aucune variable
  Docker et aucun redémarrage du conteneur ne sont nécessaires.
- **Crédits et typographie** : fenêtre À propos / Crédits avec attribution TMDB et logo embarqué ;
  Rechercher en ligne et le lien Crédits partagent la typographie du portail (lien discret, police
  et taille identiques, sans soulignement).
- **Vidéo de démonstration** : la démo Smart Artwork Search est disponible ici :
  [docs/Search_Online.mp4](https://github.com/nolipro/npvr-artwork-portal-module/blob/main/docs/Search_Online.mp4).
- Interface et documentation bilingues français et anglais.

## Sécurité

- La configuration TMDB depuis le navigateur exige une session NextPVR authentifiée, HTTPS ou
  `localhost`, une nouvelle vérification du mot de passe administrateur NextPVR, le contrôle
  CSRF/origine et une limitation des tentatives échouées.
- Le mot de passe administrateur n’est jamais enregistré ni journalisé. Le jeton TMDB est validé
  avant d’être enregistré atomiquement avec permissions propriétaire uniquement
  (`tmdb-token.txt`), et n’est jamais renvoyé au navigateur ni écrit dans les journaux.
- `TMDB_READ_ACCESS_TOKEN` dans l’environnement Docker reste prioritaire et verrouille les
  modifications du jeton via le Web. La configuration navigateur peut être désactivée avec
  `PORTAL_TMDB_BROWSER_SETUP=0` ; l’ancien mode explicite par variables
  (`PORTAL_ALLOW_TMDB_WEB_CONFIG=1` + `PORTAL_TMDB_ADMIN_KEY`) reste pris en charge.
- Les jetons d’API, fichiers `.env`, configurations NextPVR et identifiants administrateur ne
  sont pas inclus dans le dépôt ni dans l’archive de version.

## Validation

- 46 tests automatisés réussis (configuration, catalog, images, bibliothèque, mutations,
  middleware, autorisation TMDB navigateur/ancien mode, intégration à l’interface NextPVR et
  installateur).
- Build de l’image Docker `linux/amd64` réussi et vérifié avec NextPVR 7.2.0.
- Testé dans un environnement NextPVR isolé et dans Docker_TV.

## Documentation

- Fichiers README français et anglais mis à jour pour la 2.4.1.
- Guides de configuration TMDB et notes de sécurité administrateur.
- Documentation d’installation et de sécurité.

## Attribution

This product uses the TMDB API but is not endorsed or certified by TMDB.
