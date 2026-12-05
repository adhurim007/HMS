using System.Text;
using HrmsH.Application.Billing.Documents;
using HrmsH.Domain.Organization;
using HrmsH.Infrastructure.Documents;
using Xunit;

namespace HrmsH.Application.Tests;

public sealed class DocumentBrandingTests
{
    // 1×1 transparent PNG.
    private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==");

    [Fact]
    public async Task Documents_carry_the_hospital_brand_and_a_single_hospital_is_used_when_the_user_has_none()
    {
        using var t = new TestDb();
        t.Db.Hospitals.Add(new Hospital
        {
            Name = "Spitali Demo", Address = "Rr. Nënë Tereza 12", City = "Prishtinë", LegalName = "Demo SH.P.K.", BusinessNumber = "811", TaxNumber = "601",
            BankName = "Banka", BankAccount = "1501", BrandColor = "#0f766e", DocumentFooter = "Faleminderit", Logo = Png, LogoContentType = "image/png"
        });
        await t.Db.SaveChangesAsync();

        var h = await DocumentBranding.LoadAsync(t.Db, null, "Qendra", default);   // no hospital on the user → the only one
        Assert.Equal("Spitali Demo", h.HospitalName);
        Assert.Equal("Rr. Nënë Tereza 12, Prishtinë", h.HospitalAddress);
        Assert.Equal("#0f766e", h.BrandColor);
        Assert.Equal("811", h.BusinessNumber);
        Assert.NotNull(h.Logo);

        t.Db.Hospitals.Add(new Hospital { Name = "Second" });
        await t.Db.SaveChangesAsync();
        Assert.Equal("Hospital", (await DocumentBranding.LoadAsync(t.Db, null, null, default)).HospitalName);   // ambiguous: neutral header
    }

    [Fact]
    public void The_brand_colour_applies_while_rendering_and_is_restored_afterwards()
    {
        var header = new DocumentHeader("H", null, null) { BrandColor = "#0f766e" };
        Assert.Equal(HmsDocument.DefaultAccent, HmsDocument.Accent);
        using (HmsDocument.UseBrand(header)) Assert.Equal("#0f766e", HmsDocument.Accent);
        Assert.Equal(HmsDocument.DefaultAccent, HmsDocument.Accent);
        using (HmsDocument.UseBrand(header with { BrandColor = "red; drop" })) Assert.Equal(HmsDocument.DefaultAccent, HmsDocument.Accent);   // invalid colour ignored
    }

    [Fact]
    public void A_branded_invoice_with_logo_renders()
    {
        var header = new DocumentHeader("Spitali Demo", "Rr. 1, Prishtinë", "Qendra")
        {
            Logo = Png, BrandColor = "#0f766e", LegalName = "Demo SH.P.K.", BusinessNumber = "811", BankAccount = "1501", Footer = "Faleminderit"
        };
        var pdf = new QuestPdfBillingDocumentRenderer().RenderInvoice(new InvoicePrintModel(
            header, new DocumentPatient("Arta", "MRN-1", null, null), "INV-1", DateTime.Now, "Paid",
            [new InvoicePrintLine("Konsultë", 1, 25, 25)], [], 25, 25, DateTime.Now, "test"));
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(pdf, 0, 4));
    }
}
