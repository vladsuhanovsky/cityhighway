-- Disposable empty PostgreSQL database only. Simulate Supabase roles and auth.uid().
\set ON_ERROR_STOP on
create role anon;
create role authenticated;
create role service_role bypassrls;
create schema auth;
create table auth.users(id uuid primary key);
create function auth.uid() returns uuid language sql stable as $$
  select nullif(current_setting('request.jwt.claim.sub', true),'')::uuid
$$;
grant usage on schema auth to authenticated;
\ir ../supabase/migrations/20261119_players_admin.sql
\ir ../supabase/migrations/20261120_social_records_clubs.sql
\ir ../supabase/migrations/20261125_idempotent_social_records.sql
\ir ../supabase/migrations/20261230_operations.sql
\ir ../supabase/migrations/20261231_live_seats.sql
\ir ../supabase/migrations/20270101_result_review.sql

-- Exercise the upgrade from the permissive legacy grants.
grant all on public.players, public.admins, public.admin_actions to authenticated, anon;
grant all on public.admin_actions to service_role;
\ir ../supabase/migrations/20270102_delivery.sql
\ir ../supabase/migrations/20270103_sync_finish.sql
\ir ../supabase/migrations/20270104_cutover.sql
\ir ../supabase/migrations/20270105_stage_status.sql
\ir ../supabase/migrations/20270106_stage_binding.sql
\ir ../supabase/migrations/20270107_guest_profiles.sql
\ir ../supabase/migrations/20270108_guest_revisions.sql
\ir preflight.sql

insert into auth.users values ('11111111-1111-4111-8111-111111111111');
insert into public.admins(user_id) select id from auth.users;
insert into public.players(id,platform,platform_user_id,wallet,updated_at)
  values ('steam:123456','steam','123456',12,'2026-01-01');
set role service_role;
insert into public.match_reports(id,player_id,submission_hash,mode,map_name,map_path,score,won,game_version,updated_at)
  values ('22222222-2222-4222-8222-222222222222','steam:123456',repeat('a',64),'classic','Moscow','moscow',40,true,'1','2026-01-01')
  on conflict (player_id,submission_hash) do nothing;
reset role;
set role authenticated;
set request.jwt.claim.sub='33333333-3333-4333-8333-333333333333';
do $$
begin
  if exists(select from public.match_reports) then raise exception 'non-admin read'; end if;
  begin
    perform public.ops_apply(gen_random_uuid(),'steam:123456',null,'2026-01-01','ban','public','private');
    raise exception 'non-admin write';
  exception when insufficient_privilege then null;
  end;
end $$;

set request.jwt.claim.sub='11111111-1111-4111-8111-111111111111';
select public.ops_apply('44444444-4444-4444-8444-444444444444','steam:123456',null,'2026-01-01','grant_influence','6','internal only');
select public.ops_apply(gen_random_uuid(),'steam:123456','22222222-2222-4222-8222-222222222222','2026-01-01','corrected','55','score review');
do $$
begin
  if (select count(*) from public.operation_log) <> 2 then raise exception 'audit missing'; end if;
  if not exists(select from public.match_reports where score=40 and reviewed_score=55) then raise exception 'original lost'; end if;
  begin
    update public.operation_log set reason='tampered';
    raise exception 'audit mutable';
  exception when insufficient_privilege then null;
  end;
  begin
    perform public.ops_apply(gen_random_uuid(),'steam:123456',null,'2026-01-01','message','hi','stale row');
    raise exception 'accepted stale version';
  exception when raise_exception then if sqlerrm <> 'stale selection' then raise; end if;
  end;
