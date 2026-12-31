-- Only for the disposable smoke fixture, including its restored copy.
-- Explicit action numbers keep identity sequences unchanged on rollback.
begin;
set local role authenticated;
do $$
begin
  begin
    perform public.finish_player_sync('steam:111111',repeat('a',32),'{}');
    raise exception 'console could finalize sync';
  exception when insufficient_privilege then null;
  end;
end $$;
reset role;

update public.players set verified=true, profile=jsonb_build_object(
  'steamId','111111','cloudRevision',repeat('a',32),'pendingCloudRevision','',
  'appliedActions',jsonb_build_array(71001,71003))
  where id='steam:111111';
insert into public.admin_actions(id,player_id,kind,amount,note) overriding system value values
  (71001,'steam:111111','grant_influence',5,''),
  (71002,'steam:111111','message',0,'hello'),
  (71003,'steam:222222','message',0,'foreign');
-- Device B wins the next profile write between A's upload and acknowledgement.
update public.players set profile=jsonb_set(profile,'{cloudRevision}',to_jsonb(repeat('b',32)))
  where id='steam:111111';
set local role service_role;
do $$
declare
  response jsonb;
  recorded timestamptz;
begin
  response := public.finish_player_sync('steam:111111',repeat('a',32),array[71001]);
  if response <> '{"stale":true}'::jsonb or exists(select from public.admin_actions where id=71001 and applied_at is not null)
    then raise exception 'stale device got a delivery or confirmed a receipt'; end if;

  response := public.finish_player_sync('steam:111111',repeat('b',32),array[71001,71001,71002,71003]);
  if response->'acknowledged' is distinct from '[71001]'::jsonb or
    response->'actions' is distinct from '[{"id":71002,"kind":"message","amount":0,"item":"","note":"hello"}]'::jsonb or
    response->>'banned' is distinct from 'false' or response->>'stale' is distinct from 'false'
    then raise exception 'incorrect delivery response'; end if;
  select applied_at into strict recorded from public.admin_actions where id=71001;
  if recorded is null or exists(select from public.admin_actions where id in (71002,71003) and applied_at is not null)
    then raise exception 'unrequested or foreign receipt'; end if;

  response := public.finish_player_sync('steam:111111',repeat('b',32),array[71001]);
  if response->'acknowledged' is distinct from '[71001]'::jsonb or
     (select applied_at from public.admin_actions where id=71001) is distinct from recorded
    then raise exception 'lost response retry changed confirmation'; end if;
  begin
    perform public.finish_player_sync('steam:111111',repeat('b',32),array_fill(71001::bigint,array[501]));
    raise exception 'accepted oversized receipt batch';
  exception when invalid_parameter_value then null;
  end;
end $$;
reset role;

insert into public.admin_actions(id,player_id,kind,note) overriding system value
  select 72000+n,'steam:111111','message','sample' from generate_series(1,501) n;
set local role service_role;
do $$
declare response jsonb;
begin
  response := public.finish_player_sync('steam:111111',repeat('b',32),'{}');
  if jsonb_array_length(response->'actions') <> 500 or response#>>'{actions,0,id}' <> '71002'
    or response#>>'{actions,499,id}' <> '72499' then raise exception 'incorrect pending page'; end if;
end $$;
reset role;
update public.players set verified=false where id='steam:111111';
set local role service_role;
do $$
begin
  if public.finish_player_sync('steam:111111',repeat('b',32),'{}') <> '{"stale":true}'::jsonb
    then raise exception 'unverified profile exposed'; end if;
end $$;
rollback;
select 'two-device sync smoke passed';
