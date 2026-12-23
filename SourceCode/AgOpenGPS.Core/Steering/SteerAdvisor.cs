using System;
using System.Collections.Generic;
using System.Linq;

namespace AgOpenGPS.Core.Steering
{
    public enum SteerAdviceKind
    {
        MoreDataNeeded,
        Good,
        CheckWheelAngleSensor,
        LowerGain,
        RaiseGain,
        RaiseMinimum,
        RaiseLookAhead,
        CheckOffset
    }

    public enum TurnAdviceKind
    {
        NoTurnsYet,
        Good,
        RadiusTooSmall,
        TooFast,
        UseTurnLookAhead,
        CheckSteering
    }

    /// <summary>The settings the advice is about.</summary>
    public struct SteerTuning
    {
        public int Gain;
        public int MinPwm;
        public int HighPwm;
        public double LookAhead;
        public bool IsStanley;
    }

    public struct TurnTuning
    {
        public double Radius;
        public double Width;
        public double Wheelbase;
        public double MaxSteerAngle;
        public bool IsTurnLookAheadOn;
        public bool IsStanley;
    }

    public sealed class SteerAdvice
    {
        public SteerAdviceKind Kind { get; internal set; }
        public double Current { get; internal set; }
        public double Proposed { get; internal set; }

        /// <summary>True when the proposal is a value the program can fill in itself.</summary>
        public bool CanApply =>
            Kind == SteerAdviceKind.LowerGain || Kind == SteerAdviceKind.RaiseGain
            || Kind == SteerAdviceKind.RaiseMinimum || Kind == SteerAdviceKind.RaiseLookAhead;
    }

    public sealed class TurnAdvice
    {
        public TurnAdviceKind Kind { get; internal set; }

        /// <summary>Radius in metres or speed in km/h, depending on the kind.</summary>
        public double Limit { get; internal set; }
    }

    /// <summary>
    /// Turns measurements into one piece of advice at a time, the most basic cause first.
    /// Steps are small and stay inside fixed limits.
    /// </summary>
    public static class SteerAdvisor
    {
        public const int LowestGain = 5;
        public const int HighestGain = 200;
        public const double LongestLookAhead = 7.0;

        private const double NoticeableWeave = 0.03;
        private const double NoticeableOffset = 0.025;
        private const double NoticeableBias = 1.0;
        private const double IgnoredCorrections = 0.65;
        private const double SlowLag = 0.7;
        private const double GoodTurnError = 0.25;

        public static SteerAdvice ForLine(LineResult line, double? lag, SteerTuning tuning)
        {
            if (line == null) return new SteerAdvice { Kind = SteerAdviceKind.MoreDataNeeded };

            // Everything else is built on the wheels going where they are sent
            if (Math.Abs(line.AngleBias) > NoticeableBias)
                return new SteerAdvice { Kind = SteerAdviceKind.CheckWheelAngleSensor, Current = line.AngleBias };

            if (line.WeaveAmplitude > NoticeableWeave)
            {
                bool isMotorAtLimit = line.MotorLimitShare > 0.2;

                if (line.AngleOvershoot > 1.25)
                    return Gain(SteerAdviceKind.LowerGain, tuning, 0.85);

                // The wheels ignore small corrections, so the tractor drifts until a big one comes. A longer
                // look-ahead asks for even smaller corrections and makes this worse.
                if (line.AngleOvershoot < IgnoredCorrections)
                {
                    int proposed = tuning.MinPwm + Math.Max(2, tuning.MinPwm / 10);
                    if (proposed <= tuning.HighPwm / 2)
                        return new SteerAdvice { Kind = SteerAdviceKind.RaiseMinimum, Current = tuning.MinPwm, Proposed = proposed };

                    return new SteerAdvice { Kind = SteerAdviceKind.CheckWheelAngleSensor, Current = line.AngleBias };
                }

                if (lag > SlowLag && !isMotorAtLimit && tuning.Gain < HighestGain)
                    return Gain(SteerAdviceKind.RaiseGain, tuning, 1.15);

                if (!tuning.IsStanley && tuning.LookAhead < LongestLookAhead)
                {
                    return new SteerAdvice
                    {
                        Kind = SteerAdviceKind.RaiseLookAhead,
                        Current = tuning.LookAhead,
                        Proposed = Math.Min(LongestLookAhead, Math.Round(tuning.LookAhead + 0.5, 1))
                    };
                }
            }

            if (Math.Abs(line.MeanError) > NoticeableOffset)
                return new SteerAdvice { Kind = SteerAdviceKind.CheckOffset, Current = line.MeanError };

            return new SteerAdvice { Kind = SteerAdviceKind.Good };
        }

        public static TurnAdvice ForTurns(IReadOnlyList<TurnResult> turns, SteerResponse response, TurnTuning tuning)
        {
            // Known before the first turn is driven
            double minRadius = TurnLookAhead.MinRadius(tuning.Wheelbase, tuning.MaxSteerAngle);
            if (tuning.Radius < minRadius)
                return new TurnAdvice { Kind = TurnAdviceKind.RadiusTooSmall, Limit = minRadius };

            if (turns.Count == 0) return new TurnAdvice { Kind = TurnAdviceKind.NoTurnsYet };

            List<TurnResult> last = turns.Skip(Math.Max(0, turns.Count - 3)).ToList();
            if (last.Average(x => Math.Max(x.MaxError, x.ExitError)) < GoodTurnError)
                return new TurnAdvice { Kind = TurnAdviceKind.Good };

            double maxSpeed = TurnLookAhead.MaxSpeedKmh(tuning.Radius, tuning.Width, tuning.Wheelbase, response);
            if (last.Average(x => x.MeanSpeedKmh) > maxSpeed)
                return new TurnAdvice { Kind = TurnAdviceKind.TooFast, Limit = maxSpeed };

            if (!tuning.IsTurnLookAheadOn && !tuning.IsStanley)
                return new TurnAdvice { Kind = TurnAdviceKind.UseTurnLookAhead };

            return new TurnAdvice { Kind = TurnAdviceKind.CheckSteering };
        }

        private static SteerAdvice Gain(SteerAdviceKind kind, SteerTuning tuning, double factor)
        {
            int proposed = (int)Math.Round(tuning.Gain * factor);
            if (proposed == tuning.Gain) proposed += factor > 1 ? 1 : -1;
            proposed = Math.Max(LowestGain, Math.Min(HighestGain, proposed));

            return new SteerAdvice { Kind = kind, Current = tuning.Gain, Proposed = proposed };
        }
    }
}
