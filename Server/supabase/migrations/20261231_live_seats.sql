-- Temporary, self-reported Steam table presence. No commands, IPs, tickets or reconnect tokens.
begin;
create table private.live_seats (
  player_id text not null references public.players(id) on delete cascade,
  connection uuid not null,
  match_id uuid not null,
  seq integer not null check (seq > 0),
  mode text not null check (mode in ('classic','coop')),
  map_name text not null check (length(map_name) between 1 and 64),
  seats integer not null check (seats between 1 and 8),
  seat integer not null check (seat >= 0 and seat < seats),
  host boolean not null,
  commands integer not null check (commands between 0 and 1000000),
  closed boolean not null,
  seen_at timestamptz not null default clock_timestamp(),
  primary key (player_id, connection)
);
create index live_seats_seen on private.live_seats(seen_at);
alter table private.live_seats enable row level security;
revoke all on private.live_seats from public, anon, authenticated;

-- An exit arriving before the first pulse creates a tombstone. A reconnect
-- gets a new connection ID, so a delayed exit cannot close the new seat.
create function public.live_pulse(p_player text, p_connection uuid, p_match uuid, p_sequence integer,
  p_mode text, p_map text, p_seats integer, p_seat integer, p_host boolean, p_commands integer,
  p_leaving boolean) returns boolean language plpgsql security definer set search_path = '' as $$
begin
  perform 1 from public.players where id=p_player and verified and not banned for update;
  if not found then return false; end if;
  -- Bound the cleanup work of any single pulse. Visibility expires independently.
  delete from private.live_seats where (player_id,connection) in (
    select player_id,connection from private.live_seats where seen_at < now() - interval '15 minutes'
    order by seen_at limit 64 for update skip locked
  );
  if not exists (select from private.live_seats where player_id=p_player and connection=p_connection)
    and (select count(*) from private.live_seats where player_id=p_player) >= 32 then return false; end if;
  insert into private.live_seats as current_seat
    (player_id,connection,match_id,seq,mode,map_name,seats,seat,host,commands,closed)
    values (p_player,p_connection,p_match,p_sequence,p_mode,p_map,p_seats,p_seat,p_host,p_commands,p_leaving)
  on conflict (player_id,connection) do update
    set seq=excluded.seq, commands=excluded.commands, closed=excluded.closed, seen_at=clock_timestamp()
    where not current_seat.closed and current_seat.seq < excluded.seq
      and current_seat.match_id=excluded.match_id and current_seat.mode=excluded.mode
      and current_seat.seat=excluded.seat and current_seat.host=excluded.host;
  if not found then return false; end if;
  if not p_leaving then
    update private.live_seats set closed=true where player_id=p_player
      and connection<>p_connection and not closed;
  end if;
  return true;
end;
$$;
revoke all on function public.live_pulse(text,uuid,uuid,integer,text,text,integer,integer,boolean,integer,boolean)
  from public,anon,authenticated;
grant execute on function public.live_pulse(text,uuid,uuid,integer,text,text,integer,integer,boolean,integer,boolean)
  to service_role;

-- Filter after grouping so looking up one player still shows the other seats.
create function public.ops_live(p_query text default '', p_mode text default 'all', p_page integer default 0)
returns setof jsonb language plpgsql stable security definer set search_path = '' as $$
begin
  if auth.uid() is null or not private.is_admin() then
    raise exception 'admin required' using errcode = '42501';
  end if;
  if p_mode not in ('all','classic','coop') or length(p_query)>64
    or p_page is null or p_page not between 0 and 100000 then raise exception 'invalid filter'; end if;
  return query
  with recent as (
    select distinct on (s.player_id) s.*, p.name
    from private.live_seats s join public.players p on p.id=s.player_id
    where s.seen_at > now() - interval '90 seconds' and p.verified and not p.banned and not s.closed
    order by s.player_id, s.seen_at desc, s.connection
  ), active as (
    select *, row_number() over(partition by match_id order by host desc,seen_at desc,player_id) as priority
    from recent where not closed
  ), tables as (
    select match_id, max(seen_at) as latest, count(*) as connected,
      max(mode) filter(where priority=1) as game_mode, max(map_name) filter(where priority=1) as city,
      max(seats) filter(where priority=1) as capacity, bool_or(host) as has_host,
      jsonb_agg(jsonb_build_object('id',player_id,'name',name,'seat',seat,'host',host,'commands',commands,
        'age',greatest(0,floor(extract(epoch from now()-seen_at)))) order by seat,player_id)
        filter(where priority<=8) as members
    from active group by match_id
    having p_query='' or match_id::text=p_query or bool_or(player_id=p_query or
      strpos(lower(name),lower(p_query))>0)
  )
  select jsonb_build_object('id',match_id,'map_name',city,'mode',game_mode,'seats',capacity,
    'connected',connected,'has_host',has_host,'members',members,'seen_at',latest)
    from tables where p_mode='all' or game_mode=p_mode
    order by latest desc,match_id limit 11 offset p_page*10;
end;
$$;
revoke all on function public.ops_live(text,text,integer) from public,anon;
grant execute on function public.ops_live(text,text,integer) to authenticated;
commit;
