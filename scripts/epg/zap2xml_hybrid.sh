#!/bin/bash
#
# zap2xml_hybrid.sh - Pipeline unifié de génération du guide TV pour NextPVR
#
# Remplace et combine :
#   - zap2xml.sh                    (téléchargement + copie + gzip + refresh)
#   - zap2xml_reformat_exec.sh      (lanceur du reformatage)
#   - zap2xml_reformat_new.sh       (reformatage bash très lent)
#   - cleanup_cache.sh              (nettoyage du cache)
#   - epg_nextpvr_update.sh         (demande de rechargement à NextPVR)
#
# Le reformatage XML est confié à epg_postprocess_v2.pl (Perl, une passe).
# Les scripts d'origine ne sont pas modifiés.
#
# Version hybride (zap2xml_hybrid.pl) :
#   - reprend zap2xml.pl et remplace le résumé tronqué du grid par le
#     synopsis complet de l'épisode (upcomingEpisodeTab.synopsis), la même
#     donnée que celle affichée par TVTV.ca ;
#   - ajoute les balises <audio> stéréo / DVS fournies par TMS ;
#   - ajoute <video><quality>HDTV</quality></video> quand TMS indique HD ;
#   - conserve tout le pipeline v2 (post-traitement, publication, NextPVR).
#
# Utilisation :
#   ./zap2xml_hybrid.sh                  Pipeline complet (défaut)
#   ./zap2xml_hybrid.sh --no-update      Tout sauf le rechargement NextPVR
#   ./zap2xml_hybrid.sh --no-publish     Ne pas copier vers le dossier web
#   ./zap2xml_hybrid.sh --no-cleanup     Ne pas nettoyer le cache
#   ./zap2xml_hybrid.sh --no-download    Retraiter le XML existant
#   ./zap2xml_hybrid.sh --update-only    Seulement demander le refresh NextPVR
#   ./zap2xml_hybrid.sh --reset-epg      Vider puis recharger complètement l'EPG
#                                    NextPVR (opération exceptionnelle)
#   ./zap2xml_hybrid.sh --verbose        Afficher la progression de zap2xml
#   ./zap2xml_hybrid.sh --help
#
# Les chemins et paramètres peuvent être surchargés par variables
# d'environnement (voir la section Configuration ci-dessous).
#
# Compatible macOS / bash 3.2.
#

set -u
set -o pipefail

# ---------------------------------------------------------------------------
# Configuration (surchargable par l'environnement)
# ---------------------------------------------------------------------------

SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd -P)"
TEST_ROOT="${TEST_ROOT:-$(cd "$SCRIPT_DIR/../.." && pwd -P)}"

BASE_DIR="${BASE_DIR:-$SCRIPT_DIR}"
CACHE_DIR="${CACHE_DIR:-$BASE_DIR/cache}"
CONFIG_FILE="${CONFIG_FILE:-$BASE_DIR/zap2xmlrc_v2}"
ZAP2XML="${ZAP2XML:-$BASE_DIR/zap2xml_hybrid.pl}"
POSTPROC="${POSTPROC:-$BASE_DIR/epg_postprocess_v2.pl}"
VALIDATOR="${VALIDATOR:-/opt/gracenote/validate_xmltv.pl}"
WORK_XML_EXPLICIT=0
[ -n "${WORK_XML:-}" ] && WORK_XML_EXPLICIT=1
WORK_XML="${WORK_XML:-$BASE_DIR/zap2xml_hybrid.xmltv}"

EPG_DIR="${EPG_DIR:-$BASE_DIR}"
EPG_NAME="${EPG_NAME:-epg.xml}"

NEXTPVR_URL="${NEXTPVR_URL:-}"
NEXTPVR_RETRIES="${NEXTPVR_RETRIES:-3}"
NEXTPVR_RETRY_DELAY="${NEXTPVR_RETRY_DELAY:-10}"
NEXTPVR_TIMEOUT="${NEXTPVR_TIMEOUT:-120}"
# Fichier de configuration NextPVR, utilisé pour lire PinMD5 et ouvrir une
# session API valide. Surchargeable si NextPVR tourne ailleurs.
NEXTPVR_CONFIG="${NEXTPVR_CONFIG:-$TEST_ROOT/nextpvr/config/config.xml}"
# Code PIN NextPVR en clair (facultatif). Si absent, PinMD5 est lu dans
# NEXTPVR_CONFIG. Le PIN par défaut de NextPVR est 0000.
NEXTPVR_PIN="${NEXTPVR_PIN:-}"
# Attendre la fin du rechargement après un --reset-epg (1/0).
NEXTPVR_WAIT="${NEXTPVR_WAIT:-1}"

# Badge « Live » dans NextPVR.
# NextPVR ne remplit jamais EPG_EVENT.significance pour une source XMLTV,
# même avec <live/> ou <category>Live</category>. On installe donc deux
# triggers SQLite qui mettent significance='Live' pour les programmes dont
# le genre contient exactement « Live ». Les triggers s'appliquent aussi aux
# mises à jour EPG déclenchées par NextPVR lui-même.
#   LIVE_SIGNIFICANCE=0        désactive complètement le mécanisme
#   LIVE_SIGNIFICANCE_WAIT=0   ne pas attendre la fin de l'import EPG
NPVR_DB="${NPVR_DB:-$TEST_ROOT/nextpvr/config/npvr.db3}"
LIVE_SIGNIFICANCE="${LIVE_SIGNIFICANCE:-1}"
LIVE_SIGNIFICANCE_WAIT="${LIVE_SIGNIFICANCE_WAIT:-300}"
case "$LIVE_SIGNIFICANCE" in
    1|yes|true|on) LIVE_SIGNIFICANCE=1 ;;
    *)             LIVE_SIGNIFICANCE=0 ;;
esac

# Pays Gracenote : CAN (Canada) ou USA (États-Unis).
# Variable absente : détection automatique par le moteur Perl.
if [ -n "${GRACENOTE_COUNTRY:-}" ]; then
    GRACENOTE_COUNTRY="$(printf '%s' "$GRACENOTE_COUNTRY" | tr '[:lower:]' '[:upper:]')"
    case "$GRACENOTE_COUNTRY" in
        CAN|USA)
            export GRACENOTE_COUNTRY
            ;;
        *)
            printf 'GRACENOTE_COUNTRY doit être CAN ou USA.\n' >&2
            exit 2
            ;;
    esac
fi

