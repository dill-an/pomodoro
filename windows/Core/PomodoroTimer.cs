using System;

namespace PomoCat.Core
{
    public enum Phase { Focus, ShortBreak, LongBreak }
    public enum TimerEvent { None, FocusFinished, BreakFinished }
    public enum TimerState { Ready, Running, Paused }

    public sealed class Lengths
    {
        public const int Min = 1, Max = 180;
        public int Focus { get; }
        public int ShortBreak { get; }
        public int LongBreak { get; }
        public bool LongBreaksOn { get; }

        public Lengths(int focus = 25, int shortBreak = 5, int longBreak = 15, bool longBreaksOn = true)
        {
            int Clamp(int n) => Math.Min(Math.Max(n, Min), Max);
            Focus = Clamp(focus);
            ShortBreak = Clamp(shortBreak);
            LongBreak = Clamp(longBreak);
            LongBreaksOn = longBreaksOn;
        }
    }

    /// Times passed in are local times; only differences and the calendar day matter.
    /// A port of Sources/PomoCatCore/PomodoroTimer.swift; keep the two in step.
    public sealed class PomodoroTimer
    {
        public const int SessionsPerLongBreak = 4;
        private Lengths lengths;
        private DateTime until;
        private double pausedRemaining;

        public Phase Phase { get; private set; } = Phase.Focus;
        public TimerState State { get; private set; } = TimerState.Ready;
        /// Finished focus sessions since the last long break, today.
        public int Finished { get; private set; }
        public DateTime? Day { get; private set; }
        /// Full length of the current phase in seconds, fixed once it starts.
        public double Total { get; private set; }

        public PomodoroTimer(Lengths lengths = null, int finished = 0, DateTime? day = null)
        {
            this.lengths = lengths ?? new Lengths();
            Finished = finished >= 0 && finished < SessionsPerLongBreak ? finished : 0;
            Day = day;
            Total = this.lengths.Focus * 60;
        }

        /// A change applies to the current phase only if it hasn't started yet.
        public Lengths Lengths
        {
            get => lengths;
            set { lengths = value; if (State == TimerState.Ready) Total = LengthOf(Phase); }
        }

        public bool IsRunning => State == TimerState.Running;
        public bool IsBreak => Phase != Phase.Focus;
        public bool IsFocusRunning => Phase == Phase.Focus && IsRunning;

        public double Remaining(DateTime now) =>
            State == TimerState.Ready ? Total : State == TimerState.Paused ? pausedRemaining : Math.Min(Total, Math.Max(0, (until - now).TotalSeconds));

        public string Text(DateTime now)
        {
            var seconds = (int)Math.Ceiling(Remaining(now));
            return $"{seconds / 60:00}:{seconds % 60:00}";
        }

        public void Start(DateTime now)
        {
            if (IsRunning) return;
            StartNewDay(now);
            until = now.AddSeconds(Remaining(now));
            State = TimerState.Running;
        }

        public void Pause(DateTime now)
        {
            if (!IsRunning) return;
            pausedRemaining = Remaining(now);
            State = TimerState.Paused;
        }

        public void Reset()
        {
            Total = LengthOf(Phase);
            State = TimerState.Ready;
        }

        public void Skip(DateTime now)
        {
            if (Phase == Phase.Focus) Enter(Phase.ShortBreak, now); else FinishBreak();
        }

        /// Call when time has passed. Returns what ended, if anything.
        public TimerEvent Update(DateTime now)
        {
            if (!IsRunning || now < until) return TimerEvent.None;
            if (Phase != Phase.Focus)
            {
                FinishBreak();
                return TimerEvent.BreakFinished;
            }
            StartNewDay(now);
            if (lengths.LongBreaksOn) Finished++;
            Enter(Finished >= SessionsPerLongBreak ? Phase.LongBreak : Phase.ShortBreak, now);
            return TimerEvent.FocusFinished;
        }

        /// Time with the computer asleep isn't focus, but it is a break.
        public void ComputerSlept(DateTime since)
        {
            if (Phase == Phase.Focus) Pause(since);
        }

        public void StartNewDay(DateTime now)
        {
            if (Day?.Date == now.Date) return;
            Day = now;
            if (Phase != Phase.LongBreak) Finished = 0;
        }

        private void FinishBreak()
        {
            if (Phase == Phase.LongBreak) Finished = 0;
            Phase = Phase.Focus;
            Reset();
        }

        private void Enter(Phase phase, DateTime now)
        {
            Phase = phase;
            Total = LengthOf(phase);
            until = now.AddSeconds(Total);
            State = TimerState.Running;
        }

        private double LengthOf(Phase phase) =>
            60 * (phase == Phase.Focus ? lengths.Focus : phase == Phase.ShortBreak ? lengths.ShortBreak : lengths.LongBreak);
    }
}
