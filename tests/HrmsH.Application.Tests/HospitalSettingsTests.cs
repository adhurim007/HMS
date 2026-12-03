using FluentValidation;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Organization.Hospitals;
using HrmsH.Domain.Organization;
using MediatR;
using Xunit;

namespace HrmsH.Application.Tests;

public sealed class HospitalSettingsTests
{
    private sealed class SettingsMediator : IMediator
    {
        private readonly TestDb _t;
        public SettingsMediator(TestDb t) => _t = t;

        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default) => request switch
        {
            GetHospitalSettingsQuery q => (Task<TResponse>)(object)new GetHospitalSettingsQueryHandler(_t.Db, _t.User).Handle(q, cancellationToken),
            _ => throw new NotSupportedException(request.GetType().Name)
        };

        public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default) where TRequest : IRequest => throw new NotSupportedException();
        public Task<object?> Send(object request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamRequest<TResponse> request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task Publish(object notification, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default) where TNotification : INotification => Task.CompletedTask;
    }

    private static async Task<TestDb> TwoHospitalsAsync()
    {
        var t = new TestDb();
        t.Db.Hospitals.Add(new Hospital { Id = 1, Name = "Klinika A", Code = "A" });
        t.Db.Hospitals.Add(new Hospital { Id = 2, Name = "Klinika B", Code = "B" });
        await t.Db.SaveChangesAsync();
        return t;
    }

    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52];

    [Fact]
    public async Task An_administrator_edits_only_their_own_hospital()
    {
        using var t = await TwoHospitalsAsync();
        t.User.HospitalId = 1;
        var handler = new UpdateHospitalSettingsCommandHandler(t.Db, t.User, new SettingsMediator(t));

        var saved = await handler.Handle(new UpdateHospitalSettingsCommand
        {
            Name = " Klinika A ", TaxNumber = "811234567", BankAccount = "xk05 1212 0123", BrandColor = "#0e7c7b", Email = " "
        }, default);

        Assert.Equal(1, saved.HospitalId);
        Assert.Equal("Klinika A", saved.Name);
        Assert.Equal("XK05 1212 0123", saved.BankAccount);
        Assert.Equal("#0E7C7B", saved.BrandColor);
        Assert.Null(saved.Email);

        await Assert.ThrowsAsync<ForbiddenAccessException>(() =>
            handler.Handle(new UpdateHospitalSettingsCommand { HospitalId = 2, Name = "Taken over" }, default));
        Assert.Equal("Klinika B", t.Db.Hospitals.Single(h => h.Id == 2).Name);
    }

    [Fact]
    public async Task A_super_admin_must_say_which_hospital()
    {
        using var t = await TwoHospitalsAsync();
        t.User.IsSuperAdmin = true;
        t.User.HospitalId = null;
        var query = new GetHospitalSettingsQueryHandler(t.Db, t.User);

        await Assert.ThrowsAsync<ValidationException>(() => query.Handle(new GetHospitalSettingsQuery(null), default));
        Assert.Equal("Klinika B", (await query.Handle(new GetHospitalSettingsQuery(2), default)).Name);
    }

    [Fact]
    public async Task Logo_upload_accepts_real_images_and_can_be_removed()
    {
        using var t = await TwoHospitalsAsync();
        var mediator = new SettingsMediator(t);

        var validator = new UploadHospitalLogoCommandValidator();
        Assert.True((await validator.ValidateAsync(new UploadHospitalLogoCommand(null, Png, "image/png"))).IsValid);
        // Renamed text file, SVG and oversized files are refused.
        Assert.False((await validator.ValidateAsync(new UploadHospitalLogoCommand(null, "hello, not an image"u8.ToArray(), "image/png"))).IsValid);
        Assert.False((await validator.ValidateAsync(new UploadHospitalLogoCommand(null, Png, "image/svg+xml"))).IsValid);
        Assert.False((await validator.ValidateAsync(new UploadHospitalLogoCommand(null, new byte[UploadHospitalLogoCommandValidator.MaxBytes + 1], "image/png"))).IsValid);

        var withLogo = await new UploadHospitalLogoCommandHandler(t.Db, t.User, mediator).Handle(new UploadHospitalLogoCommand(null, Png, "image/png"), default);
        Assert.True(withLogo.HasLogo);
        var logo = await new GetHospitalLogoQueryHandler(t.Db, t.User).Handle(new GetHospitalLogoQuery(null), default);
        Assert.Equal("image/png", logo!.ContentType);

        var without = await new DeleteHospitalLogoCommandHandler(t.Db, t.User, mediator).Handle(new DeleteHospitalLogoCommand(null), default);
        Assert.False(without.HasLogo);
    }

    [Fact]
    public void Invalid_settings_are_refused()
    {
        var v = new UpdateHospitalSettingsCommandValidator();
        Assert.True(v.Validate(new UpdateHospitalSettingsCommand { Name = "Klinika", Email = "info@klinika.com", BrandColor = "#112233", Phone = "+383 44 123 456" }).IsValid);
        Assert.False(v.Validate(new UpdateHospitalSettingsCommand { Name = "" }).IsValid);
        Assert.False(v.Validate(new UpdateHospitalSettingsCommand { Name = "K", Email = "not-an-email" }).IsValid);
        Assert.False(v.Validate(new UpdateHospitalSettingsCommand { Name = "K", BrandColor = "teal" }).IsValid);
        Assert.False(v.Validate(new UpdateHospitalSettingsCommand { Name = "K", Phone = "<script>" }).IsValid);
    }
}
