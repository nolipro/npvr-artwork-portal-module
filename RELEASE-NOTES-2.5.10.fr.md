# Artwork Portal 2.5.10 - Notes de version

## Corrections

- **Enregistrer vs Actualiser (EPG)** : **Enregistrer** sauvegarde désormais uniquement les réglages pour TVTV.ca et Gracenote. **Actualiser le guide** lance le téléchargement pour les deux sources, sans boîte de confirmation navigateur bloquante, et fonctionne donc dans la page Settings intégrée de NextPVR comme dans la fenêtre du portail.
- **Enregistrement TVTV.ca** : sauvegarder les réglages TVTV.ca ne lance plus de téléchargement depuis la requête d’enregistrement ; utiliser **Actualiser le guide** pour télécharger explicitement.
- **Traductions du panneau intégré** : ajout des messages Actualiser manquants dans le panneau NextPVR intégré.
- **Langue du panneau intégré** : le panneau EPG suit désormais le choix FR/EN d’Artwork Portal (et la langue du navigateur en repli) au lieu de la langue propre à NextPVR.
- **Filtrage de la recherche d’artworks** : les affiches/visuels TMS (`p`, `v`, `b_v` vertical) ne sont proposés que pour **Affiche** ; les arrière-plans horizontaux (`b_h`) et photos d’épisodes (`e`) uniquement pour **Fanart** et **Paysage**.
- **Priorité à l’affiche du guide** : les artworks du guide téléchargé passent avant les artworks du site TVTV.ca afin que l’affiche présente dans le guide soit la première suggestion par défaut ; la logique des autres formats est conservée.
- Mise à jour des versions du module et du cache des ressources vers 2.5.10.

## Validation

- Compilation Release .NET 10 réussie sans avertissement.
- 96 tests automatisés .NET réussis.
- Tests de syntaxe des scripts EPG, de validation XMLTV et Retry-After réussis.
