using System;

namespace StealAndRun
{
    /// <summary>Sprint stamina (GDD §6.2). Pure logic so it can be unit-tested.</summary>
    public sealed class Stamina
    {
        readonly float _max;
        readonly float _refillSeconds;
        readonly float _refillDelay;
        float _restTimer;

        public float Value { get; private set; }
        public float Normalized => _max <= 0f ? 0f : Value / _max;

        public Stamina(float seconds, float refillSeconds, float refillDelay)
        {
            _max = Math.Max(0f, seconds);
            _refillSeconds = Math.Max(0.0001f, refillSeconds);
            _refillDelay = Math.Max(0f, refillDelay);
            Value = _max;
        }

        /// <summary>
        /// Advances time. <paramref name="wantsSprint"/> is true while the player is holding sprint and moving.
        /// Returns true if the player is actually sprinting this step.
        /// Holding sprint on an empty bar neither sprints nor refills: the player must let go to rest.
        /// </summary>
        public bool Tick(float deltaTime, bool wantsSprint)
        {
            if (wantsSprint)
            {
                _restTimer = 0f;
                if (Value <= 0f) return false;
                Value = Math.Max(0f, Value - deltaTime);
                return true;
            }

            _restTimer += deltaTime;
            if (_restTimer >= _refillDelay && Value < _max)
                Value = Math.Min(_max, Value + _max / _refillSeconds * deltaTime);
            return false;
        }
    }
}
