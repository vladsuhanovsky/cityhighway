-- Stage 12. Read-only status for operators. No DB names, player data,
-- pause identifiers, service credentials or pause controls leave the server.
begin;
create function public.ops_stage_status(p_summary boolean default false)
returns jsonb language plpgsql stable security definer set search_path = '' as $$
declare
  result jsonb;
  pending bigint;
  late bigint;
  seats bigint;
begin
  if not private.is_admin() then
    raise exception 'administrator required' using errcode='42501';
  end if;
  -- cutover_id raises on a partial installation. Never interpret it as open.
  result := jsonb_build_object('schema',10,'paused',private.cutover_id() is not null,
    'checked_at',statement_timestamp());
  if p_summary then
    select count(*), count(*) filter (where created_at<=now()-interval '24 hours')
      into pending,late from public.admin_actions where applied_at is null;
    select count(distinct s.player_id) into seats
      from private.live_seats s join public.players p on p.id=s.player_id
      where s.seen_at>now()-interval '90 seconds' and not s.closed and p.verified and not p.banned;
    result := result || jsonb_build_object('pending',pending,'late',late,'seats',seats);
  end if;
  return result;
end $$;
revoke all on function public.ops_stage_status(boolean) from public, anon, service_role;
grant execute on function public.ops_stage_status(boolean) to authenticated;
commit;
