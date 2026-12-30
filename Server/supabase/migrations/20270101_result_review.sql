-- Apply before deploying journal-aware replay ingestion. Reconciliation is
-- a separate, explicitly confirmed administrator action, never a score edit.
begin;
alter table public.match_reports add column removed_from_results boolean not null default false;
alter table public.club_report_receipts add column credited_amount integer
  check (credited_amount between 0 and 1000);

-- Keep a private copy of each validated replay on journal-enabled boards.
-- A pre-migration high score has no report_id and cannot be moderated by guesswork.
create table private.record_pool (
  id uuid primary key default gen_random_uuid(),
  report_id uuid unique references public.match_reports(id) on delete cascade,
  player_id text not null references public.players(id) on delete cascade,
  mode text not null check (mode in ('classic','coop')),
  map_path text not null,
  map_name text not null,
  score integer not null check (score between -100 and 1000),
  won boolean not null,
  seats integer not null check (seats between 1 and 8),
  seed integer not null,
  replay text not null check (length(replay) between 1 and 716800),
  game_version text not null,
  created_at timestamptz not null
);
create index record_pool_by_board on private.record_pool(player_id,mode,map_path,score desc,created_at,id);
alter table private.record_pool enable row level security;
revoke all on private.record_pool from public,anon,authenticated;

create function public.journal_best(
  p_player text, p_mode text, p_map_path text, p_map_name text,
  p_score integer, p_won boolean, p_seats integer, p_seed integer,
  p_replay text, p_game_version text, p_submission_hash text
) returns jsonb language plpgsql security definer set search_path = '' as $$
declare
  entry public.match_reports%rowtype;
  prior public.records%rowtype;
begin
  perform 1 from public.players where id=p_player for update;
  select * into strict entry from public.match_reports
    where player_id=p_player and submission_hash=p_submission_hash for update;
  if (entry.mode,entry.map_path,entry.score,entry.won,entry.seats) is distinct from
     (p_mode,p_map_path,p_score,p_won,p_seats) then raise exception 'report mismatch'; end if;

  -- Unity requires best >= submitted score to acknowledge delivery. This
  -- echo acknowledges the duplicate without reinstating it on the board.
  if entry.removed_from_results then
    return jsonb_build_object('best',p_score,'improved',false,'suppressed',true);
  end if;
  select * into prior from public.records
    where player_id=p_player and mode=p_mode and map_path=p_map_path for update;
  if found and prior.replay <> p_replay and not exists(
    select from private.record_pool where player_id=p_player and mode=p_mode and map_path=p_map_path
      and score=prior.score and replay=prior.replay
  ) then
    insert into private.record_pool(player_id,mode,map_path,map_name,score,won,seats,seed,replay,game_version,created_at)
      values(p_player,p_mode,p_map_path,prior.map_name,prior.score,prior.won,prior.seats,prior.seed,
        prior.replay,prior.game_version,prior.created_at);
  end if;
  -- A previously archived legacy winner may be uploaded again after rollout.
  -- Link the exact replay once rather than leaving an unmoderated duplicate.
  update private.record_pool set report_id=entry.id
    where player_id=p_player and mode=p_mode and map_path=p_map_path and score=p_score
      and report_id is null and replay=p_replay
      and not exists(select from private.record_pool where report_id=entry.id);
  insert into private.record_pool(report_id,player_id,mode,map_path,map_name,score,won,seats,seed,replay,game_version,created_at)
    values(entry.id,p_player,p_mode,p_map_path,p_map_name,p_score,p_won,p_seats,p_seed,p_replay,p_game_version,entry.created_at)
    on conflict (report_id) do nothing;
  return public.record_upsert_best(p_player,p_mode,p_map_path,p_map_name,p_score,p_won,p_seats,
    p_seed,p_replay,p_game_version);
end $$;
revoke all on function public.journal_best(text,text,text,text,integer,boolean,integer,integer,text,text,text)
  from public,anon,authenticated;
grant execute on function public.journal_best(text,text,text,text,integer,boolean,integer,integer,text,text,text)
  to service_role;

create or replace function public.club_contribute_once(
  p_club uuid, p_week text, p_player text, p_kind text, p_target integer,
  p_amount integer, p_submission_hash text
)
returns jsonb
language plpgsql security definer set search_path = ''
as $$
declare
  inserted boolean := false;
  completed boolean := false;
