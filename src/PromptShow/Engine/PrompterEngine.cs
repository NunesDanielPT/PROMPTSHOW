using System;
using System.Threading;

namespace PromptShow.Engine
{
    /// <summary>
    /// Scroll engine. Position is in page pixels (0 = first line on the reading line).
    /// Speed is page pixels per second. Direction +1 forward / -1 reverse.
    /// Speed changes are ramped (Acceleration px/s²) so starts/stops are smooth.
    /// </summary>
    public sealed class PrompterEngine
    {
        private double _position;
        private double _shared;
        private double _nudgeRemaining;

        public double MaxPosition { get; set; }
        public double TargetSpeed { get; set; } = 75;
        public double CurrentSpeed { get; private set; }
        public int Direction { get; set; } = 1;
        public bool IsPlaying { get; set; }
        public double Acceleration { get; set; } = 500;
        public bool StopAtEnd { get; set; } = true;

        public double Position
        {
            get => _position;
            private set
            {
                _position = Math.Clamp(value, 0, Math.Max(0, MaxPosition));
                Volatile.Write(ref _shared, _position);
            }
        }

        /// <summary>Thread-safe snapshot for output threads (NDI).</summary>
        public double SharedPosition => Volatile.Read(ref _shared);

        public double Progress => MaxPosition <= 0 ? 0 : Position / MaxPosition;

        public event Action? ReachedEnd;

        public void Tick(double dt)
        {
            if (dt <= 0) return;
            if (dt > 0.1) dt = 0.1; // never jump after a stall

            double desired = IsPlaying ? TargetSpeed * Direction : 0;
            if (Acceleration <= 0) CurrentSpeed = desired;
            else
            {
                double step = Acceleration * dt;
                if (Math.Abs(desired - CurrentSpeed) <= step) CurrentSpeed = desired;
                else CurrentSpeed += Math.Sign(desired - CurrentSpeed) * step;
            }

            double move = CurrentSpeed * dt;

            if (_nudgeRemaining != 0)
            {
                // ease nudges over ~120 ms
                double part = _nudgeRemaining * Math.Min(1, dt * 14);
                if (Math.Abs(_nudgeRemaining - part) < 0.5) part = _nudgeRemaining;
                _nudgeRemaining -= part;
                move += part;
            }

            if (move == 0) return;
            Position = _position + move;

            if (IsPlaying && Direction > 0 && _position >= MaxPosition && StopAtEnd)
            {
                IsPlaying = false;
                CurrentSpeed = 0;
                ReachedEnd?.Invoke();
            }
            else if (IsPlaying && Direction < 0 && _position <= 0)
            {
                IsPlaying = false;
                CurrentSpeed = 0;
            }
        }

        public void JumpTo(double pos)
        {
            _nudgeRemaining = 0;
            Position = pos;
        }

        public void Nudge(double delta) => _nudgeRemaining += delta;

        public void PlayPause()
        {
            IsPlaying = !IsPlaying;
        }

        public void SetDirection(int dir)
        {
            Direction = dir >= 0 ? 1 : -1;
        }
    }
}
