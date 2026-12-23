using System;
using System.Collections.Generic;
using System.Linq;

namespace AgOpenGPS.Core.Steering
{
    /// <summary>One guidance cycle. Angles in degrees, error in metres, time in seconds.</summary>
    public struct SteerSample
    {
        public double Time;
        public double SetAngle;
        public double ActualAngle;
        public double SpeedKmh;
        public double CrossTrackError;
        public bool IsMotorAtLimit;
        public bool IsInTurn;

        /// <summary>False when steering is off, in reverse, without RTK or without a steer module.</summary>
        public bool IsUsable;
    }

    /// <summary>How well the vehicle holds a line. All distances in metres.</summary>
    public sealed class LineResult
    {
        public double Seconds { get; internal set; }
        public double MeanError { get; internal set; }
        public double RmsError { get; internal set; }

        /// <summary>Half the width of the weave around the mean, 0 when there is no regular weave.</summary>
        public double WeaveAmplitude { get; internal set; }
        public double WeavePeriod { get; internal set; }

        /// <summary>Mean difference between the wanted and the actual wheel angle.</summary>
        public double AngleBias { get; internal set; }

        /// <summary>Movement of the wheels compared with what was asked. Above 1 they overshoot.</summary>
        public double AngleOvershoot { get; internal set; }

        /// <summary>Share of the time the motor ran at its limit, 0 to 1.</summary>
        public double MotorLimitShare { get; internal set; }
    }

    public sealed class TurnResult
    {
        public double MaxError { get; internal set; }
        public double ExitError { get; internal set; }
        public double MeanSpeedKmh { get; internal set; }

        /// <summary>Share of the turn in which the wheels were still far from the wanted angle.</summary>
        public double BehindShare { get; internal set; }
    }

    /// <summary>
    /// Watches the wanted and the actual wheel angle while driving and works out what the steering
    /// can do and how well it follows. It only measures, it never changes the steering.
    /// </summary>
    public sealed class SteerMonitor
    {
        public const double WindowSeconds = 60;
        public const double SecondsForResult = 20;

        private const double SettleSeconds = 5;     // after engaging or leaving a turn
        private const double ExitSeconds = 6;       // the first seconds on the new line belong to the turn
        private const double MaxGapSeconds = 1.0;
        private const double RateSpanSeconds = 0.2;
        private const double ChasingAngle = 8.0;    // error that only builds up when the motor cannot keep up
        private const double BehindAngle = 5.0;
        private const double SlowestSpeedKmh = 1.5;
        private const int RatesForResult = 15;
        private const int KeptRates = 200;
        private const int KeptTurns = 10;

        private readonly List<SteerSample> _line = new List<SteerSample>();
        private readonly List<SteerSample> _recent = new List<SteerSample>();
        private readonly Queue<double> _rates = new Queue<double>();
        private readonly List<TurnResult> _turns = new List<TurnResult>();
        private readonly List<SteerSample> _turn = new List<SteerSample>();

        private double _lastTime = double.NaN;
        private double _steadySince = double.NaN;
        private double _turnEndedAt = double.NaN;
        private bool _wasInTurn;

        public IReadOnlyList<TurnResult> Turns => _turns;

        /// <summary>Seconds of steady driving still needed before there is a result.</summary>
        public double SecondsMissing => Math.Max(0, SecondsForResult - LineSeconds());

        public void Reset()
        {
            _line.Clear();
            _rates.Clear();
            _turns.Clear();
            Interrupt();
        }

        /// <summary>Forget the line driven so far, for instance because a setting has changed.</summary>
        public void RestartLine()
        {
            _line.Clear();
            _steadySince = double.NaN;
        }

        public void Add(SteerSample s)
        {
            bool isGap = !double.IsNaN(_lastTime) && (s.Time - _lastTime > MaxGapSeconds || s.Time < _lastTime);
            _lastTime = s.Time;

            if (isGap || !s.IsUsable || s.SpeedKmh < SlowestSpeedKmh)
            {
                Interrupt();
                _lastTime = s.Time;
                return;
            }

            AddRate(s);

            if (s.IsInTurn)
            {
                _turn.Add(s);
                _wasInTurn = true;
                _steadySince = double.NaN;
                return;
            }

            if (_wasInTurn)
            {
                _wasInTurn = false;
                _turnEndedAt = s.Time;
            }

            if (!double.IsNaN(_turnEndedAt))
            {
                if (s.Time - _turnEndedAt < ExitSeconds)
                {
                    _turn.Add(s);
                    return;
                }
                FinishTurn();
            }

            if (double.IsNaN(_steadySince)) _steadySince = s.Time;
            if (s.Time - _steadySince < SettleSeconds) return;

            // A pause between two passes must not look like one long pass
            _line.Add(s);
            while (_line.Count > 0 && s.Time - _line[0].Time > 10 * WindowSeconds) _line.RemoveAt(0);
            while (LineSeconds() > WindowSeconds) _line.RemoveAt(0);
        }

        private void Interrupt()
        {
            _recent.Clear();
            _turn.Clear();
            _wasInTurn = false;
            _turnEndedAt = double.NaN;
            _steadySince = double.NaN;
        }

