-- Owner only. Run with psql -X -v expected_database=... -f pause.sql
\set ON_ERROR_STOP on
begin;
set local lock_timeout='5s';
set local statement_timeout='30s';
select private.change_cutover(:'expected_database',null) as pause_id \gset
commit;
select :'pause_id' as pause_id;
