-- Stage 12. Apply after the social receipts migration, before enabling MATCH_JOURNAL.
begin;

create table public.match_reports (
  id uuid primary key default gen_random_uuid(),
  player_id text not null references public.players(id) on delete cascade,
  submission_hash text not null check (submission_hash ~ '^[0-9a-f]{64}$'),
  mode text not null check (mode in ('classic','coop','magnate')),
  map_name text not null check (length(map_name) between 1 and 64),
  map_path text not null,
  score integer not null check (score between -100 and 1000),
  won boolean not null,
  seats integer check (seats between 1 and 8),
  game_version text not null,
  created_at timestamptz not null default now(),
  updated_at timestamptz not null default now(),
  review_state text not null default 'received'
    check (review_state in ('received','review','cleared','excluded','corrected')),
  reviewed_score integer check (reviewed_score between -100 and 1000),
  unique (player_id, submission_hash)
);
create index match_recent on public.match_reports (created_at desc, id);
create index match_player on public.match_reports (player_id, created_at desc);
create index match_review on public.match_reports (review_state, created_at desc);
create trigger match_touch before update on public.match_reports
  for each row execute function private.touch_updated_at();

-- Deliberately separate staff-only reasons from messages visible in the game.
create table public.operation_log (
  request_id uuid primary key,
  actor uuid not null,
  player_id text not null,
  report_id uuid,
  kind text not null,
  reason text not null,
  before_data jsonb not null,
  after_data jsonb not null,
  action_id bigint,
  created_at timestamptz not null default now()
);
create index operation_recent on public.operation_log (created_at desc, request_id);
create index operation_player on public.operation_log (player_id, created_at desc);
alter table public.match_reports enable row level security;
alter table public.operation_log enable row level security;
revoke all on public.match_reports, public.operation_log from public, anon, authenticated;
grant select on public.match_reports, public.operation_log to authenticated;
grant insert, select on public.match_reports to service_role;
create policy match_admin_read on public.match_reports for select to authenticated
  using ((select private.is_admin()));
create policy operation_admin_read on public.operation_log for select to authenticated
  using ((select private.is_admin()));

-- All changes from this console and their audit entry commit together.
-- The unique request ID also fences a concurrent retry after a lost response.
create function public.ops_apply(
  p_request uuid, p_player text, p_report uuid, p_expected timestamptz,
  p_kind text, p_value text, p_reason text
) returns uuid language plpgsql security definer set search_path = '' as $$
declare
  actor_id uuid := auth.uid();
  profile_row public.players%rowtype;
  report_row public.match_reports%rowtype;
  old_data jsonb;
  new_data jsonb;
  queued bigint;
  amount_value integer := 0;
  item text := '';
  message text := '';
begin
  if actor_id is null or not private.is_admin() then
    raise exception 'admin required' using errcode = '42501';
  end if;
  if p_request is null or p_expected is null or p_kind is null or p_player is null
     or p_reason is null or length(btrim(p_reason)) not between 4 and 400
     or p_value is null or length(p_value) > 400 then
    raise exception 'invalid operation';
  end if;
  if p_report is null then
    select * into profile_row from public.players where id = p_player for update;
    if not found or profile_row.updated_at <> p_expected then raise exception 'stale selection'; end if;
    if p_kind in ('ban','unban') then
      if profile_row.banned = (p_kind = 'ban') or
        (p_kind = 'ban' and length(btrim(p_value)) not between 1 and 200)
        then raise exception 'invalid restriction'; end if;
      old_data := jsonb_build_object('banned', profile_row.banned, 'reason', profile_row.ban_reason);
      update public.players set banned = (p_kind = 'ban'),
        ban_reason = case when p_kind = 'ban' then btrim(p_value) else '' end
        where id = p_player;
      new_data := jsonb_build_object('banned', p_kind = 'ban', 'reason', case when p_kind = 'ban' then btrim(p_value) else '' end);
    elsif p_kind in ('grant_influence','set_wallet','grant_item','revoke_item','message') then
      if p_kind in ('grant_influence','set_wallet') then
        if p_value !~ '^-?[0-9]{1,7}$' then raise exception 'invalid amount'; end if;
        amount_value := p_value::integer;
        if abs(amount_value) > 1000000 or (p_kind = 'grant_influence' and amount_value = 0)
          or (p_kind = 'set_wallet' and amount_value < 0)
          or (p_kind = 'grant_influence' and profile_row.wallet::bigint + amount_value not between 0 and 2147483647)
          or profile_row.earned_total::bigint + greatest(0, amount_value::bigint -
            case when p_kind = 'set_wallet' then profile_row.wallet else 0 end) > 2147483647
          then raise exception 'invalid balance'; end if;
        if exists (select 1 from public.admin_actions where player_id = p_player
          and kind in ('grant_influence','set_wallet') and applied_at is null)
          then raise exception 'wallet change pending'; end if;
      elsif p_kind = 'message' then
        message := btrim(p_value);
        if message = '' then raise exception 'empty message'; end if;
      else
        if p_value !~ '^[A-Za-z0-9_./:-]{1,96}$' then raise exception 'invalid item'; end if;
        item := p_value;
      end if;
      old_data := jsonb_build_object('wallet', profile_row.wallet);
      insert into public.admin_actions(player_id, kind, amount, item_id, note)
        values(p_player,p_kind,amount_value,item,message) returning id into queued;
      new_data := jsonb_build_object('value',p_value,'queued',queued);
      -- Invalidate an open confirmation on a second workstation.
      update public.players set updated_at = clock_timestamp() where id = p_player;
    else raise exception 'unknown profile operation';
    end if;
  else
    select * into report_row from public.match_reports
      where id = p_report and player_id = p_player for update;
    if not found or report_row.updated_at <> p_expected then raise exception 'stale selection'; end if;
    if p_kind not in ('review','cleared','excluded','corrected') then raise exception 'unknown report operation'; end if;
    if p_kind = 'corrected' then
      if p_value !~ '^-?[0-9]{1,4}$' or p_value::integer not between -100 and 1000
        then raise exception 'invalid reviewed score'; end if;
      amount_value := p_value::integer;
    end if;
    old_data := jsonb_build_object('state',report_row.review_state,'original',report_row.score,'score',report_row.reviewed_score);
    update public.match_reports set review_state = p_kind,
      reviewed_score = case when p_kind = 'corrected' then amount_value end where id = p_report;
    new_data := jsonb_build_object('state',p_kind,'score',case when p_kind = 'corrected' then amount_value end);
  end if;
  insert into public.operation_log(request_id,actor,player_id,report_id,kind,reason,before_data,after_data,action_id)
    values (p_request,actor_id,p_player,p_report,p_kind,btrim(p_reason),old_data,new_data,queued);
  return p_request;
end;
$$;
revoke all on function public.ops_apply(uuid,text,uuid,timestamptz,text,text,text) from public, anon;
grant execute on function public.ops_apply(uuid,text,uuid,timestamptz,text,text,text) to authenticated;
commit;
