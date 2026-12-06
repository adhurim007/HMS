using System.Globalization;
using System.Text;
using HrmsH.Domain.Common;

namespace HrmsH.Domain.Patients;

/// <summary>Why two patient records look like the same person (lower value = stronger evidence).</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]
public enum DuplicateReason
{
    /// <summary>Same name (word order, case and diacritics ignored) and same date of birth.</summary>
    NameAndBirthDate = 1,
    /// <summary>Same name and same phone number.</summary>
    NameAndPhone = 2,
    /// <summary>Same phone number and same date of birth.</summary>
    PhoneAndBirthDate = 3,
    /// <summary>Same name, date of birth missing on at least one record.</summary>
    NameOnly = 4,
    /// <summary>Same e-mail address.</summary>
    Email = 5
}

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]
public enum DuplicateConfidence
{
    Medium = 1,
    High = 2
}

/// <summary>Pure rules for finding records of the same person entered twice (typos in diacritics, swapped name order, +383 vs 0).</summary>
public static class PatientMatching
{
    /// <summary>"Arbën  KRASNIQI" and "Krasniqi Arben" → "arben krasniqi". Null when there is too little to compare.</summary>
    public static string? NameKey(string? fullName)
    {
        if (string.IsNullOrWhiteSpace(fullName)) return null;
        var sb = new StringBuilder(fullName.Length);
        foreach (var ch in fullName.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(char.IsLetter(ch) ? char.ToLowerInvariant(ch) : ' ');
        }
        var words = sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length > 1).OrderBy(w => w, StringComparer.Ordinal).ToArray();
        return words.Length >= 2 ? string.Join(' ', words) : null;
    }

    /// <summary>"+383 44 123 456", "00383-44-123456" and "044123456" → "44123456" (last 8 digits). Null for short numbers.</summary>
    public static string? PhoneKey(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return null;
        var digits = new string(phone.Where(char.IsDigit).ToArray());
        return digits.Length >= 8 ? digits[^8..] : null;
    }

    public static string? EmailKey(string? email) =>
        string.IsNullOrWhiteSpace(email) || !email.Contains('@') ? null : email.Trim().ToLowerInvariant();

    /// <summary>The strongest reason two records match, or null when they do not.</summary>
    public static DuplicateReason? Compare(Candidate a, Candidate b)
    {
        var name = a.NameKey is not null && a.NameKey == b.NameKey;
        var phone = a.PhoneKey is not null && a.PhoneKey == b.PhoneKey;
        var birthKnown = a.BirthDate.HasValue && b.BirthDate.HasValue;
        var birth = birthKnown && a.BirthDate!.Value.Date == b.BirthDate!.Value.Date;

        if (name && birth) return DuplicateReason.NameAndBirthDate;
        if (name && phone && !birthKnown) return DuplicateReason.NameAndPhone;
        if (phone && birth) return DuplicateReason.PhoneAndBirthDate;
        if (name && !birthKnown) return DuplicateReason.NameOnly;
        if (a.EmailKey is not null && a.EmailKey == b.EmailKey && (!birthKnown || birth)) return DuplicateReason.Email;
        return null;
    }

    public static DuplicateConfidence ConfidenceOf(DuplicateReason r) =>
        r is DuplicateReason.NameAndBirthDate or DuplicateReason.NameAndPhone ? DuplicateConfidence.High : DuplicateConfidence.Medium;

    public sealed record Candidate(int Id, string? NameKey, string? PhoneKey, string? EmailKey, DateTime? BirthDate)
    {
        public static Candidate From(int id, string? fullName, string? phone, string? email, DateTime? birthDate) =>
            new(id, PatientMatching.NameKey(fullName), PatientMatching.PhoneKey(phone), PatientMatching.EmailKey(email), birthDate);
    }

    /// <summary>All matching pairs (lower id first), comparing only records that share a name, phone or e-mail key.</summary>
    public static IReadOnlyList<(int A, int B, DuplicateReason Reason)> FindPairs(IReadOnlyCollection<Candidate> candidates)
    {
        var pairs = new Dictionary<(int, int), DuplicateReason>();
        void Scan(Func<Candidate, string?> key)
        {
            foreach (var group in candidates.Where(c => key(c) is not null).GroupBy(key).Where(g => g.Count() > 1))
            {
                var list = group.OrderBy(c => c.Id).Take(50).ToList();   // a shared clinic phone must not explode into thousands of pairs
                for (var i = 0; i < list.Count; i++)
                    for (var j = i + 1; j < list.Count; j++)
                    {
                        if (Compare(list[i], list[j]) is not { } reason) continue;
                        var k = (list[i].Id, list[j].Id);
                        if (!pairs.TryGetValue(k, out var existing) || reason < existing) pairs[k] = reason;
                    }
            }
        }
        Scan(c => c.NameKey);
        Scan(c => c.PhoneKey);
        Scan(c => c.EmailKey);
        return pairs.Select(p => (p.Key.Item1, p.Key.Item2, p.Value)).ToList();
    }
}

/// <summary>A pair of patient records that staff checked and marked as different people, so it is no longer suggested.</summary>
public class PatientDuplicateDismissal : BaseEntity
{
    public int? HospitalId { get; set; }
    /// <summary>Lower id of the pair.</summary>
    public int PatientIdA { get; set; }
    /// <summary>Higher id of the pair.</summary>
    public int PatientIdB { get; set; }
    public string? DismissedBy { get; set; }
}
