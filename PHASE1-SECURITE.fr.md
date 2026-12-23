# Phase 1 : sécurité et tests TMDB

- Les modifications du jeton via l'interface sont **désactivées par défaut**.
- Pour un test isolé uniquement, définir `PORTAL_ALLOW_TMDB_WEB_CONFIG=1` dans le conteneur de test.
- Le jeton Docker `TMDB_READ_ACCESS_TOKEN` reste prioritaire et empêche les modifications Web.
- Le jeton Web est écrit atomiquement dans `/config/artwork-portal/tmdb-token.txt`, avec permissions utilisateur seul sous Linux.
- Ne pas exposer le conteneur de test à Internet. Le portail doit disposer d'un contrôle d'accès administrateur vérifié avant d'activer cette fonction sur un serveur public.
- Tester : absence de jeton, jeton invalide, jeton valide, redémarrage, suppression, jeton Docker prioritaire, réponse 403 sans option.
- Le jeton ne doit jamais apparaître dans les journaux ni les réponses JSON.

## Test isolé

1. Reconstruire une image distincte.
2. Recréer uniquement le conteneur isolé avec `-e PORTAL_ALLOW_TMDB_WEB_CONFIG=1`, **sans** `TMDB_READ_ACCESS_TOKEN`.
3. Vérifier que la configuration Web fonctionne, puis retirer l'option avant toute publication.

**Non prêt pour une version stable publique** tant que l'autorisation administrateur et les tests de sécurité ne sont pas validés.
