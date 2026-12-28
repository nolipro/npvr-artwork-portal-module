#!/usr/bin/env perl
#
# validate_xmltv.pl - validation structurée d'un guide XMLTV Gracenote avant publication.
#
# Usage:
#   validate_xmltv.pl [options] candidat.xml [precedent.xml]
#
# Contrôles toujours effectués sur le candidat :
#   - document XML bien formé (entités externes et expansion désactivées),
#   - racine <tv>, au moins une chaîne et un programme,
#   - identifiants de chaînes non vides et uniques,
#   - programmes rattachés à une chaîne déclarée,
#   - attributs start/stop présents, dates valides, stop > start, durée <= 72 h,
#   - pas de doublon (chaîne, début),
#   - aucune chaîne déclarée sans programme,
#   - couverture temporelle suffisante et prolongée dans le futur,
#   - couverture minimale par chaîne par rapport à la fenêtre globale.
#
# Comparaison au guide précédent (si présent et lisible) :
#   - nombre de chaînes (sauf --allow-channel-change),
#   - couverture temporelle (sauf --allow-period-change),
#   - nombre de programmes, mis à l'échelle de la fenêtre demandée (GUIDE_DAYS),
#   - couverture de chaque chaîne commune.
#
# Les seuils sont configurables par options ou variables d'environnement. Une
# réduction légitime de la période (GUIDE_DAYS plus petit) est acceptée sans
# réglage supplémentaire ; une sélection de chaînes réduite intentionnellement
# se valide avec --allow-channel-change.
#
use strict;
use warnings;
use POSIX qw(strftime);
use Time::Local qw(timegm);
use XML::Parser;

my %opt = (
    min_programme_ratio         => env_num('VALIDATE_MIN_PROGRAMME_RATIO', 0.80),
    min_coverage_ratio          => env_num('VALIDATE_MIN_COVERAGE_RATIO', 0.80),
    min_channel_ratio           => env_num('VALIDATE_MIN_CHANNEL_RATIO', 0.95),
    min_channel_coverage_ratio  => env_num('VALIDATE_MIN_CHANNEL_COVERAGE_RATIO', 0.75),
    min_future_hours            => env_num('VALIDATE_MIN_FUTURE_HOURS', 1.0),
    min_span_hours              => env_num('VALIDATE_MIN_SPAN_HOURS', 6.0),
    max_duration_hours          => env_num('VALIDATE_MAX_DURATION_HOURS', 72.0),
    guide_days                  => env_optional_int('GUIDE_DAYS'),
    now                         => env_optional_int('VALIDATE_NOW_EPOCH'),
    allow_channel_change        => env_flag('VALIDATE_ALLOW_CHANNEL_CHANGE'),
    allow_period_change         => env_flag('VALIDATE_ALLOW_PERIOD_CHANGE'),
);

sub env_num {
    my ($name, $default) = @_;
    my $value = $ENV{$name};
    return $default if !defined($value) || $value !~ /^\d+(?:\.\d+)?$/;
    return $value + 0;
}

sub env_optional_int {
    my ($name) = @_;
    my $value = $ENV{$name};
    return undef if !defined($value) || $value !~ /^\d+$/;
    return int($value);
}

sub env_flag {
    my ($name) = @_;
    my $value = $ENV{$name};
    return 0 if !defined($value);
    return ($value =~ /^(?:1|true|yes|on)$/i) ? 1 : 0;
}

my @files;
for my $arg (@ARGV) {
    if ($arg =~ /^--([a-z0-9-]+)(?:=(.*))?$/) {
        my ($name, $value) = ($1, $2);
        $name =~ tr/-/_/;
        if ($name eq 'allow_channel_change' || $name eq 'allow_period_change') {
            $opt{$name} = (defined($value) && $value =~ /^(?:0|false|no|off)$/i) ? 0 : 1;
        } elsif ($name eq 'guide_days' || $name eq 'now') {
            die "Option --$1 : entier attendu.\n" unless defined($value) && $value =~ /^\d+$/;
            $opt{$name} = int($value);
        } elsif (exists $opt{$name}) {
            die "Option --$1 : nombre attendu.\n" unless defined($value) && $value =~ /^\d+(?:\.\d+)?$/;
            $opt{$name} = $value + 0;
        } else {
            die "Option inconnue : --$1\n";
        }
    } else {
        push @files, $arg;
    }
}

die "Usage: validate_xmltv.pl [options] candidat.xml [precedent.xml]\n"
    unless @files >= 1 && @files <= 2;

my ($candidate, $previous) = @files;
my $now = defined($opt{now}) ? $opt{now} : time();

