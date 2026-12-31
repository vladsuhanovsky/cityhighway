-- Run with writes paused, using psql -X -qAt -v ON_ERROR_STOP=1 -o snapshot.json -f transfer.sql
-- Full scan. Output contains aggregate fingerprints only. Excludes temporary presence and Auth.
begin transaction isolation level repeatable read read only;
set local search_path = pg_catalog;
set local row_security = off;
set local time zone 'UTC';
set local datestyle = 'ISO, YMD';
set local intervalstyle = 'postgres';
set local extra_float_digits = 3;
set local bytea_output = 'hex';

-- Keep a pause/resume from crossing this snapshot.
lock table public.players in access share mode;
with fingerprints(area, fingerprint) as (
  select 'players', sha256(convert_to(to_jsonb(t)::text, 'UTF8')) from public.players t
  union all
  select 'admins', sha256(convert_to(to_jsonb(t)::text, 'UTF8')) from public.admins t
  union all
  select 'admin_actions', sha256(convert_to(to_jsonb(t)::text, 'UTF8')) from public.admin_actions t
  union all
  select 'records', sha256(convert_to(to_jsonb(t)::text, 'UTF8')) from public.records t
  union all
  select 'clubs', sha256(convert_to(to_jsonb(t)::text, 'UTF8')) from public.clubs t
  union all
  select 'club_members', sha256(convert_to(to_jsonb(t)::text, 'UTF8')) from public.club_members t
  union all
  select 'club_weeks', sha256(convert_to(to_jsonb(t)::text, 'UTF8')) from public.club_weeks t
  union all
  select 'club_contrib', sha256(convert_to(to_jsonb(t)::text, 'UTF8')) from public.club_contrib t
  union all
  select 'club_logos', sha256(convert_to(to_jsonb(t)::text, 'UTF8')) from public.club_logos t
  union all
  select 'club_report_receipts', sha256(convert_to(to_jsonb(t)::text, 'UTF8')) from public.club_report_receipts t
  union all
  select 'match_reports', sha256(convert_to(to_jsonb(t)::text, 'UTF8')) from public.match_reports t
  union all
  select 'operation_log', sha256(convert_to(to_jsonb(t)::text, 'UTF8')) from public.operation_log t
  union all
  select 'record_pool', sha256(convert_to(to_jsonb(t)::text, 'UTF8')) from private.record_pool t
), ranked as (
  -- Sort raw bytes, independent of physical row order and database collation.
  select area, fingerprint, (row_number() over (partition by area order by fingerprint) - 1) / 4096 as batch
  from fingerprints
), blocks as (
  select area, batch, count(*) as n, sha256(string_agg(fingerprint, ''::bytea order by fingerprint)) as digest
  from ranked group by area, batch
), summary as (
  select area, coalesce(sum(n), 0)::text as total,
    encode(sha256(coalesce(string_agg(digest, ''::bytea order by batch), ''::bytea)), 'hex') as checksum
  from (values
    ('players'), ('admins'), ('admin_actions'), ('records'), ('clubs'), ('club_members'),
    ('club_weeks'), ('club_contrib'), ('club_logos'), ('club_report_receipts'),
    ('match_reports'), ('operation_log'), ('record_pool')
  ) names(area) left join blocks using (area)
  group by area
)
select jsonb_build_object(
  'format', 'cityhighways-transfer-v2',
  'pause', private.cutover_id(),
  'capture', gen_random_uuid(),
  'capturedAt', to_char(transaction_timestamp(), 'YYYY-MM-DD"T"HH24:MI:SS.MS"Z"'),
  'tables', (select jsonb_object_agg(area, jsonb_build_object('count', total, 'checksum', checksum)) from summary),
  'sequences', jsonb_build_object(
    'records', (select jsonb_build_object('last', last_value::text, 'called', is_called,
      'maximum', coalesce((select max(id) from public.records), 0)::text) from public.records_id_seq),
    'admin_actions', (select jsonb_build_object('last', last_value::text, 'called', is_called,
      'maximum', coalesce((select max(id) from public.admin_actions), 0)::text) from public.admin_actions_id_seq)
  )
);
commit;
