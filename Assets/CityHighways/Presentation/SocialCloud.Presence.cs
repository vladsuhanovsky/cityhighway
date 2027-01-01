using System;
using CityHighways.Core;
using CityHighways.Net;
using UnityEngine;
using UnityEngine.Networking;

namespace CityHighways.Presentation
{
    public static partial class SocialCloud
    {
        internal const string StageId = "";
        internal const string StageBuild = "";
        // Observer only. A table cannot be transferred to a different Steam
        // session, even on an A -> B -> A account switch.
        internal sealed class LiveLease
        {
            internal readonly string Owner, Match, Connection;
            internal readonly int Generation;
            internal int Sequence { get; private set; }
            internal bool Closed { get; private set; }
            double _due;

            internal LiveLease(string owner, int generation, string match)
            {
                Owner = owner;
                Generation = generation;
                Match = match;
                Connection = Guid.NewGuid().ToString("N");
            }

            internal bool Next(string owner, int generation, double now, bool leaving)
            {
                if (Closed) return false;
                if (owner != Owner || generation != Generation || !SocialReportOutbox.ValidOwner(owner))
                {
                    Closed = true;
                    return false;
                }
                if (!leaving && now < _due) return false;
                Closed = leaving;
                if (leaving && Sequence == 0) return false;
                _due = now + 30;
                Sequence++;
                return true;
            }

            internal bool CanSend(int sequence, string owner, int generation) =>
                sequence > 0 && sequence == Sequence && Owner == owner && Generation == generation;
        }

        [Serializable]
        internal sealed class LivePulse
        {
            public string platform = "steam", action = "live_seat", ticket, claimedId;
            public string match, connection, mode, mapName;
            public int sequence, seats, seat, commands;
            public bool host, leaving;
        }

        internal sealed class LiveTable
        {
            // The offline staging packager enables this in a separate source copy.
#if CITYHIGHWAYS_STAGE_PRESENCE
            static readonly bool Enabled = true;
#else
            static readonly bool Enabled = false;
#endif
            NetSession _source;
            LiveLease _lease;
            LivePulse _last;

            internal void Tick(NetSession net)
            {
                if (!Enabled) return;
                bool playing = net != null && net.InGame && !net.IsClosed && net.Transport?.Kind == "Steam" &&
                    net.Game != null && net.Game.Phase != GamePhase.GameOver &&
                    net.LocalSeat >= 0 && net.LocalSeat < net.Game.Players.Count;
                if (_lease != null && (!playing || !ReferenceEquals(_source, net) || _lease.Match != net.MatchId))
                {
                    if (_last != null && Available && _lease.Next(_accountScope.Owner, _accountScope.Generation,
                        Time.realtimeSinceStartupAsDouble, true))
                        Publish(_lease, _last, true);
                    _source = null;
                    _lease = null;
                    _last = null;
                }
                if (!playing) return;
                if (_lease == null)
                {
                    if (!Guid.TryParseExact(net.MatchId, "N", out var id) || id == Guid.Empty) return;
                    _source = net;
                    _lease = new LiveLease(_accountScope.Owner, _accountScope.Generation, net.MatchId);
                }
                if (!Available || !_lease.Next(_accountScope.Owner, _accountScope.Generation,
                    Time.realtimeSinceStartupAsDouble, false)) return;

                _last = new LivePulse
                {
                    mode = net.Game.Config.Cooperative ? "coop" : "classic",
                    mapName = net.Game.Map.Name,
                    seats = net.Game.Players.Count, seat = net.LocalSeat, host = net.IsHost,
                    commands = net.Game.History.Count
                };
                Publish(_lease, _last, false);
            }

            // Do not let a failed optional heartbeat set Problem or touch the
            // persistent report queue. Expiration also handles abrupt exits.
            static void Publish(LiveLease lease, LivePulse snapshot, bool leaving)
            {
                var steam = NetPlatforms.Steam;
                int sequence = lease.Sequence;
                Tickets.Request(callback => steam.RequestWebApiTicket(TicketIdentity, callback), ticket =>
                {
                    if (!Available || !lease.CanSend(sequence, CurrentSteamAccount, CurrentAccountGeneration) ||
                        steam.SteamId != lease.Owner) return;
                    var pulse = new LivePulse
                    {
                        ticket = ticket, claimedId = lease.Owner, match = lease.Match,
                        connection = lease.Connection, sequence = sequence, leaving = leaving,
                        mode = snapshot.mode, mapName = snapshot.mapName, seats = snapshot.seats,
                        seat = snapshot.seat, host = snapshot.host, commands = snapshot.commands
                    };
                    UnityWebRequest web = null;
                    try
                    {
                        web = new UnityWebRequest(CloudProfiles.Url + Function, UnityWebRequest.kHttpVerbPOST);
                        web.uploadHandler = new UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes(JsonUtility.ToJson(pulse)));
                        web.timeout = 10;
                        web.redirectLimit = 0;
                        web.SetRequestHeader("Content-Type", "application/json");
                        web.SetRequestHeader("apikey", CloudProfiles.PublishableKey);
                        CloudProfiles.ApplyStageHeader(web);
                        web.SendWebRequest().completed += _ => web.Dispose();
                    }
                    catch (Exception) { web?.Dispose(); }
                }, () => { });
            }
        }
    }
}