begin
  if p_submission_hash is null or
     p_submission_hash !~ '^[0-9a-f]{64}$' or
     p_amount is null or p_amount not between 0 and 1000 or
     p_target is null or p_target < 1 then
    raise exception 'invalid club report';
  end if;

  -- Serialize a delayed retry with the moderator's change. Do not remove the receipt.
  perform 1 from public.match_reports where player_id=p_player
    and submission_hash=p_submission_hash for update;
  if exists(select from public.match_reports where player_id=p_player
    and submission_hash=p_submission_hash and removed_from_results) then
    return jsonb_build_object('accepted',false,'closed',false);
  end if;

  -- A stale membership read in the Edge Function cannot contribute to
  -- a club that the player has already left.
  if not exists (
    select 1 from public.club_members
      where club_id = p_club and player_id = p_player
      for key share
  ) then
    raise exception 'club membership changed';
  end if;

  insert into public.club_report_receipts
    (player_id, submission_hash, club_id, week, credited_amount)
  values (p_player, p_submission_hash, p_club, p_week, p_amount)
  on conflict (player_id, submission_hash) do nothing
  returning true into inserted;

  if not coalesce(inserted, false) then
    return jsonb_build_object('accepted', false, 'closed', false);
  end if;

  completed := public.club_contribute(
    p_club, p_week, p_player, p_kind, p_target, p_amount);
  -- The club keeps any logo already awarded. Crossing the same goal
  -- after a review must not award another one.
  if completed and exists(select from public.club_logos where club_id=p_club and week=p_week)
    then completed := false; end if;
  return jsonb_build_object('accepted', true, 'closed', completed);
end;
$$;

revoke all on function public.club_contribute_once(
  uuid, text, text, text, integer, integer, text
) from public, anon, authenticated;
grant execute on function public.club_contribute_once(
  uuid, text, text, text, integer, integer, text
) to service_role;

-- A delayed logo grant can race with a review after the contribution commits.
create function private.check_week_grant() returns trigger
language plpgsql security definer set search_path = '' as $$
begin
  if new.week <> '' then
    perform 1 from public.club_weeks where club_id=new.club_id and week=new.week
      and completed_at is not null for update;
    if not found or exists(select from public.club_logos where club_id=new.club_id and week=new.week)
      then raise exception 'weekly grant not available'; end if;
  end if;
  return new;
end $$;
revoke all on function private.check_week_grant() from public,anon,authenticated;
create trigger check_week_grant before insert on public.club_logos
  for each row execute function private.check_week_grant();

-- A preview never changes data. Confirmation sends back that exact JSON.
-- Recompute under row locks to catch a changed board, week or decision.
create function public.ops_reconcile(p_report uuid, p_expected timestamptz,
  p_preview jsonb default null, p_request uuid default null, p_reason text default null)
returns jsonb language plpgsql security definer set search_path = '' as $$
declare
  target public.match_reports%rowtype;
  current_best public.records%rowtype;
  winner private.record_pool%rowtype;
  receipt public.club_report_receipts%rowtype;
  goal public.club_weeks%rowtype;
  member public.club_contrib%rowtype;
  actor_id uuid := auth.uid();
  owner_id text;
  removing boolean;
  factor integer;
  delta integer;
  impact jsonb;
  prior jsonb;
  proposed jsonb;
