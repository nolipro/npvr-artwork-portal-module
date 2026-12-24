# Artwork Portal 2.5.0 — préparation EPG locale (sans API TV Media)

Cette branche expérimentale ajoute une source EPG locale facultative **désactivée par défaut** et les vignettes des sauvegardes Artwork Portal. Le guide TVTV.ca ne peut **pas** être téléchargé : aucune clé API TV Media n'est disponible et le module ne contient ni scraper ni appel réseau vers ce site.

## Configuration

1. Installer cette version **uniquement sur une instance de test** d'Artwork Portal 2.5.0 et ouvrir le portail avec une session NextPVR authentifiée.
2. Ouvrir **Guide TV (EPG)**. Saisir un code postal canadien (`J2G 1A1` ou `J2G1A1`), choisir le mode `Câble / Satellite / Antenne / IPTV` et saisir librement le fournisseur (obligatoire sauf pour antenne).
3. Cocher **Activer la source EPG locale**, enregistrer, puis importer un JSON local autorisé. La sélection du fournisseur est **déclarative** et n'entraîne ni recherche automatique d'opérateurs ni récupération de grilles externes.
4. Télécharger le XMLTV généré dans le panneau. L'URL `artwork-portal/api/epg/xmltv` requiert la session NextPVR et n'est **pas** une URL publique pour l'ordonnanceur NextPVR. L'import/association automatique des chaînes NextPVR n'est **pas** implémenté : importer le fichier XMLTV manuellement dans les réglages EPG de l'instance de test selon la procédure de cette instance.

Paramétrage persisté dans le dossier de données NextPVR sous `artwork-portal/epg-settings.json` ; guide généré : `artwork-portal/epg.xml`. Aucun changement de `config.xml`, d'identifiants de production, ni de configuration EPG native. Désactiver l'option bloque import et téléchargement, sans effacer les données locales.

## Schéma de l'import JSON

Le fichier `tests/fixtures/epg-fictif.json` est entièrement fictif ; c'est une donnée de test, pas une grille de TVTV.ca. Format attendu :

```json
{
  "channels": [{"id":"example.1","name":"Chaîne fictive"}],
  "programmes": [{
    "channel":"example.1",
    "start":"2026-12-25T19:30:00-05:00",
    "stop":"2026-12-25T20:00:00-05:00",
    "title":"Exemple fictif",
    "description":"Facultative",
    "category":"Info",
    "language":"fr"
  }]
}
```

Contraintes : horodatages ISO-8601 avec fuseau explicite, `stop > start`, ID de chaîne unique, références valides, 2 Mio maximum, 5 000 chaînes et 30 000 programmes maximum. Textes XML échappés; aucune donnée fournisseur ou programmation ajoutée par le convertisseur.

## Vignettes de sauvegardes

La fenêtre **Sauvegardes et restauration** présente la **miniature de la version sauvegardée** pour chaque entrée contenant une image JPG dans l'archive, à côté de la date, du nom et des fichiers. Les boutons **Restaurer** et **Supprimer** restent inchangés. Si une sauvegarde ne contient que `catalog.xml`, ou si l'image est illisible, un pictogramme neutre s'affiche. Aucun accès à une image vivante en guise de faux aperçu de sauvegarde.

Les miniatures sont générées à la demande via un endpoint authentifié; accès limité au fichier figurant dans le manifeste validé, sans traversal, sans symlinks d'image, et sans écriture dans l'archive. La photo d'origine n'est jamais modifiée.

## Tests et statut

- Tests C# d'intégration de la configuration/validation, de la conversion XMLTV, des protections de l'API, des vignettes, des sauvegardes sans image et des actions conservées dans la liste : `scripts/test.sh` (**.NET 10 SDK requis**).
- Tests rapides JavaScript indépendants : `node tests/ui-backup-render.test.cjs` et `node tests/ui-backup-behavior.test.cjs` (simulation du rendu : image sauvegardée, placeholder, métadonnées, actions, lecture seule).
- Dans le conteneur de fabrication présent, Node.js est disponible mais le SDK .NET 10 est absent : la suite C# est incluse **mais ne peut pas être déclarée réussie** tant qu'elle n'a pas été exécutée sur la machine de test.
- Les tests en direct sur le conteneur macOS `NextPVR_Artwork_Portal` nécessitent une exécution depuis le Mac OrbStack. Ce conteneur n'est pas accessible directement depuis le sandbox de génération et **aucun déploiement n'a été tenté**.

Travail basé exclusivement sur l'archive `ArtworkPortal-2.5.0-EPG-Source.zip.txt` fournie le 24 décembre 2026. Son `git archive` ne contient pas l'historique Git ni les changements éventuellement non commités de la machine source. Pour réintégrer, comparer la branche de test au référentiel local et à la sauvegarde 2.5.0 avant de fusionner.
