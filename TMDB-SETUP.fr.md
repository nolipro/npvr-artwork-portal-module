# Smart Artwork Search : configuration TMDB

TVmaze fonctionne sans clé. TMDB est facultatif.

1. Ouvrir Artwork Portal et une fiche d’émission.
2. Cliquer sur **Search Online**, puis **Configurer TMDB**.
3. Obtenir son jeton personnel sur https://www.themoviedb.org/settings/api.
4. Coller le **Jeton d’accès en lecture à l’API**, puis cliquer sur **Tester et enregistrer**.
5. Choisir TMDB comme source de recherche.

Alternative Docker : ajouter `TMDB_READ_ACCESS_TOKEN` à l’environnement du conteneur.
La variable Docker est prioritaire et rend la configuration Web non modifiable.

Le jeton enregistré dans l’interface est stocké sur le volume NextPVR (`/config/artwork-portal/tmdb-token.txt`), jamais dans l’image.
Protéger l’accès administrateur à NextPVR et sauvegarder le volume de configuration.
Ne jamais publier de fichier `.env` contenant un jeton.

Attribution TMDB obligatoire : ajouter dans la section Crédits de l’application le logo TMDB approuvé et la mention :
“This product uses the TMDB API but is not endorsed or certified by TMDB.”

Avant publication publique, vérifier les droits d’accès au panneau de configuration et les tests de sécurité.
