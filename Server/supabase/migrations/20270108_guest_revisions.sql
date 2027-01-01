-- Guest summaries use optimistic writes. Existing guests upgrade on the first
-- conditional write. A previous client cannot subsequently overwrite that row.
begin;
alter table public.players
  add column guest_revision text not null default 'none',
  add column guest_updates bigint not null default 0,
  add constraint guest_revision_shape check (
    (guest_revision='none' and guest_updates=0) or
    (platform='guest' and guest_updates>0 and guest_revision ~ '^[0-9a-f]{32}$'
      and guest_revision <> repeat('0',32))
  );

create or replace function public.save_guest_snapshot(
  p_guest text, p_name text, p_wallet integer, p_games integer, p_wins integer, p_version text
) returns boolean language plpgsql security definer set search_path = '' as $$
begin
  if p_guest is null or p_guest !~ '^[0-9a-f]{32}$' or
     p_name is null or length(btrim(p_name)) not between 1 and 16 or p_name ~ '[[:cntrl:]<>]' or
     p_wallet is null or p_wallet < 0 or p_games is null or p_games < 0 or
     p_wins is null or p_wins not between 0 and p_games or
     p_version is null or length(p_version)>64 or p_version ~ '[[:cntrl:]<>]' then
    raise exception 'invalid guest snapshot' using errcode='22023';
  end if;
  insert into public.players as player
    (id,platform,platform_user_id,name,wallet,games,wins,game_version)
  values ('guest:'||p_guest,'guest',p_guest,btrim(p_name),p_wallet,p_games,p_wins,p_version)
  on conflict (id) do update set
    name=excluded.name, wallet=excluded.wallet, games=excluded.games, wins=excluded.wins,
    game_version=excluded.game_version, last_seen=statement_timestamp(), updated_at=statement_timestamp()
  where player.platform='guest' and player.platform_user_id=p_guest and not player.verified
    and player.guest_revision='none';
  return found;
end $$;

-- Explicit comparison only. Return no profile JSON, device key, or operator data.
create function public.review_guest_snapshot(p_guest text)
returns jsonb language sql stable security definer set search_path = '' as $$
  select coalesce((
    select jsonb_build_object('result','review','revision',guest_revision,
      'name',name,'wallet',wallet,'games',games,'wins',wins)
    from public.players
    where p_guest ~ '^[0-9a-f]{32}$' and id='guest:'||p_guest
      and platform='guest' and platform_user_id=p_guest and not verified
  ),jsonb_build_object('result','missing','revision','none'));
$$;
revoke all on function public.review_guest_snapshot(text) from public, anon, authenticated;
grant execute on function public.review_guest_snapshot(text) to service_role;

create function public.commit_guest_snapshot(
  p_guest text, p_name text, p_wallet integer, p_games integer, p_wins integer,
  p_version text, p_base text, p_revision text
) returns jsonb language plpgsql security definer set search_path = '' as $$
declare
  current_row public.players%rowtype;
  outcome text;
begin
  if p_guest is null or p_guest !~ '^[0-9a-f]{32}$' or
     p_name is null or length(btrim(p_name)) not between 1 and 16 or p_name ~ '[[:cntrl:]<>]' or
     p_wallet is null or p_wallet < 0 or p_games is null or p_games < 0 or
     p_wins is null or p_wins not between 0 and p_games or
     p_version is null or length(p_version)>64 or p_version ~ '[[:cntrl:]<>]' then
    raise exception 'invalid guest snapshot' using errcode='22023';
  end if;
  if p_base is null or p_revision is null or p_revision=p_base
    or p_revision !~ '^[0-9a-f]{32}$' or p_revision=repeat('0',32)
    or (p_base<>'none' and (p_base !~ '^[0-9a-f]{32}$' or p_base=repeat('0',32))) then
    raise exception 'invalid guest revision' using errcode='22023';
  end if;

  if p_base='none' then
    insert into public.players
      (id,platform,platform_user_id,name,wallet,games,wins,game_version,guest_revision,guest_updates)
    values ('guest:'||p_guest,'guest',p_guest,btrim(p_name),p_wallet,p_games,p_wins,p_version,p_revision,1)
    on conflict (id) do nothing;
    if found then return jsonb_build_object('result','saved','revision',p_revision); end if;
  end if;
  select * into current_row from public.players
    where id='guest:'||p_guest and platform='guest' and platform_user_id=p_guest and not verified
    for update;
  if not found then
    return jsonb_build_object('result','conflict','revision','none');
  end if;

  if current_row.guest_revision=p_revision then
    -- The acknowledgement was lost. If local progress changed while offline,
    -- acknowledge the earlier write and request a new revision for the new data.
    outcome := case when (current_row.name,current_row.wallet,current_row.games,current_row.wins,current_row.game_version)
      = (btrim(p_name),p_wallet,p_games,p_wins,p_version) then 'repeat' else 'refresh' end;
    return jsonb_build_object('result',outcome,'revision',p_revision);
  end if;
  if current_row.guest_revision<>p_base then
    return jsonb_build_object('result','conflict','revision',current_row.guest_revision);
  end if;
  update public.players set name=btrim(p_name),wallet=p_wallet,games=p_games,wins=p_wins,
    game_version=p_version,guest_revision=p_revision,guest_updates=guest_updates+1,
    last_seen=clock_timestamp(),updated_at=clock_timestamp() where id=current_row.id;
  return jsonb_build_object('result','saved','revision',p_revision);
end $$;
revoke all on function public.commit_guest_snapshot(text,text,integer,integer,integer,text,text,text)
  from public, anon, authenticated;
grant execute on function public.commit_guest_snapshot(text,text,integer,integer,integer,text,text,text) to service_role;

create or replace function public.ops_bound_status(p_stage text, p_summary boolean default false)
returns jsonb language plpgsql stable security definer set search_path = '' as $$
declare
  result jsonb;
begin
  if not private.is_admin() or not public.stage_matches(p_stage) then
    raise exception 'stage unavailable' using errcode='42501';
  end if;
  result := public.ops_stage_status(p_summary) || jsonb_build_object('schema',13);
  if p_summary then
    select result || jsonb_build_object('guests',count(*),
      'guest_legacy',count(*) filter (where guest_updates=0)) into result
    from public.players where platform='guest';
  end if;
  return result;
end $$;
commit;