my $MAX_XML_BYTES = 256 * 1024 * 1024;
my $MAX_DURATION_SECONDS = $opt{max_duration_hours} * 3600;

sub xmltv_time {
    my ($raw, $context) = @_;
    die "REFUS: $context : date manquante.\n" unless defined($raw);
    my $value = "$raw";
    $value =~ s/^\s+|\s+$//g;
    my ($y, $mo, $d, $h, $mi, $s, $sign, $oh, $om) =
        $value =~ /^(\d{4})(\d{2})(\d{2})(\d{2})(\d{2})(\d{2})(?:\s*([+-])(\d{2}):?(\d{2}))?$/;
    die "REFUS: $context : date XMLTV invalide '$raw'.\n"
        unless defined $y;
    die "REFUS: $context : date XMLTV hors limites '$raw'.\n"
        unless $mo >= 1 && $mo <= 12 && $d >= 1 && $d <= 31 &&
               $h <= 23 && $mi <= 59 && $s <= 59;
    if (defined $oh) {
        die "REFUS: $context : fuseau horaire invalide '$raw'.\n"
            unless $oh <= 23 && $om <= 59;
    }
    my $epoch = eval { timegm($s, $mi, $h, $d, $mo - 1, $y) };
    die "REFUS: $context : date XMLTV invalide '$raw'.\n" unless defined $epoch;
    my @back = gmtime($epoch);
    die "REFUS: $context : date XMLTV invalide '$raw'.\n"
        unless $back[5] + 1900 == $y && $back[4] + 1 == $mo && $back[3] == $d;
    if (defined $sign) {
        my $offset = ($oh * 3600 + $om * 60) * ($sign eq '+' ? 1 : -1);
        $epoch -= $offset;
    }
    return $epoch;
}

sub duration_hours {
    my ($seconds) = @_;
    return sprintf('%.2f', $seconds / 3600.0);
}

