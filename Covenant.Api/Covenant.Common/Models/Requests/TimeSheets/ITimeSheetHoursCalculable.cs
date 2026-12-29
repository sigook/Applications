namespace Covenant.Common.Models.Requests.TimeSheets;

/// <summary>
/// Interface for timesheet models that can be used for hours calculation
/// </summary>
public interface ITimeSheetHoursCalculable
{
    Guid WorkerId { get; }
    Guid RequestId { get; }
    DateTime Date { get; }
    bool IsHoliday { get; }
    DateTime? TimeInApproved { get; }
    DateTime? TimeOutApproved { get; }
    TimeSpan DurationBreak { get; }
    bool BreakIsPaid { get; }
    TimeSpan OvertimeStartsAfter { get; }
}
