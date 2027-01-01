#!/usr/bin/env perl
#
# epg_postprocess_v2.pl - Post-traitement XMLTV pour NextPVR
#
# Remplace avantageusement zap2xml_reformat_new*.sh (boucle bash ligne par
# ligne, très lente sur un fichier de ~33 Mo) par un traitement Perl en
# flux, programme par programme.
#
# Transformations effectuées (identiques à l'ancien script, avec quelques
# corrections de bugs) :
#   1. Pour les chaînes francophones : lang="en" -> lang="fr" sur les
#      balises <title>, <sub-title> et <desc>.
#   2. Corrige les balises <date> qui contiennent une date postérieure à la
#      date de diffusion du programme.
#   3. Ajoute <category lang="en">Live</category> aux émissions d'actualités
#      (catégorie News) et aux émissions sportives dont le titre correspond
#      à la liste configurée.
#   4. Évite les badges PREM abusifs dans NextPVR. NextPVR ne lit pas
#      <premiere> : il déduit "Series Premiere" / "Season Premiere" de
#      <episode-num system="xmltv_ns"> quand l'épisode est le premier de la
#      saison. Pour les programmes anciens ou déjà diffusés
#      (<previously-shown>), on retire :
#        - la balise <premiere> (utilisée par d'autres clients) ;
#        - la balise <episode-num system="xmltv_ns">, remplacée par
#          <episode-num system="onscreen">SxxEyy</episode-num>. NextPVR parse
#          "onscreen" pour season/episode mais n'en déduit pas de
#          significance. La balise <common> est conservée pour les autres
#          clients.
#      Par défaut, un programme est considéré comme "nouveau" si l'année de
#      <date> est >= à l'année courante (ou si la date manque mais que
#      <new/> est présent), et s'il n'a pas <previously-shown>.
#   5. Réécrit l'hôte des icônes TMS. zap2it.tmsimg.com ne résout plus
#      (NXDOMAIN), alors que zpmc.tmsimg.com sert les mêmes chemins
#      /assets/... . Sans cette réécriture, NextPVR ne peut plus télécharger
#      les vignettes des nouvelles émissions, notamment les actualités.
#
# Variables d'environnement optionnelles :
#   FRENCH_CHANNEL_PREFIXES  préfixes des chaînes FR, séparés par des virgules
#   LIVE_TITLE_KEYWORDS      mots-clés des titres sportifs, séparés par virgules
#   PREM_MIN_YEAR            année minimale pour conserver les marqueurs de
#                            première (défaut : année courante ; 0 = tout
#                            garder ; 9999 = supprimer les premières datées)
#   ICON_HOST                hôte de remplacement des icônes TMS
#                            (défaut : zpmc.tmsimg.com ; "keep" pour désactiver)
#
# Améliorations :
#   - Une seule passe, mémoire limitée à un programme à la fois.
#   - L'état est réinitialisé à chaque <programme> (l'ancien script laissait
#     fuiter la catégorie d'un programme sur le suivant).
#   - Idempotent : relancer le script ne duplique pas les catégories Live.
#   - L'indentation de la ligne </url> est réutilisée (au lieu de 16 espaces
#     codés en dur).
#
# Usage :
#   perl epg_postprocess_v2.pl entree.xml [sortie.xml]
#   (sortie.xml omis ou "-" => écriture sur stdout)
#

use strict;
use warnings;
use utf8;

binmode(STDERR, ':encoding(UTF-8)');

my $input  = shift @ARGV;
my $output = shift @ARGV;

if (!defined $input) {
    print STDERR "Usage: $0 <entree.xml> [sortie.xml]\n";
    exit 2;
}

if (!-f $input) {
    print STDERR "Erreur: fichier introuvable: $input\n";
    exit 1;
}

# ---------------------------------------------------------------------------
# Configuration (surchargeable par variables d'environnement)
# ---------------------------------------------------------------------------

my $french_cfg = (defined $ENV{FRENCH_CHANNEL_PREFIXES}
                  && length $ENV{FRENCH_CHANNEL_PREFIXES})
    ? $ENV{FRENCH_CHANNEL_PREFIXES}
    : 'I2.1,I7.1,I9.1,I10.1,I17.,I24.1,I29.1,I30.1,I35.1';

