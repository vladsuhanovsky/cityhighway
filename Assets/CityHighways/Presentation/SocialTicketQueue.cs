using System;
using System.Collections.Generic;

namespace CityHighways.Presentation
{
    // Each social request waits for its own ticket. A late or repeated Steam
    // callback must never start a second POST or finish a newer operation.
    internal sealed class SocialTicketQueue
    {
        internal const double Timeout = 15;
        readonly Func<double> _now;
        readonly List<Waiter> _pending = new List<Waiter>();

        sealed class Waiter
        {
            internal double Deadline;
            internal Action Failed;
            internal Action<string> Ready;
            internal SocialTicketQueue Queue;

            internal void Receive(string ticket)
            {
                if (!Queue._pending.Remove(this)) return;
                var ready = Ready;
                var failed = Failed;
                Release();
                if (Queue._now() >= Deadline || string.IsNullOrWhiteSpace(ticket)) failed();
                else ready(ticket);
            }

            // The platform may retain the delegate until a late callback.
            // Release the potentially large replay and all UI callbacks now.
            internal void Release() { Ready = null; Failed = null; }
        }

        internal SocialTicketQueue(Func<double> now) { _now = now; }

        internal void Request(Action<Action<string>> begin, Action<string> ready, Action failed)
        {
            var waiter = new Waiter { Queue = this, Deadline = _now() + Timeout, Failed = failed, Ready = ready };
            _pending.Add(waiter);
            try
            {
                begin(waiter.Receive);
            }
            catch (Exception)
            {
                // A synchronous provider can call back before throwing.
                if (!_pending.Remove(waiter)) throw;
                waiter.Release();
                failed();
            }
        }

        internal void Tick()
        {
            if (_pending.Count == 0) return;
            double now = _now();
            // Remove first. A failure callback may cancel or start requests.
            while (_pending.Count > 0 && now >= _pending[0].Deadline)
            {
                var waiter = _pending[0];
                _pending.RemoveAt(0);
                var failed = waiter.Failed;
                waiter.Release();
                failed();
            }
        }

        internal void CancelAll()
        {
            foreach (var waiter in _pending) waiter.Release();
            _pending.Clear();
        }
    }
}
