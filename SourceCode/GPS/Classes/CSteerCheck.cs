using AgLibrary.Logging;
using AgOpenGPS.Core.Steering;
using System;
using System.Diagnostics;

namespace AgOpenGPS
{
    /// <summary>
    /// Feeds the steer monitor from the main loop, keeps what is known about the steering motor and
    /// applies or takes back a proposed setting. Nothing is changed without a press of a button.
    /// </summary>
    public class CSteerCheck
    {
        private const double StandingStillKmh = 0.5;

        private readonly FormGPS mf;
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private SteerStepTest stepTest;

        private SteerAdvice applied;

        public CSteerCheck(FormGPS _f)
        {
            mf = _f;
        }

        public SteerMonitor Monitor { get; } = new SteerMonitor();

        public bool IsMeasuring => stepTest != null;
        public bool HasMeasurementFailed { get; private set; }

        public bool IsMotorKnown => Properties.VehicleSettings.Default.setAS_steerRate > 0;

        /// <summary>The setting that can be put back, or null.</summary>
        public SteerAdvice Applied => applied;

        /// <summary>Average error in metres before the last change.</summary>
        public double ErrorBefore { get; private set; }

        public bool IsTurnLookAheadOn
        {
            get => Properties.VehicleSettings.Default.setAS_isTurnLookAheadOn;
            set
            {
                Properties.VehicleSettings.Default.setAS_isTurnLookAheadOn = value;
                Save();
                Log.EventWriter("Steer check: turn look-ahead " + (value ? "on" : "off"));
            }
        }

        public SteerResponse Response
        {
            get
            {
                if (IsMotorKnown)
                {
                    return new SteerResponse(
                        Properties.VehicleSettings.Default.setAS_steerRate,
                        Properties.VehicleSettings.Default.setAS_steerLag);
                }

                SteerResponse cautious = SteerResponse.Unmeasured;
                return new SteerResponse(Monitor.MeasuredRate() ?? cautious.MaxRate, cautious.Lag);
            }
        }

        public double GetTurnLookAhead(double radius)
        {
            return TurnLookAhead.Distance(mf.avgSpeed, radius, mf.vehicle.VehicleConfig.Wheelbase, Response);
        }

        public SteerAdvice GetLineAdvice()
        {
            return SteerAdvisor.ForLine(Monitor.Line(), Monitor.MeasuredLag(), new SteerTuning
            {
                Gain = Properties.VehicleSettings.Default.setAS_Kp,
                MinPwm = Properties.VehicleSettings.Default.setAS_minSteerPWM,
                HighPwm = Properties.VehicleSettings.Default.setAS_highSteerPWM,
                LookAhead = mf.vehicle.goalPointLookAheadHold,
                IsStanley = mf.isStanleyUsed
            });
        }

        public TurnAdvice GetTurnAdvice()
        {
            return SteerAdvisor.ForTurns(Monitor.Turns, Response, new TurnTuning
            {
                Radius = mf.yt.youTurnRadius,
                Width = (mf.tool.width - mf.tool.overlap) * mf.yt.rowSkipsWidth,
                Wheelbase = mf.vehicle.VehicleConfig.Wheelbase,
                MaxSteerAngle = mf.vehicle.maxSteerAngle,
                IsTurnLookAheadOn = IsTurnLookAheadOn,
                IsStanley = mf.isStanleyUsed
            });
        }

        /// <summary>Called once per guidance cycle, after the steer angle has been sent.</summary>
        public void AddSample()
        {
            bool isSim = mf.timerSim.Enabled;
            bool isConnected = isSim || mf.steerModuleConnectedCounter < 30;
            bool hasRtk = isSim || mf.pn.fixQuality == 4;
            bool isOnTrack = mf.guidanceLineDistanceOff < 29000 && mf.trk.idx > -1 && !mf.ct.isContourBtnOn
                && !mf.recPath.isDrivingRecordedPath;

            Monitor.Add(new SteerSample
            {
                Time = clock.Elapsed.TotalSeconds,
                SetAngle = mf.guidanceLineSteerAngle * 0.01,
                ActualAngle = mf.mc.actualSteerAngleDegrees,
                SpeedKmh = Math.Abs(mf.avgSpeed),
                CrossTrackError = mf.guidanceLineDistanceOff * 0.001,
                IsMotorAtLimit = mf.mc.pwmDisplay >= Properties.VehicleSettings.Default.setAS_highSteerPWM * 0.95,
                IsInTurn = mf.yt.isYouTurnTriggered,
                IsUsable = mf.isBtnAutoSteerOn && !mf.isReverse && !mf.vehicle.isInFreeDriveMode
                    && isConnected && hasRtk && isOnTrack
            });
        }

