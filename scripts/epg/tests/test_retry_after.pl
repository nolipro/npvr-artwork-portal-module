#!/usr/bin/env perl
use strict;
use warnings;
use HTTP::Response;
use HTTP::Date;

my $source = shift @ARGV
    or die "Usage: test_retry_after.pl zap2xml_hybrid.pl\n";

open my $fh, '<', $source or die "Lecture impossible: $!";
local $/;
my $code = <$fh>;
close $fh;

my ($body) = $code =~
    /sub retryAfterSeconds \{(.*?)\n\}\n\nsub detailsSuspended/s;

die "Fonction retryAfterSeconds introuvable\n"
    unless defined $body;

our $RATE_LIMIT_DEFAULT_SECONDS = 300;
our $RATE_LIMIT_MAX_SECONDS = 86400;

my $function = "sub retryAfterSeconds {" . $body . "\n}";

eval $function;
die "Compilation de la fonction impossible: $@" if $@;

my $now = 1700000000;

sub check {
    my ($label, $value, $expected) = @_;

    my $response = HTTP::Response->new(429);

    $response->header('Retry-After' => $value)
        if defined $value;

    my $actual = retryAfterSeconds($response, $now);

    die "FAIL $label: attendu=$expected obtenu=$actual\n"
        unless $actual == $expected;

    print "PASS $label ($actual secondes)\n";
}

check("Délai numérique", "120", 120);
check("Date future", HTTP::Date::time2str($now + 180), 180);
check("Date expirée", HTTP::Date::time2str($now - 60), 300);
check("Valeur absente", undef, 300);
check("Valeur invalide", "invalid", 300);
check("Délai excessif", "999999", 86400);
check("Délai zéro", "0", 300);

print "OK : 7 tests Retry-After réussis.\n";
