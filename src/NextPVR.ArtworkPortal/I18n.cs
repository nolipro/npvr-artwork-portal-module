using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;

namespace NextPVR.ArtworkPortal;

/// <summary>
/// Server-side messages (API errors, mutation messages, logs) in French and English.
/// The current request language flows through an AsyncLocal, like the original portal.
/// </summary>
public static class PortalI18n
{
    public const string DefaultLang = "fr";

    private static readonly AsyncLocal<string?> Current = new();

    private static readonly Dictionary<string, Dictionary<string, string>> Messages = new(StringComparer.Ordinal)
    {
        ["fr"] = new(StringComparer.Ordinal)
        {
            // Logs
            ["log.bytes"] = "octets",
            ["log.lastFileDeleted"] = "(dernier fichier supprimé)",
            ["log.moduleLoaded"] = "Module Artwork Portal v{version} chargé dans NextPVR (catalog 1.2)",
            ["log.userDataDir"] = "données NextPVR : {dir}",
            ["log.showsDir"] = "media/shows     : {dir}",
            ["log.thumbsDir"] = "thumbs          : {dir}",
            ["log.backupDir"] = "sauvegardes     : {dir}",
            ["log.cacheDir"] = "cache           : {dir}",
            ["log.containerShows"] = "containerShows  : {dir}",
            ["log.nextpvrUrl"] = "lien NextPVR    : {url}",
            ["log.themeEnabled"] = "thème NextPVR  : activé (palette Artwork Portal)",
            ["log.themeDisabled"] = "thème NextPVR  : désactivé (thème d’origine)",
            ["log.themeSelected"] = "thème NextPVR  : {theme} (choisi dans Settings)",
            ["log.readOnlyEnabled"] = "lecture seule   : activée (aucune écriture autorisée)",
            ["log.readOnlyDisabled"] = "lecture seule   : désactivée",

            // Settings theme switch
            ["theme.menuLabel"] = "Thème",
            ["theme.heading"] = "Thème de l’interface NextPVR",
            ["theme.description"] = "Choisissez l’apparence de l’interface web de NextPVR. Le thème Artwork Portal est utilisé par défaut.",
            ["theme.artworkTitle"] = "Artwork Portal",
            ["theme.artworkDesc"] = "Palette marine et ambre du portail Artwork (par défaut).",
            ["theme.originalTitle"] = "NextPVR d’origine",
            ["theme.originalDesc"] = "Thème Cyborg d’origine de NextPVR.",
            ["theme.envForced"] = "Le thème d’origine est forcé par la variable d’environnement NPVR_THEME ; ce choix est verrouillé.",
            ["theme.saveError"] = "Impossible d’enregistrer le thème. Réessayez.",
            ["theme.invalid"] = "Thème inconnu",

            // NextPVR Guide page: button opening the portal EPG dialog and embedded EPG panel.
            ["epg.open"] = "Guide TV (EPG)",
            ["epg.enable"] = "Activer le téléchargement de cette source",
            ["epg.enableHint"] = "Cette option s’applique uniquement à la source sélectionnée. Pour activer les deux guides, enregistrez chaque source séparément.",
            ["epg.source"] = "Source du guide",
            ["epg.sourceTvtv"] = "TVTV.ca (automatique)",
            ["epg.sourceGracenote"] = "Gracenote (automatique, zap2xml)",
            ["epg.sourceLocal"] = "Fichier local (JSON)",
            ["epg.independentGuideHint"] = "Configurez TVTV.ca et Gracenote séparément. Chaque guide actif se télécharge indépendamment.",
            ["epg.channelMappingHint"] = "Les guides sont téléchargés au complet. Les chaînes actives sans association sont liées automatiquement si une correspondance est trouvée; les associations existantes restent inchangées.",
            ["epg.activeSources"] = "Guides actifs",
            ["epg.active"] = "Actif",
            ["epg.inactive"] = "Inactif",
            ["epg.autoMapping"] = "Association des chaînes actives",
            ["epg.autoMappingStatus"] = "Chaînes actives : {active} · sans association : {unmapped} (les associations existantes sont conservées).",
            ["epg.autoMappingUnavailable"] = "Base de données NextPVR introuvable.",
            ["epg.postal"] = "Code postal canadien",
            ["epg.country"] = "Pays",
            ["epg.countryCanada"] = "Canada",
            ["epg.countryUsa"] = "États-Unis",
            ["epg.gracenotePostal"] = "Code postal / ZIP",
            ["epg.gracenoteUsername"] = "Compte Gracenote / zap2xml",
            ["epg.gracenotePassword"] = "Mot de passe",
            ["epg.gracenoteAccountHint"] = "Saisissez les deux identifiants pour remplacer ceux du serveur. Laissez-les vides pour conserver la configuration existante.",
            ["epg.gracenoteDays"] = "Durée du guide Gracenote",
            ["epg.gracenoteDetailDays"] = "Détails enrichis (jours)",
            ["epg.oneDay"] = "1 jour",
            ["epg.twoDays"] = "2 jours",
            ["epg.threeDays"] = "3 jours",
            ["epg.sevenDays"] = "7 jours",
            ["epg.tenDays"] = "10 jours",
            ["epg.fourteenDays"] = "14 jours",
            ["epg.showSchedulesDirect"] = "Afficher Schedules Direct",
            ["epg.channelMode"] = "Chaînes à inclure",
            ["epg.channelModeActive"] = "Chaînes actives dans NextPVR (par défaut)",
            ["epg.channelModeAll"] = "Toutes les chaînes",
            ["epg.channelModeSelected"] = "Seulement les chaînes sélectionnées",
            ["epg.activeChannelsSelected"] = "{count} chaînes actives de NextPVR correspondent au guide.",
            ["epg.activeChannelsNoMatch"] = "Aucune chaîne active de NextPVR ne correspond à ce guide.",
            ["epg.activeChannelsError"] = "Impossible de charger les chaînes actives de NextPVR.",
            ["epg.loadChannels"] = "Charger la liste des chaînes",
            ["epg.selectAllChannels"] = "Tout sélectionner",
            ["epg.clearChannels"] = "Tout désélectionner",
            ["epg.channelFilter"] = "Filtrer les chaînes",
            ["epg.channelFilterPlaceholder"] = "Nom, numéro ou ID TVTV / Gracenote",
            ["epg.channelSummary"] = "{shown} affichées / {total} chaînes · {selected} sélectionnées",
            ["epg.hideUnselected"] = "Masquer les non sélectionnées",
            ["epg.showUnselected"] = "Afficher les non sélectionnées",
            ["epg.invalidLogo"] = "URL de logo invalide",
            ["epg.phase.tvtv.preparing"] = "Préparation du guide TVTV…",
            ["epg.phase.tvtv.downloading"] = "Téléchargement du guide TVTV…",
            ["epg.phase.tvtv.metadata"] = "Préparation des métadonnées TVTV…",
            ["epg.phase.tvtv.fetchingMetadata"] = "Récupération des métadonnées TVTV…",
            ["epg.phase.tvtv.fetchingEpisodes"] = "Récupération des épisodes TVTV…",
            ["epg.phase.tvtv.converting"] = "Conversion du guide XMLTV…",
            ["epg.phase.tvtv.upToDate"] = "Guide à jour",
            ["epg.phase.tvtv.cancelled"] = "Téléchargement annulé",
            ["epg.phase.tvtv.error"] = "Erreur d’acquisition",
            ["epg.phase.tvtv.available"] = "Guide disponible",
            ["epg.phase.tvtv.none"] = "Aucun guide téléchargé",
            ["epg.error.tvtv.timeout"] = "TVTV.ca n’a pas répondu à temps.",
            ["epg.error.tvtv.join"] = "Impossible de joindre TVTV.ca ({reason}).",
            ["epg.error.tvtv.format"] = "Réponse TVTV invalide : {reason}",
            ["epg.error.tvtv.tooLarge"] = "Guide TVTV trop volumineux (limite 192 Mo).",
            ["epg.error.tvtv.disk"] = "Impossible d’écrire le guide TVTV sur le disque.",
            ["epg.error.tvtv.failed"] = "Échec de l’acquisition du guide TVTV.ca.",
            ["epg.phase.gracenote.starting"] = "Téléchargement du guide Gracenote en cours…",
            ["epg.phase.gracenote.configIncomplete"] = "Configuration Gracenote incomplète",
            ["epg.phase.gracenote.cancelled"] = "Acquisition annulée",
            ["epg.phase.gracenote.upToDate"] = "Guide Gracenote à jour",
            ["epg.phase.gracenote.available"] = "Guide disponible",
            ["epg.phase.gracenote.none"] = "Aucun guide généré",
            ["epg.phase.gracenote.failed"] = "Échec de l’acquisition Gracenote",
            ["epg.error.gracenote.timeout"] = "Le téléchargement Gracenote a dépassé 90 minutes.",
            ["epg.error.gracenote.rateLimit"] = "Gracenote limite actuellement les requêtes (HTTP 429). Le guide précédent est conservé. Réessayez après le délai indiqué.",
            ["epg.error.gracenote.incomplete"] = "L’acquisition Gracenote est incomplète. Le guide précédent est conservé.",
            ["epg.error.gracenote.pipeline"] = "Le pipeline zap2xml a échoué (code {code}). Consultez son journal.",
            ["epg.error.gracenote.noXml"] = "Le pipeline zap2xml n’a pas produit de fichier XMLTV.",
            ["epg.error.gracenote.validationTimeout"] = "La validation XMLTV Gracenote a dépassé le délai global de 90 minutes.",
            ["epg.error.gracenote.cancelled"] = "Acquisition Gracenote annulée.",
            ["epg.error.gracenote.validation"] = "Validation XMLTV Perl refusée : {detail}",
            ["epg.error.gracenote.missingFile"] = "Fichier requis pour l’acquisition Gracenote introuvable : {file}.",
            ["epg.error.gracenote.failed"] = "Échec de l’acquisition Gracenote : {reason}",
            ["epg.error.gracenote.launch"] = "Impossible de lancer le pipeline Gracenote.",
            ["epg.error.gracenote.noChannel"] = "Aucune chaîne Gracenote sélectionnée.",
            ["epg.error.gracenote.databaseMissing"] = "Base NextPVR introuvable pour le filtrage Gracenote.",
            ["epg.error.gracenote.noActiveChannel"] = "Aucune chaîne active associée à Gracenote. Acquisition annulée.",
            ["epg.error.gracenote.invalidId"] = "Identifiant Gracenote invalide : {reason}",
            ["epg.error.gracenote.credentials"] = "Fichier d’identifiants Gracenote invalide ou incomplet.",
            ["epg.error.gracenote.tooLarge"] = "Le guide Gracenote dépasse la limite de 192 Mo.",
            ["epg.error.gracenote.invalidXml"] = "Le pipeline zap2xml n’a pas produit un document XMLTV valide.",
            ["epg.error.refreshTvtvDisabled"] = "TVTV.ca est désactivé.",
            ["epg.error.refreshTvtvStart"] = "Acquisition TVTV.ca déjà en cours ou configuration incomplète.",
            ["epg.error.refreshGracenoteDisabled"] = "Gracenote est désactivé.",
            ["epg.error.refreshGracenoteStart"] = "Acquisition déjà en cours ou configuration Gracenote incomplète.",
            ["epg.error.refreshSource"] = "Cette source ne peut pas être téléchargée.",
            ["epg.phase.local.available"] = "Guide disponible",
            ["epg.phase.local.none"] = "Aucun guide importé",
            ["epg.channelsRemoteOnly"] = "La sélection des chaînes est disponible pour TVTV.ca et Gracenote.",
            ["epg.channelsLoading"] = "Chargement de la liste des chaînes…",
            ["epg.channelsLoaded"] = "{count} chaînes chargées.",
            ["epg.channelsEmpty"] = "Aucune chaîne trouvée dans le guide.",
            ["epg.channelsNeedGuide"] = "Aucun guide disponible. Téléchargez d’abord un guide complet pour charger la liste.",
            ["epg.needSelectedChannels"] = "Sélectionnez au moins une chaîne ou choisissez « Toutes les chaînes ».",
            ["epg.sessionRequired"] = "La session NextPVR du portail n’est pas disponible. Connectez-vous dans le nouvel onglet, puis actualisez cette page.",
            ["epg.sessionSignIn"] = "Ouvrir la connexion du portail",
            ["epg.reception"] = "Type de réception",
            ["epg.choose"] = "Choisir…",
            ["epg.antenna"] = "Antenne",
            ["epg.cable"] = "Câble",
            ["epg.satellite"] = "Satellite",
            ["epg.lineup"] = "Fournisseur / lineup TVTV",
            ["epg.lineupEmpty"] = "Saisir le code postal et le type de réception…",
            ["epg.lineupChoose"] = "Choisir un fournisseur…",
            ["epg.lineupChooseHint"] = "Plusieurs fournisseurs sont disponibles : choisissez le vôtre.",
            ["epg.lineupHint"] = "Le lineup est résolu automatiquement selon le code postal et la réception.",
            ["epg.lineupLoading"] = "Recherche des fournisseurs TVTV…",
            ["epg.lineupReady"] = "Lineup sélectionné : {id}",
            ["epg.lineupNone"] = "Aucun fournisseur TVTV trouvé pour ce code postal.",
            ["epg.lineupOffline"] = "Liste des fournisseurs indisponible : lineup enregistré conservé.",
            ["epg.tvtvHint"] = "Le guide TVTV.ca (~14 jours) se télécharge avec « Actualiser le guide » (ou automatiquement selon l’horaire configuré). Les identifiants de chaînes TVTV existants sont conservés.",
            ["epg.nextpvrSourceChecking"] = "Vérification de la source XMLTV dans NextPVR…",
            ["epg.nextpvrSourcePresent"] = "Source XMLTV inscrite dans NextPVR (Settings → Guide → EPG Sources) : {path}",
            ["epg.nextpvrSourceAdded"] = "Source XMLTV ajoutée automatiquement à NextPVR (Settings → Guide → EPG Sources) : {path}. Associez les chaînes dans Settings → Channels.",
            ["epg.nextpvrSourceManual"] = "Source XMLTV non inscrite dans NextPVR. Ajoutez-la dans Settings → Guide → EPG Sources → Add XMLTV Channel Lineup : {path}, puis associez les chaînes dans Settings → Channels.",
            ["epg.save"] = "Enregistrer",
            ["epg.saveLocal"] = "Enregistrer le guide local",
            ["epg.saveGracenote"] = "Enregistrer",
            ["epg.saving"] = "Enregistrement et préparation du guide…",
            ["epg.saved"] = "Configuration enregistrée.",
            ["epg.savedAuto"] = "Configuration enregistrée. Téléchargement du guide en cours…",
            ["epg.needPostal"] = "Saisissez un code postal canadien.",
            ["epg.needGracenotePostal"] = "Saisissez un code postal ou ZIP pour Gracenote.",
            ["epg.needGracenoteCredentials"] = "Saisissez le nom du compte et le mot de passe ensemble.",
            ["epg.needReception"] = "Choisissez un type de réception.",
            ["epg.needLineup"] = "Choisissez un fournisseur / lineup TVTV.",
            ["epg.statusTitle"] = "État du guide",
            ["epg.statusSource"] = "Source",
            ["epg.statusLineup"] = "Fournisseur / lineup",
            ["epg.statusZone"] = "Zone",
            ["epg.statusChannels"] = "Chaînes",
            ["epg.statusDuration"] = "Durée",
            ["epg.statusDownloadTime"] = "Temps de téléchargement",
            ["epg.downloadedIn"] = "téléchargé en {time}",
            ["epg.durationValue"] = "{days} j (détails : {detail} j)",
            ["epg.durationDays"] = "{days} j",
            ["epg.includedChannels"] = "Chaînes incluses",
            ["epg.includedAvailable"] = "{count} disponibles",
            ["epg.includedActive"] = "{count} actives NextPVR",
            ["epg.includedUnknown"] = "{count} sélectionnées (total actif indisponible)",
            ["epg.statusProgrammes"] = "Émissions",
            ["epg.statusPeriod"] = "Période couverte",
            ["epg.statusUpdated"] = "Dernière mise à jour",
            ["epg.statusNever"] = "Jamais",
            ["epg.statusSize"] = "Taille",
            ["epg.statusEmpty"] = "Aucun guide disponible. Activez une source, enregistrez les paramètres, puis cliquez sur « Actualiser le guide ».",
            ["epg.statusReady"] = "Guide prêt à être utilisé par NextPVR.",
            ["epg.statusDownloading"] = "Téléchargement du guide…",
            ["epg.progressDownloaded"] = "{size} téléchargés",
            ["epg.progressDuration"] = "Durée : {days} j (détails : {detail} j)",
            ["epg.progressElapsed"] = "Temps écoulé : {time}",
            ["epg.statusDownloaded"] = "Guide téléchargé.",
            ["epg.localImport"] = "Importer un guide JSON local",
            ["epg.importHint"] = "Importer un JSON local de chaînes et émissions pour générer un XMLTV. Aucun téléchargement depuis un fournisseur n’est effectué.",
            ["epg.gracenoteImportTitle"] = "Importer un XMLTV Gracenote",
            ["epg.gracenoteHint"] = "Le portail génère automatiquement le XMLTV Gracenote et permet aussi d’importer un fichier manuellement.",
            ["epg.file"] = "Fichier JSON local",
            ["epg.gracenoteFile"] = "Fichier XMLTV Gracenote",
            ["epg.chooseFile"] = "Choisir un fichier",
            ["epg.noFile"] = "Aucun fichier sélectionné",
            ["epg.import"] = "Convertir en XMLTV",
            ["epg.gracenoteImport"] = "Importer XMLTV",
            ["epg.importing"] = "Conversion du fichier local…",
            ["epg.imported"] = "XMLTV créé à partir des données locales.",
            ["epg.gracenoteImporting"] = "Importation du XMLTV Gracenote…",
            ["epg.gracenoteImported"] = "XMLTV Gracenote importé.",
            ["epg.download"] = "Télécharger XMLTV",
        ["epg.refresh"] = "Actualiser le guide",
        ["epg.refreshConfirm"] = "Lancer une acquisition avec les paramètres enregistrés ?",
        ["epg.refreshStarting"] = "Démarrage de l'acquisition…",
        ["epg.refreshStarted"] = "Acquisition démarrée.",
        ["epg.refreshFailed"] = "Impossible de démarrer l'acquisition.",
            ["epg.tooLarge"] = "Fichier trop volumineux (maximum 2 Mo).",
            ["epg.autoUpdateTitle"] = "Mise à jour automatique du guide",
            ["epg.autoUpdateTime"] = "Heure :",
            ["epg.autoUpdateHint"] = "Horaire quotidien propre à ce guide (facultatif).",
            ["unit.b"] = "o",
            ["unit.kb"] = "Ko",
            ["unit.mb"] = "Mo",
            ["unit.gb"] = "Go",
            ["common.serverUnreachable"] = "Serveur injoignable",

            // HTTP errors
            ["http.tooLarge"] = "Contenu trop volumineux",
            ["http.aborted"] = "Requête interrompue",
            ["http.invalidJson"] = "JSON invalide",
            ["http.csrfMissing"] = "Requête refusée (en-tête de protection manquant)",
            ["http.badOrigin"] = "Origine non autorisée",
            ["http.authRequired"] = "Authentification requise (session NextPVR)",
            ["http.readOnly"] = "Portail en lecture seule : les modifications sont désactivées",
            ["error.internal"] = "Erreur interne du serveur",
            ["error.unknownEndpoint"] = "Endpoint inconnu",
            ["error.methodNotAllowed"] = "Méthode non autorisée",

            // Library
            ["library.showsInaccessible"] = "Dossier media/shows inaccessible ({dir}) : {code}",
            ["library.unknownFilter"] = "Filtre inconnu",
            ["library.unknownSort"] = "Tri inconnu",
            ["library.showNotFound"] = "Œuvre introuvable",
            ["library.catalogReadError"] = "Lecture impossible",
            ["library.invalidArtKind"] = "Type d’artwork invalide",
            ["library.imageNotFound"] = "Image introuvable",
            ["library.cacheCleared"] = "Cache vidé ({files} fichier{s} supprimé{s})",
            ["library.cacheEmpty"] = "Cache déjà vide (0 fichier)",

            // Util
            ["util.catalogEmpty"] = "Fichier vide",
            ["util.catalogBadTags"] = "Balises <Catalog> manquantes ou fichier tronqué",
            ["util.catalogNoVersion"] = "<Version> manquante",
            ["util.convertFailed"] = "Impossible de convertir cette image en JPEG (fichier corrompu ou format non pris en charge)",

            // Mutations
            ["mut.invalidKind"] = "Type d’artwork invalide",
            ["mut.fileTooLarge"] = "Fichier trop volumineux (max {mb} Mo)",
            ["mut.fileEmptyInvalid"] = "Fichier vide ou invalide",
            ["mut.formatUnrecognized"] = "Format non reconnu. Utilisez JPEG, PNG, WebP ou GIF.",
            ["mut.jpegUnreadable"] = "Image JPEG illisible ou corrompue",
            ["mut.catalogUnreadableWarning"] = "Image enregistrée, mais catalog.xml est illisible et n’a pas été modifié.",
            ["mut.msgReplacedUrl"] = "Image remplacée depuis l’URL",
            ["mut.msgAddedUrl"] = "Image ajoutée depuis l’URL",
            ["mut.msgReplaced"] = "Image remplacée",
            ["mut.msgAdded"] = "Image ajoutée",
            ["mut.urlMissing"] = "URL manquante",
            ["mut.urlTooLong"] = "URL trop longue",
            ["mut.urlInvalid"] = "URL invalide (exemple : https://exemple.com/affiche.jpg)",
            ["mut.urlProtocol"] = "Seules les URL http:// et https:// sont acceptées",
            ["mut.downloadFailed"] = "Téléchargement impossible : {reason}",
            ["mut.redirectNoTarget"] = "Redirection distante sans destination",
            ["mut.tooManyRedirects"] = "Trop de redirections",
            ["mut.redirectInvalid"] = "Redirection distante invalide",
            ["mut.redirectProtocol"] = "Redirection vers un protocole non autorisé",
            ["mut.remoteStatus"] = "Le serveur distant a répondu {status}",
            ["mut.remoteTooLarge"] = "Image distante trop volumineuse (max {mb} Mo)",
            ["mut.downloadInterrupted"] = "Téléchargement interrompu : {reason}",
            ["mut.downloadedEmpty"] = "Fichier téléchargé vide",
            ["mut.notImage"] = "L’URL ne pointe pas vers une image reconnue (JPEG, PNG, WebP ou GIF)",
            ["mut.downloadedTooSmall"] = "Image téléchargée vide ou trop petite",
            ["mut.noImageToDelete"] = "Aucune image à supprimer pour ce type",
            ["mut.imageDeleted"] = "Image supprimée (sauvegarde créée)",
            ["mut.invalidAction"] = "Action invalide",
            ["mut.noCatalogToDelete"] = "Aucun catalog.xml à supprimer",
            ["mut.catalogDeleted"] = "catalog.xml supprimé — NextPVR le régénérera",
            ["mut.catalogExists"] = "Un catalog.xml existe déjà pour cette œuvre",
            ["mut.catalogCreated"] = "catalog.xml minimal créé",
            ["mut.noCatalogToFix"] = "Aucun catalog.xml à réparer",
            ["mut.catalogUnreadable"] = "catalog.xml est illisible. Supprimez-le pour que NextPVR le régénère.",
            ["mut.catalogFixed"] = "Catalog réparé ({count} modification{s})",
            ["mut.catalogAlreadyOk"] = "Catalog déjà cohérent",

            // TV guide suggestions
            ["grid.titleInvalid"] = "Titre invalide pour la recherche dans la grille TV",
            ["grid.invalidUrl"] = "URL d’image de la grille TV invalide",
            ["grid.unavailable"] = "Grille TV indisponible (npvr.db3 absent ou illisible)",

            // TVTV.ca & Gracenote artwork sources
            ["tvtv.titleInvalid"] = "Titre invalide pour la recherche TVTV.ca",
            ["tvtv.invalidUrl"] = "URL d’image TVTV.ca invalide",
            ["tvtv.unavailable"] = "Guide XMLTV TVTV.ca absent ou illisible",
            ["tvtv.serviceUnavailable"] = "TVTV.ca est configuré, mais les données du guide sont temporairement indisponibles.",
            ["tvtvArtwork.titleInvalid"] = "Titre invalide pour la recherche TVTV.ca",
            ["tvtvArtwork.invalidUrl"] = "URL d’image TVTV.ca invalide",
            ["tvtvArtwork.unavailable"] = "Guide XMLTV TVTV.ca absent ou illisible",

            // Gracenote artwork source
            ["gracenoteArtwork.titleInvalid"] = "Titre invalide pour la recherche Gracenote",
            ["gracenoteArtwork.invalidUrl"] = "URL d’image Gracenote invalide",

            // NextPVR artwork plugins (Schedules Direct, TMDB, TheTVDB, TVmaze, FanArt.tv)
            ["nextpvr.titleInvalid"] = "Titre invalide pour la recherche des sources NextPVR",
            ["nextpvr.invalidUrl"] = "URL d’image NextPVR invalide",
            ["nextpvr.unavailable"] = "Sources d’artwork NextPVR indisponibles (service local ou configuration inaccessible)",
            ["gracenoteArtwork.unavailable"] = "Guide XMLTV Gracenote absent ou illisible",

            // Backup listing, restore and delete
            ["backup.invalidName"] = "Nom de sauvegarde invalide",
            ["backup.notFound"] = "Sauvegarde introuvable",
            ["backup.invalidManifest"] = "Manifeste de sauvegarde invalide ou incomplet",
            ["backup.restored"] = "Sauvegarde restaurée (sauvegarde préalable créée)",
            ["backup.deleted"] = "Sauvegarde supprimée définitivement",

            // Network reasons
            ["net.timeout25"] = "délai dépassé (25 s)",
            ["net.timeout"] = "délai dépassé",
            ["net.badPort"] = "port non autorisé",
            ["net.refused"] = "connexion refusée",
            ["net.notFound"] = "hôte introuvable",
            ["net.reset"] = "connexion réinitialisée",
            ["net.dnsTemp"] = "DNS temporairement indisponible",
            ["net.hostUnreachable"] = "hôte injoignable",
            ["net.netUnreachable"] = "réseau injoignable",
            ["net.certExpired"] = "certificat TLS expiré",
            ["net.certSelfSigned"] = "certificat TLS auto-signé",
            ["net.certInvalid"] = "certificat TLS invalide",
            ["net.certAltName"] = "certificat TLS ne correspondant pas à l’hôte",
            ["net.generic"] = "erreur réseau",
        },
        ["en"] = new(StringComparer.Ordinal)
        {
            // Logs
            ["log.bytes"] = "bytes",
            ["log.lastFileDeleted"] = "(last file deleted)",
            ["log.moduleLoaded"] = "Artwork Portal module v{version} loaded inside NextPVR (catalog 1.2)",
            ["log.userDataDir"] = "NextPVR user data: {dir}",
            ["log.showsDir"] = "media/shows      : {dir}",
            ["log.thumbsDir"] = "thumbs           : {dir}",
            ["log.backupDir"] = "backups          : {dir}",
            ["log.cacheDir"] = "cache            : {dir}",
            ["log.containerShows"] = "containerShows   : {dir}",
            ["log.nextpvrUrl"] = "NextPVR link     : {url}",
            ["log.themeEnabled"] = "NextPVR theme    : enabled (Artwork Portal palette)",
            ["log.themeDisabled"] = "NextPVR theme    : disabled (original theme)",
            ["log.themeSelected"] = "NextPVR theme    : {theme} (selected in Settings)",
            ["log.readOnlyEnabled"] = "read-only mode  : enabled (all writes disabled)",
            ["log.readOnlyDisabled"] = "read-only mode  : disabled",

            // Settings theme switch
            ["theme.menuLabel"] = "Theme",
            ["theme.heading"] = "NextPVR interface theme",
            ["theme.description"] = "Choose how NextPVR's web interface looks. The Artwork Portal theme is used by default.",
            ["theme.artworkTitle"] = "Artwork Portal",
            ["theme.artworkDesc"] = "Navy and amber palette from the Artwork portal (default).",
            ["theme.originalTitle"] = "NextPVR original",
            ["theme.originalDesc"] = "NextPVR's original Cyborg theme.",
            ["theme.envForced"] = "The original theme is forced by the NPVR_THEME environment variable; this choice is locked.",
            ["theme.saveError"] = "Could not save the theme. Please try again.",
            ["theme.invalid"] = "Unknown theme",

            // NextPVR Guide page: button opening the portal EPG dialog and embedded EPG panel.
            ["epg.open"] = "TV guide (EPG)",
            ["epg.enable"] = "Enable downloads for this source",
            ["epg.enableHint"] = "This setting applies only to the selected source. To enable both guides, save each source separately.",
            ["epg.source"] = "Guide source",
            ["epg.sourceTvtv"] = "TVTV.ca (automatic)",
            ["epg.sourceGracenote"] = "Gracenote (automatic, zap2xml)",
            ["epg.sourceLocal"] = "Local file (JSON)",
            ["epg.independentGuideHint"] = "Configure TVTV.ca and Gracenote separately. Each active guide downloads independently.",
            ["epg.channelMappingHint"] = "Guides are downloaded in full. Active NextPVR channels without a mapping are associated automatically when a match is found; existing mappings are left unchanged.",
            ["epg.activeSources"] = "Active guides",
            ["epg.active"] = "Active",
            ["epg.inactive"] = "Inactive",
            ["epg.autoMapping"] = "Active channel association",
            ["epg.autoMappingStatus"] = "Active channels: {active} · without an association: {unmapped} (existing mappings are preserved).",
            ["epg.autoMappingUnavailable"] = "NextPVR database not found.",
            ["epg.postal"] = "Canadian postal code",
            ["epg.country"] = "Country",
            ["epg.countryCanada"] = "Canada",
            ["epg.countryUsa"] = "United States",
            ["epg.gracenotePostal"] = "Postal code / ZIP",
            ["epg.gracenoteUsername"] = "Gracenote / zap2xml account",
            ["epg.gracenotePassword"] = "Password",
            ["epg.gracenoteAccountHint"] = "Enter both credentials to replace the server account. Leave both blank to keep the current configuration.",
            ["epg.gracenoteDays"] = "Gracenote guide duration",
            ["epg.gracenoteDetailDays"] = "Enriched details (days)",
            ["epg.oneDay"] = "1 day",
            ["epg.twoDays"] = "2 days",
            ["epg.threeDays"] = "3 days",
            ["epg.sevenDays"] = "7 days",
            ["epg.tenDays"] = "10 days",
            ["epg.fourteenDays"] = "14 days",
            ["epg.showSchedulesDirect"] = "Show Schedules Direct",
            ["epg.channelMode"] = "Channels to include",
            ["epg.channelModeActive"] = "Active NextPVR channels (default)",
            ["epg.channelModeAll"] = "All channels",
            ["epg.channelModeSelected"] = "Selected channels only",
            ["epg.activeChannelsSelected"] = "{count} active NextPVR channels match this guide.",
            ["epg.activeChannelsNoMatch"] = "No active NextPVR channels match this guide.",
            ["epg.activeChannelsError"] = "Could not load active NextPVR channels.",
            ["epg.loadChannels"] = "Load channel list",
            ["epg.selectAllChannels"] = "Select all",
            ["epg.clearChannels"] = "Deselect all",
            ["epg.channelFilter"] = "Filter channels",
            ["epg.channelFilterPlaceholder"] = "Name, number, or TVTV / Gracenote ID",
            ["epg.channelSummary"] = "{shown} shown / {total} channels · {selected} selected",
            ["epg.hideUnselected"] = "Hide unselected",
            ["epg.showUnselected"] = "Show unselected",
            ["epg.invalidLogo"] = "Invalid logo URL",
            ["epg.phase.tvtv.preparing"] = "Preparing the TVTV guide…",
            ["epg.phase.tvtv.downloading"] = "Downloading the TVTV guide…",
            ["epg.phase.tvtv.metadata"] = "Preparing TVTV metadata…",
            ["epg.phase.tvtv.fetchingMetadata"] = "Fetching TVTV metadata…",
            ["epg.phase.tvtv.fetchingEpisodes"] = "Fetching TVTV episodes…",
            ["epg.phase.tvtv.converting"] = "Converting the XMLTV guide…",
            ["epg.phase.tvtv.upToDate"] = "Guide up to date",
            ["epg.phase.tvtv.cancelled"] = "Download cancelled",
            ["epg.phase.tvtv.error"] = "Download error",
            ["epg.phase.tvtv.available"] = "Guide available",
            ["epg.phase.tvtv.none"] = "No guide downloaded",
            ["epg.error.tvtv.timeout"] = "TVTV.ca did not respond in time.",
            ["epg.error.tvtv.join"] = "Unable to reach TVTV.ca ({reason}).",
            ["epg.error.tvtv.format"] = "Invalid TVTV response: {reason}",
            ["epg.error.tvtv.tooLarge"] = "TVTV guide too large (192 MB limit).",
            ["epg.error.tvtv.disk"] = "Unable to write the TVTV guide to disk.",
            ["epg.error.tvtv.failed"] = "TVTV.ca guide download failed.",
            ["epg.phase.gracenote.starting"] = "Downloading the Gracenote guide…",
            ["epg.phase.gracenote.configIncomplete"] = "Gracenote configuration incomplete",
            ["epg.phase.gracenote.cancelled"] = "Download cancelled",
            ["epg.phase.gracenote.upToDate"] = "Gracenote guide up to date",
            ["epg.phase.gracenote.available"] = "Guide available",
            ["epg.phase.gracenote.none"] = "No guide generated",
            ["epg.phase.gracenote.failed"] = "Gracenote download failed",
            ["epg.error.gracenote.timeout"] = "The Gracenote download exceeded 90 minutes.",
            ["epg.error.gracenote.rateLimit"] = "Gracenote is currently rate limiting requests (HTTP 429). The previous guide is kept. Try again after the indicated delay.",
            ["epg.error.gracenote.incomplete"] = "The Gracenote download is incomplete. The previous guide is kept.",
            ["epg.error.gracenote.pipeline"] = "The zap2xml pipeline failed (code {code}). Check its log.",
            ["epg.error.gracenote.noXml"] = "The zap2xml pipeline did not produce an XMLTV file.",
            ["epg.error.gracenote.validationTimeout"] = "Gracenote XMLTV validation exceeded the 90-minute global timeout.",
            ["epg.error.gracenote.cancelled"] = "Gracenote download cancelled.",
            ["epg.error.gracenote.validation"] = "Perl XMLTV validation failed: {detail}",
            ["epg.error.gracenote.missingFile"] = "Required file for Gracenote acquisition not found: {file}.",
            ["epg.error.gracenote.failed"] = "Gracenote download failed: {reason}",
            ["epg.error.gracenote.launch"] = "Unable to start the Gracenote pipeline.",
            ["epg.error.gracenote.noChannel"] = "No Gracenote channel selected.",
            ["epg.error.gracenote.databaseMissing"] = "NextPVR database not found for Gracenote filtering.",
            ["epg.error.gracenote.noActiveChannel"] = "No active channel associated with Gracenote. Download cancelled.",
            ["epg.error.gracenote.invalidId"] = "Invalid Gracenote identifier: {reason}",
            ["epg.error.gracenote.credentials"] = "Gracenote credentials file is invalid or incomplete.",
            ["epg.error.gracenote.tooLarge"] = "Gracenote guide exceeds the 192 MB limit.",
            ["epg.error.gracenote.invalidXml"] = "The zap2xml pipeline did not produce a valid XMLTV document.",
            ["epg.error.refreshTvtvDisabled"] = "TVTV.ca is disabled.",
            ["epg.error.refreshTvtvStart"] = "TVTV.ca download already running or incomplete configuration.",
            ["epg.error.refreshGracenoteDisabled"] = "Gracenote is disabled.",
            ["epg.error.refreshGracenoteStart"] = "Gracenote download already running or incomplete configuration.",
            ["epg.error.refreshSource"] = "This source cannot be downloaded.",
            ["epg.phase.local.available"] = "Guide available",
            ["epg.phase.local.none"] = "No guide imported",
            ["epg.channelsRemoteOnly"] = "Channel selection is available for TVTV.ca and Gracenote.",
            ["epg.channelsLoading"] = "Loading channel list…",
            ["epg.channelsLoaded"] = "{count} channels loaded.",
            ["epg.channelsEmpty"] = "No channels found in the guide.",
            ["epg.channelsNeedGuide"] = "No guide is available. Download a full guide first to load the channel list.",
            ["epg.needSelectedChannels"] = "Select at least one channel or choose “All channels”.",
            ["epg.sessionRequired"] = "The portal cannot access the current NextPVR session. Sign in in the new tab, then refresh this page.",
            ["epg.sessionSignIn"] = "Open portal sign-in",
            ["epg.reception"] = "Reception type",
            ["epg.choose"] = "Choose…",
            ["epg.antenna"] = "Antenna",
            ["epg.cable"] = "Cable",
            ["epg.satellite"] = "Satellite",
            ["epg.lineup"] = "TVTV provider / lineup",
            ["epg.lineupEmpty"] = "Enter a postal code and reception type…",
            ["epg.lineupChoose"] = "Choose a provider…",
            ["epg.lineupChooseHint"] = "Several providers are available: choose yours.",
            ["epg.lineupHint"] = "The lineup is resolved automatically from the postal code and reception.",
            ["epg.lineupLoading"] = "Looking up TVTV providers…",
            ["epg.lineupReady"] = "Selected lineup: {id}",
            ["epg.lineupNone"] = "No TVTV provider found for this postal code.",
            ["epg.lineupOffline"] = "Provider list unavailable: saved lineup kept.",
            ["epg.tvtvHint"] = "The TVTV.ca guide (~14 days) is downloaded with Refresh guide (or automatically at the configured schedule). Existing TVTV channel IDs are preserved.",
            ["epg.nextpvrSourceChecking"] = "Checking the XMLTV source in NextPVR…",
            ["epg.nextpvrSourcePresent"] = "XMLTV source registered in NextPVR (Settings → Guide → EPG Sources): {path}",
            ["epg.nextpvrSourceAdded"] = "XMLTV source automatically added to NextPVR (Settings → Guide → EPG Sources): {path}. Map channels in Settings → Channels.",
            ["epg.nextpvrSourceManual"] = "XMLTV source is not registered in NextPVR. Add it in Settings → Guide → EPG Sources → Add XMLTV Channel Lineup: {path}, then map channels in Settings → Channels.",
            ["epg.save"] = "Save",
            ["epg.saveLocal"] = "Save local guide",
            ["epg.saveGracenote"] = "Save",
            ["epg.saving"] = "Saving and preparing the guide…",
            ["epg.saved"] = "Configuration saved.",
            ["epg.savedAuto"] = "Configuration saved. Downloading the guide…",
            ["epg.needPostal"] = "Enter a Canadian postal code.",
            ["epg.needGracenotePostal"] = "Enter a postal code or ZIP code for Gracenote.",
            ["epg.needGracenoteCredentials"] = "Enter the account name and password together.",
            ["epg.needReception"] = "Choose a reception type.",
            ["epg.needLineup"] = "Choose a TVTV provider / lineup.",
            ["epg.statusTitle"] = "Guide status",
            ["epg.statusSource"] = "Source",
            ["epg.statusLineup"] = "Provider / lineup",
            ["epg.statusZone"] = "Area",
            ["epg.statusChannels"] = "Channels",
            ["epg.statusDuration"] = "Duration",
            ["epg.statusDownloadTime"] = "Download time",
            ["epg.downloadedIn"] = "downloaded in {time}",
            ["epg.durationValue"] = "{days} d (details: {detail} d)",
            ["epg.durationDays"] = "{days} d",
            ["epg.includedChannels"] = "Channels included",
            ["epg.includedAvailable"] = "{count} available",
            ["epg.includedActive"] = "{count} active NextPVR",
            ["epg.includedUnknown"] = "{count} selected (active total unavailable)",
            ["epg.statusProgrammes"] = "Programmes",
            ["epg.statusPeriod"] = "Coverage",
            ["epg.statusUpdated"] = "Last updated",
            ["epg.statusNever"] = "Never",
            ["epg.statusSize"] = "Size",
            ["epg.statusEmpty"] = "No guide available. Enable a source, save the settings, then click “Refresh guide”.",
            ["epg.statusReady"] = "Guide ready for NextPVR.",
            ["epg.statusDownloading"] = "Downloading the guide…",
            ["epg.progressDownloaded"] = "{size} downloaded",
            ["epg.progressDuration"] = "Duration: {days} d (details: {detail} d)",
            ["epg.progressElapsed"] = "Elapsed: {time}",
            ["epg.statusDownloaded"] = "Guide downloaded.",
            ["epg.localImport"] = "Import a local JSON guide",
            ["epg.importHint"] = "Import a local JSON file of channels and programmes to generate XMLTV. No provider download is performed.",
            ["epg.gracenoteImportTitle"] = "Import Gracenote XMLTV",
            ["epg.gracenoteHint"] = "The portal generates Gracenote XMLTV automatically and also allows manual XMLTV import.",
            ["epg.file"] = "Local JSON file",
            ["epg.gracenoteFile"] = "Gracenote XMLTV file",
            ["epg.chooseFile"] = "Choose file",
            ["epg.noFile"] = "No file selected",
            ["epg.import"] = "Convert to XMLTV",
            ["epg.gracenoteImport"] = "Import XMLTV",
            ["epg.importing"] = "Converting local file…",
            ["epg.imported"] = "XMLTV generated from local data.",
            ["epg.gracenoteImporting"] = "Importing Gracenote XMLTV…",
            ["epg.gracenoteImported"] = "Gracenote XMLTV imported.",
            ["epg.download"] = "Download XMLTV",
        ["epg.refresh"] = "Refresh guide",
        ["epg.refreshConfirm"] = "Start a download using the saved settings?",
        ["epg.refreshStarting"] = "Starting download…",
        ["epg.refreshStarted"] = "Download started.",
        ["epg.refreshFailed"] = "Unable to start download.",
            ["epg.tooLarge"] = "File too large (2 MB maximum).",
            ["epg.autoUpdateTitle"] = "Automatic EPG Update",
            ["epg.autoUpdateTime"] = "Time:",
            ["epg.autoUpdateHint"] = "Daily schedule for this guide only (optional).",
            ["unit.b"] = "B",
            ["unit.kb"] = "KB",
            ["unit.mb"] = "MB",
            ["unit.gb"] = "GB",
            ["common.serverUnreachable"] = "Server unreachable",

            // HTTP errors
            ["http.tooLarge"] = "Request body too large",
            ["http.aborted"] = "Request aborted",
            ["http.invalidJson"] = "Invalid JSON",
            ["http.csrfMissing"] = "Request refused (missing protection header)",
            ["http.badOrigin"] = "Origin not allowed",
            ["http.authRequired"] = "Authentication required (NextPVR session)",
            ["http.readOnly"] = "Portal is in read-only mode: changes are disabled",
            ["error.internal"] = "Internal server error",
            ["error.unknownEndpoint"] = "Unknown endpoint",
            ["error.methodNotAllowed"] = "Method not allowed",

            // Library
            ["library.showsInaccessible"] = "media/shows folder inaccessible ({dir}): {code}",
            ["library.unknownFilter"] = "Unknown filter",
            ["library.unknownSort"] = "Unknown sort",
            ["library.showNotFound"] = "Show not found",
            ["library.catalogReadError"] = "Unable to read",
            ["library.invalidArtKind"] = "Invalid artwork type",
            ["library.imageNotFound"] = "Image not found",
            ["library.cacheCleared"] = "Cache cleared ({files} file{s} deleted)",
            ["library.cacheEmpty"] = "Cache already empty (0 files)",

            // Util
            ["util.catalogEmpty"] = "Empty file",
            ["util.catalogBadTags"] = "Missing <Catalog> tags or truncated file",
            ["util.catalogNoVersion"] = "Missing <Version>",
            ["util.convertFailed"] = "Unable to convert this image to JPEG (corrupted file or unsupported format)",

            // Mutations
            ["mut.invalidKind"] = "Invalid artwork type",
            ["mut.fileTooLarge"] = "File too large (max {mb} MB)",
            ["mut.fileEmptyInvalid"] = "Empty or invalid file",
            ["mut.formatUnrecognized"] = "Unrecognized format. Use JPEG, PNG, WebP or GIF.",
            ["mut.jpegUnreadable"] = "Unreadable or corrupted JPEG image",
            ["mut.catalogUnreadableWarning"] = "Image saved, but catalog.xml is unreadable and was not modified.",
            ["mut.msgReplacedUrl"] = "Image replaced from URL",
            ["mut.msgAddedUrl"] = "Image added from URL",
            ["mut.msgReplaced"] = "Image replaced",
            ["mut.msgAdded"] = "Image added",
            ["mut.urlMissing"] = "Missing URL",
            ["mut.urlTooLong"] = "URL too long",
            ["mut.urlInvalid"] = "Invalid URL (example: https://example.com/poster.jpg)",
            ["mut.urlProtocol"] = "Only http:// and https:// URLs are accepted",
            ["mut.downloadFailed"] = "Download failed: {reason}",
            ["mut.redirectNoTarget"] = "Remote redirect without a destination",
            ["mut.tooManyRedirects"] = "Too many redirects",
            ["mut.redirectInvalid"] = "Invalid remote redirect",
            ["mut.redirectProtocol"] = "Redirect to a disallowed protocol",
            ["mut.remoteStatus"] = "Remote server responded {status}",
            ["mut.remoteTooLarge"] = "Remote image too large (max {mb} MB)",
            ["mut.downloadInterrupted"] = "Download interrupted: {reason}",
            ["mut.downloadedEmpty"] = "Downloaded file is empty",
            ["mut.notImage"] = "The URL does not point to a recognized image (JPEG, PNG, WebP or GIF)",
            ["mut.downloadedTooSmall"] = "Downloaded image is empty or too small",
            ["mut.noImageToDelete"] = "No image to delete for this type",
            ["mut.imageDeleted"] = "Image deleted (backup created)",
            ["mut.invalidAction"] = "Invalid action",
            ["mut.noCatalogToDelete"] = "No catalog.xml to delete",
            ["mut.catalogDeleted"] = "catalog.xml deleted — NextPVR will regenerate it",
            ["mut.catalogExists"] = "A catalog.xml already exists for this show",
            ["mut.catalogCreated"] = "Minimal catalog.xml created",
            ["mut.noCatalogToFix"] = "No catalog.xml to repair",
            ["mut.catalogUnreadable"] = "catalog.xml is unreadable. Delete it so NextPVR can regenerate it.",
            ["mut.catalogFixed"] = "Catalog repaired ({count} change{s})",
            ["mut.catalogAlreadyOk"] = "Catalog already consistent",

            // TV guide suggestions
            ["grid.titleInvalid"] = "Invalid title for TV guide search",
            ["grid.invalidUrl"] = "Invalid TV guide image URL",
            ["grid.unavailable"] = "TV guide unavailable (npvr.db3 missing or unreadable)",

            // TVTV.ca & Gracenote artwork sources
            ["tvtv.titleInvalid"] = "Invalid title for TVTV.ca search",
            ["tvtv.invalidUrl"] = "Invalid TVTV.ca image URL",
            ["tvtv.unavailable"] = "TVTV.ca XMLTV guide is missing or unreadable",
            ["tvtv.serviceUnavailable"] = "TVTV.ca is configured, but guide data is temporarily unavailable.",
            ["tvtvArtwork.titleInvalid"] = "Invalid title for TVTV.ca artwork search",
            ["tvtvArtwork.invalidUrl"] = "Invalid TVTV.ca artwork URL",
            ["tvtvArtwork.unavailable"] = "TVTV.ca XMLTV guide is missing or unreadable",

            // Gracenote artwork source
            ["gracenoteArtwork.titleInvalid"] = "Invalid title for Gracenote artwork search",
            ["gracenoteArtwork.invalidUrl"] = "Invalid Gracenote artwork URL",

            // NextPVR artwork plugins (Schedules Direct, TMDB, TheTVDB, TVmaze, FanArt.tv)
            ["nextpvr.titleInvalid"] = "Invalid title for NextPVR artwork sources search",
            ["nextpvr.invalidUrl"] = "Invalid NextPVR artwork image URL",
            ["nextpvr.unavailable"] = "NextPVR artwork sources unavailable (local service or configuration unreachable)",
            ["gracenoteArtwork.unavailable"] = "Gracenote XMLTV guide is missing or unreadable",

            // Backup listing, restore and delete
            ["backup.invalidName"] = "Invalid backup name",
            ["backup.notFound"] = "Backup not found",
            ["backup.invalidManifest"] = "Backup manifest is invalid or incomplete",
            ["backup.restored"] = "Backup restored (pre-restore backup created)",
            ["backup.deleted"] = "Backup permanently deleted",

            // Network reasons
            ["net.timeout25"] = "timed out (25 s)",
            ["net.timeout"] = "timed out",
            ["net.badPort"] = "port not allowed",
            ["net.refused"] = "connection refused",
            ["net.notFound"] = "host not found",
            ["net.reset"] = "connection reset",
            ["net.dnsTemp"] = "DNS temporarily unavailable",
            ["net.hostUnreachable"] = "host unreachable",
            ["net.netUnreachable"] = "network unreachable",
            ["net.certExpired"] = "expired TLS certificate",
            ["net.certSelfSigned"] = "self-signed TLS certificate",
            ["net.certInvalid"] = "invalid TLS certificate",
            ["net.certAltName"] = "TLS certificate does not match host",
            ["net.generic"] = "network error",
        },
    };