sub parse_guide {
    my ($file) = @_;

    die "REFUS: fichier absent ou vide : $file\n" unless -f $file && -s $file;
    my $size = -s $file;
    die "REFUS: fichier trop volumineux ($size octets) : $file\n" if $size > $MAX_XML_BYTES;

    my %channels;          # id => 1
    my %channel_order;     # id => ordre de déclaration
    my %seen_programme;    # "channel\0epoch" => 1
    my %stats;             # id => { programmes, start, stop, duration }
    my ($root_seen, $channel_count, $programme_count) = (0, 0, 0);
    my @errors;

    my $parser = XML::Parser->new(
        NoExpand => 1,
        Handlers => {
            Start => sub {
                my ($expat, $element, %attrs) = @_;
                my $depth = $expat->depth;
                if ($depth == 0) {
                    if ($element ne 'tv') {
                        push @errors, "racine <$element> au lieu de <tv>";
                        return;
                    }
                    $root_seen = 1;
                    return;
                }
                return if $depth != 1;
                if ($element eq 'channel') {
                    my $id = defined($attrs{id}) ? $attrs{id} : '';
                    $id =~ s/^\s+|\s+$//g;
                    if ($id eq '') {
                        push @errors, "chaîne sans attribut id";
                        return;
                    }
                    if ($id =~ /[\x00-\x1f\x7f]/) {
                        push @errors, "identifiant de chaîne invalide";
                        return;
                    }
                    if ($channels{$id}++) {
                        push @errors, "identifiant de chaîne en double : $id";
                        return;
                    }
                    $channel_order{$id} = $channel_count++;
                    $stats{$id} = { programmes => 0, start => undef, stop => undef, duration => 0 };
                } elsif ($element eq 'programme') {
                    my $id = defined($attrs{channel}) ? $attrs{channel} : '';
                    $id =~ s/^\s+|\s+$//g;
                    my $start_raw = $attrs{start};
                    my $stop_raw = $attrs{stop};
                    my $start = eval { xmltv_time($start_raw, "programme $id") };
                    if ($@) { push @errors, substr($@, 0, 240); return; }
                    my $stop = eval { xmltv_time($stop_raw, "programme $id") };
                    if ($@) { push @errors, substr($@, 0, 240); return; }
                    if ($id eq '') {
                        push @errors, "programme sans attribut channel";
                        return;
                    }
                    my $duration = $stop - $start;
                    if ($duration <= 0) {
                        push @errors, "programme $id : stop <= start";
                        return;
                    }
                    if ($duration > $MAX_DURATION_SECONDS) {
                        push @errors, "programme $id : durée anormale (" . duration_hours($duration) . " h)";
                        return;
                    }
                    if ($seen_programme{"$id\x00$start"}++) {
                        push @errors, "programme en double pour $id au début $start_raw";
                    }
                    $programme_count++;
                }
            },
        },
    );

    my $ok = eval { $parser->parsefile($file); 1 };
    if (!$ok) {
        my $error = $@ || 'erreur XML inconnue';
        $error =~ s/\s+$//;
        die "REFUS: XML invalide dans $file : $error\n";
    }
    if (@errors) {
        my $more = @errors > 8 ? "\n  ... et " . (@errors - 8) . " autre(s) erreur(s)" : '';
        die "REFUS: guide invalide ($file) :\n  " . join("\n  ", @errors[0 .. (@errors > 8 ? 7 : $#errors)]) . "$more\n";
    }
    die "REFUS: racine <tv> absente dans $file\n" unless $root_seen;
    die "REFUS: aucune chaîne dans $file\n" unless $channel_count;
    die "REFUS: aucun programme dans $file\n" unless $programme_count;

    # Rattachement des programmes aux chaînes et couverture par chaîne.
    # (Deuxième passe légère : le parseur ci-dessus ne conserve que les compteurs.)
    my $parser2 = XML::Parser->new(
        NoExpand => 1,
        Handlers => {
            Start => sub {
                my ($expat, $element, %attrs) = @_;
                return unless $element eq 'programme' && $expat->depth == 1;
                my $id = defined($attrs{channel}) ? $attrs{channel} : '';
                $id =~ s/^\s+|\s+$//g;
                if (!exists $channels{$id}) {
                    push @errors, "programme rattaché à une chaîne inconnue : '$id'";
                    return;
                }
                my $start = eval { xmltv_time($attrs{start}, "programme $id") };
                my $stop = eval { xmltv_time($attrs{stop}, "programme $id") };
                return if $@;
                my $entry = $stats{$id};
                $entry->{programmes}++;
                $entry->{start} = $start if !defined($entry->{start}) || $start < $entry->{start};
                $entry->{stop} = $stop if !defined($entry->{stop}) || $stop > $entry->{stop};
                $entry->{duration} += ($stop - $start);
            },
        },
    );
    eval { $parser2->parsefile($file); 1 } or do {
        my $error = $@ || 'erreur XML inconnue';
        $error =~ s/\s+$//;
        die "REFUS: XML invalide dans $file : $error\n";
    };
    if (@errors) {
        my $more = @errors > 8 ? "\n  ... et " . (@errors - 8) . " autre(s) erreur(s)" : '';
        die "REFUS: guide invalide ($file) :\n  " . join("\n  ", @errors[0 .. (@errors > 8 ? 7 : $#errors)]) . "$more\n";
    }

    my $empty_channels = 0;
    my (@min_start, @max_stop);
    for my $id (keys %channels) {
        my $entry = $stats{$id};
        if (!$entry->{programmes}) {
            $empty_channels++;
            push @errors, "chaîne sans programme : $id";
            next;
        }
        push @min_start, $entry->{start};
        push @max_stop, $entry->{stop};
    }
    if (@errors) {
        my $more = @errors > 8 ? "\n  ... et " . (@errors - 8) . " autre(s) erreur(s)" : '';
        die "REFUS: guide invalide ($file) :\n  " . join("\n  ", @errors[0 .. (@errors > 8 ? 7 : $#errors)]) . "$more\n";
    }

    my ($min_start, $max_stop) = ($min_start[0], $max_stop[0]);
    for my $value (@min_start) { $min_start = $value if $value < $min_start; }
    for my $value (@max_stop)  { $max_stop  = $value if $value > $max_stop; }
    my $span = $max_stop - $min_start;
    die "REFUS: couverture temporelle nulle dans $file\n" unless $span > 0;

    return {
        file          => $file,
        size          => $size,
        channels      => \%channels,
        channel_order => \%channel_order,
        channel_count => $channel_count,
        programmes    => $programme_count,
        stats         => \%stats,
        start         => $min_start,
        stop          => $max_stop,
        span          => $span,
    };
}

sub fmt_time {
    my ($epoch) = @_;
    return strftime('%Y-%m-%d %H:%M:%S UTC', gmtime($epoch));
}

my $new = parse_guide($candidate);

print "Guide candidat: $new->{channel_count} chaînes, $new->{programmes} programmes, "
    . duration_hours($new->{span}) . " h de couverture ("
    . fmt_time($new->{start}) . " -> " . fmt_time($new->{stop}) . ")\n";

# Contrôles temporels du candidat.
if ($opt{min_span_hours} > 0 && $new->{span} < $opt{min_span_hours} * 3600) {
    die "REFUS: couverture trop courte (" . duration_hours($new->{span}) . " h < "
        . sprintf('%.2f', $opt{min_span_hours}) . " h)\n";
}
if ($opt{min_future_hours} > 0) {
    my $minimum_end = $now + $opt{min_future_hours} * 3600;
    if ($new->{stop} < $minimum_end) {
        die "REFUS: le guide ne couvre pas le futur (fin " . fmt_time($new->{stop})
            . ", minimum attendu " . fmt_time($minimum_end) . ")\n";
    }
}

# Couverture minimale par chaîne dans la fenêtre globale du candidat.
for my $id (sort keys %{$new->{channels}}) {
    my $entry = $new->{stats}{$id};
    my $channel_span = $entry->{stop} - $entry->{start};
    my $required = $new->{span} * $opt{min_channel_coverage_ratio};
    if ($channel_span < $required) {
        die "REFUS: couverture insuffisante pour la chaîne $id ("
            . duration_hours($channel_span) . " h < " . duration_hours($required) . " h)\n";
    }
}

print "Contrôles structurels et couverture par chaîne: OK\n";

if (defined $previous && -s $previous) {
    my $old = eval { parse_guide($previous) };
    if (!$old) {
        my $error = $@ || 'erreur inconnue';
        $error =~ s/\s+$//;
        print "AVERTISSEMENT: guide précédent illisible, comparaison ignorée ($error)\n";
    } else {
        print "Guide précédent: $old->{channel_count} chaînes, $old->{programmes} programmes, "
            . duration_hours($old->{span}) . " h de couverture\n";

        # Fenêtre attendue : limitée par la période demandée (GUIDE_DAYS) si fournie.
        my $expected_window = $old->{span};
        if (defined $opt{guide_days}) {
            die "REFUS: GUIDE_DAYS doit être compris entre 1 et 15\n"
                unless $opt{guide_days} >= 1 && $opt{guide_days} <= 15;
            my $requested = $opt{guide_days} * 86400 + 3 * 3600;
            $expected_window = $requested if $requested < $expected_window;
        }
        my $window_scale = $expected_window / $old->{span};

        if (!$opt{allow_channel_change}) {
            my $minimum_channels = $old->{channel_count} * $opt{min_channel_ratio};
            if ($new->{channel_count} < $minimum_channels) {
                die "REFUS: réduction excessive du nombre de chaînes ($new->{channel_count} < "
                    . sprintf('%.1f', $minimum_channels) . ")\n";
            }
        }
        if (!$opt{allow_channel_change} && !$opt{allow_period_change}) {
            my $expected_programmes = $old->{programmes} * $window_scale * $opt{min_programme_ratio};
            if ($new->{programmes} < $expected_programmes) {
                die "REFUS: réduction excessive du nombre de programmes ($new->{programmes} < "
                    . sprintf('%.0f', $expected_programmes) . ")\n";
            }
        }

        if (!$opt{allow_period_change}) {
            my $minimum_span = $expected_window * $opt{min_coverage_ratio};
            if ($new->{span} < $minimum_span) {
                die "REFUS: couverture temporelle insuffisante ("
                    . duration_hours($new->{span}) . " h < " . duration_hours($minimum_span)
                    . " h attendues)\n";
            }
        }

        # Chaque chaîne connue doit conserver une couverture comparable à la
        # fenêtre minimale (ancienne couverture de la chaîne ou fenêtre attendue).
        my $missing = 0;
        my @short;
        for my $id (sort keys %{$new->{channels}}) {
            my $new_entry = $new->{stats}{$id};
            my $channel_span = $new_entry->{stop} - $new_entry->{start};
            my $reference = $opt{allow_period_change} ? $new->{span} : $expected_window;
            if (!$opt{allow_period_change} && exists $old->{stats}{$id}) {
                my $old_entry = $old->{stats}{$id};
                my $old_span = $old_entry->{stop} - $old_entry->{start};
                $reference = $old_span if $old_span < $reference;
            }
            my $required = $reference * $opt{min_channel_coverage_ratio};
            if ($channel_span < $required) {
                push @short, $id;
            }
        }
        if (@short) {
            die "REFUS: couverture insuffisante sur " . scalar(@short) . " chaîne(s) : "
                . join(', ', @short[0 .. (@short > 5 ? 4 : $#short)])
                . (@short > 5 ? ', ...' : '') . "\n";
        }
        print "Comparaison au guide précédent: OK\n";
    }
}

print "VALIDATION OK\n";
exit 0;
