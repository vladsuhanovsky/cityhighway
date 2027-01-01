-- Run as the database operator on the isolated target after all migrations.
-- Catalog checks only. No user identifiers, tickets or application data are read.
begin transaction read only;
do $$
declare
  rel text;
  fn regprocedure;
  guest_review regprocedure := 'public.review_guest_snapshot(text)'::regprocedure;
  guest_commit regprocedure := 'public.commit_guest_snapshot(text,text,integer,integer,integer,text,text,text)'::regprocedure;
  guest_write regprocedure := 'public.save_guest_snapshot(text,text,integer,integer,integer,text)'::regprocedure;
  bound_status regprocedure := 'public.ops_bound_status(text,boolean)'::regprocedure;
  stage_matches regprocedure := 'public.stage_matches(text)'::regprocedure;
  stage_status regprocedure := 'public.ops_stage_status(boolean)'::regprocedure;
  finish_sync regprocedure := 'public.finish_player_sync(text,text,bigint[])'::regprocedure;
  deliveries regprocedure := 'public.ops_deliveries(text,text,bigint)'::regprocedure;
  journal regprocedure := 'public.journal_best(text,text,text,text,integer,boolean,integer,integer,text,text,text)'::regprocedure;
  reconcile regprocedure := 'public.ops_reconcile(uuid,timestamptz,jsonb,uuid,text)'::regprocedure;
  pulse regprocedure := 'public.live_pulse(text,uuid,uuid,integer,text,text,integer,integer,boolean,integer,boolean)'::regprocedure;
  live regprocedure := 'public.ops_live(text,text,integer)'::regprocedure;
  apply_op regprocedure := 'public.ops_apply(uuid,text,uuid,timestamptz,text,text,text)'::regprocedure;
