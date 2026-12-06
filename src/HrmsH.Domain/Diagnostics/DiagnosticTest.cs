using HrmsH.Domain.Common;

namespace HrmsH.Domain.Diagnostics;

public class DiagnosticTest : BaseEntity
{
    public string Code { get; set; } = default!;
    public string Name { get; set; } = default!;
    public DiagnosticType Type { get; set; } = DiagnosticType.Lab;
    public decimal Price { get; set; }
    public bool IsActive { get; set; } = true;
    /// <summary>Specimen / tube the test needs, e.g. "Gjak (EDTA)", "Serum", "Urinë"; tests with the same one share a tube.</summary>
    public string? SampleType { get; set; }
}
