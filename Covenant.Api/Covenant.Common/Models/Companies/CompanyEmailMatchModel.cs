namespace Covenant.Common.Models.Companies;

public class CompanyEmailMatchModel
{
    public Guid CompanyProfileId { get; set; }
    public string CompanyName { get; set; }
    public Guid? CompanyUserId { get; set; }
}
