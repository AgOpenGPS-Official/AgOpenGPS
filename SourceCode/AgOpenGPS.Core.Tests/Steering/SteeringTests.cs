using System.Linq;
using AgOpenGPS.Core.Steering;
using NUnit.Framework;

namespace AgOpenGPS.Core.Tests.Steering
{
    public class SteeringTests
    {
        private static double TurnError(double lookAhead, double rate, double width, double speed, bool own)
        {
            var response = new SteerResponse(rate, 0.45);
            var sim = new DrivingSimulation { LookAhead = lookAhead, WheelRate = rate, TurnWidth = width, SpeedKmh = speed };
            if (own) sim.TurnDistance = v => TurnLookAhead.Distance(v, sim.Radius, sim.Wheelbase, response);
            sim.DriveTurn();
            return sim.LargestTurnError;
        }

        [TestCase(20, 12)]
        [TestCase(35, 12)]
        [TestCase(20, 18)]
        [TestCase(35, 6)]
        public void TurnLookAheadHalvesTheErrorOfACalmLineSetting(double rate, double width)
        {
            double shared = TurnError(4, rate, width, 8, false);
            double own = TurnError(4, rate, width, 8, true);

            Assert.That(shared, Is.GreaterThan(0.35));
            Assert.That(own, Is.LessThan(shared * 0.5));
        }

        [Test]
        public void TurnErrorNoLongerDependsOnTheLineSetting()
        {
            Assert.That(TurnError(6, 20, 12, 8, true), Is.EqualTo(TurnError(3, 20, 12, 8, true)).Within(0.03));
        }

        [TestCase(10)]
        [TestCase(20)]
        [TestCase(40)]
        public void BelowTheSpeedLimitTheTurnIsFollowed(double rate)
        {
            double limit = TurnLookAhead.MaxSpeedKmh(6, 6, 2.8, new SteerResponse(rate, 0.45));
            Assert.That(TurnError(4, rate, 6, limit, true), Is.LessThan(0.5));
        }

        [Test]
        public void SlowSteeringNeedsALongerLookAheadButNeverMoreThanTheRadius()
        {
            double fast = TurnLookAhead.Distance(8, 6, 2.8, new SteerResponse(40, 0.4));
            double slow = TurnLookAhead.Distance(8, 6, 2.8, new SteerResponse(12, 0.4));

            Assert.That(slow, Is.GreaterThan(fast));
            Assert.That(TurnLookAhead.Distance(25, 6, 2.8, new SteerResponse(5, 1)), Is.EqualTo(6));
            Assert.That(TurnLookAhead.Distance(0, 6, 2.8, new SteerResponse(40, 0.4)), Is.EqualTo(2));
        }

        [TestCase(8)]
        [TestCase(12)]
        public void TheSpeedOfASlowMotorIsFoundFromTurns(double rate)
        {
            var sim = new DrivingSimulation { WheelRate = rate, TurnWidth = 6, LookAhead = 3 };
            for (int i = 0; i < 3; i++) sim.DriveTurn();

            Assert.That(sim.Monitor.MeasuredRate(), Is.EqualTo(rate).Within(rate * 0.15));
        }

        [Test]
        public void EveryTurnIsJudgedOnce()
        {
            var sim = new DrivingSimulation();
            for (int i = 0; i < 3; i++) sim.DriveTurn();

            Assert.That(sim.Monitor.Turns.Count, Is.EqualTo(3));
            Assert.That(sim.Monitor.Turns[0].MaxError, Is.EqualTo(sim.LargestTurnError).Within(0.05));
        }

        [Test]
        public void AMotorThatAlwaysKeepsUpHasNoKnownLimit()
        {
            var sim = new DrivingSimulation { WheelRate = 60, TurnWidth = 14, SpeedKmh = 5, WheelGain = 8 };
            sim.DriveTurn();
            Assert.That(sim.Monitor.MeasuredRate(), Is.Null);
        }

        [TestCase(8, 0.2)]
        [TestCase(20, 0.2)]
        [TestCase(45, 0.4)]
        public void TheStepTestFindsSpeedAndDelay(double rate, double deadTime)
        {
            var test = new SteerStepTest();
            var delay = new System.Collections.Generic.Queue<double>();
            double wheels = 1.5, target = 0;
            for (int i = 0; !test.IsFinished && i < 5000; i++)
            {
                if (i % 5 == 0) target = test.Update(i * 0.02, wheels);
                delay.Enqueue(target);
                double wanted = delay.Count > deadTime / 0.02 ? delay.Dequeue() : 0;
                wheels += 0.02 * System.Math.Max(-rate, System.Math.Min(rate, 6 * (wanted - wheels)));
            }

            Assert.That(test.IsSuccessful, Is.EqualTo(true));
            Assert.That(test.Result.MaxRate, Is.EqualTo(rate).Within(rate * 0.15));
            Assert.That(test.Result.Lag, Is.InRange(deadTime, deadTime + 0.35));
        }

        [Test]
        public void TheStepTestStopsWhenTheWheelsDoNotMove()
        {
            var test = new SteerStepTest();
            for (int i = 0; i < 1000 && !test.IsFinished; i++) test.Update(i * 0.1, 0);

            Assert.That(test.IsFinished, Is.EqualTo(true));
            Assert.That(test.IsSuccessful, Is.False);
            Assert.That(test.Update(200, 0), Is.EqualTo(0));
        }

