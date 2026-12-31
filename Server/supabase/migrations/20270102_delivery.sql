-- Stage 12. Apply after 20270101_result_review, before publishing the new console.
begin;

-- Keep the operator read policies. Writes must use the audited RPCs.
drop policy if exists "admins update players" on public.players;
drop policy if exists "admins delete players" on public.players;
drop policy if exists "admins add actions" on public.admin_actions;
drop policy if exists "admins delete actions" on public.admin_actions;
revoke all on public.players, public.admins, public.admin_actions from public, anon, authenticated;
revoke all on sequence public.admin_actions_id_seq from public, anon, authenticated;
grant select on public.players, public.admins, public.admin_actions to authenticated;
revoke all on public.admin_actions from service_role;
grant select on public.admin_actions to service_role;
grant update (applied_at) on public.admin_actions to service_role;

-- On a retry, an older Edge request may observe a different profile by the
-- time it acknowledges a batch. Recheck the numeric receipt under a row lock.
create function private.check_delivery_receipt() returns trigger
language plpgsql security definer set search_path = '' as $$
begin
  if old.applied_at is not null or new.player_id is distinct from old.player_id
     or new.id is distinct from old.id then
    raise exception 'delivery already confirmed or reassigned' using errcode = '23514';
  end if;
  perform 1 from public.players p where p.id = old.player_id
    and (p.profile -> 'appliedActions') @> jsonb_build_array(old.id)
    for share;
  if not found then
    raise exception 'receipt missing in saved profile' using errcode = '23514';
  end if;
  return new;
end $$;
revoke all on function private.check_delivery_receipt() from public, anon, authenticated;
create trigger require_delivery_receipt before update of applied_at on public.admin_actions
  for each row when (new.applied_at is distinct from old.applied_at)
  execute function private.check_delivery_receipt();

create index delivery_pending on public.admin_actions (id desc) where applied_at is null;
create index delivery_player on public.admin_actions (player_id, id desc);
create index delivery_log on public.operation_log (action_id) where action_id is not null;

-- Exclusive cursor, newest first. Return IDs as strings, including bigint IDs
-- beyond the browser's Number range. Never expose the underlying profile JSON.
create function public.ops_deliveries(
  p_query text, p_state text, p_before bigint default null
) returns setof jsonb language plpgsql stable security definer set search_path = '' as $$
declare
  q text := btrim(p_query);
  by_number bigint;
begin
  if not private.is_admin() then
    raise exception 'administrator required' using errcode = '42501';
  end if;
  if q is null or length(q) > 64 or p_before <= 0 or p_state is null
    or p_state not in ('pending','waiting','saved','late','confirmed','all') then
    raise exception 'invalid delivery filter' using errcode = '22023';
  end if;
  if left(q,1) = '#' then
    if q !~ '^#[1-9][0-9]{0,18}$' then
      raise exception 'invalid delivery number' using errcode = '22023';
    end if;
    if substring(q from 2)::numeric > 9223372036854775807 then
      raise exception 'invalid delivery number' using errcode = '22023';
    end if;
    by_number := substring(q from 2)::bigint;
  end if;
  return query
    with deliveries as (
      select a.*, p.name, p.banned, p.last_seen,
        case when a.applied_at is not null then 'confirmed'
          when (p.profile -> 'appliedActions') @> jsonb_build_array(a.id) then 'saved'
          else 'waiting' end as delivery_state,
        a.applied_at is null and a.created_at <= now() - interval '24 hours' as late
      from public.admin_actions a join public.players p on p.id = a.player_id
      where (p_before is null or a.id < p_before)
        and (q = '' or (by_number is not null and a.id = by_number)
          or (by_number is null and (a.player_id = q or
            (q !~ '^(steam|epic):' and strpos(lower(p.name), lower(q)) > 0))))
        and (p_state = 'all' or (p_state = 'confirmed') = (a.applied_at is not null))
    ), page as (
      select * from deliveries
      where p_state in ('all','pending') or (p_state = 'late' and late) or delivery_state = p_state
      order by id desc limit 11
    )
    select jsonb_build_object(
      'id', a.id::text, 'player_id', a.player_id, 'name', a.name, 'banned', a.banned,
      'kind', a.kind, 'amount', a.amount, 'item_id', a.item_id, 'note', a.note,
      'created_at', a.created_at, 'applied_at', a.applied_at, 'last_seen', a.last_seen,
      'state', a.delivery_state, 'late', a.late, 'reason', l.reason, 'request_id', l.request_id
    )
    from page a left join public.operation_log l on l.action_id = a.id and l.player_id = a.player_id
    order by a.id desc;
end $$;
revoke all on function public.ops_deliveries(text,text,bigint) from public, anon, service_role;
grant execute on function public.ops_deliveries(text,text,bigint) to authenticated;
commit;
