using System.Text.RegularExpressions;
using FluentValidation;

namespace HrmsH.Application.Patients.Commands;

/// <summary>Validation rules shared by create and update patient commands.</summary>
public static partial class PatientValidationRules
{
    public static readonly string[] BloodGroups = ["A+", "A-", "B+", "B-", "AB+", "AB-", "O+", "O-"];

    [GeneratedRegex(@"^\+?[0-9 ()\-./]{6,25}$")]
    private static partial Regex PhoneRegex();

    [GeneratedRegex(@"^[A-Za-z0-9\-/.]+$")]
    private static partial Regex MrnRegex();

    public static IRuleBuilderOptions<T, string> ValidMrn<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty()
            .MaximumLength(50)
            .Must(v => v is null || MrnRegex().IsMatch(v.Trim()))
            .WithMessage("Medical record number may contain only letters, digits, '-', '/' and '.'.");

    public static IRuleBuilderOptions<T, string> ValidFullName<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty()
            .MaximumLength(200)
            .Must(v => v is null || v.Trim().Length >= 2)
            .WithMessage("Full name must have at least 2 characters.");

    public static IRuleBuilderOptions<T, string?> ValidPhone<T>(this IRuleBuilder<T, string?> rule) =>
        rule.MaximumLength(50)
            .Must(v => string.IsNullOrWhiteSpace(v) || PhoneRegex().IsMatch(v.Trim()))
            .WithMessage("Phone number is not valid (digits, spaces, '+', '-', '(' and ')' only).");

    public static IRuleBuilderOptions<T, DateTime?> ValidDateOfBirth<T>(this IRuleBuilder<T, DateTime?> rule) =>
        rule.Must(d => d is null || d.Value.Date <= DateTime.UtcNow.Date.AddDays(1))
            .WithMessage("Date of birth cannot be in the future.")
            .Must(d => d is null || d.Value.Year >= DateTime.UtcNow.Year - 130)
            .WithMessage("Date of birth is too far in the past.");

    public static IRuleBuilderOptions<T, string?> ValidBloodGroup<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Must(v => string.IsNullOrWhiteSpace(v) || BloodGroups.Contains(NormalizeBloodGroup(v)))
            .WithMessage($"Blood group must be one of: {string.Join(", ", BloodGroups)}.");

    /// <summary>"0 rh+" / "a +" / "AB-" -> "O+" / "A+" / "AB-".</summary>
    public static string NormalizeBloodGroup(string value)
    {
        var v = value.Trim().ToUpperInvariant().Replace(" ", "").Replace("RH", "");
        if (v.StartsWith('0'))
            v = "O" + v[1..];
        return v;
    }

    public static IRuleBuilderOptions<T, decimal?> ValidMeasurement<T>(this IRuleBuilder<T, decimal?> rule, decimal max, string name) =>
        rule.Must(v => v is null || (v > 0 && v <= max))
            .WithMessage($"{name} must be between 0 and {max}.");
}
