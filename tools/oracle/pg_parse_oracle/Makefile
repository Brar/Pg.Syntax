# contrib/pg_parse_oracle/Makefile -- in-tree only (needs gramparse.h / generated gram.h)
MODULE_big = pg_parse_oracle
OBJS = pgo_main.o pgo_lex.o pgo_trace.o
PGFILEDESC = "pg_parse_oracle - differential-testing oracle for raw_parser()"
EXTENSION = pg_parse_oracle
DATA = pg_parse_oracle--1.0.sql
EXTRA_CLEAN = pgo_tokens.h
PG_CPPFLAGS = -I$(top_builddir)/src/backend/parser -I$(top_srcdir)/src/backend/parser \
	-I$(top_builddir)/src/pl/plpgsql/src

subdir = contrib/pg_parse_oracle
top_builddir = ../..
include $(top_builddir)/src/Makefile.global
include $(top_srcdir)/contrib/contrib-global.mk

$(top_builddir)/src/backend/parser/gram.h:
	$(MAKE) -C $(top_builddir)/src/backend/parser gram.h

pgo_tokens.h: $(top_builddir)/src/backend/parser/gram.h $(srcdir)/gen_token_names.pl
	$(PERL) $(srcdir)/gen_token_names.pl $< > $@

# PL/pgSQL's reserved keyword list, generated where plpgsql is built.
$(top_builddir)/src/pl/plpgsql/src/pl_reserved_kwlist_d.h:
	$(MAKE) -C $(top_builddir)/src/pl/plpgsql/src pl_reserved_kwlist_d.h

pgo_lex.o: pgo_tokens.h $(top_builddir)/src/pl/plpgsql/src/pl_reserved_kwlist_d.h
