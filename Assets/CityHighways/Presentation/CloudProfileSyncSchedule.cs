using System;
using System.Collections.Generic;
using System.Linq;

namespace CityHighways.Presentation
{
    // Never infer an acknowledgement from absence in a (possibly truncated) action list.
    public static class CloudActionReceipts
    {
        public const int BatchSize = 500;

        public static long[] Batch(List<long> pending) =>
            pending == null ? Array.Empty<long>() :
            pending.Where(id => id > 0).Distinct().Take(BatchSize).ToArray();

        public static bool Confirm(List<long> pending, long[] sent, long[] acknowledged, IEnumerable<long> outstanding)
        {
            if (acknowledged == null || acknowledged.Length == 0) return false;
            var confirmed = new HashSet<long>(sent);
            confirmed.IntersectWith(acknowledged);
            confirmed.ExceptWith(outstanding);
            return pending.RemoveAll(confirmed.Contains) > 0;
        }
    }

    /// <summary>Single-flight sync schedule. Ticket callbacks are fenced by token;
    /// A separate deadline covers a missing HTTP completion callback.</summary>
    public sealed class CloudProfileSyncSchedule
    {
        public const float TicketTimeout = 15f;
        public const int RequestTimeout = 20;
        public const float HttpTimeout = RequestTimeout + 5f;
        public const float SaveDelay = 8f;
        public const float Period = 300f;
        const float InitialRetry = 15f;
        enum Phase { Idle, Ticket, Http }
        Phase _phase;
        float _due = 1f, _retryAt, _deadline;
        int _token, _failures;

        public int Token => _token;
        public bool Pending { get; private set; }
        internal int RetrySeconds(float now) => (int)Math.Ceiling(Math.Max(0f, _retryAt - now));
        public bool Busy => _phase != Phase.Idle;
        public bool WaitingForTicket => _phase == Phase.Ticket;

        void Advance()
        {
            unchecked { _token++; }
            if (_token == 0) _token = 1;
        }

        public void Reset(float now)
        {
            Advance();
            _phase = Phase.Idle;
            _failures = 0;
            _retryAt = 0;
            Pending = true;
            _due = now + 1f;
        }

        public void MarkDirty(float now, float delay = SaveDelay)
        {
            Pending = true;
            _due = Math.Min(_due, now + delay);
        }

        public bool Due(float now) => !Busy && now >= _due && now >= _retryAt;
        public bool IsCurrent(int token) => Busy && token != 0 && token == _token;
        public bool TicketExpired(float now) => WaitingForTicket && now >= _deadline;

        internal bool HttpExpired(float now) => _phase == Phase.Http && now >= _deadline;
        internal int SecondsLeft(float now) => Busy ? (int)Math.Ceiling(Math.Max(0, _deadline - now)) : 0;

        public bool TryBegin(float now, out int token)
        {
            token = 0;
            if (Busy || now < _retryAt) return false;
            Advance();
            token = _token;
            _phase = Phase.Ticket;
            _deadline = now + TicketTimeout;
            _due = float.PositiveInfinity;
            return true;
        }

        public bool BeginHttp(int token) => BeginHttp(token, _deadline - TicketTimeout);

        public bool BeginHttp(int token, float now)
        {
            if (!IsCurrent(token) || !WaitingForTicket || TicketExpired(now)) return false;
            _phase = Phase.Http;
            _deadline = now + HttpTimeout;
            return true;
        }

        public bool Fail(int token, float now)
        {
            if (!IsCurrent(token)) return false;
            _phase = Phase.Idle;
            _failures = Math.Min(_failures + 1, 6);
            _retryAt = now + Math.Min(Period, InitialRetry * (1 << (_failures - 1)));
            _due = Math.Min(_due, _retryAt);
            return true;
        }

        public bool Complete(int token, float now)
        {
            if (!IsCurrent(token)) return false;
            _phase = Phase.Idle;
            _failures = 0;
            _retryAt = 0;
            // Changes queued while the request was in flight still need a round trip.
            Pending = !float.IsPositiveInfinity(_due);
            _due = Math.Min(_due, now + Period);
            return true;
        }

        public void Defer(float now)
        {
            if (!Busy) _due = now + Period;
        }
    }
}