        // The speed of the wheels while they are chasing an angle that is well away from them
        private void AddRate(SteerSample s)
        {
            _recent.Add(s);
            while (s.Time - _recent[0].Time > RateSpanSeconds + 0.05) _recent.RemoveAt(0);

            double span = s.Time - _recent[0].Time;
            if (span < RateSpanSeconds * 0.7) return;

            int direction = Math.Sign(s.SetAngle - s.ActualAngle);
            foreach (SteerSample r in _recent)
            {
                double error = (r.SetAngle - r.ActualAngle) * direction;
                if (error < ChasingAngle) return;
            }

            double rate = (s.ActualAngle - _recent[0].ActualAngle) * direction / span;
            if (rate < 1) return; // still in the dead time, or the wheels are held

            _rates.Enqueue(rate);
            if (_rates.Count > KeptRates) _rates.Dequeue();
        }

        private void FinishTurn()
        {
            double endedAt = _turnEndedAt;
            _turnEndedAt = double.NaN;

            List<SteerSample> turn = _turn.Where(x => x.Time < endedAt).ToList();
            List<SteerSample> exit = _turn.Where(x => x.Time >= endedAt).ToList();
            _turn.Clear();
            if (turn.Count < 20 || exit.Count == 0) return;

            _turns.Add(new TurnResult
            {
                MaxError = turn.Max(x => Math.Abs(x.CrossTrackError)),
                ExitError = exit.Max(x => Math.Abs(x.CrossTrackError)),
                MeanSpeedKmh = turn.Average(x => x.SpeedKmh),
                BehindShare = turn.Count(x => Math.Abs(x.SetAngle - x.ActualAngle) > BehindAngle) / (double)turn.Count
            });
            if (_turns.Count > KeptTurns) _turns.RemoveAt(0);
        }

        /// <summary>
        /// Highest speed of the wheels in degrees per second, or null as long as the motor has always
        /// kept up. Then its limit is not known, use <see cref="SteerStepTest"/> to find it.
        /// </summary>
        public double? MeasuredRate()
        {
            if (_rates.Count < RatesForResult) return null;
            double[] sorted = _rates.OrderBy(x => x).ToArray();
            return sorted[(int)(sorted.Length * 0.9)];
        }

        /// <summary>Delay in seconds between wanted and actual angle on the line, or null while unknown.</summary>
        public double? MeasuredLag()
        {
            if (LineSeconds() < SecondsForResult) return null;

            double[] set = _line.Select(x => x.SetAngle).ToArray();
            double[] actual = _line.Select(x => x.ActualAngle).ToArray();
            if (Deviation(set) < 0.2) return null; // the wheels hardly moved, nothing to compare

            double step = LineSeconds() / (_line.Count - 1);
            int maxShift = Math.Min(_line.Count / 3, (int)(1.5 / step));
            double best = double.MaxValue;
            int bestShift = 0;

            for (int shift = 0; shift <= maxShift; shift++)
            {
                int n = 0;
                double sum = 0, sumSquares = 0;
                for (int i = shift; i < _line.Count; i++)
                {
                    // Skip pairs from two different passes
                    if (_line[i].Time - _line[i - shift].Time > shift * step + MaxGapSeconds) continue;
                    double d = actual[i] - set[i - shift];
                    sum += d;
                    sumSquares += d * d;
                    n++;
                }
                if (n < 20) break;
                double variance = sumSquares / n - (sum / n) * (sum / n);
                if (variance < best)
                {
                    best = variance;
                    bestShift = shift;
                }
            }
            return bestShift * step;
        }

        /// <summary>Result for the line, or null until enough of it has been driven.</summary>
        public LineResult Line()
        {
            double seconds = LineSeconds();
            if (seconds < SecondsForResult) return null;

            double[] error = _line.Select(x => x.CrossTrackError).ToArray();
            double mean = error.Average();
            double deviation = Deviation(error);

            double setDeviation = Deviation(_line.Select(x => x.SetAngle).ToArray());
            double actualDeviation = Deviation(_line.Select(x => x.ActualAngle).ToArray());

            var result = new LineResult
            {
                Seconds = seconds,
                MeanError = mean,
                RmsError = Math.Sqrt(error.Average(x => x * x)),
                AngleBias = _line.Average(x => x.SetAngle - x.ActualAngle),
                AngleOvershoot = setDeviation < 0.1 ? 1 : actualDeviation / setDeviation,
                MotorLimitShare = _line.Count(x => x.IsMotorAtLimit) / (double)_line.Count
            };

            FindWeave(error, mean, deviation, seconds, result);
            return result;
        }

        // Counts swings that cross from well left to well right of the mean, so noise does not count
        private static void FindWeave(double[] error, double mean, double deviation, double seconds, LineResult result)
        {
            double band = Math.Max(0.005, deviation * 0.5);
            int side = 0, crossings = 0;
            foreach (double e in error)
            {
                int now = e - mean > band ? 1 : e - mean < -band ? -1 : 0;
                if (now == 0 || now == side) continue;
                if (side != 0) crossings++;
                side = now;
            }

            if (crossings < 3) return;
            result.WeavePeriod = 2 * seconds / crossings;
            result.WeaveAmplitude = deviation * Math.Sqrt(2);
        }

        private double LineSeconds()
        {
            if (_line.Count < 2) return 0;
            double seconds = _line[_line.Count - 1].Time - _line[0].Time;
            if (seconds <= WindowSeconds) return seconds;

            // Several passes with turns between them: count only the time on the line
            seconds = 0;
            for (int i = 1; i < _line.Count; i++)
            {
                double d = _line[i].Time - _line[i - 1].Time;
                if (d <= MaxGapSeconds) seconds += d;
            }
            return seconds;
        }

        private static double Deviation(double[] values)
        {
            double mean = values.Average();
            return Math.Sqrt(values.Average(x => (x - mean) * (x - mean)));
        }
    }
}
