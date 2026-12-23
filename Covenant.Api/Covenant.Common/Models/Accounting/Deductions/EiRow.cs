namespace Covenant.Common.Models.Accounting.Deductions;

public readonly record struct EiRow(int Year, decimal Rate, decimal MaximumInsurableEarnings, decimal MaximumAnnualPremium);
