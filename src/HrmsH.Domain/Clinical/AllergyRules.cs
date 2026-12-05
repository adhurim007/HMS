using System.Globalization;
using System.Text;
using System.Text.Json.Serialization;

namespace HrmsH.Domain.Clinical;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AllergyMatchKind
{
    /// <summary>The medicine contains the very substance the patient is allergic to.</summary>
    SameSubstance = 1,
    /// <summary>The medicine belongs to the drug class the patient is allergic to (penicillin allergy → amoxicillin).</summary>
    SameClass = 2,
    /// <summary>Known cross-reactivity between classes (penicillin → cephalosporins); prescribe with caution.</summary>
    CrossReactivity = 3
}

public sealed record AllergyConflict(int AllergyId, string Substance, AllergySeverity Severity, string? Reaction, int ProductId, string Medicine, AllergyMatchKind Kind);

/// <summary>
/// Matches medicines against a patient's medication allergies. Names are compared without case and diacritics
/// (ë, ç), in Albanian and English, by the product's name and generic name. Deliberately simple and transparent:
/// it warns, the prescriber decides.
/// </summary>
public static class AllergyRules
{
    private sealed record DrugClass(string Key, string[] AllergenNames, string[] Members);

    private static readonly DrugClass[] Classes =
    [
        new("penicillin", ["penicilin", "penicillin", "penicilina", "betalaktam", "beta-lactam", "betalactam"],
            ["penicilin", "penicillin", "amoxicilin", "amoxicillin", "amoksicilin", "ampicilin", "ampicillin", "flucloxacillin", "kloksacilin",
             "cloxacillin", "piperacillin", "amoxiclav", "augmentin", "benzathine", "benzylpenicillin", "phenoxymethylpenicillin"]),
        new("cephalosporin", ["cefalosporin", "cephalosporin", "cefalosporina"],
            ["cef", "ceph"]),
        new("nsaid", ["nsaid", "aine", "antiinflamator", "aspirin", "aspirine", "acetylsalicyl", "acetilsalicil"],
            ["aspirin", "acetylsalicyl", "acetilsalicil", "ibuprofen", "diclofenac", "diklofenak", "naproxen", "ketoprofen", "ketorolac", "indomethacin",
             "meloxicam", "nimesulid", "piroxicam", "dexketoprofen", "etoricoxib", "celecoxib"]),
        new("sulfonamide", ["sulfonamid", "sulfa", "sulfametoksazol", "sulfamethoxazol"],
            ["sulfamethoxazol", "sulfametoksazol", "cotrimoxazol", "co-trimoxazol", "trimethoprim/sulfa", "sulfasalazin", "bactrim"]),
        new("macrolide", ["makrolid", "macrolide", "macrolid"],
            ["azithromycin", "azitromicin", "clarithromycin", "klaritromicin", "erythromycin", "eritromicin"]),
        new("opioid", ["opioid", "opiat", "opiate"],
            ["codein", "kodein", "tramadol", "morphin", "morfin", "oxycodon", "fentanyl", "pethidin", "hydromorphon"]),
        new("quinolone", ["kinolon", "quinolone", "fluorokinolon", "fluoroquinolone"],
            ["ciprofloxacin", "ciprofloksacin", "levofloxacin", "levofloksacin", "moxifloxacin", "ofloxacin", "norfloxacin"]),
    ];

    /// <summary>Allergy to the first class implies caution with the second.</summary>
    private static readonly (string From, string To)[] Cross = [("penicillin", "cephalosporin")];

    public static string Normalize(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "";
        var d = s.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(d.Length);
        foreach (var ch in d)
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(ch);
        return sb.ToString().Normalize(NormalizationForm.FormC).Replace('ç', 'c');
    }

    /// <summary>
    /// Spelling-independent key so Albanian and English names meet: diklofenak = diclofenac, amoksicilin = amoxicillin,
    /// klaritromicin = clarithromycin (c→k, x→ks, ph→f, th→t, y→i, double letters collapsed).
    /// </summary>
    public static string Key(string? s)
    {
        var n = Normalize(s).Replace("ph", "f").Replace("th", "t").Replace("x", "ks").Replace('c', 'k').Replace('y', 'i');
        var sb = new StringBuilder(n.Length);
        foreach (var ch in n)
            if (sb.Length == 0 || sb[^1] != ch || !char.IsLetter(ch)) sb.Append(ch);
        return sb.ToString();
    }

    private static DrugClass? ClassOfAllergen(string keyedSubstance) =>
        Classes.FirstOrDefault(c => c.AllergenNames.Any(n => keyedSubstance.Contains(Key(n))));

    private static bool InClass(DrugClass c, string keyedMedicine) =>
        c.Key == "cephalosporin"
            ? keyedMedicine.Split(' ', '-', '/', ',', '+').Any(w => w.StartsWith("kef"))
            : c.Members.Any(m => keyedMedicine.Contains(Key(m)));

    /// <param name="allergies">The patient's active medication allergies: (id, substance, severity, reaction).</param>
    /// <param name="medicines">Medicines to check: (product id, name, generic name).</param>
    public static IReadOnlyList<AllergyConflict> Check(
        IEnumerable<(int Id, string Substance, AllergySeverity Severity, string? Reaction)> allergies,
        IEnumerable<(int ProductId, string Name, string? GenericName)> medicines)
    {
        var meds = medicines.Select(m => (m.ProductId, m.Name, Text: Key($"{m.Name} {m.GenericName}"))).ToList();
        var result = new List<AllergyConflict>();
        foreach (var a in allergies)
        {
            var substance = Key(a.Substance);
            if (substance.Length < 3) continue;
            var cls = ClassOfAllergen(substance);
            foreach (var m in meds)
            {
                AllergyMatchKind? kind = null;
                // The allergen word itself in the medicine (e.g. "ibuprofen" in "Ibuprofen 400mg"), ignoring short tokens.
                if (substance.Split(' ', '-', '/', ',').Any(w => w.Length >= 4 && m.Text.Contains(w))) kind = AllergyMatchKind.SameSubstance;
                else if (cls is not null && InClass(cls, m.Text)) kind = AllergyMatchKind.SameClass;
                else if (cls is not null && Cross.Any(x => x.From == cls.Key && InClass(Classes.First(c => c.Key == x.To), m.Text)))
                    kind = AllergyMatchKind.CrossReactivity;
                if (kind is not null)
                    result.Add(new AllergyConflict(a.Id, a.Substance, a.Severity, a.Reaction, m.ProductId, m.Name, kind.Value));
            }
        }
        return result;
    }
}
