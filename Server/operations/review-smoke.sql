-- Included only by the disposable smoke database, never by the deployment.
insert into public.players(id,platform,platform_user_id,verified) values ('steam:555555','steam','555555',true);
insert into public.clubs(id,name,tag,invite_code)
  values ('cccccccc-1111-4111-8111-111111111111','Reviewers','QA','review');
insert into public.club_members(player_id,club_id) values ('steam:555555','cccccccc-1111-4111-8111-111111111111');
insert into public.match_reports(player_id,submission_hash,mode,map_name,map_path,score,won,seats,game_version)
  select 'steam:555555',repeat(k,64),'classic','Town','map/a',points,true,2,'1'
  from (values ('a',100),('b',85),('c',90)) s(k,points);
insert into public.match_reports(player_id,submission_hash,mode,map_name,map_path,score,won,game_version)
  values ('steam:555555',repeat('d',64),'magnate','Town','',20,true,'1');

set role service_role;
select public.record_upsert_best('steam:555555','classic','map/a','Town',55,true,2,7,'old','1');
select public.record_upsert_best('steam:555555','classic','map/other','Town',500,true,2,7,'other','1');
select public.journal_best('steam:555555','classic','map/a','Town',100,true,2,8,'best','1',repeat('a',64));
select public.journal_best('steam:555555','classic','map/a','Town',85,true,2,9,'second','1',repeat('b',64));
select public.club_contribute_once('cccccccc-1111-4111-8111-111111111111','2026-W48','steam:555555','contracts',5,5,repeat('a',64));
reset role;
insert into public.club_logos(club_id,week,logo) values ('cccccccc-1111-4111-8111-111111111111','2026-W48','earned');
set role authenticated;
set request.jwt.claim.sub='33333333-3333-4333-8333-333333333333';
do $$
begin
  begin
    perform public.ops_reconcile(gen_random_uuid(),now());
    raise exception 'non-admin preview';
  exception when insufficient_privilege then null;
  end;
  begin
    perform public.journal_best('steam:555555','classic','map/a','Town',100,true,2,8,'best','1',repeat('a',64));
    raise exception 'authenticated cannot publish replays';
  exception when insufficient_privilege then null;
  end;
end $$;
reset role;
set request.jwt.claim.sub='11111111-1111-4111-8111-111111111111';
do $$
declare
  p text := 'steam:555555';
  club uuid := 'cccccccc-1111-4111-8111-111111111111';
  r public.match_reports%rowtype;
  preview jsonb;
  ack jsonb;
  op_id uuid := gen_random_uuid();
begin
  select * into strict r from public.match_reports where player_id=p and submission_hash=repeat('a',64);
  perform public.ops_apply(gen_random_uuid(),p,r.id,r.updated_at,'excluded','','invalid run');
  select * into r from public.match_reports where id=r.id;
  preview := public.ops_reconcile(r.id,r.updated_at);
  if preview#>>'{after,best}' is distinct from '85' or preview#>>'{after,progress}' is distinct from '0'
    or (select score from public.records where player_id=p and map_path='map/a')<>100 then raise exception 'bad preview'; end if;
  perform public.journal_best(p,'classic','map/a','Town',90,true,2,10,'third','1',repeat('c',64));
  begin
    perform public.ops_reconcile(r.id,r.updated_at,preview,op_id,'stale review');
    raise exception 'stale preview accepted';
  exception when raise_exception then if sqlerrm<>'preview changed' then raise; end if;
  end;
  preview := public.ops_reconcile(r.id,r.updated_at);
  begin
    perform public.ops_reconcile(r.id,r.updated_at,preview,op_id,'');
    raise exception 'empty reason accepted';
  exception when raise_exception then if sqlerrm<>'invalid reason' then raise; end if;
  end;
  perform public.ops_reconcile(r.id,r.updated_at,preview,op_id,'confirmed exclusion');
  if not exists(select from public.records where player_id=p and map_path='map/a' and score=90 and seed=10 and replay='third')
     or not exists(select from public.records where player_id=p and map_path='map/other' and score=500)
     or not exists(select from public.club_weeks where club_id=club and progress=0 and completed_at is null)
     or not exists(select from public.club_contrib where player_id=p and amount=0 and games=0)
     or not exists(select from public.operation_log where request_id=op_id and kind='remove_result')
     then raise exception 'partial application'; end if;
  begin
    perform public.ops_reconcile(r.id,r.updated_at,preview,op_id,'double tap');
    raise exception 'duplicate accepted';
  exception when raise_exception then if sqlerrm not in ('stale selection','decision not actionable') then raise; end if;
  end;
  ack := public.journal_best(p,'classic','map/a','Town',100,true,2,8,'best','1',repeat('a',64));
  if ack->>'suppressed' is distinct from 'true' then raise exception 'removed replay resubmitted'; end if;
  ack := public.club_contribute_once(club,'2026-W48',p,'contracts',5,5,repeat('a',64));
  if ack->>'accepted' is distinct from 'false' then raise exception 'duplicate credit'; end if;
  select * into r from public.match_reports where id=r.id;
  perform public.ops_apply(gen_random_uuid(),p,r.id,r.updated_at,'cleared','','appeal upheld');
  select * into r from public.match_reports where id=r.id;
  preview := public.ops_reconcile(r.id,r.updated_at);
  begin
    perform public.ops_reconcile(r.id,r.updated_at,preview,op_id,'reused id');
    raise exception 'audit id reused';
  exception when unique_violation then null;
  end;
  if (select progress from public.club_weeks where club_id=club)<>0 then raise exception 'audit rollback failed'; end if;
  perform public.ops_reconcile(r.id,r.updated_at,preview,gen_random_uuid(),'restore original');
  if not exists(select from public.records where player_id=p and map_path='map/a' and replay='best' and seed=8)
    or not exists(select from public.club_weeks where club_id=club and progress=5 and completed_at is not null)
    or (select count(*) from public.club_logos where club_id=club)<>1 then raise exception 'bad restoration'; end if;
  begin
    insert into public.club_logos(club_id,week,logo) values(club,'2026-W48','duplicate');
    raise exception 'duplicate logo granted';
  exception when raise_exception then if sqlerrm<>'weekly grant not available' then raise; end if;
  end;