CACHE_DAYS="${CACHE_DAYS:-14}"
# Code de sortie dédié lorsque zap2xml_hybrid.pl interrompt l'acquisition
# après un HTTP 429 global (guide précédent conservé).
RATE_LIMIT_EXIT_CODE="${GRACENOTE_RATE_LIMIT_EXIT_CODE:-75}"
# Code de sortie dédié lorsque le téléchargement du guide est incomplet
# (chunk manquant, cache illisible): aucun XML partiel n'est publié.
INCOMPLETE_EXIT_CODE="${GRACENOTE_INCOMPLETE_EXIT_CODE:-76}"

# Âge maximal (en jours) des détails enrichis O<programme>.js.gz.
# Par défaut : 0 (jamais de renouvellement basé sur l'âge), comme le script autonome.
# Une valeur > 0 force le renouvellement des synopsis/casting après N jours.
# Les détails périmés sont renouvelés par le moteur Perl.
# L'ancien cache est conservé si le téléchargement ou le JSON échoue.
# Aucun fichier O* valide n'est supprimé avant son remplacement.
DETAILS_MAX_AGE_DAYS="${DETAILS_MAX_AGE_DAYS:-0}"
export DETAILS_MAX_AGE_DAYS

# Nombre de jours à demander au service Gracenote. Vide = utiliser zap2xmlrc.
GUIDE_DAYS="${GUIDE_DAYS:-}"
if [ -n "$GUIDE_DAYS" ] && ! [[ "$GUIDE_DAYS" =~ ^([1-9]|1[0-5])$ ]]; then
    printf 'GUIDE_DAYS doit être compris entre 1 et 15.\n' >&2
    exit 2
fi

# Options avancées de zap2xml :
#   INCLUDE_PROGRAM_ICONS=0  -> désactive -I (icônes des émissions)
#   INCLUDE_DETAILS=0        -> désactive -D (détails supplémentaires)
# Les deux sont à 1 par défaut pour conserver la qualité du guide actuel.
# Les désactiver réduit le nombre de requêtes, au prix d'informations en moins.
INCLUDE_PROGRAM_ICONS="${INCLUDE_PROGRAM_ICONS:-1}"
INCLUDE_DETAILS="${INCLUDE_DETAILS:-1}"
# Avec -D, enrichir uniquement les programmes en cours et ceux des prochaines
# heures configurées (24 par défaut, 336 maximum soit 14 jours).
DETAILS_HOURS="${DETAILS_HOURS:-24}"
if ! [[ "$DETAILS_HOURS" =~ ^[0-9]+$ ]] || [ "$DETAILS_HOURS" -lt 1 ] || [ "$DETAILS_HOURS" -gt 336 ]; then
    printf 'DETAILS_HOURS doit être compris entre 1 et 336.\n' >&2
    exit 2
fi
export DETAILS_HOURS

# NextPVR n'affiche pas les balises <credits> dans sa fenêtre de programme.
# Le script hybride recopie donc le casting (et la réalisation) à la fin de
# la description pour qu'ils soient visibles dans l'interface NextPVR.
#   APPEND_CREDITS=0       désactive l'ajout
#   APPEND_DIRECTORS=0     n'ajoute pas la réalisation
#   APPEND_ROLES=0         n'ajoute pas le rôle entre parenthèses
#   APPEND_CAST_MAX=12     nombre max d'acteurs (0 = illimité)
#   APPEND_DIRECTOR_MAX=4  nombre max de réalisateurs (0 = illimité)
APPEND_CREDITS="${APPEND_CREDITS:-1}"
APPEND_DIRECTORS="${APPEND_DIRECTORS:-1}"
APPEND_ROLES="${APPEND_ROLES:-1}"
APPEND_CAST_MAX="${APPEND_CAST_MAX:-12}"
APPEND_DIRECTOR_MAX="${APPEND_DIRECTOR_MAX:-4}"
export APPEND_CREDITS APPEND_DIRECTORS APPEND_ROLES APPEND_CAST_MAX APPEND_DIRECTOR_MAX

# Hôte de remplacement des icônes TMS. L'ancien hôte zap2it.tmsimg.com ne
# résout plus ; zpmc.tmsimg.com sert les mêmes chemins /assets/... .
# Mettre ICON_HOST=keep pour désactiver la réécriture.
ICON_HOST="${ICON_HOST:-zpmc.tmsimg.com}"
export ICON_HOST

LOG_DIR="${LOG_DIR:-$TEST_ROOT/logs}"
LOG_FILE="${LOG_FILE:-$LOG_DIR/zap2xml_hybrid.log}"
LOG_MAX_BYTES="${LOG_MAX_BYTES:-5242880}"

LOCK_DIR="${LOCK_DIR:-$BASE_DIR/.zap2xml_hybrid.lock}"

PERL_BIN="${PERL_BIN:-$(command -v perl 2>/dev/null || true)}"
CURL_BIN="${CURL_BIN:-$(command -v curl 2>/dev/null || true)}"
SQLITE3_BIN="${SQLITE3_BIN:-$(command -v sqlite3 2>/dev/null || true)}"

# Session API NextPVR, remplie par nextpvr_login.
NEXTPVR_SID=""

# Options (modifiées par les arguments)
DO_DOWNLOAD=0
DO_PUBLISH=0
DO_CLEANUP=0
DO_UPDATE=0
DO_RESET=0
DO_POSTPROCESS_ONLY=0
VERBOSE=0

TMP_FILES=()
LOCK_HELD=0
PUBLISH_BACKUP_XML=""
PUBLISH_BACKUP_GZ=""

# ---------------------------------------------------------------------------
# Fonctions utilitaires
# ---------------------------------------------------------------------------