        [Test]
        public void WheelsThatIgnoreSmallCorrectionsNeedAHigherMinimum()
        {
            var sim = new DrivingSimulation { LookAhead = 4, Stiction = 0.8, StartError = 0.2 };
            sim.DriveLine(80);
            LineResult line = sim.Monitor.Line();

            Assert.That(line.WeaveAmplitude, Is.GreaterThan(0.03));
            SteerAdvice advice = SteerAdvisor.ForLine(line, null, Tuning(4));
            Assert.That(advice.Kind, Is.EqualTo(SteerAdviceKind.RaiseMinimum));
            Assert.That(advice.Proposed, Is.EqualTo(27));
        }

        [Test]
        public void AWeaveWithWheelsThatFollowNeedsMoreLookAhead()
        {
            LineResult line = Weave(1.0, 0.4).Line();

            Assert.That(line.WeaveAmplitude, Is.EqualTo(0.06).Within(0.01));
            Assert.That(line.WeavePeriod, Is.EqualTo(4).Within(0.5));
            SteerAdvice advice = SteerAdvisor.ForLine(line, 0.4, Tuning(3));
            Assert.That(advice.Kind, Is.EqualTo(SteerAdviceKind.RaiseLookAhead));
            Assert.That(advice.Proposed, Is.EqualTo(3.5));
        }

        [TestCase(1.5, 0.4, SteerAdviceKind.LowerGain)]
        [TestCase(0.9, 1.0, SteerAdviceKind.RaiseGain)]
        public void OvershootAndDelayAreAnsweredWithTheGain(double overshoot, double lag, SteerAdviceKind expected)
        {
            SteerMonitor monitor = Weave(overshoot, lag);
            Assert.That(monitor.MeasuredLag(), Is.EqualTo(lag).Within(0.11));
            Assert.That(SteerAdvisor.ForLine(monitor.Line(), lag, Tuning(3)).Kind, Is.EqualTo(expected));
        }

        private static SteerTuning Tuning(double lookAhead)
        {
            return new SteerTuning { Gain = 50, MinPwm = 25, HighPwm = 180, LookAhead = lookAhead };
        }

        private static SteerMonitor Weave(double overshoot, double lag)
        {
            var monitor = new SteerMonitor();
            for (int i = 0; i < 600; i++)
            {
                double t = i * 0.1, w = 2 * System.Math.PI / 4;
                monitor.Add(new SteerSample
                {
                    Time = t,
                    SetAngle = 3 * System.Math.Sin(w * t),
                    ActualAngle = 3 * overshoot * System.Math.Sin(w * (t - lag)),
                    CrossTrackError = 0.06 * System.Math.Cos(w * t),
                    SpeedKmh = 8,
                    IsUsable = true
                });
            }
            return monitor;
        }

        [Test]
        public void ACalmLineNeedsNothing()
        {
            var sim = new DrivingSimulation { StartError = 0.1 };
            sim.DriveLine(80);

            SteerAdvice advice = SteerAdvisor.ForLine(sim.Monitor.Line(), null, Tuning(4));
            Assert.That(advice.Kind, Is.EqualTo(SteerAdviceKind.Good));
        }

        [Test]
        public void AWrongWheelAngleIsReportedBeforeAnythingElse()
        {
            var sim = new DrivingSimulation { SensorBias = 2 };
            sim.DriveLine(60);

            SteerAdvice advice = SteerAdvisor.ForLine(sim.Monitor.Line(), 0.3, Tuning(4));
            Assert.That(advice.Kind, Is.EqualTo(SteerAdviceKind.CheckWheelAngleSensor));
            Assert.That(advice.CanApply, Is.False);
        }

        [Test]
        public void NothingIsSaidFromTooLittleData()
        {
            var sim = new DrivingSimulation();
            sim.DriveLine(15);

            Assert.That(sim.Monitor.Line(), Is.Null);
            Assert.That(sim.Monitor.MeasuredRate(), Is.Null);
            Assert.That(SteerAdvisor.ForLine(null, null, new SteerTuning()).Kind, Is.EqualTo(SteerAdviceKind.MoreDataNeeded));
        }

        [Test]
        public void SamplesWithoutSteeringAreLeftOut()
        {
            var monitor = new SteerMonitor();
            for (int i = 0; i < 1000; i++)
                monitor.Add(new SteerSample { Time = i * 0.1, SpeedKmh = 8, CrossTrackError = 1, IsUsable = false });

            Assert.That(monitor.Line(), Is.Null);
        }

        [Test]
        public void TurnAdviceNamesTheCause()
        {
            var tuning = new TurnTuning { Radius = 6, Width = 12, Wheelbase = 2.8, MaxSteerAngle = 35 };
            var response = new SteerResponse(20, 0.45);

            var sim = new DrivingSimulation { LookAhead = 5 };
            sim.DriveTurn();
            Assert.That(SteerAdvisor.ForTurns(sim.Monitor.Turns, response, tuning).Kind, Is.EqualTo(TurnAdviceKind.UseTurnLookAhead));

            TurnAdvice fast = SteerAdvisor.ForTurns(sim.Monitor.Turns, new SteerResponse(8, 0.5), tuning);
            Assert.That(fast.Kind, Is.EqualTo(TurnAdviceKind.TooFast));
            Assert.That(fast.Limit, Is.LessThan(8));

            tuning.Radius = 3;
            TurnAdvice small = SteerAdvisor.ForTurns(new TurnResult[0].ToList(), response, tuning);
            Assert.That(small.Kind, Is.EqualTo(TurnAdviceKind.RadiusTooSmall));
            Assert.That(small.Limit, Is.InRange(4, 6));
        }
    }
}
