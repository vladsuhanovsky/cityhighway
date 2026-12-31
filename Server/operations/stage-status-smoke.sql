-- Test-only, inside the disposable deployment and its restored copy.
begin;
update public.admin_actions set created_at=now()-interval '24 hours' where applied_at is null;
update private.live_seats set seen_at=now()-interval '91 seconds';
set local role authenticated;
set local request.jwt.claim.sub='33333333-3333-4333-8333-333333333333';
do $$
begin
  begin
    perform public.ops_stage_status(true);
    raise exception 'non-admin read stage status';
  exception when insufficient_privilege then null;
  end;
end $$;

set local request.jwt.claim.sub='11111111-1111-4111-8111-111111111111';
do $$
declare
  info jsonb := public.ops_stage_status(true);
  brief jsonb := public.ops_stage_status();
  awaiting bigint := (select count(*) from public.admin_actions where applied_at is null);
begin
  begin
    perform public.ops_bound_status(repeat('a',32),true);
    raise exception 'unbound copy accepted stage marker';
  exception when insufficient_privilege then null;
  end;
  if awaiting=0 or info->>'checked_at' is null or brief-'checked_at' <> '{"schema":10,"paused":false}'::jsonb
    or info-'checked_at' is distinct from jsonb_build_object('schema',10,'paused',false,
      'pending',awaiting,'late',awaiting,'seats',0) then
    raise exception 'status contract mismatch'; end if;
end $$;
rollback;
select 'stage status smoke passed';