usage() {
    cat <<EOF
Usage: $(basename "$0") [options]

Pipeline : téléchargement zap2xml -> post-traitement -> publication -> cache -> NextPVR

Options :
  --no-update       Ne pas demander le rechargement de l'EPG à NextPVR
  --download-only   Télécharger et générer le XML local sans le publier
  --no-publish      Ne pas copier/gzipper vers le dossier EPG de test
  --no-cleanup      Ne pas nettoyer le cache
  --no-download     Ne pas télécharger, retraiter le XML existant
  --postprocess-only Retraiter uniquement WORK_XML, sans téléchargement ni publication
  --update-only     Seulement demander le rechargement à NextPVR
  --download        Autoriser explicitement le téléchargement Gracenote
  --publish         Autoriser explicitement la publication du XMLTV
  --cleanup         Autoriser explicitement le nettoyage du cache
  --update          Autoriser explicitement le rechargement NextPVR
  --reset-epg       Vider complètement l'EPG NextPVR puis le recharger
                    (opération exceptionnelle, à utiliser après un changement
                    de logique d'import)
  --verbose, -v     Afficher la progression détaillée de zap2xml
  --help, -h        Afficher cette aide

Variables d'environnement principales :
  BASE_DIR, CACHE_DIR, CONFIG_FILE, ZAP2XML, POSTPROC, WORK_XML,
  EPG_DIR, EPG_NAME, NEXTPVR_URL, NEXTPVR_RETRIES, NEXTPVR_TIMEOUT,
  NEXTPVR_CONFIG, NEXTPVR_PIN, NEXTPVR_WAIT,
  NPVR_DB, LIVE_SIGNIFICANCE (1/0, défaut 1), LIVE_SIGNIFICANCE_WAIT,
  CACHE_DAYS, DETAILS_MAX_AGE_DAYS (0 = ne pas purger les détails O*),
  LOG_FILE, LOCK_DIR,
  INCLUDE_PROGRAM_ICONS (1/0), INCLUDE_DETAILS (1/0), DETAILS_HOURS (1–336),
  APPEND_CREDITS (1/0), APPEND_DIRECTORS (1/0), APPEND_ROLES (1/0),
  APPEND_CAST_MAX (défaut 12), APPEND_DIRECTOR_MAX (défaut 4),
  ICON_HOST (hôte des icônes TMS, défaut zpmc.tmsimg.com),
  HD_CHANNEL_PREFIXES (ex. "2.1,3.1,6.1" pour marquer ces chaînes HD),
  PREM_MIN_YEAR (année minimale pour conserver les marqueurs de première)
EOF
}

log() {
    local line
    line="$(date '+%Y-%m-%d %H:%M:%S') [$$] $*"
    printf '%s\n' "$line"
    printf '%s\n' "$line" >> "$LOG_FILE" 2>/dev/null || true
}

die() {
    log "ERREUR: $*"
    exit 1
}

resolve_sandbox_path() {
    local path="$1"
    local parent

    [ ! -L "$path" ] || return 1
    if [ -d "$path" ]; then
        (cd -P "$path" 2>/dev/null && pwd -P)
        return $?
    fi

    parent="$(cd -P "$(dirname "$path")" 2>/dev/null && pwd -P)" || return 1
    printf '%s/%s\n' "$parent" "$(basename "$path")"
}

validate_test_paths() {
    local path resolved
    local data_root="/config"
    local script_root="/opt/gracenote"

    # Racines de confinement: fixes en production. Les tests hors ligne
    # peuvent les rediriger explicitement vers des dossiers temporaires.
    if [ "${ZAP2XML_GUARD_TEST_ROOTS:-0}" = "1" ]; then
        data_root="${ZAP2XML_GUARD_TEST_DATA_ROOT:-/config}"
        script_root="${ZAP2XML_GUARD_TEST_SCRIPT_ROOT:-/opt/gracenote}"
    fi
    data_root="$(cd -P "$data_root" 2>/dev/null && pwd -P)" || {
        printf 'Racine de données invalide.\n' >&2
        return 1
    }
    script_root="$(cd -P "$script_root" 2>/dev/null && pwd -P)" || {
        printf 'Racine de scripts invalide.\n' >&2
        return 1
    }
    data_root="${data_root%/}"
    script_root="${script_root%/}"
    if [ -z "$data_root" ] || [ -z "$script_root" ]; then
        printf 'Racine de confinement invalide.\n' >&2
        return 1
    fi

    local data_paths=(
        "$BASE_DIR" "$CACHE_DIR" "$CONFIG_FILE"
        "$WORK_XML" "$EPG_DIR" "$NEXTPVR_CONFIG" "$NPVR_DB"
        "$LOG_DIR" "$LOG_FILE" "$LOCK_DIR"
    )
    local script_paths=("$ZAP2XML" "$POSTPROC" "$VALIDATOR")

    for path in "${data_paths[@]}"; do
        resolved="$(resolve_sandbox_path "$path")" || {
            printf 'Chemin de données invalide: %s\n' "$path" >&2
            return 1
        }
        case "$resolved" in
            "$data_root"/*) ;;
            *)
                printf 'Chemin hors de %s refusé: %s\n' "$data_root" "$path" >&2
                return 1
                ;;
        esac
    done

    for path in "${script_paths[@]}"; do
        resolved="$(resolve_sandbox_path "$path")" || return 1
        case "$resolved" in
            "$script_root"/*) ;;
            *)
                printf 'Script hors de %s refusé: %s\n' "$script_root" "$path" >&2
                return 1
                ;;
        esac
    done

    case "$EPG_NAME" in
        ""|.|..|*/*)
            printf 'EPG_NAME doit être un nom de fichier simple.\n' >&2
            return 1
            ;;
    esac
}


cleanup() {
    local f
    if [ "${#TMP_FILES[@]}" -gt 0 ]; then
        for f in "${TMP_FILES[@]}"; do
            [ -n "$f" ] && rm -f "$f"
        done
    fi
    [ -n "$PUBLISH_BACKUP_XML" ] && rm -f "$PUBLISH_BACKUP_XML" 2>/dev/null || true
    [ -n "$PUBLISH_BACKUP_GZ" ] && rm -f "$PUBLISH_BACKUP_GZ" 2>/dev/null || true
    if [ "$LOCK_HELD" -eq 1 ]; then
        rm -rf "$LOCK_DIR" 2>/dev/null || true
    fi
}

acquire_lock() {
    if mkdir "$LOCK_DIR" 2>/dev/null; then
        echo "$$" > "$LOCK_DIR/pid"
        LOCK_HELD=1
        return 0
    fi

    local oldpid=""
    if [ -f "$LOCK_DIR/pid" ]; then
        oldpid="$(cat "$LOCK_DIR/pid" 2>/dev/null || true)"
    fi

    if [ -n "$oldpid" ] && kill -0 "$oldpid" 2>/dev/null; then
        die "Une autre instance est déjà en cours (PID $oldpid)."
    fi

    log "Verrou obsolète détecté (PID ${oldpid:-inconnu}), suppression."
    if ! mv "$LOCK_DIR" "$LOCK_DIR.stale.$$" 2>/dev/null; then
        die "Impossible de libérer le verrou obsolète: $LOCK_DIR"
    fi
    rm -rf "$LOCK_DIR.stale.$$" 2>/dev/null || true

    if mkdir "$LOCK_DIR" 2>/dev/null; then
        echo "$$" > "$LOCK_DIR/pid"
        LOCK_HELD=1
        return 0
    fi

    die "Impossible d'acquérir le verrou: $LOCK_DIR"
}

rotate_log() {
    if [ -f "$LOG_FILE" ]; then
        local size
        size="$(wc -c < "$LOG_FILE" | tr -d ' ')"
        if [ "$size" -gt "$LOG_MAX_BYTES" ]; then
            mv "$LOG_FILE" "$LOG_FILE.1"
        fi
    fi
}

