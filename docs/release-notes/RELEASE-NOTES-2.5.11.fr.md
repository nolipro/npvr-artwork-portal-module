# Artwork Portal 2.5.11

## Import XMLTV automatique

Cette version ajoute l'importation automatique de guides XMLTV à partir d'un fichier accessible au serveur NextPVR ou d'une URL HTTPS autorisée.

### Nouveautés

- Import XMLTV automatique depuis un fichier serveur ou une URL HTTPS autorisée.
- Planification quotidienne avec heure HH:mm et fuseau horaire IANA.
- Bouton « Actualiser maintenant » pour déclencher l'import.
- Affichage de la dernière tentative, du dernier succès, de la prochaine exécution et de l'état de l'import.
- Conservation des imports manuels JSON et XMLTV.
- Préservation des métadonnées et artworks XMLTV.
- Paramètres indépendants pour TVTV.ca, Gracenote et la source locale.
- Interface française et anglaise, y compris l'affichage des tailles en octets.

### Sécurité

- Accès limité aux répertoires locaux et hôtes HTTPS autorisés.
- Limites de 2 Mio pour JSON et 64 Mio pour XMLTV.
- Aucune configuration personnelle incluse dans la distribution.

### Validation

- Compilation .NET 10 Release réussie.
- 99 tests .NET réussis.
- 5 tests JavaScript réussis.
- Import automatique vérifié à l'heure programmée.
- Interface française et anglaise vérifiée.
- Aucune modification de l'environnement de production pendant les tests.
