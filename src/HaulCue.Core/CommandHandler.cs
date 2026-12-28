namespace HaulCue.Core;

public static class CommandHandler
{
    public static Announcement Execute(
        HotkeyCommand command,
        TelemetrySnapshot current,
        OutputLanguage language,
        UnitSystem units = UnitSystem.Metric,
        IServiceMapSource? services = null,
        Func<string, bool>? copyText = null)
    {
        ArgumentNullException.ThrowIfNull(current);

        if (!Enum.IsDefined(command))
        {
            throw new ArgumentOutOfRangeException(nameof(command), command, "Unsupported command.");
        }

        if (current.Status is not (TelemetryStatus.Live or TelemetryStatus.Paused))
        {
            return new Announcement(
                MessagePriority.Manual,
                DrivingValueFormatter.FormatTelemetryUnavailable(language));
        }

        var announcement = command switch
        {
            HotkeyCommand.Speed =>
                new Announcement(MessagePriority.Manual,
                    new DrivingNavigationFormatter(language, units).FormatDriving(current.SpeedMetresPerSecond, current.Driving)),
            HotkeyCommand.Navigation =>
                new Announcement(MessagePriority.Manual,
                    new DrivingNavigationFormatter(language, units).FormatNavigation(current.Navigation)),
            HotkeyCommand.Fuel =>
                new Announcement(MessagePriority.Manual,
                    new FuelDistanceFormatter(language, units).FormatFuel(current.Fuel)),
            HotkeyCommand.Distance =>
                new Announcement(MessagePriority.Manual,
                    new FuelDistanceFormatter(language, units).FormatDistance(current.TruckOdometerMetres, current.SessionDistanceMetres)),
            HotkeyCommand.Job =>
                new Announcement(MessagePriority.Manual,
                    new JobFormatter(language, units).Format(current.Job, current.GameTimeMinutes)),
            HotkeyCommand.Damage =>
                new Announcement(MessagePriority.Manual,
                    new WearTrailerFormatter(language, units).FormatTruck(current.Wear)),
            HotkeyCommand.Trailers =>
                new Announcement(MessagePriority.Manual,
                    new WearTrailerFormatter(language, units).FormatTrailers(current.Trailers, current.Job)),
            HotkeyCommand.Vehicle =>
                new Announcement(MessagePriority.Manual, new VehicleStateFormatter(language).Format(current.Vehicle)),
            HotkeyCommand.ShortStatus =>
                new Announcement(MessagePriority.Manual, new StatusFormatter(language, units).FormatShort(current)),
            HotkeyCommand.FullStatus =>
                new Announcement(MessagePriority.Manual, new StatusFormatter(language, units).FormatFull(current)),
            HotkeyCommand.ServicesAhead =>
                new Announcement(MessagePriority.Manual, new ServiceAheadFormatter(language, units).Query(services, current)),
            HotkeyCommand.NearestRoad =>
                new Announcement(MessagePriority.Manual, new NearestRoadFormatter(language, units).Query(services, current, copyText)),
            _ => throw new ArgumentOutOfRangeException(nameof(command), command, "Unsupported command."),
        };

        return current.Status == TelemetryStatus.Paused
            ? announcement with
            {
                Text = DrivingValueFormatter.PrefixPaused(announcement.Text, language),
            }
            : announcement;
    }
}
