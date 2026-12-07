using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Billing.Documents;

// ---------- Print models (renderer-agnostic) ----------

/// <summary>Who issues the document. Brand fields come from Hospital settings (see <see cref="DocumentBranding"/>).</summary>
public sealed record DocumentHeader(string HospitalName, string? HospitalAddress, string? FacilityName)
{
    public string? LegalName { get; init; }
    public string? Phone { get; init; }
    public string? Email { get; init; }
    public string? Website { get; init; }
    /// <summary>NUI / business registration number.</summary>
    public string? BusinessNumber { get; init; }
    /// <summary>NF / fiscal number.</summary>
    public string? TaxNumber { get; init; }
    public string? BankName { get; init; }
    public string? BankAccount { get; init; }
    /// <summary>Hex colour such as #0f766e; documents fall back to the default blue.</summary>
    public string? BrandColor { get; init; }
    /// <summary>Free text printed at the bottom of every document.</summary>
    public string? Footer { get; init; }
    public byte[]? Logo { get; init; }
}

public sealed record DocumentPatient(string FullName, string MedicalRecordNumber, string? Phone, DateTime? DateOfBirth);

public sealed record InvoicePrintLine(string Description, decimal Quantity, decimal UnitPrice, decimal LineTotal);

public sealed record InvoicePrintPayment(DateTime Date, string? Method, string? Reference, decimal Amount);

public sealed record InvoicePrintModel(
    DocumentHeader Header,
    DocumentPatient Patient,
    string InvoiceNumber,
    DateTime InvoiceDate,
    string Status,
    IReadOnlyList<InvoicePrintLine> Lines,
    IReadOnlyList<InvoicePrintPayment> Payments,
    decimal Total,
    decimal Paid,
    DateTime PrintedAt,
    string? PrintedBy,
    InvoiceInsuranceSplit? Insurance = null,
    decimal Credited = 0,
    decimal Discounted = 0)
{
    public decimal Balance => Total - Paid;
}

/// <summary>Patient / insurer split printed on insured invoices.</summary>
public sealed record InvoiceInsuranceSplit(
    string Insurer,
    string PolicyNumber,
    string? ClaimNumber,
    string? ClaimStatus,
    decimal InsurerAmount,
    decimal InsurerPaid,
    decimal PatientAmount,
    decimal PatientPaid)
{
    public decimal PatientBalance => PatientAmount - PatientPaid;
}

public sealed record PaymentReceiptModel(
    DocumentHeader Header,
    DocumentPatient Patient,
    int ReceiptNumber,
    string InvoiceNumber,
    DateTime PaymentDate,
    string? Method,
    string? Reference,
    decimal Amount,
    decimal InvoiceTotal,
    decimal InvoicePaidToDate,
    DateTime PrintedAt,
    string? PrintedBy)
{
    public decimal BalanceAfter => InvoiceTotal - InvoicePaidToDate;
}

/// <summary>Renders billing documents to PDF. Implemented in Infrastructure (QuestPDF).</summary>
public interface IBillingDocumentRenderer
{
    byte[] RenderInvoice(InvoicePrintModel model);
    byte[] RenderPaymentReceipt(PaymentReceiptModel model);
}

public sealed record PdfDocumentResult(string FileName, byte[] Content);

// ---------- Queries ----------

public sealed record GetInvoicePdfQuery(int InvoiceId) : IRequest<PdfDocumentResult>;

public sealed record GetPaymentReceiptPdfQuery(int PaymentId) : IRequest<PdfDocumentResult>;

