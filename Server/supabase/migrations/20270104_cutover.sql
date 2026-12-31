-- Stage 12. Installing this migration does not pause writes. A pause is a
-- transactional set of statement triggers copied in pg_dump's post-data section.
begin;

create function private.cutover_tables() returns regclass[]
language sql stable set search_path = '' as $$
  select array[
    'public.players','public.admins','public.admin_actions','public.records',
    'public.clubs','public.club_members','public.club_weeks','public.club_contrib',
    'public.club_logos','public.club_report_receipts','public.match_reports',
    'public.operation_log','private.record_pool','private.live_seats'
  ]::regclass[];
$$;

create function private.reject_cutover_write() returns trigger
language plpgsql set search_path = '' as $$
begin
  raise exception 'cityhighways_writes_paused' using errcode = '55000';
end $$;

-- Fail closed on a partial restore, wrong trigger events or a disabled guard.
create function private.cutover_id() returns uuid
language plpgsql stable set search_path = '' as $$
declare
  rels regclass[] := private.cutover_tables();
  guards integer;
  covered integer;
  names integer;
  marker text;
  intact boolean;
begin
  select count(*), count(distinct tgrelid), count(distinct tgname), min(tgname::text),
    bool_and(tgfoid='private.reject_cutover_write()'::regprocedure
      and tgenabled='A' and tgtype=62 and tgqual is null and tgnargs=0)
    into guards, covered, names, marker, intact
    from pg_catalog.pg_trigger
    where tgrelid=any(rels) and (starts_with(tgname::text,'ch_pause_')
      or tgfoid='private.reject_cutover_write()'::regprocedure);
  if guards=0 then return null; end if;
  -- 62 = BEFORE STATEMENT for INSERT, UPDATE, DELETE and TRUNCATE.
  if guards<>cardinality(rels) or covered<>guards or names<>1 or not intact
    or marker !~ '^ch_pause_[0-9a-f]{32}$' then
    raise exception 'incomplete cutover guards' using errcode='55000';
  end if;
  return substring(marker from 10)::uuid;
end $$;

-- Owner-only, invoker rights. No public RPC can toggle this state.
create function private.change_cutover(expected_database text, resume_id uuid) returns uuid
language plpgsql set search_path = '' as $$
declare
  rel regclass;
  rels regclass[] := private.cutover_tables();
  previous uuid;
  marker uuid;
  guard text;
begin
  if expected_database is distinct from current_database() then
    raise exception 'wrong cutover database' using errcode='22023';
  end if;
  -- Drain in-flight writes before inspecting guards. A lock timeout rolls
  -- everything back, including DDL on earlier tables.
  foreach rel in array rels loop
    execute format('lock table %s in access exclusive mode',rel);
  end loop;
  previous := private.cutover_id();
  if previous is distinct from resume_id then
    raise exception 'unexpected cutover state or id' using errcode='55000';
  end if;
  marker := coalesce(resume_id,gen_random_uuid());
  guard := 'ch_pause_' || replace(marker::text,'-','');
  foreach rel in array rels loop
    if resume_id is null then
      execute format('create trigger %I before insert or update or delete or truncate on %s
        for each statement execute function private.reject_cutover_write()',guard,rel);
      execute format('alter table %s enable always trigger %I',rel,guard);
    else
      execute format('drop trigger %I on %s',guard,rel);
    end if;
  end loop;
  return marker;
end $$;

revoke all on function private.cutover_tables(), private.reject_cutover_write(),
  private.cutover_id(), private.change_cutover(text,uuid) from public, anon, authenticated, service_role;
commit;
