-- Run explicitly as the database owner. The kit generator supplies stage_id.
\set ON_ERROR_STOP on
begin;
set local lock_timeout='5s';
set local statement_timeout='15s';
select pg_advisory_xact_lock(183724, 12);
select set_config('viatopia.expected_db', :'expected_database', true) as db,
       set_config('viatopia.expected_stage', :'previous_stage', true) as previous,
       set_config('viatopia.next_stage', :'stage_id', true) as next_stage \gset bind_
do $$
declare
  target text := current_setting('viatopia.next_stage');
begin
  if current_database() <> current_setting('viatopia.expected_db')
    or target !~ '^[0-9a-f]{32}$'
    or coalesce(private.bound_stage(),'none') <> current_setting('viatopia.expected_stage') then
    raise exception 'database or stage mismatch';
  end if;
  execute format('alter database %I set viatopia.stage_id = %L',current_database(),target);
end $$;
do $$
begin
  if not public.stage_matches(current_setting('viatopia.next_stage')) then
    raise exception 'stage binding failed';
  end if;
end $$;
commit;