validate_xml() {
    local f="$1"
    [ -s "$f" ] || return 1
    grep -q '</tv>' "$f" || return 1
    grep -q '<programme ' "$f" || return 1
    return 0
}

# ---------------------------------------------------------------------------
# Étapes du pipeline
# ---------------------------------------------------------------------------

GRACENOTE_REQUEST_DELAY="${GRACENOTE_REQUEST_DELAY:-0}"

if ! [[ "$GRACENOTE_REQUEST_DELAY" =~ ^([0-9]|10)$ ]]; then
    echo "ERREUR : GRACENOTE_REQUEST_DELAY doit être compris entre 0 et 10."
    exit 2
fi

download_guide() {
    DOWNLOADED_XML="$BASE_DIR/.zap2xml_hybrid.$$.xml"
    TMP_FILES+=("$DOWNLOADED_XML")

    local cmd=("$PERL_BIN" "$ZAP2XML"
               -U -a -M -L
               -C "$CONFIG_FILE"
               -c "$CACHE_DIR"
               -o "$DOWNLOADED_XML")

    [ -n "${GRACENOTE_POSTAL_CODE:-}" ] && cmd+=(-Z "$GRACENOTE_POSTAL_CODE")
    if [ -n "$GUIDE_DAYS" ]; then
        # -d N couvre N jours à partir du début de journée ; -s 0 démarre au
        # créneau courant pour ne pas consommer un jour dans le passé.
        cmd+=(-d "$GUIDE_DAYS" -s 0)
    fi
    cmd+=(-S "$GRACENOTE_REQUEST_DELAY")
    [ "$INCLUDE_PROGRAM_ICONS" -eq 1 ] && cmd+=(-I)
    [ "$INCLUDE_DETAILS" -eq 1 ] && cmd+=(-D)

    # -q réduit fortement le journal (milliers de lignes "Parsing").
    if [ "$VERBOSE" -eq 0 ]; then
        cmd+=(-q)
    fi

    log "Téléchargement du guide avec zap2xml..."
    local rc=0
    "${cmd[@]}" || rc=$?

    if [ "$rc" -eq "$RATE_LIMIT_EXIT_CODE" ]; then
        log "ERREUR: HTTP 429 Gracenote; acquisition interrompue (code $rc), guide publié inchangé."
        exit "$RATE_LIMIT_EXIT_CODE"
    fi
    if [ "$rc" -eq "$INCOMPLETE_EXIT_CODE" ]; then
        log "ERREUR: téléchargement Gracenote incomplet (code $rc), guide publié inchangé."
        exit "$INCOMPLETE_EXIT_CODE"
    fi
    if [ "$rc" -ne 0 ]; then
        die "zap2xml a échoué (code $rc)."
    fi

    validate_xml "$DOWNLOADED_XML" \
        || die "Le XML téléchargé est vide ou incomplet: $DOWNLOADED_XML"

    log "Téléchargement terminé."
}

postprocess_guide() {
    local input="$1"
    local before_prem after_prem before_ns after_ns before_icon after_icon
    before_prem="$(grep -c '<premiere' "$input" 2>/dev/null || true)"
    before_ns="$(grep -c 'system="xmltv_ns"' "$input" 2>/dev/null || true)"
    before_icon="$(grep -F -c 'zap2it.tmsimg.com' "$input" 2>/dev/null || true)"

    PROCESSED_XML="$BASE_DIR/.zap2xml_hybrid.processed.$$.xml"
    TMP_FILES+=("$PROCESSED_XML")

    log "Post-traitement XML (langues FR, dates, catégories Live)..."
    "$PERL_BIN" "$POSTPROC" "$input" > "$PROCESSED_XML"
    local rc=$?

    if [ "$rc" -ne 0 ]; then
        die "Échec du post-traitement (code $rc)."
    fi

    validate_xml "$PROCESSED_XML" \
        || die "Le XML post-traité est vide ou incomplet."

    mv "$PROCESSED_XML" "$WORK_XML" \
        || die "Impossible d'écrire $WORK_XML."

    local count size
    count="$(grep -c '<programme ' "$WORK_XML" | tr -d ' ')"
    size="$(du -h "$WORK_XML" | cut -f1 | tr -d ' ')"
    after_prem="$(grep -c '<premiere' "$WORK_XML" 2>/dev/null || true)"
    after_ns="$(grep -c 'system="xmltv_ns"' "$WORK_XML" 2>/dev/null || true)"
    after_icon="$(grep -F -c 'zap2it.tmsimg.com' "$WORK_XML" 2>/dev/null || true)"

    if [ "${before_prem:-0}" -gt "${after_prem:-0}" ]; then
        log "Premieres anciennes supprimées: $((before_prem - after_prem))."
    fi

    if [ "${before_ns:-0}" -gt "${after_ns:-0}" ]; then
        log "Balises xmltv_ns converties en onscreen: $((before_ns - after_ns))."
    fi

    if [ "${before_icon:-0}" -gt "${after_icon:-0}" ]; then
        log "Icônes TMS réécrites vers $ICON_HOST: $((before_icon - after_icon))."
    fi

    log "Guide généré: $WORK_XML ($size, $count programmes)."
}

rollback_publication() {
    # Restaure les fichiers publiés précédents (ou retire les nouveaux fichiers
    # s'il n'y en avait pas). Les sauvegardes sont déplacées: en cas d'échec de
    # restauration, elles restent sur disque pour une récupération manuelle.
    local had_xml="$1" had_gz="$2" failed=0
    local target_xml="$EPG_DIR/$EPG_NAME"
    local target_gz="$EPG_DIR/$EPG_NAME.gz"

    if [ "$had_xml" -eq 1 ] && [ -n "$PUBLISH_BACKUP_XML" ] && [ -f "$PUBLISH_BACKUP_XML" ]; then
        if mv -f "$PUBLISH_BACKUP_XML" "$target_xml" 2>/dev/null; then
            log "Rollback: $EPG_NAME précédent restauré."
        else
            log "ERREUR: rollback de $EPG_NAME impossible; sauvegarde conservée: $PUBLISH_BACKUP_XML"
            failed=1
        fi
    else
        rm -f "$target_xml" 2>/dev/null || failed=1
    fi

    if [ "$had_gz" -eq 1 ] && [ -n "$PUBLISH_BACKUP_GZ" ] && [ -f "$PUBLISH_BACKUP_GZ" ]; then
        if mv -f "$PUBLISH_BACKUP_GZ" "$target_gz" 2>/dev/null; then
            log "Rollback: $EPG_NAME.gz précédent restauré."
        else
            log "ERREUR: rollback de $EPG_NAME.gz impossible; sauvegarde conservée: $PUBLISH_BACKUP_GZ"
            failed=1
        fi
    else
        rm -f "$target_gz" 2>/dev/null || failed=1
    fi

    # Ne jamais laisser cleanup() supprimer une sauvegarde non restaurée.
    PUBLISH_BACKUP_XML=""
    PUBLISH_BACKUP_GZ=""
    return "$failed"
}

