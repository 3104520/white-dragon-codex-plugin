using System;
using System.Collections.Generic;

namespace DragonQuota
{
    // Check each window independently. An old record, a hidden panel or a failed request is not a new warning.
    internal sealed class QuotaWarning
    {
        private readonly Dictionary<string, DateTimeOffset> _warned = new Dictionary<string, DateTimeOffset>();

        public RateWindow Observe(QuotaSample sample, DateTimeOffset now, int cadence)
        {
            if (sample == null || sample.At > now.AddSeconds(5) ||
                now - sample.At > TimeSpan.FromSeconds(Math.Max(30, cadence * 2))) return null;
            RateWindow lowest = null;
            int index = 0;
            foreach (var window in new[] { sample.Short, sample.Long })
            {
                index++;
                if (window == null || window.ResetsAt <= now) continue;
                string key = sample.Id + "/" + (window.Minutes == 0 ? -index : window.Minutes);
                DateTimeOffset until;
                bool seen = _warned.TryGetValue(key, out until) && until > now;
                if (window.Remaining > 10)
                {
                    if (window.Remaining > 12 && !window.ResetsAt.HasValue) _warned.Remove(key);
                    continue;
                }
                if (seen) continue;
                _warned[key] = window.ResetsAt ?? now.AddHours(1);
                if (lowest == null || window.Remaining < lowest.Remaining) lowest = window;
            }
            return lowest;
        }
    }

    // Time-based so that hidden windows, drag frames and low frame rates cannot accumulate timers.
    internal sealed class Companion
    {
        private readonly Random _random = new Random();
        private DateTimeOffset _blinkAt;
        private DateTimeOffset _lastActive;
        private DateTimeOffset _winkUntil;
        private DateTimeOffset _startUntil;
        private DateTimeOffset _previewUntil;
        private DragonPose _preview;
        private bool _working;

        public Companion(DateTimeOffset now) { Wake(now); }

        public void Wake(DateTimeOffset now)
        {
            _lastActive = now;
            _blinkAt = now.AddMilliseconds(_random.Next(3200, 6500));
        }

        public void Wink(DateTimeOffset now)
        {
            Wake(now);
            _winkUntil = now.AddMilliseconds(1050);
        }

        public void Preview(DragonPose pose, DateTimeOffset now)
        {
            Wake(now);
            _preview = pose;
            _previewUntil = now.AddMilliseconds(1800);
        }

        public DragonPose Resolve(DateTimeOffset now, bool working, bool motion, bool poked, bool happy, bool warning)
        {
            if (working && !_working) _startUntil = now.AddMilliseconds(1300);
            _working = working;
            if (working || happy || poked || warning) _lastActive = now;
            else if (_lastActive >= _blinkAt) Wake(now);
            if (now < _previewUntil) return _preview;
            if (warning) return DragonPose.Worried;
            if (happy) return DragonPose.Celebrate;
            if (poked) return DragonPose.Poke;
            if (now < _winkUntil) return DragonPose.Wink;
            if (working) return motion && now < _startUntil ? DragonPose.Cheer : DragonPose.Thinking;
            if (!motion) return DragonPose.Idle;
            if (now - _lastActive >= TimeSpan.FromMinutes(3)) return DragonPose.Sleep;
            if (now >= _blinkAt)
            {
                _blinkAt = now.AddMilliseconds(_random.Next(3500, 7800));
                return DragonPose.Blink;
            }
            return DragonPose.Idle;
        }
    }
}