    private static readonly Regex VarPattern = new(@"\{(\w+)\}", RegexOptions.Compiled);

    public static string? Normalize(string? raw)
    {
        var s = (raw ?? string.Empty).Trim().ToLowerInvariant();
        if (s.StartsWith("en", StringComparison.Ordinal)) return "en";
        if (s.StartsWith("fr", StringComparison.Ordinal)) return "fr";
        return null;
    }

    public static string ResolveSystem()
    {
        return Normalize(Environment.GetEnvironmentVariable("PORTAL_LANG"))
            ?? Normalize(Environment.GetEnvironmentVariable("LC_ALL"))
            ?? Normalize(Environment.GetEnvironmentVariable("LC_MESSAGES"))
            ?? Normalize(Environment.GetEnvironmentVariable("LANG"))
            ?? "en";
    }

    public static string ResolveRequest(HttpContext ctx)
    {
        var explicitLang = Normalize(ctx.Request.Headers["X-Portal-Lang"].ToString());
        if (explicitLang != null) return explicitLang;
        var accept = ctx.Request.Headers.AcceptLanguage.ToString();
        if (!string.IsNullOrWhiteSpace(accept))
        {
            foreach (var part in accept.Split(','))
            {
                var token = part.Split(';')[0].Trim();
                var lang = Normalize(token);
                if (lang != null) return lang;
            }
        }
        return DefaultLang;
    }

