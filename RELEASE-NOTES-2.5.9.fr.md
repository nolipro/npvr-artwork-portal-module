# Artwork Portal 2.5.9 - Notes de version

## Nouveautés et corrections

- **Sélecteur de chaînes EPG** : ajout de **Masquer les non sélectionnées** / **Afficher les non sélectionnées** à côté de **Tout désélectionner** dans la fenêtre EPG du portail et le panneau intégré NextPVR. Les chaînes cochées restent visibles et sélectionnées ; les chaînes non sélectionnées peuvent être masquées puis réaffichées sans perte de sélection.
- **Tuiles de chaînes** : cartes compactes sur trois colonnes avec cases à cocher, pastilles de numéro de chaîne, logos de chaînes issus du guide et identifiant numérique sous le nom (par exemple `72750` pour CHLTDT, `53502` pour CBMDT). Les cartes sélectionnées et non sélectionnées restent distinctes par la couleur, sans effet de zoom. La ligne des modes de sélection ne déborde plus sur iPad.
- **Logos de chaînes TVTV.ca** : les logos des chaînes de la grille sont écrits dans les nouveaux guides XMLTV TVTV ; les anciens guides TVTV sans icône de chaîne réutilisent les logos Gracenote correspondants par identifiant numérique TMS jusqu’au prochain rafraîchissement. Les logos passent par un proxy authentifié limité à une liste blanche.
- **Couverture du guide Gracenote** : les durées sélectionnées démarrent désormais au créneau courant au lieu de la veille (`-s 0`) et récupèrent un créneau de 3 h supplémentaire, pour qu’une sélection de 14 jours couvre 14 jours réels à partir de maintenant.
- **Progression de téléchargement localisée** : les phases/détails et principales erreurs de téléchargement TVTV.ca et Gracenote sont localisés en français lorsque la langue du portail est le français, en anglais sinon. Le panneau intégré envoie le même en-tête de langue.
- **Artworks du site TVTV.ca** : la recherche TVTV.ca interroge aussi la fenêtre de programme du site pour récupérer les URLs d’artworks plus récentes (`https://www.tvtv.ca/api/v2/gn/pi/assets/...`), les ajoute aux artworks du guide téléchargé lorsqu’il s’agit d’assets différents, et prend en charge leur aperçu et leur import. L’image de série TVTV est conservée comme icône XMLTV secondaire.
- **Bouton Ouvrir NextPVR** : ouvre `guide.html` au lieu de `index.html`.
- **Invite de soutien du script de mise à jour** : `scripts/update-stack.sh` affiche un message bilingue EN/FR avec lien cliquable `https://buymeacoffee.com/nolipro` et une boîte de dialogue macOS facultative (`SUPPORT_DIALOG=0` désactive la boîte de dialogue).
- **Guides génériques** : ajout de `docs/guide-installation-update-en.md`, `docs/guide-installation-mise-a-jour-fr.md` et de leurs versions HTML, liés depuis les deux README et `MISE-A-JOUR-NEXTPVR.fr.md`.
- Mise à jour des versions du module et du cache des ressources vers 2.5.9.

## Validation

- Compilation Release .NET 10 réussie sans avertissement.
- 95 tests automatisés .NET réussis.
- Tests de syntaxe des scripts EPG, de validation XMLTV et Retry-After réussis.
