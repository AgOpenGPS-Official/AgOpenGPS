using System;
using System.Collections.Generic;

namespace AgOpenGPS.Core.Steering
{
    /// <summary>
    /// Finds how fast the wheels can turn and how late they react, by sending them left and right a few
    /// times. Call <see cref="Update"/> every guidance cycle and steer to the angle it returns.
    /// </summary>
    public sealed class SteerStepTest
    {
        public const double StepAngle = 12;

        private const double StepSeconds = 4;
        private const double LongestStepSeconds = 8;
        private static readonly double[] Targets = { 0, StepAngle, -StepAngle, StepAngle, -StepAngle, 0 };

        private readonly List<double[]> _samples = new List<double[]>(); // time since the step, angle
        private readonly List<double> _rates = new List<double>();
        private readonly List<double> _delays = new List<double>();
        private int _step;
        private double _stepStart = double.NaN;

        public bool IsFinished { get; private set; }
        public bool IsSuccessful { get; private set; }
        public SteerResponse Result { get; private set; }
        public double Progress => IsFinished ? 1 : _step / (double)Targets.Length;

        public double Update(double time, double actualAngle)
        {
            if (IsFinished) return 0;
            if (double.IsNaN(_stepStart)) _stepStart = time;

            double elapsed = time - _stepStart;
            _samples.Add(new[] { elapsed, actualAngle });

            bool hasArrived = Math.Abs(actualAngle - Targets[_step]) < 2;
            if (elapsed >= LongestStepSeconds && !hasArrived)
            {
                Cancel(); // motor off, sensor loose or wheels blocked
                return 0;
            }

            if (elapsed >= StepSeconds && hasArrived)
            {
                // The first step only straightens the wheels, the last only brings them back
                if (_step > 0 && _step < Targets.Length - 1) Evaluate();
                _samples.Clear();
                _stepStart = time;
                _samples.Add(new[] { 0.0, actualAngle });

                if (++_step == Targets.Length)
                {
                    Finish();
                    return 0;
                }
            }
            return Targets[_step];
        }

        public void Cancel()
        {
            IsFinished = true;
            IsSuccessful = false;
        }

        // The middle part of the movement is driven at full speed, starting and braking are left out
        private void Evaluate()
        {
            double from = _samples[0][1], travel = Targets[_step] - from;
            if (Math.Abs(travel) < StepAngle * 0.5) return;

            double t1 = TimeAt(from, travel, 0.2), t2 = TimeAt(from, travel, 0.6);
            if (double.IsNaN(t1) || double.IsNaN(t2) || t2 - t1 < 0.02) return;

            double rate = Math.Abs(travel) * 0.4 / (t2 - t1);
            _rates.Add(rate);
            _delays.Add(t1 - Math.Abs(travel) * 0.2 / rate);
        }

        private double TimeAt(double from, double travel, double share)
        {
            for (int i = 1; i < _samples.Count; i++)
            {
                double a = (_samples[i - 1][1] - from) / travel, b = (_samples[i][1] - from) / travel;
                if (b < share) continue;
                double part = b - a < 1e-6 ? 1 : (share - a) / (b - a);
                return _samples[i - 1][0] + part * (_samples[i][0] - _samples[i - 1][0]);
            }
            return double.NaN;
        }

        private void Finish()
        {
            IsFinished = true;
            if (_rates.Count < 3) return;

            // One direction is often slower, the turn is limited by that one
            double slowest = double.MaxValue, delay = 0;
            foreach (double r in _rates) slowest = Math.Min(slowest, r);
            foreach (double d in _delays) delay += d / _delays.Count;

            // The last degrees of a correction are always slower than the middle of a step
            Result = new SteerResponse(slowest, delay + 0.15);
            IsSuccessful = true;
        }
    }
}