    public static string CurrentLang => Current.Value ?? DefaultLang;

    public static IDisposable UseLanguage(string lang)
    {
        var prev = Current.Value;
        Current.Value = Normalize(lang) ?? DefaultLang;
        return new Scope(prev);
    }

    private sealed class Scope : IDisposable
    {
        private readonly string? _previous;
        public Scope(string? previous) => _previous = previous;
        public void Dispose() => Current.Value = _previous;
    }

    public static string T(string key, IReadOnlyDictionary<string, object?>? vars = null)
        => Translate(CurrentLang, key, vars);

    public static string Translate(string lang, string key, IReadOnlyDictionary<string, object?>? vars = null)
    {
        var table = Messages.TryGetValue(lang, out var l) ? l : Messages["en"];
        if (!table.TryGetValue(key, out var template))
        {
            if (!Messages["en"].TryGetValue(key, out template)
                && !Messages["fr"].TryGetValue(key, out template))
            {
                return key;
            }
        }
        if (vars == null || vars.Count == 0) return template;
        return VarPattern.Replace(template, m =>
        {
            var k = m.Groups[1].Value;
            return vars.TryGetValue(k, out var value) && value != null ? Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? m.Value : m.Value;
        });
    }

    public static Dictionary<string, object?> Vars(params (string Key, object? Value)[] pairs)
    {
        var d = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (key, value) in pairs) d[key] = value;
        return d;
    }
}
