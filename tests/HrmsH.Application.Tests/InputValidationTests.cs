using HrmsH.Application.Billing.DoctorRevenueRules.Commands;
using HrmsH.Application.Clinical.Prescriptions;
using HrmsH.Application.Common.Validation;
using HrmsH.Application.Localization;
using HrmsH.Application.Menus.Commands;
using HrmsH.Application.Patients.Duplicates;
using HrmsH.Application.Staff.Doctors.Commands;
using Xunit;

namespace HrmsH.Application.Tests;

public class InputValidationTests
{
    [Fact]
    public void Merging_a_patient_into_itself_is_refused()
    {
        var v = new MergePatientsCommandValidator();
        Assert.True(v.Validate(new MergePatientsCommand(1, 2)).IsValid);
        Assert.False(v.Validate(new MergePatientsCommand(3, 3)).IsValid);
        Assert.False(v.Validate(new MergePatientsCommand(0, 2)).IsValid);
    }

    [Fact]
    public void Weekly_schedule_needs_valid_ordered_times_on_working_days()
    {
        var v = new UpsertDoctorWeeklyScheduleCommandValidator();
        UpsertDoctorWeeklyScheduleCommand Cmd(params DoctorWeeklyScheduleDayInput[] d) => new(5, d);
        static DoctorWeeklyScheduleDayInput D(int day, bool working, string? from, string? to) => new(day, working, from, to);

        Assert.True(v.Validate(Cmd(D(1, true, "08:00", "16:00"), D(2, true, "9:00", "17:30"), D(0, false, null, null))).IsValid);
        Assert.False(v.Validate(Cmd(D(1, true, "16:00", "08:00"))).IsValid);        // ends before it starts
        Assert.False(v.Validate(Cmd(D(1, true, "8 am", "16:00"))).IsValid);         // not HH:mm
        Assert.False(v.Validate(Cmd(D(1, true, null, "16:00"))).IsValid);           // missing start
        Assert.False(v.Validate(Cmd(D(7, false, null, null))).IsValid);             // no such day
        Assert.False(v.Validate(Cmd(D(1, false, null, null), D(1, true, "08:00", "12:00"))).IsValid); // duplicate day
        Assert.True(v.Validate(Cmd(D(1, true, "09:00", "10:00"), D(3, true, "9:00", "10:00"))).IsValid);
    }

    [Fact]
    public void Revenue_shares_must_be_percentages_that_add_up_to_100()
    {
        var v = new UpsertDoctorRevenueRuleCommandValidator();
        UpsertDoctorRevenueRuleCommand Cmd(decimal doc, decimal hosp, int min = 0, int? max = null) =>
            new(null, 1, null, null, min, max, doc, hosp, true);

        Assert.True(v.Validate(Cmd(40, 60)).IsValid);
        Assert.False(v.Validate(Cmd(40, 50)).IsValid);
        Assert.False(v.Validate(Cmd(-10, 110)).IsValid);
        Assert.False(v.Validate(Cmd(40, 60, min: 10, max: 5)).IsValid);
    }

    [Fact]
    public void Dispense_quantities_and_override_reason_are_bounded()
    {
        var v = new DispensePrescriptionCommandValidator();
        Assert.True(v.Validate(new DispensePrescriptionCommand(1, [new DispenseItemInput(10, 2)])).IsValid);
        Assert.False(v.Validate(new DispensePrescriptionCommand(1, [new DispenseItemInput(10, -1)])).IsValid);
        Assert.False(v.Validate(new DispensePrescriptionCommand(1, [new DispenseItemInput(10, 1)], new string('x', 501))).IsValid);
    }

    [Fact]
    public void Menus_and_languages_reject_malformed_values()
    {
        var menu = new CreateMenuCommandValidator();
        Assert.True(menu.Validate(new CreateMenuCommand("Raportet", "reports.center", "/reports", null, 1, "chart")).IsValid);
        Assert.False(menu.Validate(new CreateMenuCommand("Raportet", "reports center", "/reports", null, 1, null)).IsValid);
        Assert.False(menu.Validate(new CreateMenuCommand("Raportet", "reports", "javascript:alert(1)", null, 1, null)).IsValid);

        var lang = new UpsertLanguageCommandValidator();
        Assert.True(lang.Validate(new UpsertLanguageCommand(null, "sr-Latn", "Srpski", false, true)).IsValid);
        Assert.False(lang.Validate(new UpsertLanguageCommand(null, "albanian", "Shqip", false, true)).IsValid);
        Assert.False(lang.Validate(new UpsertLanguageCommand(null, "sq", "Shqip", true, false)).IsValid); // default but inactive
    }
}
