-- Staging only. A public kit label distinguishes deployments, never authenticates users.
-- Read the DATABASE default directly. Session overrides and pooled connections cannot
-- replace it, and pg_restore into another existing database does not copy it.
begin;
create function private.bound_stage()
returns text language sql stable set search_path = '' as $$
  select split_part(item,'=',2)
  from pg_catalog.pg_db_role_setting s
  join pg_catalog.pg_database d on d.oid=s.setdatabase
  cross join lateral unnest(s.setconfig) as cfg(item)
  where d.datname=current_database() and s.setrole=0
    and item ~ '^viatopia[.]stage_id=[0-9a-f]{32}$'
$$;
revoke all on function private.bound_stage() from public, anon, authenticated, service_role;

create function public.stage_matches(p_stage text)
returns boolean language sql stable security definer set search_path = '' as $$
  select coalesce(p_stage ~ '^[0-9a-f]{32}$' and private.bound_stage() = p_stage,false)
$$;
revoke all on function public.stage_matches(text) from public, anon, authenticated;
grant execute on function public.stage_matches(text) to service_role;

-- Keep the previous status RPC available for older consoles. The prepared console
-- requires the bound version, with the same admin and cutover checks as before.
create function public.ops_bound_status(p_stage text, p_summary boolean default false)
returns jsonb language plpgsql stable security definer set search_path = '' as $$
begin
  if not private.is_admin() or not public.stage_matches(p_stage) then
    raise exception 'stage unavailable' using errcode='42501';
  end if;
  return public.ops_stage_status(p_summary) || jsonb_build_object('schema',11);
end $$;
revoke all on function public.ops_bound_status(text,boolean) from public, anon, service_role;
grant execute on function public.ops_bound_status(text,boolean) to authenticated;
commit;