begin
  perform private.cutover_id();
  if has_function_privilege('anon',guest_review,'EXECUTE')
    or has_function_privilege('authenticated',guest_review,'EXECUTE')
    or not has_function_privilege('service_role',guest_review,'EXECUTE')
    or not exists(select from pg_catalog.pg_proc where oid=guest_review and prosecdef and provolatile='s') then
    raise exception 'guest review permissions or volatility incorrect';
  end if;
  if has_function_privilege('anon',guest_commit,'EXECUTE')
    or has_function_privilege('authenticated',guest_commit,'EXECUTE')
    or not has_function_privilege('service_role',guest_commit,'EXECUTE')
    or not exists(select from pg_catalog.pg_proc where oid=guest_commit and prosecdef)
    or not exists(select from pg_catalog.pg_constraint where conrelid='public.players'::regclass
      and conname='guest_revision_shape' and convalidated) then
    raise exception 'guest revision permissions or constraints missing';
  end if;
  if has_function_privilege('anon',guest_write,'EXECUTE')
    or has_function_privilege('authenticated',guest_write,'EXECUTE')
    or not has_function_privilege('service_role',guest_write,'EXECUTE')
    or not exists(select from pg_catalog.pg_proc where oid=guest_write and prosecdef)
    or not exists(select from pg_catalog.pg_constraint where conrelid='public.players'::regclass
      and conname='guest_identity' and convalidated)
    or not exists(select from pg_catalog.pg_constraint where conrelid='public.admin_actions'::regclass
      and conname='no_guest_delivery' and convalidated) then
    raise exception 'guest profile permissions or constraints missing';
  end if;
  foreach fn in array array['private.bound_stage()'::regprocedure,'private.cutover_tables()'::regprocedure,
    'private.reject_cutover_write()'::regprocedure,'private.cutover_id()'::regprocedure,
    'private.change_cutover(text,uuid)'::regprocedure] loop
    if has_function_privilege('anon',fn,'EXECUTE')
      or has_function_privilege('authenticated',fn,'EXECUTE')
      or has_function_privilege('service_role',fn,'EXECUTE')
      or exists(select from pg_catalog.pg_proc where oid=fn and prosecdef) then
      raise exception 'unexpected cutover access on %',fn;
    end if;
  end loop;
  foreach rel in array array['public.players','public.admins','public.admin_actions',
      'public.records','public.club_report_receipts','public.match_reports',
      'public.operation_log','private.live_seats','private.record_pool'] loop
    if not exists (select from pg_catalog.pg_class where oid=to_regclass(rel) and relrowsecurity) then
      raise exception 'missing table or row security disabled on %', rel;
    end if;
  end loop;
  foreach rel in array array['public.players','public.admins','public.admin_actions',
      'public.match_reports','public.operation_log'] loop
    if not has_table_privilege('authenticated',rel,'SELECT') then
      raise exception 'missing read permission for the operator console on %', rel;
    end if;
  end loop;
  if has_table_privilege('authenticated','private.live_seats','SELECT,INSERT,UPDATE,DELETE,TRUNCATE')
    or has_table_privilege('anon','private.live_seats','SELECT,INSERT,UPDATE,DELETE,TRUNCATE') then
    raise exception 'live seats must be accessible only through the RPCs';
  end if;
  foreach rel in array array['public.operation_log','public.match_reports'] loop
    if has_table_privilege('authenticated',rel,'INSERT,UPDATE,DELETE,TRUNCATE') or
       has_table_privilege('anon',rel,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE') then
      raise exception 'unexpected direct grant on %', rel;
    end if;
  end loop;
  if has_table_privilege('authenticated','private.record_pool','SELECT,INSERT,UPDATE,DELETE,TRUNCATE')
    or has_table_privilege('anon','private.record_pool','SELECT,INSERT,UPDATE,DELETE,TRUNCATE') then
    raise exception 'unexpected access to private replay pool';
  end if;
  foreach rel in array array['public.players','public.admin_actions','public.admins'] loop
    if has_table_privilege('authenticated',rel,'INSERT,UPDATE,DELETE,TRUNCATE,TRIGGER,REFERENCES') or
       has_any_column_privilege('authenticated',rel,'INSERT,UPDATE,REFERENCES') or
       has_table_privilege('anon',rel,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,TRIGGER,REFERENCES') or
       has_any_column_privilege('anon',rel,'SELECT,INSERT,UPDATE,REFERENCES') then
      raise exception 'legacy profile or delivery access on %',rel;
    end if;
  end loop;
  if not exists (select from pg_catalog.pg_trigger where tgrelid='public.admin_actions'::regclass
      and tgname='require_delivery_receipt' and tgenabled in ('O','A')
      and tgfoid='private.check_delivery_receipt()'::regprocedure)
    or has_function_privilege('service_role',deliveries,'EXECUTE')
    or not has_column_privilege('service_role','public.admin_actions','applied_at','UPDATE')
    or not has_table_privilege('service_role','public.admin_actions','SELECT')
    or has_table_privilege('service_role','public.admin_actions','INSERT,DELETE,TRUNCATE,UPDATE')
    or has_column_privilege('service_role','public.admin_actions','amount','UPDATE') then
    raise exception 'delivery permissions or receipt trigger missing';
  end if;
  if has_function_privilege('anon',finish_sync,'EXECUTE')
    or has_function_privilege('authenticated',finish_sync,'EXECUTE')
    or not has_function_privilege('service_role',finish_sync,'EXECUTE')
    or not exists(select from pg_catalog.pg_proc where oid=finish_sync and prosecdef) then
    raise exception 'unexpected access to profile finalization';
  end if;
  if has_function_privilege('anon',stage_matches,'EXECUTE')
    or has_function_privilege('authenticated',stage_matches,'EXECUTE')
    or not has_function_privilege('service_role',stage_matches,'EXECUTE')
    or has_function_privilege('service_role',bound_status,'EXECUTE')
    or (select count(*) from pg_catalog.pg_proc where oid in (bound_status,stage_matches)
        and provolatile='s' and prosecdef) <> 2 then
    raise exception 'unexpected stage binding permissions or volatility';
  end if;
  if has_function_privilege('service_role',stage_status,'EXECUTE')
    or not exists(select from pg_catalog.pg_proc where oid=stage_status and provolatile='s') then
    raise exception 'unexpected stage status privileges or volatility';
  end if;
  foreach fn in array array[pulse,live,apply_op,journal,reconcile,deliveries,stage_status,bound_status] loop
    if has_function_privilege('anon',fn,'EXECUTE') or
       has_function_privilege('authenticated',fn,'EXECUTE') <> (fn not in (pulse,journal)) then
      raise exception 'unexpected client access to %',fn;
    end if;
    if not exists(select from pg_catalog.pg_proc where oid=fn and prosecdef) then
      raise exception 'expected security definer function %',fn;
    end if;
  end loop;
  if not has_function_privilege('service_role',pulse,'EXECUTE') or
     not has_function_privilege('service_role',journal,'EXECUTE') or
     not has_table_privilege('service_role','public.match_reports','INSERT') or
     not has_table_privilege('service_role','public.match_reports','SELECT') then
    raise exception 'missing server privileges';
  end if;
end $$;
select 'operations preflight passed' as result;
commit;
