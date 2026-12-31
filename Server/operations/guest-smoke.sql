-- Keep two opt-in guests in the disposable dump to exercise transfer and restore.
set role service_role;
do $$
begin
  if not public.save_guest_snapshot(repeat('c',32),'Pilot',7,3,2,'demo') or
     not public.save_guest_snapshot(repeat('d',32),'Pilot',2,1,1,'demo') or
     not public.save_guest_snapshot(repeat('c',32),'Pilot 2',9,4,3,'next') then
    raise exception 'guest upsert failed';
  end if;
  begin
    perform public.save_guest_snapshot('steam:123456','Wrong',1,1,0,'');
    raise exception 'invalid guest id accepted';
  exception when invalid_parameter_value then null;
  end;
  begin
    perform public.save_guest_snapshot(repeat('e',32),'Wrong',1,1,2,'');
    raise exception 'impossible win count accepted';
  exception when invalid_parameter_value then null;
  end;
end $$;
reset role;
begin;
set local role authenticated;
set local request.jwt.claim.sub='33333333-3333-4333-8333-333333333333';
do $$
begin
  if exists(select from public.players where platform='guest') then
    raise exception 'non-admin can read guests';
  end if;
end $$;
set local request.jwt.claim.sub='11111111-1111-4111-8111-111111111111';
do $$
declare
  g public.players%rowtype;
begin
  select * into strict g from public.players where id='guest:'||repeat('c',32);
  if g.verified or g.platform <> 'guest' or g.name <> 'Pilot 2' or g.wins<>3 or g.games<>4
     or g.wallet<>9 or g.profile<>'{}'::jsonb or (select count(*) from public.players where platform='guest')<>2 then
    raise exception 'guest readback mismatch';
  end if;
  begin
    perform public.ops_apply(gen_random_uuid(),g.id,null,g.updated_at,'grant_influence','1','test reward');
    raise exception 'guest received a delivery';
  exception when check_violation then null;
  end;
  begin
    perform public.ops_apply(gen_random_uuid(),g.id,null,g.updated_at,'ban','invalid action','test restriction');
    raise exception 'guest ban unexpectedly succeeded';
  exception when check_violation then null;
  end;
end $$;
rollback;
select 'guest smoke passed';