publish_guide() {
    [ -d "$EPG_DIR" ] || die "Dossier EPG introuvable: $EPG_DIR"

    local target_xml="$EPG_DIR/$EPG_NAME"
    local target_gz="$EPG_DIR/$EPG_NAME.gz"
    local tmp_xml="$EPG_DIR/.${EPG_NAME}.$$.tmp"
    local tmp_gz="$EPG_DIR/.${EPG_NAME}.gz.$$.tmp"
    TMP_FILES+=("$tmp_xml" "$tmp_gz")

    [ -L "$target_xml" ] && die "Lien symbolique refusé pour $target_xml."
    [ -L "$target_gz" ] && die "Lien symbolique refusé pour $target_gz."

    log "Publication vers $target_xml..."

    cp "$WORK_XML" "$tmp_xml" || die "Copie impossible vers $EPG_DIR."
    chmod 644 "$tmp_xml" 2>/dev/null || true

    # Refuser un XMLTV invalide ou une réduction excessive du guide.
    local validator="$VALIDATOR"
    [ -f "$validator" ] || die "Validateur XMLTV introuvable: $validator"
    local validator_cmd=("$PERL_BIN" "$validator")
    if [ -n "$GUIDE_DAYS" ]; then
        validator_cmd+=("--guide-days=$GUIDE_DAYS")
    fi
    validator_cmd+=("$tmp_xml" "$target_xml")
    "${validator_cmd[@]}" \
        || die "Validation XMLTV refusee; guide precedent conserve."

    # -n : pas de nom/timestamp dans l'en-tête gzip (sortie déterministe).
    gzip -n -c "$tmp_xml" > "$tmp_gz" || die "Compression gzip impossible."
    chmod 644 "$tmp_gz" 2>/dev/null || true

    # Vérifier l'archive avant de toucher aux fichiers publiés.
    gzip -t "$tmp_gz" || die "Archive gzip temporaire invalide."
    if ! gzip -dc "$tmp_gz" | cmp -s - "$tmp_xml"; then
        die "Le contenu de l'archive gzip temporaire ne correspond pas au XML."
    fi

    # Sauvegarder les versions publiées avant remplacement.
    local had_xml=0 had_gz=0
    if [ -e "$target_xml" ]; then
        PUBLISH_BACKUP_XML="$EPG_DIR/.${EPG_NAME}.$$.bak"
        cp -p "$target_xml" "$PUBLISH_BACKUP_XML" \
            || { PUBLISH_BACKUP_XML=""; die "Sauvegarde impossible de $target_xml."; }
        had_xml=1
    fi
    if [ -e "$target_gz" ]; then
        PUBLISH_BACKUP_GZ="$EPG_DIR/.${EPG_NAME}.gz.$$.bak"
        cp -p "$target_gz" "$PUBLISH_BACKUP_GZ" \
            || {
                PUBLISH_BACKUP_GZ=""
                if [ "$had_xml" -eq 1 ]; then rm -f "$PUBLISH_BACKUP_XML"; PUBLISH_BACKUP_XML=""; fi
                die "Sauvegarde impossible de $target_gz."
            }
        had_gz=1
    fi

    # Renommages atomiques : NextPVR ne voit jamais un fichier partiel.
    if ! mv -f "$tmp_xml" "$target_xml"; then
        rollback_publication "$had_xml" "$had_gz" || true
        die "Impossible d'écrire $target_xml."
    fi
    if ! mv -f "$tmp_gz" "$target_gz"; then
        rollback_publication "$had_xml" "$had_gz" || true
        die "Impossible d'écrire $target_gz; guide précédent restauré."
    fi

    # Vérification finale : les deux versions doivent exister, être valides
    # et contenir exactement le même XML. En cas d'échec, rollback complet.
    local verify_ok=1
    if [ ! -s "$target_xml" ]; then
        log "ERREUR: fichier vide: $target_xml."
        verify_ok=0
    elif [ ! -s "$target_gz" ]; then
        log "ERREUR: fichier vide: $target_gz."
        verify_ok=0
    elif ! gzip -t "$target_gz"; then
        log "ERREUR: archive gzip invalide: $target_gz."
        verify_ok=0
    elif ! gzip -dc "$target_gz" | cmp -s - "$target_xml"; then
        log "ERREUR: le contenu de $target_gz ne correspond pas à $target_xml."
        verify_ok=0
    fi
    if [ "$verify_ok" -ne 1 ]; then
        rollback_publication "$had_xml" "$had_gz" || true
        die "Vérification finale de publication échouée; guide précédent restauré."
    fi

    # Publication confirmée: supprimer les sauvegardes.
    [ -n "$PUBLISH_BACKUP_XML" ] && rm -f "$PUBLISH_BACKUP_XML" 2>/dev/null || true
    [ -n "$PUBLISH_BACKUP_GZ" ] && rm -f "$PUBLISH_BACKUP_GZ" 2>/dev/null || true
    PUBLISH_BACKUP_XML=""
    PUBLISH_BACKUP_GZ=""

    log "Publié et vérifié: $EPG_NAME + $EPG_NAME.gz."
}

# Supprime les fichiers de cache vides (0 octet). Un fichier vide fait
# échouer decode_json() dans zap2xml et interrompt tout le téléchargement ;
# ce nettoyage permet de repartir même si un ancien fichier abîmé subsiste.
prune_empty_cache() {
    [ -d "$CACHE_DIR" ] || return 0

    local n=0 f
    while IFS= read -r f; do
        [ -n "$f" ] || continue
        if rm -f "$f"; then
            n=$((n + 1))
        fi
    done <<EOF
$(find "$CACHE_DIR" -maxdepth 1 -type f -name '*.js.gz' -size 0 2>/dev/null)
EOF

    if [ "$n" -gt 0 ]; then
        log "Cache: $n fichier(s) vide(s) supprimé(s) (seront re-téléchargés)."
    fi
    return 0
}

