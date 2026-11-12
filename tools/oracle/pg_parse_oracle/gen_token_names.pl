#!/usr/bin/perl
# gen_token_names.pl: emit PGO_TOKEN(code, "NAME") for every token in bison's gram.h
use strict; use warnings;
my ($in_enum, $n) = (0, 0);
while (my $line = <>) {
    $in_enum = 1 if $line =~ /\benum\s+yytokentype\b/;
    next unless $in_enum;
    last if $line =~ /^\s*\};/;
    next unless $line =~ /^\s*([A-Za-z_][A-Za-z0-9_]*)\s*=\s*(-?\d+)/;
    next if $1 =~ /^YY/;                 # YYEMPTY, YYEOF, YYerror, YYUNDEF
    print "PGO_TOKEN($2, \"$1\")\n"; $n++;
}
die "no tokens found in gram.h\n" if $n < 500;
