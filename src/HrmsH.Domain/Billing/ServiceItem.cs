using HrmsH.Domain.Common;

namespace HrmsH.Domain.Billing;

public class ServiceItem : BaseEntity
{
    public string Code { get; set; } = default!;
    public string Name { get; set; } = default!;
    public decimal Price { get; set; }
    /// <summary>Usual length of an appointment for this service; null = the doctor's own visit length.</summary>
    public int? DurationMinutes { get; set; }
    public bool IsActive { get; set; } = true;
}

