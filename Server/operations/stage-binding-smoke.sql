-- Disposable fixture, database already bound by cutover-rehearsal.mjs.
begin;
set local viatopia.stage_id = 'bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb';
set local role service_role;
do $$
begin
  if public.stage_matches(repeat('a',32)) is not true
    or public.stage_matches(repeat('b',32)) is not false
    or public.stage_matches(null) is not false then
    raise exception 'incorrect stage binding';
  end if;
end $$;

set local role authenticated;
set local request.jwt.claim.sub='33333333-3333-4333-8333-333333333333';
do $$
begin
  begin
    perform public.ops_bound_status(repeat('a',32),true);
    raise exception 'non-admin read bound status';
  exception when insufficient_privilege then null;
  end;
end $$;
set local request.jwt.claim.sub='11111111-1111-4111-8111-111111111111';
do $$
declare
  info jsonb := public.ops_bound_status(repeat('a',32),true);
begin
  if info-'checked_at' is distinct from
    (public.ops_stage_status(true)-'checked_at') || jsonb_build_object('schema',13,'guests',2,'guest_legacy',1) then
    raise exception 'incorrect operator status';
  end if;
  if public.ops_bound_status(repeat('a',32),false) ? 'guests' then
    raise exception 'brief check requested guest totals';
  end if;
  begin
    perform public.ops_bound_status(repeat('b',32));
    raise exception 'admin reached a different stage';
  exception when insufficient_privilege then null;
  end;
end $$;
rollback;