public sealed class BillingDocumentHandlers :
    IRequestHandler<GetInvoicePdfQuery, PdfDocumentResult>,
    IRequestHandler<GetPaymentReceiptPdfQuery, PdfDocumentResult>
{
    private readonly IHrmsDbContext _db;
    private readonly IBillingDocumentRenderer _renderer;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;

    public BillingDocumentHandlers(IHrmsDbContext db, IBillingDocumentRenderer renderer, ICurrentUserService user, IDateTime clock)
    {
        _db = db;
        _renderer = renderer;
        _user = user;
        _clock = clock;
    }

    public async Task<PdfDocumentResult> Handle(GetInvoicePdfQuery request, CancellationToken ct)
    {
        // Invoices are hospital-scoped by the global query filter, so other hospitals' invoices are "not found".
        var invoice = await _db.Invoices
            .AsNoTracking()
            .Include(i => i.Items)
            .Include(i => i.Payments)
            .FirstOrDefaultAsync(i => i.Id == request.InvoiceId, ct)
            ?? throw new NotFoundException("Invoice not found.");

        var patient = await LoadPatientAsync(invoice.PatientId, ct);
        var header = await LoadHeaderAsync(patient.HospitalId, invoice.FacilityId, ct);

        var model = new InvoicePrintModel(
            header,
            patient.Model,
            invoice.InvoiceNumber,
            ToLocal(invoice.InvoiceDate),
            invoice.Status.ToString(),
            invoice.Items
                .OrderBy(i => i.Id)
                .Select(i => new InvoicePrintLine(i.Description, i.Quantity, i.UnitPrice, i.LineTotal))
                .ToList(),
            invoice.Payments
                .Where(p => !p.IsDeleted)
                .OrderBy(p => p.PaymentDate)
                .Select(p => new InvoicePrintPayment(ToLocal(p.PaymentDate), p.Method, p.Reference, p.Amount))
                .ToList(),
            invoice.TotalAmount,
            invoice.PaidAmount,
            ToLocal(_clock.UtcNow),
            _user.UserName,
            await LoadInsuranceSplitAsync(invoice, ct),
            invoice.CreditedAmount,
            invoice.DiscountAmount);

        return new PdfDocumentResult($"{invoice.InvoiceNumber}.pdf", _renderer.RenderInvoice(model));
    }

    public async Task<PdfDocumentResult> Handle(GetPaymentReceiptPdfQuery request, CancellationToken ct)
    {
        var payment = await _db.Payments
            .AsNoTracking()
            .Include(p => p.Invoice)
            .FirstOrDefaultAsync(p => p.Id == request.PaymentId, ct)
            ?? throw new NotFoundException("Payment not found.");

        // Payments have no own tenant filter: re-check the invoice through the (filtered) Invoices set.
        var invoiceVisible = await _db.Invoices.AnyAsync(i => i.Id == payment.InvoiceId, ct);
        if (!invoiceVisible)
            throw new NotFoundException("Payment not found.");
        await HrmsH.Application.Billing.Payments.PaymentRules.EnsureMayHandleAsync(_db, _user, payment.InvoiceId, ct);

        var paidToDate = await _db.Payments
            .Where(p => p.InvoiceId == payment.InvoiceId &&
                        (p.PaymentDate < payment.PaymentDate || (p.PaymentDate == payment.PaymentDate && p.Id <= payment.Id)))
            .SumAsync(p => p.Amount, ct);

        var patient = await LoadPatientAsync(payment.Invoice.PatientId, ct);
        var header = await LoadHeaderAsync(patient.HospitalId, payment.FacilityId ?? payment.Invoice.FacilityId, ct);

        var model = new PaymentReceiptModel(
            header,
            patient.Model,
            payment.Id,
            payment.Invoice.InvoiceNumber,
            ToLocal(payment.PaymentDate),
            payment.Method,
            payment.Reference,
            payment.Amount,
            payment.Invoice.TotalAmount,
            paidToDate,
            ToLocal(_clock.UtcNow),
            _user.UserName);

        return new PdfDocumentResult($"Receipt-{payment.Id:D6}.pdf", _renderer.RenderPaymentReceipt(model));
    }

    private async Task<InvoiceInsuranceSplit?> LoadInsuranceSplitAsync(Domain.Billing.Invoice invoice, CancellationToken ct)
    {
        if (invoice.PatientInsuranceId is not int policyId)
            return null;
        var policy = await _db.PatientInsurances.AsNoTracking().Where(p => p.Id == policyId)
            .Select(p => new { p.PolicyNumber, Insurer = p.InsurancePlan.Insurer.Name, Plan = p.InsurancePlan.Name })
            .FirstOrDefaultAsync(ct);
        if (policy is null)
            return null;
        var claim = await _db.InsuranceClaims.AsNoTracking()
            .Where(c => c.InvoiceId == invoice.Id && c.Status != Domain.Insurance.ClaimStatus.Cancelled)
            .Select(c => new { c.ClaimNumber, c.Status })
            .FirstOrDefaultAsync(ct);
        var insurerPaid = invoice.Payments.Where(p => !p.IsDeleted && p.InsuranceClaimId != null).Sum(p => p.Amount);
        var patientPaid = invoice.Payments.Where(p => !p.IsDeleted && p.InsuranceClaimId == null).Sum(p => p.Amount);
        return new InvoiceInsuranceSplit($"{policy.Insurer} · {policy.Plan}", policy.PolicyNumber, claim?.ClaimNumber, claim?.Status.ToString(),
            invoice.InsurerAmount, insurerPaid, invoice.PatientAmount, patientPaid);
    }

    private DateTime ToLocal(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), _clock.LocalTimeZone);

    private async Task<(DocumentPatient Model, int? HospitalId)> LoadPatientAsync(int patientId, CancellationToken ct)
    {
        var p = await _db.Patients
            .AsNoTracking()
            .Where(x => x.Id == patientId)
            .Select(x => new { x.FullName, x.MedicalRecordNumber, x.Phone, x.DateOfBirth, x.HospitalId })
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException("Patient not found.");

        return (new DocumentPatient(p.FullName, p.MedicalRecordNumber, p.Phone, p.DateOfBirth), p.HospitalId);
    }

    private async Task<DocumentHeader> LoadHeaderAsync(int? hospitalId, int? facilityId, CancellationToken ct)
    {
        string? facilityName = null;
        if (facilityId is int fid)
        {
            var facility = await _db.Facilities.AsNoTracking()
                .Where(f => f.Id == fid)
                .Select(f => new { f.Name, f.HospitalId })
                .FirstOrDefaultAsync(ct);
            facilityName = facility?.Name;
            hospitalId ??= facility?.HospitalId;
        }

        return await DocumentBranding.LoadAsync(_db, hospitalId, facilityName, ct);
    }
}
