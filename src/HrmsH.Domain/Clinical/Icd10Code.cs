namespace HrmsH.Domain.Clinical;

/// <summary>
/// ICD-10 diagnosis code (WHO International Classification of Diseases, 10th revision).
/// A curated list of common codes is seeded; administrators can import the full official list (CSV).
/// </summary>
public class Icd10Code
{
    /// <summary>e.g. "I10", "J18.9" (primary key).</summary>
    public string Code { get; set; } = default!;
    public string Title { get; set; } = default!;
    /// <summary>Optional local-language title (e.g. Albanian), searched together with the title.</summary>
    public string? LocalTitle { get; set; }
    public bool IsActive { get; set; } = true;
}
