# Artwork Portal 2.5.16

## Améliorations du guide local et des artworks du guide

Cette version améliore les imports du guide local et les contrôles de chaînes, et corrige la classification et la priorité des artworks du guide.

### Guide local

- Conservation et assainissement du nom de fichier importé au lieu d’écrire systématiquement `epg.xml`.
- Neutralisation des noms réservés (`tvtv.xml`, `gracenote.xml`) pour que le guide local n’écrase jamais une autre source.
- Nom de guide sûr dérivé des sources automatiques fichier/HTTPS, sans exposer le chemin enregistré ni les jetons d’URL.
- Affichage du fichier importé dans l’état du guide et utilisation de ce nom pour le téléchargement XMLTV.
- Activation de la liste, de la sélection et de l’association des chaînes du guide local comme pour TVTV.ca et Gracenote, avec inscription automatique de la source XMLTV dans NextPVR.
- Conservation de la planification automatique, d’Actualiser maintenant, de Retirer la source et des données XMLTV existantes.

### Artworks du guide

- Détection de l’orientation réelle des vignettes du guide : les images verticales sont proposées uniquement pour **Affiche** et les horizontales uniquement pour **Paysage/Fanart**.
- Priorité aux affiches verticales du guide dans la recherche automatique d’artworks, tout en conservant toutes les autres sources en repli.
- Normalisation des suffixes de films TMS comme `_MV01249005` pour la correspondance des artworks du guide.

### Validation

- Compilation .NET 10 réussie.
- 105 tests automatisés .NET réussis.
- 7 tests JavaScript réussis.
- Script de vérification EPG réussi.
- Validation dans un conteneur Docker isolé ; aucun conteneur de production modifié.

### Compatibilité

Les fonctionnalités NextPVR existantes, les réglages TVTV.ca/Gracenote, les planifications et les associations de chaînes sont préservés.

Aucune mise à jour automatique de production.
Aucune configuration personnelle n'est incluse.