end $$;
-- Magnate has no leaderboard replay. A receipt can still be reconciled in
-- its original club and week, including a zero contribution.
do $$
declare
  p text := 'steam:555555';
  club uuid := 'cccccccc-1111-4111-8111-111111111111';
  r public.match_reports%rowtype;
  preview jsonb;
begin
  perform public.club_contribute_once(club,'2026-W49',p,'cargo',15,0,repeat('d',64));
  select * into strict r from public.match_reports where player_id=p and submission_hash=repeat('d',64);
  perform public.ops_apply(gen_random_uuid(),p,r.id,r.updated_at,'excluded','','invalid Magnate');
  select * into r from public.match_reports where id=r.id;
  preview := public.ops_reconcile(r.id,r.updated_at);
  if preview#>>'{after,best}' is not null or preview#>>'{after,games}' is distinct from '0'
    then raise exception 'incorrect Magnate projection'; end if;
  perform public.ops_reconcile(r.id,r.updated_at,preview,gen_random_uuid(),'confirmed Magnate');
  if not exists(select from public.club_contrib where player_id=p and week='2026-W49' and games=0 and amount=0)
     or not exists(select from public.club_weeks where club_id=club and week='2026-W48' and progress=5)
     then raise exception 'wrong week changed'; end if;
end $$;

-- Removing the only replay must hide its personal best. Restore from the
-- original compressed content, never from a manually edited journal score.
insert into public.match_reports(player_id,submission_hash,mode,map_name,map_path,score,won,seats,game_version)
  values ('steam:555555',repeat('e',64),'coop','Town','map/solo',0,false,2,'1');
do $$
declare
  p text := 'steam:555555';
  r public.match_reports%rowtype;
  preview jsonb;
begin
  select * into r from public.match_reports where player_id=p and submission_hash=repeat('e',64);
  perform public.ops_apply(gen_random_uuid(),p,r.id,r.updated_at,'excluded','','check legacy');
  select * into r from public.match_reports where id=r.id;
  begin
    perform public.ops_reconcile(r.id,r.updated_at);
    raise exception 'guessed missing replay';
  exception when raise_exception then if sqlerrm<>'missing replay evidence' then raise; end if;
  end;
  perform public.journal_best(p,'coop','map/solo','Town',0,false,2,9,'zero','1',repeat('e',64));
  preview := public.ops_reconcile(r.id,r.updated_at);
  perform public.ops_reconcile(r.id,r.updated_at,preview,gen_random_uuid(),'remove sole replay');
  if exists(select from public.records where player_id=p and mode='coop') then raise exception 'record not removed'; end if;
  select * into r from public.match_reports where id=r.id;
  perform public.ops_apply(gen_random_uuid(),p,r.id,r.updated_at,'corrected','75','note only');
  select * into r from public.match_reports where id=r.id;
  begin
    perform public.ops_reconcile(r.id,r.updated_at);
    raise exception 'submitted manual score';
  exception when raise_exception then if sqlerrm<>'decision not actionable' then raise; end if;
  end;
  perform public.ops_apply(gen_random_uuid(),p,r.id,r.updated_at,'cleared','','restore original');
  select * into r from public.match_reports where id=r.id;
  preview := public.ops_reconcile(r.id,r.updated_at);
  perform public.ops_reconcile(r.id,r.updated_at,preview,gen_random_uuid(),'restore sole replay');
  if not exists(select from public.records where player_id=p and mode='coop' and score=0 and replay='zero')
     then raise exception 'lost original zero'; end if;
end $$;
-- A legacy best archived before its own retried upload is linked once.
insert into public.match_reports(player_id,submission_hash,mode,map_name,map_path,score,won,seats,game_version)
  values ('steam:555555',repeat('f',64),'classic','Town','map/a',55,true,2,'1');
select public.journal_best('steam:555555','classic','map/a','Town',55,true,2,7,'old','1',repeat('f',64));
do $$
begin
  if (select count(*) from private.record_pool where player_id='steam:555555' and replay='old')<>1
    or exists(select from private.record_pool where player_id='steam:555555' and replay='old' and report_id is null)
    then raise exception 'unlinked legacy duplicate'; end if;
end $$;
select 'review smoke passed';