my $keywords_cfg = (defined $ENV{LIVE_TITLE_KEYWORDS}
                    && length $ENV{LIVE_TITLE_KEYWORDS})
    ? $ENV{LIVE_TITLE_KEYWORDS}
    : 'NHL Hockey,Hockey Night,Football,Professional Women,MLB Baseball,'
    . 'IndyCar Racing,NASCAR,MLS Soccer,CityNews,TVA nouvelles,'
    . 'Le Québec matin,Noovo Info,Global News,Le téléjournal,CTV News,'
    . 'Global National,Salut bonjour,CBC Montreal News,Mario Dumont,'
    . 'FOX44 Morning,FOX44 News';

my @french_prefixes = grep { length } split /\s*,\s*/, $french_cfg;
my @live_keywords   = grep { length } split /\s*,\s*/, $keywords_cfg;

# Année minimale pour conserver <premiere>. Par défaut : année courante.
# 0 = tout conserver, 9999 = supprimer toutes les premieres datées.
my $prem_min_year = (localtime)[5] + 1900;
if (defined $ENV{PREM_MIN_YEAR} && $ENV{PREM_MIN_YEAR} =~ /^\d+$/) {
    $prem_min_year = $ENV{PREM_MIN_YEAR} + 0;
}

# Hôte de remplacement pour les icônes TMS. L'ancien hôte
# zap2it.tmsimg.com renvoie NXDOMAIN ; zpmc.tmsimg.com sert les mêmes
# chemins /assets/... et est déjà utilisé pour les icônes de chaînes.
my $icon_host = defined $ENV{ICON_HOST} ? $ENV{ICON_HOST} : 'zpmc.tmsimg.com';
$icon_host =~ s{^\s+|\s+$}{}g;
$icon_host =~ s{^https?://}{}i;
$icon_host =~ s{/.*$}{};

my $removed_premiere = 0;
my $converted_xmltv_ns = 0;
my $rewritten_icons = 0;

sub is_french_channel {
    my ($channel) = @_;
    return 0 unless defined $channel && length $channel;

    for my $prefix (@french_prefixes) {
        return 1 if index($channel, $prefix) == 0;
    }
    return 0;
}

# ---------------------------------------------------------------------------
# Entrée / sortie
# ---------------------------------------------------------------------------

my $fh;
if ($input eq '-') {
    $fh = \*STDIN;
    binmode($fh, ':encoding(UTF-8)');
} else {
    open($fh, '<:encoding(UTF-8)', $input)
        or die "Impossible d'ouvrir $input: $!\n";
}

my $oh;
if (!defined $output || $output eq '-') {
    $oh = \*STDOUT;
    binmode($oh, ':encoding(UTF-8)');
} else {
    open($oh, '>:encoding(UTF-8)', $output)
        or die "Impossible de créer $output: $!\n";
}

# ---------------------------------------------------------------------------
# Traitement
# ---------------------------------------------------------------------------

my $in_programme      = 0;
my $programme_date    = '';
my $date_year         = 0;
my $has_new           = 0;
my $has_previously_shown = 0;
my $episode_one       = 0;
my $common_value      = '';
my $has_onscreen      = 0;
my $french            = 0;
my $is_news           = 0;
my $is_sports         = 0;
my $title_live        = 0;
my $has_live_category = 0;
my @buffer            = ();

while (my $line = <$fh>) {

    # Début d'un nouveau programme : réinitialiser complètement l'état.
    if (!$in_programme && $line =~ /<programme\b/) {
        $in_programme      = 1;
        $programme_date    = '';
        $date_year         = 0;
        $has_new           = 0;
        $has_previously_shown = 0;
        $episode_one       = 0;
        $common_value      = '';
        $has_onscreen      = 0;
        $french            = 0;
        $is_news           = 0;
        $is_sports         = 0;
        $title_live        = 0;
        $has_live_category = 0;
        @buffer            = ();

        if ($line =~ /\bstart="([^"]+)"/) {
            $programme_date = substr($1, 0, 8);
        }
        if ($line =~ /\bchannel="([^"]+)"/) {
            $french = is_french_channel($1);
        }
    }

    if (!$in_programme) {
        print $oh $line;
        next;
    }

    # --- Corrections appliquées à la ligne courante ---

    # 1. Dates aberrantes (postérieures à la date de diffusion).
    if (length($programme_date) == 8
        && $line =~ m{<date>([^<]*)</date>}) {
        my $date = substr($1, 0, 8);
        if ($date gt $programme_date) {
            $line =~ s{<date>[^<]*</date>}{<date>$programme_date</date>};
        }
    }

    # Année du programme (pour filtrer les <premiere> trop anciennes).
    if ($date_year == 0 && $line =~ m{<date>(\d{4})}) {
        $date_year = $1 + 0;
    }

    # 2. Réécrit l'hôte des icônes TMS mort (zap2it.tmsimg.com).
    if (length $icon_host && lc($icon_host) ne 'keep'
        && $line =~ m{<icon\s+src="https?://zap2it\.tmsimg\.com/}) {
        my $count = () = $line =~ m{https?://zap2it\.tmsimg\.com/}g;
        $line =~ s{https?://zap2it\.tmsimg\.com/}{https://${icon_host}/}g;
        $rewritten_icons += $count;
    }

    # 3. Langue des textes pour les chaînes francophones.
    if ($french) {
        $line =~ s{(<(?:title|sub-title|desc)\b[^>]*\blang=")en(")}
                  {${1}fr${2}}g;
    }

    # Libellés bilingues des crédits dans les descriptions XMLTV.
    # Conserve les sauts de ligne et les crédits structurés.
    if ($line =~ /<desc\b/ || $line =~ /^\s*(?:Avec\s*:|Réalisation\s*:|Starring\s*:|Directed by\s*:)/i) {
        if ($french) {
            $line =~ s/\bStarring\s*:/Avec :/g;
            $line =~ s/\bDirected by\s*:/Réalisation :/g;
        } else {
            $line =~ s/\bAvec\s*:/Starring:/g;
            $line =~ s/\bRéalisation\s*:/Directed by:/g;
        }
    }

    # 4. Analyse du programme (titre + catégories).
    if ($line =~ m{<title\b[^>]*>(.*?)</title>}) {
        my $title = $1;
        $title_live = 0;
        for my $kw (@live_keywords) {
            if (index($title, $kw) >= 0) {
                $title_live = 1;
                last;
            }
        }
    }

    if ($line =~ m{<category\b[^>]*>(.*?)</category>}) {
        my $category = $1;
        $is_news    = 1 if index($category, 'News')   >= 0;
        $is_sports  = 1 if index($category, 'Sports') >= 0;
        $has_live_category = 1 if $category =~ /^\s*Live\s*$/;
    }

    $has_new = 1 if $line =~ /<new\s*\/>/;
    $has_previously_shown = 1 if $line =~ /<previously-shown\b/;
    $has_onscreen = 1 if $line =~ m{<episode-num system="onscreen">};
    if ($line =~ m{<episode-num system="common">([^<]*)</episode-num>}) {
        $common_value = $1;
    }

    # Détecte si <xmltv_ns> désigne le premier épisode de la saison.
    # NextPVR ne met "Season Premiere"/"Series Premiere" que dans ce cas.
    if ($line =~ m{<episode-num system="xmltv_ns">([^<]*)</episode-num>}) {
        my @parts = split /\./, $1;
        if (@parts >= 2) {
            my $ep = $parts[1];
            $ep =~ s{/.*}{};
            $episode_one = 1 if $ep =~ /^\d+$/ && $ep == 0;
        }
    }

    push @buffer, $line;

    # Fin du programme : filtrer les marqueurs de première trop anciens,
    # insérer la catégorie Live, puis vider le tampon.
    if ($line =~ m{</programme>}) {
        # 5. Un programme est "nouveau" si sa date est assez récente (ou
        #    inconnue mais marquée <new/>) et qu'il n'est pas un rediffusion.
        my $keep_new = (($date_year >= $prem_min_year)
                     || ($date_year == 0 && $has_new))
                    && !$has_previously_shown;

        if (!$keep_new) {
            my $before = scalar @buffer;
            @buffer = grep { index($_, '<premiere') < 0 } @buffer;
            $removed_premiere += $before - scalar @buffer;
        }

        # NextPVR déduit la significance de <xmltv_ns> uniquement. Pour les
        # anciens épisodes 1, on le remplace par <onscreen>SxxEyy</onscreen> :
        # NextPVR y lit season/episode sans en déduire de significance.
        # Un premier episode xmltv_ns ne prouve pas une premiere.
        # Sans <premiere> explicite, convertir en onscreen pour eviter
        # que NextPVR affiche PREM uniquement a partir du numero.
        my $has_explicit_premiere =
            scalar grep { index($_, '<premiere') >= 0 } @buffer;

        if ($episode_one && (!$keep_new || !$has_explicit_premiere)) {
            my $target = '';
            if ($common_value =~ /^(S\d{1,3}E\d{1,4})/i) {
                $target = uc($1);
            }

            my @new_buffer;
            my $replaced = 0;
            for my $l (@buffer) {
                if (!$replaced && $l =~ m{^(\s*)<episode-num system="xmltv_ns">([^<]*)</episode-num>}) {
                    my ($indent, $val) = ($1, $2);
                    # La valeur xmltv_ns est la source que NextPVR utilisait :
                    # on la privilégie pour conserver exactement SxxEyy.
                    my @parts = split /\./, $val;
                    if (@parts >= 2) {
                        my $season = ($parts[0] =~ /^\d+$/ ? $parts[0] : 0) + 1;
                        my $episode = $parts[1];
                        $episode =~ s{/.*}{};
                        $episode = 0 unless $episode =~ /^\d+$/;
                        $target = sprintf("S%02dE%02d", $season, $episode + 1);
                    }

                    if ($has_onscreen) {
                        # Une balise onscreen existe déjà : on supprime xmltv_ns.
                        $converted_xmltv_ns++;
                    } elsif ($target && !($target =~ /^S(\d+)E\d+$/ && $1 > 999)) {
                        # onscreen ne gère que 1 à 3 chiffres de saison. Au-delà
                        # (saisons exprimées en année, par exemple S2026E01),
                        # on garde xmltv_ns pour ne pas fausser la saison.
                        push @new_buffer,
                            "${indent}<episode-num system=\"onscreen\">${target}</episode-num>\n";
                        $converted_xmltv_ns++;
                    } else {
                        push @new_buffer, $l;
                    }
                    $replaced = 1;
                    next;
                }
                push @new_buffer, $l;
            }
            @buffer = @new_buffer;
        }

        my $should_add_live = 0; # Ne pas deduire Live du titre ou de la categorie

        if ($should_add_live && !$has_live_category) {
            for my $i (0 .. $#buffer) {
                # zap2xml écrit <url>...</url> sur une seule ligne : tester la
                # présence de </url>, pas le début de ligne.
                if (index($buffer[$i], '</url>') >= 0) {
                    my ($indent) = $buffer[$i] =~ /^(\s*)/;
                    $indent = "\t\t" unless defined $indent && length $indent;
                    splice(@buffer, $i + 1, 0,
                        "${indent}<category lang=\"en\">Live</category>\n");
                    last;
                }
            }
        }

        print $oh @buffer;
        @buffer            = ();
        $in_programme      = 0;
        $programme_date    = '';
        $date_year         = 0;
        $has_new           = 0;
        $has_previously_shown = 0;
        $episode_one       = 0;
        $common_value      = '';
        $has_onscreen      = 0;
        $french            = 0;
        $is_news           = 0;
        $is_sports         = 0;
        $title_live        = 0;
        $has_live_category = 0;
    }
}

# Fichier tronqué : ne pas perdre le dernier programme.
print $oh @buffer if @buffer;

if ($removed_premiere > 0) {
    print STDERR "epg_postprocess_v2: $removed_premiere balise(s) <premiere>"
        . " ancienne(s) supprimée(s).\n";
}

if ($converted_xmltv_ns > 0) {
    print STDERR "epg_postprocess_v2: $converted_xmltv_ns balise(s) <xmltv_ns>"
        . " convertie(s) en <onscreen> (badge PREM NextPVR évité).\n";
}

if ($rewritten_icons > 0) {
    print STDERR "epg_postprocess_v2: $rewritten_icons icône(s) TMS réécrite(s)"
        . " vers $icon_host.\n";
}

close($fh) unless $input eq '-';
close($oh) unless !defined $output || $output eq '-';

exit 0;
