using Covenant.Common.Entities.Accounting.Deductions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Covenant.Infrastructure.Configurations.Accounting.Deductions;

public class EiRateConfiguration : IEntityTypeConfiguration<EiRate>
{
    public void Configure(EntityTypeBuilder<EiRate> builder)
    {
        builder.ToTable("EiRates");
        builder.HasKey(x => x.Year);
        builder.Property(x => x.Year).ValueGeneratedNever();
        builder.HasData(
            new EiRate(2025, 0.0164m, 65700m, 1077.48m),
            new EiRate(2026, 0.0163m, 68900m, 1123.07m));
    }
}
