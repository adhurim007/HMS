using HrmsH.Application.Diagnostics.Laboratory;
using HrmsH.Domain.Diagnostics;
using HrmsH.Domain.Staff;
using HrmsH.Infrastructure.Documents;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HrmsH.Application.Tests;

public sealed class Code128Tests
{
    [Fact]
    public void Every_symbol_is_eleven_modules_and_the_stop_code_thirteen()
    {
        var widths = Code128.Widths("S00000042");
        // start + 9 characters + checksum = 11 symbols of 6 elements, then the 7-element stop
        Assert.Equal(11 * 6 + 7, widths.Count);
        Assert.Equal(11 * 11 + 13, widths.Sum());
        for (var i = 0; i < 11; i++) Assert.Equal(11, widths.Skip(i * 6).Take(6).Sum());
    }

    [Fact]
    public void Checksum_follows_the_weighted_mod_103_rule()
    {
        // Start B (104) + 'P'(48)*1 + 'J'(42)*2 + 'J'(42)*3 + '1'(17)*4 + '2'(18)*5 + '3'(19)*6 + 'C'(35)*7 = 879 → 879 % 103 = 55
        var symbols = Code128.Symbols("PJJ123C");
        Assert.Equal(104, symbols[0]);
        Assert.Equal(55, symbols[^2]);
        Assert.Equal(106, symbols[^1]);
        Assert.Throws<ArgumentException>(() => Code128.Symbols("ë"));
        Assert.StartsWith("<svg", Code128.ToSvg("S1"));
    }
}

public sealed class LabBarcodeTests
{
    private static async Task<(LaboratoryOrderDto Order, StaffMember Tech)> SeedAsync(TestDb t)
    {
        var patient = await t.AddPatientAsync("Arta Krasniqi");
        var tech = new StaffMember { FullName = "Lab Tech", StaffType = StaffType.Other };
        var glucose = new DiagnosticTest { Code = "GLU", Name = "Glucose", Price = 3m };                       // no type → "Gjak"
        var potassium = new DiagnosticTest { Code = "K", Name = "Potassium", Price = 4m, SampleType = "gjak" };
        var urine = new DiagnosticTest { Code = "URI", Name = "Urinalysis", Price = 2m, SampleType = "Urinë" };
        t.Db.AddRange(tech, glucose, potassium, urine);
        await t.Db.SaveChangesAsync();
        var order = await new CreateLaboratoryOrderCommandHandler(t.Db, t.Facility, t.Clock).Handle(new CreateLaboratoryOrderCommand(
            patient.Id, null, null, "check", LabPriority.High,
            new[] { glucose.Id, potassium.Id, urine.Id }.Select(id => new LaboratoryOrderItemInput(id, null)).ToList()), default);
        return (order, tech);
    }

    [Fact]
    public async Task Collect_all_makes_one_tube_per_specimen_with_automatic_barcodes()
    {
        using var t = new TestDb();
        var (order, tech) = await SeedAsync(t);
        var collectAll = new CollectAllSamplesCommandHandler(t.Db, t.Clock);

        var tubes = await collectAll.Handle(new CollectAllSamplesCommand(order.Id, tech.Id), default);

        Assert.Equal(2, tubes.Count);                                         // blood (GLU + K) and urine
        Assert.All(tubes, s => Assert.Equal(SampleBarcodes.For(s.Id), s.SampleBarcode));
        Assert.Equal(LaboratoryOrderStatus.SampleCollected, (await t.Db.LaboratoryOrders.SingleAsync()).Status);
        await Assert.ThrowsAsync<InvalidOperationException>(() => collectAll.Handle(new CollectAllSamplesCommand(order.Id, tech.Id), default));
    }

    [Fact]
    public async Task Single_collect_without_barcode_gets_one_assigned()
    {
        using var t = new TestDb();
        var (order, tech) = await SeedAsync(t);
        var sample = await new CollectLaboratorySampleCommandHandler(t.Db, t.Clock)
            .Handle(new CollectLaboratorySampleCommand(order.Id, "Gjak", null, tech.Id, null), default);
        Assert.Equal(SampleBarcodes.For(sample.Id), sample.SampleBarcode);
    }