refresh_stale_details() {
    [ "$DETAILS_MAX_AGE_DAYS" -gt 0 ] || return 0
    [ -d "$CACHE_DIR" ] || return 0

    local before after deleted
    before="$(find "$CACHE_DIR" -maxdepth 1 -type f -name 'O*.js.gz' | wc -l | tr -d ' ')"
    find "$CACHE_DIR" -maxdepth 1 -type f -name 'O*.js.gz' \
        -mmin +"$((DETAILS_MAX_AGE_DAYS * 1440))" -delete 2>/dev/null || true
    after="$(find "$CACHE_DIR" -maxdepth 1 -type f -name 'O*.js.gz' | wc -l | tr -d ' ')"
    deleted=$((before - after))

    if [ "$deleted" -gt 0 ]; then
        log "Détails: $deleted fichiers O* de plus de $DETAILS_MAX_AGE_DAYS jours supprimés (re-téléchargement)."
    fi
}

cleanup_cache() {
    if [ ! -d "$CACHE_DIR" ]; then
        log "Cache absent, nettoyage ignoré: $CACHE_DIR"
        return 0
    fi

    local before after deleted
    before="$(find "$CACHE_DIR" -type f 2>/dev/null | wc -l | tr -d ' ')" || return 1
    if ! find "$CACHE_DIR" -type f ! -name '.gracenote-retry-after' -mtime +"$CACHE_DAYS" -delete 2>/dev/null; then
        log "ERREUR: échec du nettoyage du cache: $CACHE_DIR"
        return 1
    fi
    after="$(find "$CACHE_DIR" -type f 2>/dev/null | wc -l | tr -d ' ')" || return 1
    deleted=$((before - after))

    log "Cache: $before fichiers, $deleted supprimés (> $CACHE_DAYS jours), $after restants."
    return 0
}

# Calcule un MD5 en hexadécimal minuscule depuis stdin.
md5_hex() {
    if command -v md5 >/dev/null 2>&1; then
        md5 -q
    elif command -v md5sum >/dev/null 2>&1; then
        md5sum | awk '{print $1}'
    else
        return 1
    fi
}

# Ouvre une session API NextPVR et stocke le SID dans NEXTPVR_SID.
# NextPVR attend md5(":" + md5(pin) + ":" + salt).
nextpvr_login() {
    [ -n "$CURL_BIN" ] || return 1

    local base="${NEXTPVR_URL%/}/services/service"
    local init sid salt pin_md5 hash login

    init="$("$CURL_BIN" -fsS --connect-timeout 5 --max-time 15 \
        "$base?method=session.initiate&format=json&device=zap2xml_hybrid&ver=1.0" 2>/dev/null)" || return 1
    sid="$(printf '%s' "$init" | sed -n 's/.*"sid":"\([^"]*\)".*/\1/p')"
    salt="$(printf '%s' "$init" | sed -n 's/.*"salt":"\([^"]*\)".*/\1/p')"
    [ -n "$sid" ] && [ -n "$salt" ] || return 1

    if [ -n "$NEXTPVR_PIN" ]; then
        pin_md5="$(printf '%s' "$NEXTPVR_PIN" | md5_hex | tr 'A-F' 'a-f')" || return 1
    elif [ -r "$NEXTPVR_CONFIG" ]; then
        pin_md5="$(sed -n 's:.*<PinMD5>\([^<]*\)</PinMD5>.*:\1:p' "$NEXTPVR_CONFIG" | head -n1 | tr 'A-F' 'a-f')"
    else
        pin_md5=""
    fi

    # NextPVR sans PIN : le MD5 du PIN vide est accepté par certaines versions.
    if [ -z "$pin_md5" ]; then
        pin_md5="$(printf '' | md5_hex | tr 'A-F' 'a-f')" || return 1
    fi

    hash="$(printf ':%s:%s' "$pin_md5" "$salt" | md5_hex | tr 'A-F' 'a-f')" || return 1

    login="$("$CURL_BIN" -fsS --connect-timeout 5 --max-time 15 \
        "$base?method=session.login&sid=$sid&md5=$hash" 2>/dev/null)" || return 1

    case "$login" in
        *'stat="ok"'*|*'"stat":"ok"'*|*'"stat": "ok"'*)
            NEXTPVR_SID="$sid"
            return 0
            ;;
    esac

    return 1
}

# Appelle une méthode API NextPVR avec la session courante.
nextpvr_api() {
    local method="$1"
    [ -n "$CURL_BIN" ] || return 1
    [ -n "$NEXTPVR_SID" ] || return 1

    "$CURL_BIN" -fsS --connect-timeout 5 --max-time "$NEXTPVR_TIMEOUT" \
        "${NEXTPVR_URL%/}/services/service?method=$method&sid=$NEXTPVR_SID&format=json"
}

update_nextpvr() {
    [ -n "$CURL_BIN" ] || die "curl introuvable."
    [ -n "$NEXTPVR_URL" ] || die "NEXTPVR_URL doit être défini explicitement pour une mise à jour."

    local attempt=1
    local resp

    log "Demande de rechargement EPG à NextPVR..."

    while [ "$attempt" -le "$NEXTPVR_RETRIES" ]; do
        if nextpvr_login; then
            resp="$(nextpvr_api "system.epg.update" 2>/dev/null)" || resp=""
            case "$resp" in
                *'stat="ok"'*|*'"stat":"ok"'*|*'"stat": "ok"'*)
                    log "NextPVR: rechargement EPG demandé (essai $attempt)."
                    return 0
                    ;;
            esac
            log "NextPVR: réponse inattendue à system.epg.update: ${resp:-vide}"
        fi

        log "NextPVR: échec de l'essai $attempt/$NEXTPVR_RETRIES."
        if [ "$attempt" -lt "$NEXTPVR_RETRIES" ]; then
            sleep "$NEXTPVR_RETRY_DELAY"
        fi
        attempt=$((attempt + 1))
    done

    log "ERREUR: NextPVR injoignable ou authentification impossible."
    log "Vérifier NEXTPVR_URL, NEXTPVR_PIN ou NEXTPVR_CONFIG. Le guide publié sera rechargé au prochain cycle."
    return 1
}

# Vide complètement l'EPG NextPVR puis le recharge. Opération exceptionnelle,
# utile après un changement de logique d'import (par exemple pour effacer les
# anciennes valeurs de significance). À utiliser avec --reset-epg.
reset_nextpvr_epg() {
    [ -n "$CURL_BIN" ] || die "curl introuvable."
    [ -n "$NEXTPVR_URL" ] || die "NEXTPVR_URL doit être défini explicitement pour une réinitialisation."

    local resp status i

    log "Réinitialisation complète de l'EPG NextPVR..."

    nextpvr_login || {
        log "ERREUR: authentification NextPVR impossible."
        return 1
    }

    resp="$(nextpvr_api "system.epg.empty" 2>/dev/null)" || resp=""
    case "$resp" in
        *'stat="ok"'*|*'"stat":"ok"'*|*'"stat": "ok"'*)
            log "NextPVR: EPG vidé."
            ;;
        *)
            log "ERREUR: system.epg.empty a échoué: ${resp:-vide}"
            return 1
            ;;
    esac

    resp="$(nextpvr_api "system.epg.update" 2>/dev/null)" || resp=""
    case "$resp" in
        *'stat="ok"'*|*'"stat":"ok"'*|*'"stat": "ok"'*)
            log "NextPVR: rechargement EPG demandé après vidage."
            ;;
        *)
            log "ERREUR: system.epg.update a échoué après le vidage: ${resp:-vide}"
            return 1
            ;;
    esac

    if [ "$NEXTPVR_WAIT" -eq 1 ]; then
        log "NextPVR: attente de la fin du rechargement (max. 5 min)..."
        i=1
        while [ "$i" -le 60 ]; do
            sleep 5
            status="$(nextpvr_api "system.epg.status" 2>/dev/null || true)"
            if printf '%s' "$status" | grep -qE '"updating"[[:space:]]*:[[:space:]]*false'; then
                log "NextPVR: rechargement terminé: $(printf '%s' "$status" | sed -n 's/.*"status"[[:space:]]*:[[:space:]]*"\([^"]*\)".*/\1/p')"
                return 0
            fi
            i=$((i + 1))
        done
        log "NextPVR: rechargement toujours en cours après 5 min; il continuera en arrière-plan."
    fi

    return 0
}

# Installe les triggers SQLite qui alimentent EPG_EVENT.significance pour
# les programmes dont le genre contient exactement « Live ». Idempotent.
install_live_significance() {
    [ "$LIVE_SIGNIFICANCE" -eq 1 ] || return 0
    if [ -z "$SQLITE3_BIN" ]; then
        log "AVERTISSEMENT: sqlite3 introuvable; badge Live non appliqué."
        return 0
    fi
    if [ ! -f "$NPVR_DB" ]; then
        log "AVERTISSEMENT: base NextPVR introuvable ($NPVR_DB); badge Live non appliqué."
        return 0
    fi

    local rc=0
    "$SQLITE3_BIN" -cmd '.timeout 15000' "$NPVR_DB" >/dev/null 2>&1 <<'SQL' || rc=$?
CREATE TRIGGER IF NOT EXISTS trg_epg_live_insert
AFTER INSERT ON EPG_EVENT
FOR EACH ROW
WHEN NEW.genres IS NOT NULL
 AND instr(';' || NEW.genres || ';', ';Live;') > 0
 AND (NEW.significance IS NULL OR NEW.significance = '')
BEGIN
  UPDATE EPG_EVENT SET significance = 'Live' WHERE oid = NEW.oid;
END;

CREATE TRIGGER IF NOT EXISTS trg_epg_live_update
AFTER UPDATE OF genres, significance ON EPG_EVENT
FOR EACH ROW
WHEN NEW.genres IS NOT NULL
 AND instr(';' || NEW.genres || ';', ';Live;') > 0
 AND (NEW.significance IS NULL OR NEW.significance = '')
BEGIN
  UPDATE EPG_EVENT SET significance = 'Live' WHERE oid = NEW.oid;
END;
SQL

    if [ "$rc" -ne 0 ]; then
        log "AVERTISSEMENT: installation des triggers Live impossible."
    fi
}

# Remplit significance='Live' pour les programmes déjà présents en base.
refresh_live_significance() {
    [ "$LIVE_SIGNIFICANCE" -eq 1 ] || return 0
    if [ -z "$SQLITE3_BIN" ] || [ ! -f "$NPVR_DB" ]; then
        return 0
    fi

    local rc=0 changes live
    changes="$("$SQLITE3_BIN" -cmd '.timeout 15000' "$NPVR_DB" 2>/dev/null <<'SQL'
UPDATE EPG_EVENT
   SET significance = 'Live'
 WHERE (significance IS NULL OR significance = '')
   AND genres IS NOT NULL
   AND instr(';' || genres || ';', ';Live;') > 0;
SELECT changes();
SQL
)" || rc=$?

    if [ "$rc" -ne 0 ]; then
        log "AVERTISSEMENT: mise à jour du badge Live impossible."
        return 0
    fi

    live="$("$SQLITE3_BIN" -cmd '.timeout 15000' "$NPVR_DB" \
        "SELECT COUNT(*) FROM EPG_EVENT WHERE significance='Live';" \
        2>/dev/null || true)"
    log "Badge Live: ${changes:-0} programme(s) mis à jour (total ${live:-?})."
}

