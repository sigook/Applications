using System.Globalization;

namespace Covenant.Common.Utils.Extensions;

public static class DateExtensions
{
    extension(DateTime date)
    {
        public int GetWeekOfYearStartSunday() =>
            CultureInfo.CurrentCulture.Calendar.GetWeekOfYear(date, CalendarWeekRule.FirstDay, DayOfWeek.Sunday);

        public int GetNumberOfWeeksIn(DateTime end)
        {
            if (date > end) return 0;
            if (date.Date == end.Date) return 1;
            int weekStart = date.GetWeekOfYearStartSunday();
            int weekEnd = end.GetWeekOfYearStartSunday();
            if (date.Year == end.Year)
            {
                if (weekStart == weekEnd) return 1;
                if (weekStart < weekEnd)
                {
                    var weeks = 0;
                    for (int i = weekStart; i <= weekEnd; i++) weeks++;
                    return weeks;
                }
            }
            int lastWeekOfTheYear = new DateTime(date.Year, 12, 31).GetWeekOfYearStartSunday();
            return lastWeekOfTheYear - weekStart + weekEnd;
        }

        public DateTime GetWeekEndingCurrentWeek() => date.DayOfWeek switch
        {
            DayOfWeek.Sunday => date.AddDays(6),
            DayOfWeek.Monday => date.AddDays(5),
            DayOfWeek.Tuesday => date.AddDays(4),
            DayOfWeek.Wednesday => date.AddDays(3),
            DayOfWeek.Thursday => date.AddDays(2),
            DayOfWeek.Friday => date.AddDays(1),
            DayOfWeek.Saturday => date.AddDays(0),
            _ => throw new ArgumentOutOfRangeException(),
        };

        public DateTime GetPaymentDateForExternalWorkers() => PayBeforeNewYearsDay(date.DayOfWeek switch
        {
            DayOfWeek.Sunday => date.AddDays(12),
            DayOfWeek.Monday => date.AddDays(11),
            DayOfWeek.Tuesday => date.AddDays(10),
            DayOfWeek.Wednesday => date.AddDays(9),
            DayOfWeek.Thursday => date.AddDays(8),
            DayOfWeek.Friday => date.AddDays(7),
            DayOfWeek.Saturday => date.AddDays(6),
            _ => throw new ArgumentOutOfRangeException(),
        });

        public DateTime GetPaymentDateForInternalWorkers() => PayBeforeNewYearsDay(date.DayOfWeek switch
        {
            DayOfWeek.Sunday => date.AddDays(5),
            DayOfWeek.Monday => date.AddDays(4),
            DayOfWeek.Tuesday => date.AddDays(3),
            DayOfWeek.Wednesday => date.AddDays(2),
            DayOfWeek.Thursday => date.AddDays(1),
            DayOfWeek.Friday => date.AddDays(0),
            DayOfWeek.Saturday => date.AddDays(-1),
            _ => throw new ArgumentOutOfRangeException(),
        });

        public IEnumerable<DateTime> GetRangeOfDaysWorkerMustWorkToReceiveHolidayPay() =>
            [date, date.AddDays(1), date.Subtract(TimeSpan.FromDays(1))];

        public DateTime GetStart()
        {
            const int days = 7;
            const int weeks = 4;
            const int day = 1;
            const int fourWeeks = days * weeks;
            return date.Subtract(TimeSpan.FromDays(fourWeeks - day));
        }

        public DateTime GetEnd() => date.DayOfWeek switch
        {
            DayOfWeek.Monday => date.Subtract(TimeSpan.FromDays(2)),
            DayOfWeek.Tuesday => date.Subtract(TimeSpan.FromDays(3)),
            DayOfWeek.Wednesday => date.Subtract(TimeSpan.FromDays(4)),
            DayOfWeek.Thursday => date.Subtract(TimeSpan.FromDays(5)),
            DayOfWeek.Friday => date.Subtract(TimeSpan.FromDays(6)),
            DayOfWeek.Saturday => date.Subtract(TimeSpan.FromDays(7)),
            DayOfWeek.Sunday => date.Subtract(TimeSpan.FromDays(1)),
            _ => throw new ArgumentOutOfRangeException(),
        };

        public DateTime StartOfWeekSunday() => date.Date.AddDays(-(int)date.DayOfWeek);

        public DateTime StartOfMonth() => new(date.Year, date.Month, 1);

        public DateTime StartOfQuarter() => new(date.Year, (date.Quarter() - 1) * 3 + 1, 1);

        public int Quarter() => (date.Month - 1) / 3 + 1;
    }

    private static DateTime PayBeforeNewYearsDay(DateTime paymentDate) =>
        paymentDate is { Month: 1, Day: 1 } ? paymentDate.AddDays(-1) : paymentDate;
}
