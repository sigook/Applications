namespace Covenant.Common.Entities.Accounting.Deductions;

public class EiRate
{
    private EiRate() { }

    public EiRate(int year, decimal rate, decimal maximumInsurableEarnings, decimal maximumAnnualPremium)
    {
        Year = year;
        Update(rate, maximumInsurableEarnings, maximumAnnualPremium);
    }

    public int Year { get; private set; }
    public decimal Rate { get; private set; }
    public decimal MaximumInsurableEarnings { get; private set; }
    public decimal MaximumAnnualPremium { get; private set; }

    public void Update(decimal rate, decimal maximumInsurableEarnings, decimal maximumAnnualPremium)
    {
        Rate = rate;
        MaximumInsurableEarnings = maximumInsurableEarnings;
        MaximumAnnualPremium = maximumAnnualPremium;
    }
}
