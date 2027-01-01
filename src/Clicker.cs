using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace Companian
{
    internal enum ClickButton { Left, Right, Middle }

    internal enum RepeatMode { Count, Duration, Infinite }

    internal sealed class ClickerOptions
    {
        public bool UseFixedPosition;
        public bool UseWindowPosition;
        public bool SendKeyMode;
        public ushort VirtualKey;
        public int X;
        public int Y;
        public IntPtr TargetWindow;
        public int WindowOffsetX;
        public int WindowOffsetY;
        public ClickButton Button;
        public bool DoubleClick;
        public int IntervalMs;
        public int JitterMs;
        public RepeatMode Mode;
        public int Count;
        public int DurationSec;
        public int DelaySec;
        public List<ClickStep> Steps;
        public IntPtr OwnWindow;
    }

    /// <summary>Runs mouse clicks or key presses on a background thread with millisecond timing.</summary>
    internal sealed class Clicker
    {
        private volatile bool stopRequested;
        private Thread worker;
        private int clicks;
        private volatile int currentStep = -1;
        private volatile int currentRound;

        public int CurrentStep { get { return currentStep; } }
        public int CurrentRound { get { return currentRound; } }

        public event Action<int> Countdown;
        public event Action<int> Progress;
        public event Action<int> Finished;
        public event Action Failed;

        public bool IsRunning
        {
            get { Thread t = worker; return t != null && t.IsAlive; }
        }

        public void Start(ClickerOptions options)
        {
            if (IsRunning) return;
            stopRequested = false;
            clicks = 0;
            currentStep = -1;
            currentRound = 0;
            if (options.Steps != null)
            {
                List<ClickStep> copy = new List<ClickStep>();
                foreach (ClickStep s in options.Steps) copy.Add(s.Clone());
                options.Steps = copy;
            }
            worker = new Thread(delegate() { Run(options); });
            worker.IsBackground = true;
            worker.Name = "Companian clicker";
            worker.Start();
        }

        public void Stop()
        {
            stopRequested = true;
        }

        private void Run(ClickerOptions o)
        {
            Random rng = new Random();
            Native.timeBeginPeriod(1);
            try
            {
                for (int s = o.DelaySec; s > 0 && !stopRequested; s--)
                {
                    Raise(Countdown, s);
                    if (!SleepInterruptible(1000)) return;
                }

                if (o.Steps != null)
                {
                    RunSequence(o, rng);
                    return;
                }

                Stopwatch sw = Stopwatch.StartNew();
                long durationMs = (long)o.DurationSec * 1000L;
                long next = 0;
                long lastReport = -1000;

                while (!stopRequested)
                {
                    if (o.Mode == RepeatMode.Count && clicks >= o.Count) break;
                    if (o.Mode == RepeatMode.Duration && sw.ElapsedMilliseconds >= durationMs) break;

                    bool failed;
                    if (ActionOnce(o, out failed)) Interlocked.Increment(ref clicks);
                    else if (failed) { Raise(Failed); return; }

                    long now = sw.ElapsedMilliseconds;
                    if (now - lastReport >= 100)
                    {
                        lastReport = now;
                        Raise(Progress, clicks);
                    }

                    int stepInterval = o.IntervalMs;
                    if (o.JitterMs > 0)
                    {
                        int delta = rng.Next(-o.JitterMs, o.JitterMs + 1);
                        stepInterval = Math.Max(1, stepInterval + delta);
                    }

                    next += stepInterval;
                    long wait = next - sw.ElapsedMilliseconds;
                    if (o.Mode == RepeatMode.Duration)
                        wait = Math.Min(wait, durationMs - sw.ElapsedMilliseconds);

                    if (wait < -250)
                        next = sw.ElapsedMilliseconds;
                    else if (wait > 0)
                        SleepInterruptible(wait);
                }
            }
            finally
            {
                Native.timeEndPeriod(1);
                Raise(Finished, clicks);
            }
        }

        private void RunSequence(ClickerOptions o, Random rng)
        {
            List<ClickStep> steps = o.Steps;
            Stopwatch sw = Stopwatch.StartNew();
            long durationMs = (long)o.DurationSec * 1000L;
            long lastReport = -1000;

            for (int round = 1; !stopRequested; round++)
            {
                if (o.Mode == RepeatMode.Count && round > o.Count) break;
                currentRound = round;

                for (int i = 0; i < steps.Count && !stopRequested; i++)
                {
                    if (o.Mode == RepeatMode.Duration && sw.ElapsedMilliseconds >= durationMs) return;

                    ClickStep s = steps[i];
                    currentStep = i;
                    bool failed;
                    if (ClickAt(true, s.X, s.Y, s.Button, s.DoubleClick, o.OwnWindow, out failed))
                        Interlocked.Increment(ref clicks);
                    else if (failed) { Raise(Failed); return; }

                    long now = sw.ElapsedMilliseconds;
                    if (now - lastReport >= 100)
                    {
                        lastReport = now;
                        Raise(Progress, clicks);
                    }

                    long wait = s.DelayMs;
                    if (o.JitterMs > 0)
                        wait = Math.Max(0, wait + rng.Next(-o.JitterMs, o.JitterMs + 1));
                    if (o.Mode == RepeatMode.Duration)
                        wait = Math.Min(wait, durationMs - sw.ElapsedMilliseconds);
                    if (wait > 0 && !SleepInterruptible(wait)) return;
                }
            }
        }

        private static bool ActionOnce(ClickerOptions o, out bool failed)
        {
            failed = false;
            if (o.SendKeyMode)
            {
                if (o.OwnWindow != IntPtr.Zero && Native.GetForegroundWindow() == o.OwnWindow)
                    return false;
                if (!Native.SendKey(o.VirtualKey)) { failed = true; return false; }
                return true;
            }
            if (o.UseWindowPosition)
            {
                Native.RECT rect;
                if (!Native.IsWindow(o.TargetWindow) || !Native.GetWindowRect(o.TargetWindow, out rect)) { failed = true; return false; }
                return ClickAt(true, rect.Left + o.WindowOffsetX, rect.Top + o.WindowOffsetY,
                    o.Button, o.DoubleClick, o.OwnWindow, out failed);
            }
            return ClickAt(o.UseFixedPosition, o.X, o.Y, o.Button, o.DoubleClick, o.OwnWindow, out failed);
        }

        private static bool ClickAt(bool move, int x, int y, ClickButton button, bool doubleClick, IntPtr ownWindow, out bool failed)
        {
            failed = false;
            if (move && !Native.SetCursorPos(x, y)) { failed = true; return false; }

            if (ownWindow != IntPtr.Zero)
            {
                Native.POINT p;
                if (Native.GetCursorPos(out p))
                {
                    IntPtr root = Native.GetAncestor(Native.WindowFromPoint(p), Native.GA_ROOT);
                    if (root == ownWindow) return false;
                }
            }

            uint down, up;
            switch (button)
            {
                case ClickButton.Right:
                    down = Native.MOUSEEVENTF_RIGHTDOWN; up = Native.MOUSEEVENTF_RIGHTUP; break;
                case ClickButton.Middle:
                    down = Native.MOUSEEVENTF_MIDDLEDOWN; up = Native.MOUSEEVENTF_MIDDLEUP; break;
                default:
                    down = Native.MOUSEEVENTF_LEFTDOWN; up = Native.MOUSEEVENTF_LEFTUP; break;
            }

            bool sent = doubleClick ? Native.SendMouse(down, up, down, up) : Native.SendMouse(down, up);
            if (!sent) { failed = true; return false; }
            return true;
        }

        private bool SleepInterruptible(long ms)
        {
            Stopwatch sw = Stopwatch.StartNew();
            while (!stopRequested)
            {
                long left = ms - sw.ElapsedMilliseconds;
                if (left <= 0) return true;
                Thread.Sleep((int)Math.Min(left, 20));
            }
            return false;
        }

        private static void Raise(Action<int> handler, int value)
        {
            if (handler != null) handler(value);
        }

        private static void Raise(Action handler)
        {
            if (handler != null) handler();
        }
    }
}