# Attend la fin du rechargement EPG demandé à NextPVR.
wait_nextpvr_epg() {
    [ "$LIVE_SIGNIFICANCE_WAIT" -gt 0 ] || return 0
    [ -n "$CURL_BIN" ] || return 1
    [ -n "$NEXTPVR_SID" ] || return 1

    local waited=0 status
    sleep 2
    while [ "$waited" -lt "$LIVE_SIGNIFICANCE_WAIT" ]; do
        status="$(nextpvr_api "system.epg.status" 2>/dev/null || true)"
        if printf '%s' "$status" | grep -qE '"updating"[[:space:]]*:[[:space:]]*false'; then
            return 0
        fi
        sleep 5
        waited=$((waited + 5))
    done
    return 1
}

# ---------------------------------------------------------------------------
# Arguments
# ---------------------------------------------------------------------------

parse_args() {
    while [ $# -gt 0 ]; do
        case "$1" in
            --no-update)
                DO_UPDATE=0
                ;;
            --download-only)
                DO_DOWNLOAD=1
                DO_UPDATE=0
                ;;
            --no-publish)
                DO_PUBLISH=0
                ;;
            --no-cleanup)
                DO_CLEANUP=0
                ;;
            --postprocess-only)
                DO_POSTPROCESS_ONLY=1
                ;;
            --no-download)
                DO_DOWNLOAD=0
                ;;
            --download)
                DO_DOWNLOAD=1
                ;;
            --publish)
                DO_PUBLISH=1
                ;;
            --cleanup)
                DO_CLEANUP=1
                ;;
            --update|--update-only|--reset-epg)
                echo "Option désactivée : l'intégration NextPVR est gérée par Artwork Portal." >&2
                exit 2
                ;;
            --verbose|-v)
                VERBOSE=1
                ;;
            --help|-h)
                usage
                exit 0
                ;;
            *)
                echo "Option inconnue: $1" >&2
                usage >&2
                exit 2
                ;;
        esac
        shift
    done
}

# ---------------------------------------------------------------------------
# Programme principal
# ---------------------------------------------------------------------------

