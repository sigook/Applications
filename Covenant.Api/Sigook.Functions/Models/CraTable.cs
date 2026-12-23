using Covenant.Common.Models.Accounting.Deductions;

namespace Sigook.Functions.Models;

public record CraTable(CraTableKind Kind, ImportCraTableFromBlobModel Import)
{
    public string Label => Kind switch
    {
        CraTableKind.Cpp => "CPP",
        CraTableKind.Ei => "EI",
        _ => "income tax"
    };
}
