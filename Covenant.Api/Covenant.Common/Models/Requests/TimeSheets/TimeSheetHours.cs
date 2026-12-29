namespace Covenant.Common.Models.Requests.TimeSheets;

public record TimeSheetHours<T>(T TimeSheet, TimeSheetHoursBreakdown Breakdown, TimeSpan AccumulatedHours)
    where T : ITimeSheetHoursCalculable;