main() {
    parse_args "$@"

    validate_test_paths || exit 1

    if [ "$DO_POSTPROCESS_ONLY" -eq 1 ]; then
        [ "$WORK_XML_EXPLICIT" -eq 1 ] || {
            echo "ERREUR : WORK_XML doit être défini explicitement." >&2
            exit 2
        }

        [ "$DO_DOWNLOAD" -eq 0 ] &&
        [ "$DO_PUBLISH" -eq 0 ] &&
        [ "$DO_CLEANUP" -eq 0 ] &&
        [ "$DO_UPDATE" -eq 0 ] &&
        [ "$DO_RESET" -eq 0 ] || {
            echo "ERREUR : --postprocess-only interdit les autres actions." >&2
            exit 2
        }

        local resolved_work
        resolved_work="$(resolve_sandbox_path "$WORK_XML")" || exit 2

        case "$resolved_work" in
            */gracenote.xml|*/epg.xml)
                echo "ERREUR : guide actif interdit comme fichier de travail." >&2
                exit 2
                ;;
        esac

        [ -f "$WORK_XML" ] || {
            echo "ERREUR : fichier de travail introuvable." >&2
            exit 2
        }

        [ -f "$POSTPROC" ] || exit 2
        [ -n "$PERL_BIN" ] || exit 2

        postprocess_guide "$WORK_XML"
        echo "OK : post-traitement seul terminé."
        exit 0
    fi



    if [ "$DO_UPDATE" -eq 1 ] || [ "$DO_RESET" -eq 1 ]; then
        if [ -z "$NEXTPVR_URL" ]; then
            printf 'NEXTPVR_URL doit être défini explicitement pour cette action.\n' >&2
            exit 1
        fi
    fi

    if [ "$DO_DOWNLOAD" -eq 0 ] && [ "$DO_PUBLISH" -eq 0 ] \
       && [ "$DO_CLEANUP" -eq 0 ] && [ "$DO_UPDATE" -eq 0 ] \
       && [ "$DO_RESET" -eq 0 ]; then
        printf 'Aucune action demandée; rien n’a été exécuté.\n'
        exit 0
    fi

    mkdir -p "$LOG_DIR" || { echo "Impossible de créer $LOG_DIR" >&2; exit 1; }
    mkdir -p "$(dirname "$LOG_FILE")" 2>/dev/null || true

    trap cleanup EXIT
    trap 'exit 130' INT
    trap 'exit 143' TERM

    rotate_log
    acquire_lock

    cd "$BASE_DIR" || die "Impossible d'accéder à $BASE_DIR."

    log "=== Démarrage de zap2xml_hybrid.sh ==="

    # Mode --update-only : ne rien télécharger, seulement rafraîchir NextPVR.
    if [ "$DO_DOWNLOAD" -eq 0 ] && [ "$DO_PUBLISH" -eq 0 ] \
       && [ "$DO_CLEANUP" -eq 0 ] && [ "$DO_UPDATE" -eq 1 ]; then
        install_live_significance
        if [ "$DO_RESET" -eq 1 ]; then
            reset_nextpvr_epg
        else
            update_nextpvr
        fi
        local rc=$?

        if [ "$LIVE_SIGNIFICANCE" -eq 1 ]; then
            if [ "$rc" -eq 0 ]; then
                wait_nextpvr_epg \
                    || log "AVERTISSEMENT: rechargement EPG non terminé; badge Live vérifié quand même."
            fi
            refresh_live_significance
        fi

        log "=== Terminé (code $rc) ==="
        exit "$rc"
    fi

    if [ "$DO_DOWNLOAD" -eq 0 ] && [ "$DO_PUBLISH" -eq 0 ] \
       && [ "$DO_CLEANUP" -eq 1 ] && [ "$DO_UPDATE" -eq 0 ] \
       && [ "$DO_RESET" -eq 0 ]; then
        cleanup_cache
        log "=== Terminé (cache nettoyé) ==="
        exit 0
    fi

    if [ "$DO_DOWNLOAD" -eq 1 ]; then
        [ -f "$ZAP2XML" ]    || die "Introuvable: $ZAP2XML"
        [ -f "$CONFIG_FILE" ] || {
            [ -n "${ZAP2XML_USER:-}" ] && [ -n "${ZAP2XML_PASSWORD:-}" ] \
                || die "Compte Gracenote requis: configurez les identifiants dans le portail EPG ou fournissez $CONFIG_FILE."
        }
        [ -f "$POSTPROC" ]    || die "Introuvable: $POSTPROC"
        [ -n "$PERL_BIN" ]    || die "perl introuvable."

        mkdir -p "$CACHE_DIR" || die "Impossible de créer $CACHE_DIR."
        prune_empty_cache
        # Les détails anciens sont conservés jusqu'à leur remplacement valide.
        download_guide
        postprocess_guide "$DOWNLOADED_XML"
    else
        [ -f "$WORK_XML" ] || die "Fichier existant introuvable: $WORK_XML"
        [ -f "$POSTPROC" ] || die "Introuvable: $POSTPROC"
        [ -n "$PERL_BIN" ] || die "perl introuvable."
        postprocess_guide "$WORK_XML"
    fi

    local rc=0
    if [ "$DO_PUBLISH" -eq 1 ]; then
        publish_guide || die "Publication échouée; guide précédent conservé."
    fi
    if [ "$DO_CLEANUP" -eq 1 ]; then
        cleanup_cache || rc=1
    fi

    if [ "$DO_UPDATE" -eq 1 ] || [ "$DO_RESET" -eq 1 ]; then
        install_live_significance
    fi

    local update_rc=0
    if [ "$DO_RESET" -eq 1 ]; then
        reset_nextpvr_epg || update_rc=$?
    elif [ "$DO_UPDATE" -eq 1 ]; then
        update_nextpvr || update_rc=$?
    fi
    if [ "$rc" -eq 0 ] && [ "$update_rc" -ne 0 ]; then
        rc="$update_rc"
    fi

    if [ "$LIVE_SIGNIFICANCE" -eq 1 ] \
       && { [ "$DO_UPDATE" -eq 1 ] || [ "$DO_RESET" -eq 1 ]; }; then
        if [ "$update_rc" -eq 0 ]; then
            wait_nextpvr_epg \
                || log "AVERTISSEMENT: rechargement EPG non terminé; badge Live vérifié quand même."
        fi
        refresh_live_significance
    fi

    log "=== Terminé (code $rc) ==="
    exit "$rc"
}

if [ "${ZAP2XML_GUARD_NO_MAIN:-0}" != "1" ]; then
    main "$@"
fi
