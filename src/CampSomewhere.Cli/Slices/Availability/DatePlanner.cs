namespace CampSomewhere.Cli.Slices.Availability;

public static class DatePlanner
{
    public static DateOnly PreviousSaturday(DateOnly date)
    {
        var daysBack = ((int)date.DayOfWeek + 1) % 7;
        return date.AddDays(-daysBack);
    }

    public static bool HasConsecutiveAvailability(IReadOnlySet<DateOnly> dates, DateOnly arrivalDate, int nights)
    {
        return Enumerable.Range(0, nights).All(offset => dates.Contains(arrivalDate.AddDays(offset)));
    }

    public static string RequestedStatus(
        IReadOnlySet<DateOnly> availableDates,
        IReadOnlyDictionary<DateOnly, string> statuses,
        DateOnly arrivalDate,
        int nights)
    {
        return string.Concat(Enumerable.Range(0, nights).Select(offset =>
        {
            var date = arrivalDate.AddDays(offset);
            return availableDates.Contains(date) ? "A" : statuses.GetValueOrDefault(date, "?");
        }));
    }
}
