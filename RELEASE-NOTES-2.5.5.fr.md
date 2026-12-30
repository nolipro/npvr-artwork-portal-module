# Artwork Portal 2.5.5 - Notes de version

## Corrections et améliorations

- Le sélecteur de chaînes Gracenote affiche désormais toutes les chaînes du lineup et coche les chaînes actives de NextPVR en mode actif, dans le panneau intégré comme dans la fenêtre du portail.
- Ajout de sélecteurs de durée Gracenote distincts : durée totale du guide (7, 10 ou 14 jours) et détails enrichis (1, 7 ou 14 jours, plafonnée au total). Le pipeline accepte `DETAILS_HOURS` jusqu'à 336 heures.
- Réduction du travail d'acquisition Gracenote : les détails de chaque programme ne sont traités qu'une fois par exécution, les détails de série en cache pour un autre épisode sont réutilisés avant une nouvelle requête et le cache de détails est conservé entre les exécutions par défaut (`DETAILS_MAX_AGE_DAYS=0`), tout en conservant la protection HTTP 429/Retry-After.
- La fenêtre de progression du téléchargement affiche désormais les Mo téléchargés, la durée totale du guide et des détails ainsi que le temps écoulé en plus de la phase en cours.
- La section native Schedules Direct est masquée par défaut sur la page Guide de NextPVR et peut être réaffichée avec la case « Afficher Schedules Direct » ; les identifiants enregistrés ne sont pas modifiés.
- Le panneau EPG intégré s’harmonise désormais avec le thème original de NextPVR (palette sombre/grise neutre, accents bleus, champs blancs) lorsqu’il est sélectionné ou forcé.
- Les enregistrements terminés ne conservent plus la teinte verte `guide-listing-ready` et reprennent leur couleur normale/genre.
- Comportement d'acquisition et de progression TVTV.ca inchangé.
- Correction de l'image dupliquée des réglages de mise à jour automatique EPG de NextPVR dans le README.
- Mise à jour des versions du module et de l'installateur vers 2.5.5.

## Validation

- Compilation Release .NET 10 réussie.
- 92 tests automatisés .NET réussis.
- Tests de syntaxe des scripts EPG, de validation XMLTV et Retry-After réussis.
- Testé dans un environnement Docker isolé ; la production est restée intacte pendant la préparation.

## Distribution

La release fournit trois assets téléchargeables :

- `ArtworkPortal-2.5.5.zip` : le module .NET, son manifeste de dépendances et sa documentation ;
- `NextPVR.ArtworkPortal.dll` : l'assembly du module seul ;
- `NextPVR.ArtworkPortal.deps.json` : le manifeste des dépendances du module.

Les scripts Gracenote sont distribués avec l'image Docker dans
`/opt/gracenote/`.

## Précautions

- Sauvegarder la configuration avant toute mise à niveau.
- Préserver les caches et guides EPG existants.
- Tester la nouvelle image dans un environnement isolé.
- Ne pas remplacer la production sans validation.
- Les tests locaux ne remplacent pas une acquisition réelle complète.
