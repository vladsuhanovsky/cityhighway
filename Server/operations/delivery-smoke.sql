-- Synthetic test fixture only, after smoke.sql or pg_restore of that fixture.
-- Avoid nextval here: a rollback would not undo its effect on the snapshot.
begin;
set local role authenticated;
set local request.jwt.claim.sub='33333333-3333-4333-8333-333333333333';
do $$
begin
  begin
    perform public.ops_deliveries('','all');
    raise exception 'non-admin queue access';
  exception when insufficient_privilege then null;
  end;
end $$;
set local request.jwt.claim.sub='11111111-1111-4111-8111-111111111111';
do $$
declare item jsonb;
begin
  begin
    update public.players set wallet=0 where id='steam:123456';
    raise exception 'legacy profile write';
  exception when insufficient_privilege then null;
  end;
  begin
    delete from public.admin_actions where player_id='steam:123456';
    raise exception 'legacy queue delete';
  exception when insufficient_privilege then null;
  end;
  begin
    perform public.ops_deliveries('#oops','all');
    raise exception 'invalid action number';
  exception when invalid_parameter_value then null;
  end;
  select * into strict item from public.ops_deliveries('steam:123456','pending');
  if item->>'state' is distinct from 'waiting' or item->>'reason' is distinct from 'internal only'
    or item ? 'profile' or item->>'amount' is distinct from '6' or item->>'note' <> ''
    then raise exception 'pending action mismatch'; end if;
end $$;
reset role;
update public.players set name='Delivery Test', profile='{"appliedActions":["1"]}' where id='steam:123456';
update public.admin_actions set created_at=now()-interval '25 hours' where player_id='steam:123456';
insert into public.admin_actions(id,player_id,kind,note) overriding system value
  select 9007199254740992::bigint+n,'steam:222222','message','sample'
  from generate_series(1,12) n;
set local role authenticated;
do $$
declare item jsonb;
begin
  select * into strict item from public.ops_deliveries('delivery','late');
  if item->>'state' <> 'waiting' or not (item->>'late')::boolean then raise exception 'late receipt'; end if;
  if (select count(*) from public.ops_deliveries('steam:222222','waiting')) <> 11 or
     (select count(*) from public.ops_deliveries('steam:222222','waiting',9007199254740995)) <> 2 then
    raise exception 'cursor paging'; end if;
  select * into strict item from public.ops_deliveries('#9007199254740993','all');
  if item->>'id' <> '9007199254740993' or jsonb_typeof(item->'id') <> 'string'
    or item->>'request_id' is not null then raise exception 'legacy action mismatch'; end if;
end $$;
set local role service_role;
do $$
begin
  begin
    update public.admin_actions set applied_at=now() where player_id='steam:123456';
    raise exception 'accepted missing or text receipt';
  exception when check_violation then null;
  end;
  begin
    update public.admin_actions set amount=10 where player_id='steam:123456';
    raise exception 'edited amount during acknowledgement';
  exception when insufficient_privilege then null;
  end;
end $$;
reset role;
update public.players p set wallet=wallet+6,
  profile=jsonb_build_object('appliedActions',jsonb_build_array(a.id))
  from public.admin_actions a where p.id='steam:123456' and a.player_id=p.id;
set local role authenticated;
do $$
declare item jsonb;
begin
  select * into strict item from public.ops_deliveries('steam:123456','saved');
  if item->>'state' <> 'saved' or exists(select from public.ops_deliveries('steam:123456','waiting'))
    then raise exception 'saved receipt not detected'; end if;
end $$;
-- A stale batch must fail atomically, even when it contains a valid
-- receipt and the missing ID happens to be present in another profile.
reset role;
update public.players set profile=jsonb_set(profile,'{appliedActions}',
  (profile->'appliedActions') || '[9007199254740993]'::jsonb) where id='steam:123456';
set local role service_role;
do $$
begin
  begin
    update public.admin_actions set applied_at=now()
      where player_id='steam:123456' or id=9007199254740993;
    raise exception 'cross-player confirmation';
  exception when check_violation then null;
  end;
  if exists(select from public.admin_actions where player_id='steam:123456' and applied_at is not null)
    then raise exception 'partially confirmed batch'; end if;
  update public.admin_actions set applied_at=now() where player_id='steam:123456' and applied_at is null;
  if not found then raise exception 'missing confirmation'; end if;
  update public.admin_actions set applied_at=now() where player_id='steam:123456' and applied_at is null;
  if found then raise exception 'repeated confirmation'; end if;
  begin
    update public.admin_actions set applied_at=null where player_id='steam:123456';
    raise exception 'reopened grant';
  exception when check_violation then null;
  end;
end $$;
reset role;
update public.players set profile='{}' where id='steam:123456';
set local role authenticated;
do $$
declare item jsonb;
begin
  select * into strict item from public.ops_deliveries('steam:123456','confirmed');
  if item->>'state' <> 'confirmed' or item->>'applied_at' is null
    or exists(select from public.ops_deliveries('steam:123456','pending'))
    or (select wallet from public.players where id='steam:123456') <> 18
    then raise exception 'confirmed delivery mismatch'; end if;
end $$;
rollback;
select 'delivery smoke passed';
