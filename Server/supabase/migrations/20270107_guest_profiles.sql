-- Opt-in, self-reported local profiles. No Steam identity, inventory or remote save.
begin;
alter table public.players drop constraint players_platform_check;
alter table public.players add constraint players_platform_check
  check (platform in ('steam','epic','guest'));
alter table public.players add constraint guest_identity check (
  case when platform='guest' then
    platform_user_id ~ '^[0-9a-f]{32}$' and id='guest:'||platform_user_id
    and not verified and not banned and profile='{}'::jsonb
    and wallet>=0 and games>=0 and wins between 0 and games
  else id not like 'guest:%' end
);
create index players_platform_seen on public.players(platform,last_seen desc,id);

-- The service derives the public ID from a random device credential. Neither
-- the credential nor the local statistics ID is stored in the database.
create function public.save_guest_snapshot(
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
  where player.platform='guest' and player.platform_user_id=p_guest and not player.verified;
  return found;
end $$;
revoke all on function public.save_guest_snapshot(text,text,integer,integer,integer,text)
  from public, anon, authenticated;
grant execute on function public.save_guest_snapshot(text,text,integer,integer,integer,text) to service_role;

-- Even an older operator console cannot enqueue an undeliverable reward.
alter table public.admin_actions add constraint no_guest_delivery check (player_id not like 'guest:%');
-- Keep the aggregate admin-only. Brief checks before edits do not count players.
create or replace function public.ops_bound_status(p_stage text, p_summary boolean default false)
returns jsonb language plpgsql stable security definer set search_path = '' as $$
declare
  result jsonb;
begin
  if not private.is_admin() or not public.stage_matches(p_stage) then
    raise exception 'stage unavailable' using errcode='42501';
  end if;
  result := public.ops_stage_status(p_summary) || jsonb_build_object('schema',12);
  if p_summary then
    result := result || jsonb_build_object('guests',(select count(*) from public.players where platform='guest'));
  end if;
  return result;
end $$;
commit;
