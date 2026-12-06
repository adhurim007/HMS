using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Patients.Photo;
using HrmsH.Domain.Organization;
using HrmsH.Infrastructure.Documents;
using Xunit;

namespace HrmsH.Application.Tests;

public class PatientPhotoCardTests
{
    // Smallest valid PNG (1×1 pixel).
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    [Fact]
    public async Task A_photo_is_stored_once_per_patient_and_appears_on_the_card()
    {
        using var t = new TestDb();
        t.Db.Hospitals.Add(new Hospital { Id = 1, Name = "Klinika Dardania", Phone = "038 000 111" });
        await t.Db.SaveChangesAsync();
        var patient = await t.AddPatientAsync();

        Assert.Null(await new GetPatientPhotoQueryHandler(t.Db).Handle(new GetPatientPhotoQuery(patient.Id), default));
        var upload = new UploadPatientPhotoCommandHandler(t.Db);
        await upload.Handle(new UploadPatientPhotoCommand(patient.Id, Png, "image/png"), default);
        await upload.Handle(new UploadPatientPhotoCommand(patient.Id, Png, "image/png"), default);   // replaces, not a second row
        Assert.Single(t.Db.PatientPhotos);
        var photo = await new GetPatientPhotoQueryHandler(t.Db).Handle(new GetPatientPhotoQuery(patient.Id), default);
        Assert.Equal("image/png", photo!.ContentType);
        await Assert.ThrowsAsync<NotFoundException>(() => upload.Handle(new UploadPatientPhotoCommand(999, Png, "image/png"), default));

        var v = new UploadPatientPhotoCommandValidator();
        Assert.False(v.Validate(new UploadPatientPhotoCommand(patient.Id, "<svg onload=alert(1)>"u8.ToArray(), "image/png")).IsValid);
        Assert.False(v.Validate(new UploadPatientPhotoCommand(patient.Id, Png, "image/svg+xml")).IsValid);
        Assert.False(v.Validate(new UploadPatientPhotoCommand(patient.Id, new byte[UploadPatientPhotoCommandValidator.MaxBytes + 1], "image/png")).IsValid);
        Assert.True(v.Validate(new UploadPatientPhotoCommand(patient.Id, Png, "image/png")).IsValid);

        var card = await new GetPatientCardPdfQueryHandler(t.Db, new QuestPdfPatientCardRenderer(), t.Clock, t.User)
            .Handle(new GetPatientCardPdfQuery(patient.Id), default);
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(card.Content, 0, 4));
        Assert.Equal($"karta-{patient.MedicalRecordNumber}.pdf", card.FileName);

        await new DeletePatientPhotoCommandHandler(t.Db).Handle(new DeletePatientPhotoCommand(patient.Id), default);
        Assert.Empty(t.Db.PatientPhotos);
    }

    [Fact]
    public void The_qr_code_is_an_svg_of_the_record_number()
    {
        var svg = QuestPdfPatientCardRenderer.QrSvg("MRN-000123");
        Assert.StartsWith("<svg", svg.TrimStart().StartsWith("<?xml") ? svg[svg.IndexOf("<svg", StringComparison.Ordinal)..] : svg.TrimStart());
        Assert.Contains("rect", svg);
    }
}
