-- capture.sh: the deparsed definitions of the current database, one row per object (kind, identity, definition).
-- A definition that cannot be produced is skipped, so one odd object does not lose the rest.
CREATE FUNCTION pg_temp.pgo_def(kind text, id oid) RETURNS text LANGUAGE plpgsql AS $$
BEGIN
  RETURN CASE kind
    WHEN 'view' THEN pg_get_viewdef(id)
    WHEN 'rule' THEN pg_get_ruledef(id)
    WHEN 'function' THEN pg_get_functiondef(id)
    WHEN 'trigger' THEN pg_get_triggerdef(id)
  END;
EXCEPTION WHEN OTHERS THEN
  RETURN NULL;
END $$;

COPY (
  SELECT o.kind, o.identity, d.definition
    FROM (
      SELECT 'view' AS kind, c.oid, c.oid::regclass::text AS identity
        FROM pg_class c WHERE c.relkind IN ('v', 'm')
      UNION ALL
      SELECT 'rule', r.oid, r.rulename || ' ON ' || r.ev_class::regclass::text
        FROM pg_rewrite r WHERE r.rulename <> '_RETURN'
      UNION ALL
      -- every function outside pg_catalog, and pg_catalog's SQL-standard bodies (system_functions.sql)
      SELECT 'function', p.oid, p.oid::regprocedure::text
        FROM pg_proc p
       WHERE p.prokind <> 'a'
         AND (p.pronamespace <> 'pg_catalog'::regnamespace OR p.prosqlbody IS NOT NULL)
      UNION ALL
      SELECT 'trigger', t.oid, t.tgname || ' ON ' || t.tgrelid::regclass::text
        FROM pg_trigger t WHERE NOT t.tgisinternal
    ) o
   CROSS JOIN LATERAL (SELECT pg_temp.pgo_def(o.kind, o.oid) AS definition) d
   WHERE d.definition IS NOT NULL
   ORDER BY o.kind, o.identity, d.definition
) TO STDOUT;