end $$;
reset role;
do $$
declare stamp timestamptz;
begin
  select updated_at into stamp from public.players where id='steam:123456';
  begin
    perform public.ops_apply('44444444-4444-4444-8444-444444444444','steam:123456',null,stamp,'message','hi','duplicate');
    raise exception 'accepted duplicate';
  exception when unique_violation then null;
  end;
  begin
    perform public.ops_apply(gen_random_uuid(),'steam:123456',null,stamp,'set_wallet','0','double adjustment');
    raise exception 'accepted pending adjustment';
  exception when raise_exception then if sqlerrm <> 'wallet change pending' then raise; end if;
  end;
  if (select count(*) from public.admin_actions) <> 1 or not exists(
    select from public.admin_actions where amount=6 and note='' and created_by=auth.uid())
    then raise exception 'queue mismatch'; end if;
  if (select wallet from public.players where id='steam:123456') <> 12 then raise exception 'balance overwritten'; end if;
  perform public.ops_apply(gen_random_uuid(),'steam:123456',null,stamp,'ban','visible reason','private reason');
  if not exists(select from public.players where banned and ban_reason='visible reason') then raise exception 'ban failed'; end if;
end $$;
-- Observe grouped tables under the same admin identity, without granting
-- direct access to private rows. Delayed pulses cannot reopen a closed seat.
insert into public.players(id,platform,platform_user_id,name,verified) values
 ('steam:111111','steam','111111','Blue',true),('steam:222222','steam','222222','Red',true);
set role service_role;
do $$
declare
  a uuid := gen_random_uuid();
  b uuid := gen_random_uuid();
  c uuid := gen_random_uuid();
  m uuid := gen_random_uuid();
begin
  if not public.live_pulse('steam:111111',a,m,1,'classic','City',3,0,true,9,false)
    or not public.live_pulse('steam:222222',b,m,2,'classic','City',3,1,false,8,false)
    then raise exception 'missing seat'; end if;
  if public.live_pulse('steam:222222',b,m,1,'classic','City',3,1,false,1,false)
    then raise exception 'accepted stale sequence'; end if;
  if not public.live_pulse('steam:222222',c,m,1,'classic','City',3,1,false,10,false)
    then raise exception 'rejoin failed'; end if;
  if public.live_pulse('steam:222222',b,m,4,'classic','City',3,1,false,12,true)
    then raise exception 'late exit'; end if;
  if public.live_pulse('steam:123456',gen_random_uuid(),m,1,'classic','City',3,2,false,12,false)
    then raise exception 'blocked player visible'; end if;
  b := gen_random_uuid();
  perform public.live_pulse('steam:222222',b,m,2,'classic','City',3,1,false,3,true);
  if public.live_pulse('steam:222222',b,m,1,'classic','City',3,1,false,3,false)
    then raise exception 'exit before first pulse'; end if;
end $$;
reset role;
set role authenticated;
do $$
declare details jsonb;
begin
  select * into details from public.ops_live('blue','classic',0);
  if details is null or details->>'connected'<>'2' or details#>>'{members,1,commands}'<>'10'
    then raise exception 'participant or grouping lost'; end if;
  if exists(select from public.ops_live('','coop',0)) then raise exception 'mode filter failed'; end if;
  begin
    perform public.live_pulse('steam:111111',gen_random_uuid(),gen_random_uuid(),1,'coop','City',2,0,true,0,false);
    raise exception 'admin fabricated a pulse';
  exception when insufficient_privilege then null;
  end;
end $$;
set request.jwt.claim.sub='33333333-3333-4333-8333-333333333333';
do $$
begin
  begin
    perform public.ops_live();
    raise exception 'non-admin read live tables';
  exception when insufficient_privilege then null;
  end;
end $$;
reset role;
set request.jwt.claim.sub='11111111-1111-4111-8111-111111111111';
update private.live_seats set seen_at=now()-interval '91 seconds' where host;
do $$
declare details jsonb;
begin
  select * into details from public.ops_live('steam:222222','all',0);
  if details is null or details->>'connected'<>'1' or details->>'has_host'<>'false'
    then raise exception 'expired host visible'; end if;
end $$;
\ir review-smoke.sql
\ir delivery-smoke.sql
\ir sync-smoke.sql
\ir stage-status-smoke.sql
\ir guest-smoke.sql
\ir guest-revision-smoke.sql
select 'operations smoke passed';