        #region Change settings

        public void Apply(SteerAdvice advice)
        {
            LineResult line = Monitor.Line();
            if (!advice.CanApply || line == null) return;

            ErrorBefore = line.RmsError;
            applied = advice;
            SetValue(advice.Kind, advice.Proposed);
        }

        public void Undo()
        {
            if (applied == null) return;
            SetValue(applied.Kind, applied.Current);
            applied = null;
        }

        private void SetValue(SteerAdviceKind kind, double value)
        {
            switch (kind)
            {
                case SteerAdviceKind.RaiseLookAhead:
                    mf.vehicle.goalPointLookAheadHold = value;
                    Properties.ToolSettings.Default.setVehicle_goalPointLookAheadHold = value;
                    break;

                case SteerAdviceKind.RaiseMinimum:
                    Properties.VehicleSettings.Default.setAS_minSteerPWM = mf.p_252.pgn[mf.p_252.minPWM] = (byte)value;
                    mf.SendPgnToLoop(mf.p_252.pgn);
                    break;

                case SteerAdviceKind.LowerGain:
                case SteerAdviceKind.RaiseGain:
                    Properties.VehicleSettings.Default.setAS_Kp = mf.p_252.pgn[mf.p_252.gainProportional] = (byte)value;
                    mf.SendPgnToLoop(mf.p_252.pgn);
                    break;

                default:
                    return;
            }

            Save();
            Monitor.RestartLine();
            Log.EventWriter("Steer check: " + kind + " set to " + value.ToString("0.#"));
        }

        private void Save()
        {
            // Easy Drive runs on temporary settings
            if (mf.isEasyDriveMode) return;
            Properties.VehicleSettings.Default.Save();
            Properties.ToolSettings.Default.Save();
        }

        #endregion

        #region Measure motor

        public bool CanMeasure => Math.Abs(mf.avgSpeed) < StandingStillKmh && !mf.isBtnAutoSteerOn
            && !mf.timerSim.Enabled && mf.steerModuleConnectedCounter < 30;

        public void StartMeasuring()
        {
            if (!CanMeasure) return;
            HasMeasurementFailed = false;
            stepTest = new SteerStepTest();
            mf.vehicle.driveFreeSteerAngle = 0;
            mf.vehicle.isInFreeDriveMode = true;
        }

        public void StopMeasuring()
        {
            if (stepTest == null) return;
            stepTest = null;
            mf.vehicle.driveFreeSteerAngle = 0;
            mf.vehicle.isInFreeDriveMode = false;
        }

        /// <summary>Called once per guidance cycle, before the steer angle is sent.</summary>
        public void UpdateStepTest()
        {
            if (stepTest == null) return;

            // Someone else ended free drive, the tractor moved off or the module went away
            if (!mf.vehicle.isInFreeDriveMode || !CanMeasure)
            {
                HasMeasurementFailed = true;
                StopMeasuring();
                return;
            }

            mf.vehicle.driveFreeSteerAngle = stepTest.Update(clock.Elapsed.TotalSeconds, mf.mc.actualSteerAngleDegrees);
            if (!stepTest.IsFinished) return;

            HasMeasurementFailed = !stepTest.IsSuccessful;
            if (stepTest.IsSuccessful)
            {
                Properties.VehicleSettings.Default.setAS_steerRate = Math.Round(stepTest.Result.MaxRate, 1);
                Properties.VehicleSettings.Default.setAS_steerLag = Math.Round(stepTest.Result.Lag, 2);
                Save();
                Log.EventWriter("Steer check: motor " + stepTest.Result.MaxRate.ToString("0.0") + " deg/s");
            }
            StopMeasuring();
        }

        #endregion
    }
}
