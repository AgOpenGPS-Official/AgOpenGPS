using System;

namespace AgOpenGPS.Core.Steering
{
    /// <summary>
    /// Look-ahead and limits for driving a U-turn with pure pursuit.
    /// The look-ahead that keeps a tractor calm on a straight line is too long for a turn of a few
    /// metres radius: the goal point sits far around the bend, so the tractor cuts the corner.
    /// </summary>
    public static class TurnLookAhead
    {
        public const double MinimumDistance = 2.0;

        // Share of the turn radius that may be used up while the wheels are still travelling.
        private const double UsableShareOfRadius = 0.8;

        /// <summary>Steer angle (degrees) needed to hold a circle of this radius.</summary>
        public static double SteerAngleForRadius(double wheelbase, double radius)
        {
            return radius <= 0 ? 0 : Math.Atan(wheelbase / radius) * 180.0 / Math.PI;
        }

        /// <summary>
        /// Look-ahead distance in metres. Long enough for the wheels to reach the angle of the turn in
        /// time, never longer than the radius.
        /// </summary>
        public static double Distance(double speedKmh, double radius, double wheelbase, SteerResponse response)
        {
            double speed = Math.Abs(speedKmh) / 3.6;
            double steerTime = response.Lag + SteerAngleForRadius(wheelbase, radius) / response.MaxRate;

            double distance = Math.Max(speed + 1.0, speed * steerTime);
            return Math.Max(MinimumDistance, Math.Min(radius, distance));
        }

        /// <summary>
        /// Highest speed (km/h) at which the steering can still follow the turn. A turn narrower than
        /// two radii first swings out, so the wheels have to go from full lock to full lock.
        /// </summary>
        public static double MaxSpeedKmh(double radius, double turnWidth, double wheelbase, SteerResponse response)
        {
            double travel = SteerAngleForRadius(wheelbase, radius);
            if (Math.Abs(turnWidth) < 2.0 * radius) travel *= 2.0;

            return 3.6 * UsableShareOfRadius * radius / (response.Lag + travel / response.MaxRate);
        }

        /// <summary>Smallest radius that leaves 10 % of the steer angle in hand for corrections.</summary>
        public static double MinRadius(double wheelbase, double maxSteerAngle)
        {
            double usable = Math.Max(1.0, maxSteerAngle * 0.9) * Math.PI / 180.0;
            return wheelbase / Math.Tan(usable);
        }
    }

    /// <summary>What the steering of this vehicle can do.</summary>
    public struct SteerResponse
    {
        public const double SlowestRate = 5.0;
        public const double FastestRate = 90.0;

        public SteerResponse(double maxRate, double lag)
        {
            MaxRate = Math.Max(SlowestRate, Math.Min(FastestRate, maxRate));
            Lag = Math.Max(0.1, Math.Min(1.5, lag));
        }

        /// <summary>Fastest wheel movement in degrees per second.</summary>
        public double MaxRate { get; }

        /// <summary>Delay in seconds between the wanted and the actual angle for small corrections.</summary>
        public double Lag { get; }

        /// <summary>Cautious values for a vehicle that has not been measured yet.</summary>
        public static SteerResponse Unmeasured => new SteerResponse(15.0, 0.5);
    }
}
