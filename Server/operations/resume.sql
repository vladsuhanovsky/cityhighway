-- Owner only. Verify the destination host and name separately before resuming.
\set ON_ERROR_STOP on
begin;
set local lock_timeout='5s';
set local statement_timeout='30s';
select private.change_cutover(:'expected_database',:'pause_id'::uuid) as resumed_id \gset
commit;
select :'resumed_id' as resumed_id;
