using System;
using System.Collections.Generic;
using AgOpenGPS.Core.Steering;

namespace AgOpenGPS.Core.Tests.Steering
{
    /// <summary>
    /// A tractor whose wheels have a delay and a highest speed, driven with the pure pursuit formulas of
    /// CABLine and CYouTurn. The GPS runs at 10 Hz, the tractor is moved every 20 ms.
    /// </summary>
    internal sealed class DrivingSimulation
    {
        public double Wheelbase = 2.8, MaxSteerAngle = 35;
        public double SpeedKmh = 8, LookAhead = 4, LookAheadMult = 1.5, AcquireFactor = 0.9;
        public double WheelRate = 20, DeadTime = 0.2, WheelGain = 4;
        public double Radius = 6, TurnWidth = 12;
        public double SensorBias, StartError, Stiction;
        public Func<double, double> TurnDistance;

        public readonly SteerMonitor Monitor = new SteerMonitor();
        public double LargestTurnError { get; private set; }

        private const double Step = 0.02;
        private double _x, _y, _heading, _wheels, _command, _time, _next;
        private readonly Queue<double> _delay = new Queue<double>();

        public void DriveLine(double seconds)
        {
            _x = StartError;
            double end = _time + seconds;
            while (_time < end) Tick(null, 0);
        }

        // Up the line at x = 0, around, and back down the line at x = TurnWidth
        public void DriveTurn()
        {
            _y = -40; _x = 0; _heading = 0;
            List<double[]> path = Path();
            bool[] state = new bool[2];
            int progress = 0;
            double stop = _time + 150;
            while (_time < stop && !(state[1] && _y < -60)) progress = Tick(path, progress, state);
        }

        private int Tick(List<double[]> path, int progress, bool[] state = null)
        {
            if (_time >= _next)
            {
                _next = _time + 0.1 - 1e-9;
                double error, gx, gy;
                bool inTurn = false;

                if (path != null && !state[0] && Distance(path[2]) < 1) state[0] = true;

                if (path != null && state[0] && !state[1] && TurnGoal(path, ref progress, out error, out gx, out gy))
                {
                    inTurn = true;
                    LargestTurnError = Math.Max(LargestTurnError, Math.Abs(error));
                }
                else
                {
                    bool back = path != null && state[0];
                    if (back) state[1] = true;
                    double line = back ? path[path.Count - 1][0] : 0;
                    error = back ? line - _x : _x - line;
                    double d = LineDistance(error);
                    gx = line;
                    gy = back ? _y - d : _y + d;
                }

                double dx = gx - _x, dy = gy - _y;
                double side = dx * Math.Cos(_heading) - dy * Math.Sin(_heading);
                _command = Math.Atan(2 * side * Wheelbase / (dx * dx + dy * dy)) * 180 / Math.PI;
                _command = Math.Max(-MaxSteerAngle, Math.Min(MaxSteerAngle, _command));

                Monitor.Add(new SteerSample
                {
                    Time = _time,
                    SetAngle = _command,
                    ActualAngle = _wheels + SensorBias,
                    SpeedKmh = SpeedKmh,
                    CrossTrackError = error,
                    IsInTurn = inTurn,
                    IsUsable = true
                });
            }

            _delay.Enqueue(_command);
            double wanted = _delay.Count > (int)(DeadTime / Step) ? _delay.Dequeue() : 0;
            double rate = Math.Max(-WheelRate, Math.Min(WheelRate, WheelGain * (wanted - _wheels)));
            if (Math.Abs(wanted - _wheels) < Stiction) rate = 0; // too small a push to move the wheels
            _wheels += rate * Step;

            double v = SpeedKmh / 3.6;
            _heading += v * Step * Math.Tan(_wheels * Math.PI / 180) / Wheelbase;
            _x += v * Step * Math.Sin(_heading);
            _y += v * Step * Math.Cos(_heading);
            _time += Step;
            return progress;
        }

        // CVehicle.UpdateGoalPointDistance
        private double LineDistance(double error)
        {
            double e = Math.Abs(error), acquire = LookAhead * AcquireFactor, hold = LookAhead;
            if (e >= 0.4) hold = acquire;
            else if (e > 0.1) hold = (1 - (e - 0.1) / 0.3) * (LookAhead - acquire) + acquire;
            return Math.Max(2, SpeedKmh * 0.05 * LookAheadMult * hold + hold);
        }

        private bool TurnGoal(List<double[]> path, ref int progress, out double error, out double gx, out double gy)
        {
            int a = Math.Max(0, progress - 5);
            for (int i = a; i < path.Count; i++) if (Distance(path[i]) < Distance(path[a])) a = i;
            int b = a == 0 ? 1 : a == path.Count - 1 ? a - 1 : Distance(path[a - 1]) < Distance(path[a + 1]) ? a - 1 : a + 1;
            if (a > b) { int t = a; a = b; b = t; }
            progress = Math.Max(progress, a);

            double dx = path[b][0] - path[a][0], dy = path[b][1] - path[a][1];
            error = (dy * _x - dx * _y + path[b][0] * path[a][1] - path[b][1] * path[a][0]) / Math.Sqrt(dx * dx + dy * dy);
            double u = ((_x - path[a][0]) * dx + (_y - path[a][1]) * dy) / (dx * dx + dy * dy);
            double sx = path[a][0] + u * dx, sy = path[a][1] + u * dy;

            double goal = TurnDistance == null ? LineDistance(error) : TurnDistance(SpeedKmh), sum = 0;
            for (int i = b; i < path.Count; i++)
            {
                double d = Math.Sqrt(Math.Pow(path[i][0] - sx, 2) + Math.Pow(path[i][1] - sy, 2));
                if (sum + d > goal)
                {
                    double j = (goal - sum) / d;
                    gx = (1 - j) * sx + j * path[i][0];
                    gy = (1 - j) * sy + j * path[i][1];
                    return true;
                }
                sum += d;
                sx = path[i][0];
                sy = path[i][1];
            }
            gx = gy = 0;
            return false;
        }

        private double Distance(double[] p)
        {
            return Math.Sqrt((p[0] - _x) * (p[0] - _x) + (p[1] - _y) * (p[1] - _y));
        }

        private List<double[]> Path()
        {
            var parts = new List<double[]> { new[] { 0.0, 4 } }; // curvature, length
            if (TurnWidth >= 2 * Radius)
            {
                parts.Add(new[] { 1 / Radius, Math.PI * Radius / 2 });
                if (TurnWidth > 2 * Radius) parts.Add(new[] { 0.0, TurnWidth - 2 * Radius });
                parts.Add(new[] { 1 / Radius, Math.PI * Radius / 2 });
            }
            else
            {
                double swing = Math.Acos((2 * Radius + TurnWidth) / (4 * Radius));
                parts.Add(new[] { -1 / Radius, swing * Radius });
                parts.Add(new[] { 1 / Radius, (Math.PI + 2 * swing) * Radius });
                parts.Add(new[] { -1 / Radius, swing * Radius });
            }
            parts.Add(new[] { 0.0, 10 });

            var path = new List<double[]> { new[] { 0.0, 0.0 } };
            double x = 0, y = 0, h = 0;
            foreach (double[] part in parts)
            {
                int n = Math.Max(1, (int)Math.Round(part[1] / (Radius * 0.1)));
                double ds = part[1] / n;
                for (int i = 0; i < n; i++)
                {
                    h += part[0] * ds / 2;
                    x += ds * Math.Sin(h);
                    y += ds * Math.Cos(h);
                    h += part[0] * ds / 2;
                    path.Add(new[] { x, y });
                }
            }
            return path;
        }
    }
}
