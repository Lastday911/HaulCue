using HaulCue.Core;

namespace HaulCue.Telemetry;

internal sealed class DrivingSessionReducer
{
    private const ulong NanosecondsPerSecond = 1_000_000_000;
    private const double MaximumPlausibleSpeedMetresPerSecond = 100;
    private const double SampleToleranceMetres = 5;
    private const double MaximumContinuousSampleSeconds = 10;

    private double sessionDistanceMetres;
    private double? lastOdometerMetres;
    private ulong? lastTimestampNanoseconds;

    public TelemetrySnapshot Reduce(
        TelemetrySnapshot snapshot,
        ulong timestampNanoseconds,
        bool continuesSession)
    {
        if (!continuesSession)
        {
            sessionDistanceMetres = 0;
            Rebase(snapshot.TruckOdometerMetres, timestampNanoseconds);
            return snapshot with { SessionDistanceMetres = 0 };
        }

        if (snapshot.TruckOdometerMetres is not double odometerMetres)
        {
            return snapshot with { SessionDistanceMetres = sessionDistanceMetres };
        }

        if (lastOdometerMetres is not double previousOdometer
            || lastTimestampNanoseconds is not ulong previousTimestamp
            || timestampNanoseconds <= previousTimestamp)
        {
            Rebase(odometerMetres, timestampNanoseconds);
            return snapshot with { SessionDistanceMetres = sessionDistanceMetres };
        }

        var elapsedSeconds = (timestampNanoseconds - previousTimestamp)
            / (double)NanosecondsPerSecond;
        var deltaMetres = odometerMetres - previousOdometer;
        var maximumDelta = SampleToleranceMetres
            + OdometerQuantumMetres(previousOdometer)
            + (MaximumPlausibleSpeedMetresPerSecond * elapsedSeconds);
        if (elapsedSeconds <= MaximumContinuousSampleSeconds
            && deltaMetres >= 0
            && deltaMetres <= maximumDelta)
        {
            var candidate = sessionDistanceMetres + deltaMetres;
            if (double.IsFinite(candidate))
            {
                sessionDistanceMetres = candidate;
            }
        }

        Rebase(odometerMetres, timestampNanoseconds);
        return snapshot with { SessionDistanceMetres = sessionDistanceMetres };
    }

    // SCS publishes truck.odometer as a 32-bit float in kilometres. One sample can
    // therefore advance by a whole float step, which is 31.25 m from 262,144 km,
    // however little the truck moved since the previous sample.
    private static double OdometerQuantumMetres(double odometerMetres)
    {
        var kilometres = (float)(odometerMetres / 1_000d);
        var quantum = (MathF.BitIncrement(kilometres) - kilometres) * 1_000d;
        return double.IsFinite(quantum) ? quantum : 0;
    }

    private void Rebase(double? odometerMetres, ulong timestampNanoseconds)
    {
        lastOdometerMetres = odometerMetres;
        lastTimestampNanoseconds = odometerMetres is null ? null : timestampNanoseconds;
    }
}
