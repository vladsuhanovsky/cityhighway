-- Run after 20270102_delivery. Enable SYNC_FINISH only on the staged player-sync.
begin;

-- Serialize the final receipt check, acknowledgement and pending list against
-- a different device changing the same profile. The upload itself still uses CAS.
create function public.finish_player_sync(p_player text, p_revision text, p_receipts bigint[])
returns jsonb language plpgsql security definer set search_path = '' as $$
declare
  player public.players%rowtype;
  confirmed bigint[];
  pending jsonb;
begin
  if p_player is null or p_player !~ '^steam:[0-9]{5,20}$'
    or p_revision is null or p_revision !~ '^[a-f0-9]{32}$'
    or p_receipts is null or cardinality(p_receipts) > 500
    or exists(select from unnest(p_receipts) x where x is null or x not between 1 and 9007199254740991) then
    raise exception 'invalid sync batch' using errcode = '22023';
  end if;

  select * into player from public.players where id=p_player for update;
  if not found or not player.verified or player.platform <> 'steam'
    or 'steam:' || player.platform_user_id <> p_player
    or player.profile->>'steamId' is distinct from player.platform_user_id
    or player.profile->>'cloudRevision' is distinct from p_revision
    or player.profile->>'pendingCloudRevision' is distinct from '' then
    return jsonb_build_object('stale',true);
  end if;

  -- Return matching IDs even on retry after an earlier response was lost.
  -- Never confirm another player's ID or an ID present only on the device.
  select coalesce(array_agg(a.id order by a.id), '{}'::bigint[]) into confirmed
    from public.admin_actions a
    where a.player_id=p_player and a.id=any(p_receipts)
      and (player.profile->'appliedActions') @> jsonb_build_array(a.id);
  update public.admin_actions set applied_at=statement_timestamp()
    where player_id=p_player and id=any(confirmed) and applied_at is null;

  select coalesce(jsonb_agg(to_jsonb(batch) order by batch.id),'[]'::jsonb) into pending
    from (
      select id,kind,amount,item_id as item,note from public.admin_actions
      where player_id=p_player and applied_at is null order by id limit 500
    ) batch;
  return jsonb_build_object('stale',false,'banned',player.banned,'banReason',player.ban_reason,
    'acknowledged',confirmed,'actions',pending);
end $$;
revoke all on function public.finish_player_sync(text,text,bigint[]) from public, anon, authenticated;
grant execute on function public.finish_player_sync(text,text,bigint[]) to service_role;
commit;