    [Fact]
    public async Task Scanning_receives_once_and_rejecting_sends_the_order_to_retest()
    {
        using var t = new TestDb();
        var (order, tech) = await SeedAsync(t);
        var tubes = await new CollectAllSamplesCommandHandler(t.Db, t.Clock).Handle(new CollectAllSamplesCommand(order.Id, tech.Id), default);
        var blood = tubes.Single(s => s.SampleType == "Gjak");
        var urine = tubes.Single(s => s.SampleType == "Urinë");

        var scanned = await new ScanSampleQueryHandler(t.Db).Handle(new ScanSampleQuery(" " + blood.SampleBarcode.ToLowerInvariant() + " "), default);
        Assert.Equal("Arta Krasniqi", scanned.PatientName);
        Assert.Equal(new[] { "Glucose", "Potassium" }, scanned.Tests);
        Assert.False(scanned.AlreadyReceived);

        var receive = new ReceiveSampleCommandHandler(t.Db, t.User, t.Clock);
        var first = await receive.Handle(new ReceiveSampleCommand(blood.SampleBarcode), default);
        Assert.False(first.AlreadyReceived);
        Assert.NotNull(first.Sample.ReceivedAt);
        Assert.Equal(t.User.UserName, first.Sample.ReceivedByName);
        Assert.True((await receive.Handle(new ReceiveSampleCommand(blood.SampleBarcode), default)).AlreadyReceived);

        Assert.False(new RejectSampleCommandValidator().Validate(new RejectSampleCommand(urine.SampleBarcode, " ")).IsValid);
        var rejected = await new RejectSampleCommandHandler(t.Db, t.Clock).Handle(new RejectSampleCommand(urine.SampleBarcode, "Hemolized"), default);
        Assert.Equal("Hemolized", rejected.Sample.RejectionReason);
        Assert.Equal(LaboratoryOrderStatus.ReTest, (await t.Db.LaboratoryOrders.SingleAsync()).Status);
        await Assert.ThrowsAsync<InvalidOperationException>(() => receive.Handle(new ReceiveSampleCommand(urine.SampleBarcode), default));

        // a new urine tube can be collected after the rejection
        var again = await new CollectAllSamplesCommandHandler(t.Db, t.Clock).Handle(new CollectAllSamplesCommand(order.Id, tech.Id), default);
        Assert.Equal("Urinë", Assert.Single(again).SampleType);
    }

    [Fact]
    public async Task Unknown_or_other_hospital_barcodes_are_not_found()
    {
        using var t = new TestDb();
        var (order, tech) = await SeedAsync(t);
        var tubes = await new CollectAllSamplesCommandHandler(t.Db, t.Clock).Handle(new CollectAllSamplesCommand(order.Id, tech.Id), default);
        await Assert.ThrowsAsync<HrmsH.Application.Common.Exceptions.NotFoundException>(() =>
            new ScanSampleQueryHandler(t.Db).Handle(new ScanSampleQuery("S99999999"), default));

        using var other = t.ContextFor(new FakeCurrentUser { HospitalId = 2 });
        await Assert.ThrowsAsync<HrmsH.Application.Common.Exceptions.NotFoundException>(() =>
            new ScanSampleQueryHandler(other).Handle(new ScanSampleQuery(tubes[0].SampleBarcode), default));
    }

    [Fact]
    public async Task Labels_pdf_renders_for_the_order_tubes()
    {
        using var t = new TestDb();
        var (order, tech) = await SeedAsync(t);
        await new CollectAllSamplesCommandHandler(t.Db, t.Clock).Handle(new CollectAllSamplesCommand(order.Id, tech.Id), default);
        var pdf = await new GetSampleLabelsPdfQueryHandler(t.Db, new QuestPdfSampleLabelRenderer(), t.Clock)
            .Handle(new GetSampleLabelsPdfQuery(order.Id, null), default);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf.Content, 0, 4));
    }
}
