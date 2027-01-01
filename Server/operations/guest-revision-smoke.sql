-- Disposable fixture after guest-smoke.sql. Upgrade one row and keep one legacy row.
set role service_role;
do $$
begin
  if public.commit_guest_snapshot(repeat('c',32),'Pilot',8,3,2,'demo','none',repeat('1',32))
    <> jsonb_build_object('result','saved','revision',repeat('1',32)) then raise exception 'upgrade failed'; end if;
  if public.review_guest_snapshot(repeat('c',32)) is distinct from
      jsonb_build_object('result','review','revision',repeat('1',32),'name','Pilot','wallet',8,'games',3,'wins',2)
    or public.review_guest_snapshot(repeat('e',32)) is distinct from
      jsonb_build_object('result','missing','revision','none') then raise exception 'guest comparison failed'; end if;
end $$;
reset role;
-- Inspect the underlying row only as the fixture owner.
do $$
declare
  guest text := repeat('c',32);
  a text := repeat('1',32);
  b text := repeat('2',32);
  c text := repeat('3',32);
  stamp timestamptz;
  answer jsonb;
begin
  select updated_at into strict stamp from public.players where id='guest:'||guest;
  if public.commit_guest_snapshot(guest,'Pilot',8,3,2,'demo','none',a)->>'result'<>'repeat' or
     public.commit_guest_snapshot(guest,'Later',9,4,3,'next','none',a)->>'result'<>'refresh' then
    raise exception 'ambiguous retry';
  end if;
  perform public.review_guest_snapshot(guest);
  if public.save_guest_snapshot(guest,'Old build',0,0,0,'old') or
    not exists(select from public.players where id='guest:'||guest and guest_updates=1
      and updated_at=stamp and wallet=8) then raise exception 'repeat or legacy write changed data'; end if;
  if public.commit_guest_snapshot(guest,'Pilot 2',9,4,3,'next',a,b)->>'result'<>'saved' then
    raise exception 'next revision failed';
  end if;
  answer := public.commit_guest_snapshot(guest,'Stale',1,1,1,'old',a,c);
  if answer<>jsonb_build_object('result','conflict','revision',b) or
    not exists(select from public.players where id='guest:'||guest and guest_updates=2
      and guest_revision=b and wallet=9 and name='Pilot 2') then raise exception 'stale overwrite'; end if;
  if public.commit_guest_snapshot(repeat('e',32),'Missing',1,1,0,'',a,b)
    <> jsonb_build_object('result','conflict','revision','none') then raise exception 'missing row recreated'; end if;
  begin
    perform public.commit_guest_snapshot(guest,'Invalid',1,1,0,'',a,a);
    raise exception 'same revision accepted';
  exception when invalid_parameter_value then null;
  end;
end $$;
select 'guest revision smoke passed';
