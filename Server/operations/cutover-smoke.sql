-- Disposable fixture only, while paused. Test both direct and RPC writes.
begin;
do $$
declare
  rel regclass;
  marker uuid := private.cutover_id();
begin
  if marker is null or cardinality(private.cutover_tables())<>14 then raise exception 'missing pause'; end if;
  foreach rel in array private.cutover_tables() loop
    begin
      execute format('delete from %s where false',rel);
      raise exception 'unprotected table %',rel;
    exception when object_not_in_prerequisite_state then
      if sqlerrm <> 'cityhighways_writes_paused' then raise; end if;
    end;
  end loop;
  begin
    insert into public.admin_actions(player_id,kind) values ('steam:123456','message');
    raise exception 'queued during pause';
  exception when object_not_in_prerequisite_state then
    if sqlerrm <> 'cityhighways_writes_paused' then raise; end if;
  end;
  begin
    truncate private.live_seats;
    raise exception 'truncate during pause';
  exception when object_not_in_prerequisite_state then
    if sqlerrm <> 'cityhighways_writes_paused' then raise; end if;
  end;
  begin
    execute format('alter table public.players disable trigger %I','ch_pause_'||replace(marker::text,'-',''));
    perform private.cutover_id();
    raise exception 'accepted partial guard';
  exception when object_not_in_prerequisite_state then
    if sqlerrm <> 'incomplete cutover guards' then raise; end if;
  end;
end $$;

set local role authenticated;
set local request.jwt.claim.sub='11111111-1111-4111-8111-111111111111';
do $$
declare stamp timestamptz;
begin
  if public.ops_stage_status(false)->'paused' is distinct from 'true'::jsonb then
    raise exception 'console missed pause'; end if;
  select updated_at into strict stamp from public.players where id='steam:123456';
  if not exists(select from public.ops_deliveries('steam:123456','pending')) then
    raise exception 'lost read access to queue'; end if;
  begin
    perform public.ops_apply(gen_random_uuid(),'steam:123456',null,stamp,'message','hello','pause test');
    raise exception 'accepted operator write during pause';
  exception when object_not_in_prerequisite_state then
    if sqlerrm <> 'cityhighways_writes_paused' then raise; end if;
  end;
  begin
    perform private.change_cutover(current_database(),null);
    raise exception 'operator changed pause';
  exception when insufficient_privilege then null;
  end;
end $$;
set local role service_role;
do $$
begin
  begin
    update public.admin_actions set applied_at=now() where player_id='steam:123456';
    raise exception 'acknowledged during pause';
  exception when object_not_in_prerequisite_state then
    if sqlerrm <> 'cityhighways_writes_paused' then raise; end if;
  end;
end $$;
rollback;
select 'write pause smoke passed';