begin
  if actor_id is null or not private.is_admin() then
    raise exception 'admin required' using errcode = '42501';
  end if;
  select player_id into owner_id from public.match_reports where id=p_report;
  perform 1 from public.players where id=owner_id for update;
  select * into target from public.match_reports where id=p_report for update;
  if not found or p_expected is distinct from target.updated_at then raise exception 'stale selection'; end if;
  removing := target.review_state='excluded';
  if target.review_state not in ('excluded','cleared') or target.removed_from_results=removing
    then raise exception 'decision not actionable'; end if;
  factor := case when removing then -1 else 1 end;
  if target.mode<>'magnate' then
    if not exists(select from private.record_pool where report_id=target.id)
      then raise exception 'missing replay evidence'; end if;
    select * into current_best from public.records
      where player_id=owner_id and mode=target.mode and map_path=target.map_path for update;
    if found and not exists(select from private.record_pool
      where player_id=owner_id and mode=target.mode and map_path=target.map_path
        and score=current_best.score and replay=current_best.replay)
      then raise exception 'unknown board result'; end if;
    select candidate.* into winner
      from private.record_pool candidate
      left join public.match_reports r on candidate.report_id=r.id
      where candidate.player_id=owner_id and candidate.mode=target.mode and candidate.map_path=target.map_path
        and case when candidate.report_id=target.id then not removing
                 else not coalesce(r.removed_from_results,false) end
      order by candidate.score desc, (candidate.replay=current_best.replay) desc,
        candidate.created_at,candidate.id limit 1;
  end if;
  select * into receipt from public.club_report_receipts
    where player_id=owner_id and submission_hash=target.submission_hash for update;
  if found then
    if receipt.credited_amount is null then raise exception 'missing club evidence'; end if;
    select * into member from public.club_contrib
      where club_id=receipt.club_id and week=receipt.week and player_id=owner_id for update;
    select * into goal from public.club_weeks
      where club_id=receipt.club_id and week=receipt.week for update;
    delta := factor*receipt.credited_amount;
    if member.games is null or goal.progress is null or member.games+factor<0
       or member.amount+delta<0 or goal.progress+delta<0
      then raise exception 'missing club evidence'; end if;
  elsif target.mode='magnate' then
    raise exception 'missing club evidence';
  end if;

  prior := jsonb_build_object('best',current_best.score,'progress',goal.progress,'amount',member.amount,
    'games',member.games,'removed',target.removed_from_results);
  proposed := jsonb_build_object('best',winner.score,'progress',goal.progress+delta,'amount',member.amount+delta,
    'games',member.games+factor,'removed',removing);
  impact := jsonb_build_object('report',target.id,'player',owner_id,'version',target.updated_at,
    'winner',winner.id,'boardVersion',current_best.created_at,'club',receipt.club_id,
    'week',receipt.week,'goal',goal.goal_target,'kind',goal.goal_kind,'before',prior,'after',proposed);
  if p_request is null and p_preview is null then return impact; end if;
  if p_request is null or p_preview is distinct from impact then raise exception 'preview changed'; end if;
  if p_reason is null or length(btrim(p_reason)) not between 4 and 400
    then raise exception 'invalid reason'; end if;

  if target.mode<>'magnate' then
    if winner.id is null then
      delete from public.records where id=current_best.id;
    elsif current_best.id is null then
      insert into public.records(player_id,mode,map_path,map_name,score,won,seats,seed,replay,game_version,created_at)
        values(owner_id,winner.mode,winner.map_path,winner.map_name,winner.score,winner.won,
          winner.seats,winner.seed,winner.replay,winner.game_version,winner.created_at);
    elsif current_best.replay is distinct from winner.replay then
      update public.records set map_name=winner.map_name,score=winner.score,won=winner.won,
        seats=winner.seats,seed=winner.seed,replay=winner.replay,game_version=winner.game_version,
        created_at=winner.created_at where id=current_best.id;
    end if;
  end if;
  if receipt.club_id is not null then
    update public.club_contrib set games=games+factor,amount=amount+delta
      where club_id=receipt.club_id and week=receipt.week and player_id=owner_id;
    update public.club_weeks set progress=progress+delta,
      completed_at=case when progress+delta>=goal_target then coalesce(completed_at,now()) end
      where club_id=receipt.club_id and week=receipt.week;
  end if;
  update public.match_reports set removed_from_results=removing where id=target.id;
  insert into public.operation_log(request_id,actor,player_id,report_id,kind,reason,before_data,after_data)
    values(p_request,actor_id,owner_id,target.id,case when removing then 'remove_result' else 'restore_result' end,
      btrim(p_reason),prior,proposed || jsonb_build_object('club',receipt.club_id,'week',receipt.week));
  return jsonb_build_object('request',p_request,'applied',true);
end $$;
revoke all on function public.ops_reconcile(uuid,timestamptz,jsonb,uuid,text) from public,anon;
grant execute on function public.ops_reconcile(uuid,timestamptz,jsonb,uuid,text) to authenticated;
commit;
