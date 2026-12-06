using HrmsH.Domain.Common;

namespace HrmsH.Domain.Organization;

public sealed class Hospital : BaseEntity
{
    public string Name { get; set; } = default!;
    public string? Code { get; set; }
    public string? Address { get; set; }

    // ---- Identity and branding: printed on invoices, prescriptions, lab reports and other documents.

    /// <summary>Registered legal name (e.g. "Klinika X Sh.p.k."), when it differs from the display name.</summary>
    public string? LegalName { get; set; }
    /// <summary>Fiscal number (NUI).</summary>
    public string? TaxNumber { get; set; }
    /// <summary>Business registration number (NRB).</summary>
    public string? BusinessNumber { get; set; }
    public string? City { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Website { get; set; }
    public string? BankName { get; set; }
    /// <summary>IBAN / account number shown in document footers.</summary>
    public string? BankAccount { get; set; }
    /// <summary>Accent colour for documents, as #RRGGBB.</summary>
    public string? BrandColor { get; set; }
    /// <summary>Extra footer line on documents (e.g. licence number or a thank-you note).</summary>
    public string? DocumentFooter { get; set; }
    /// <summary>Logo image (PNG, JPEG or WebP, up to 512 KB).</summary>
    public byte[]? Logo { get; set; }
    public string? LogoContentType { get; set; }

    /// <summary>Largest discount (percent of the invoice) reception, pharmacy and other staff give without approval.</summary>
    public decimal DiscountLimitStaffPercent { get; set; } = 10;
    /// <summary>Largest discount the finance role gives without approval. Managers and administrators have no limit.</summary>
    public decimal DiscountLimitFinancePercent { get; set; } = 25;

    /// <summary>Optional modules switched off for this hospital, comma separated; null = all on.</summary>
    public string? DisabledModules { get; set; }

    public HrmsH.Domain.Billing.FiscalMode FiscalMode { get; set; }
    /// <summary>When fiscal receipts started to be followed; earlier payments are not asked for.</summary>
    public DateTime? FiscalSince { get; set; }

    public ICollection<Facility> Facilities { get; set; } = new List<Facility>();
}
