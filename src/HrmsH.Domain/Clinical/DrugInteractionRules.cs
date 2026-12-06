using System.Text.Json.Serialization;

namespace HrmsH.Domain.Clinical;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum InteractionSeverity
{
    /// <summary>Monitor or adjust; shown, no reason needed.</summary>
    Moderate = 1,
    /// <summary>Clinically significant; going ahead needs a stated reason.</summary>
    Major = 2,
    /// <summary>Should not be combined; going ahead needs a stated reason.</summary>
    Contraindicated = 3
}

/// <param name="ProductA">The medicine being prescribed or dispensed now.</param>
/// <param name="MedicineB">The other medicine: from the same order, or from the patient's current therapy.</param>
/// <param name="BIsCurrentTherapy">True when B is something the patient already takes (another prescription, an inpatient order).</param>
public sealed record DrugInteraction(int ProductA, string MedicineA, string MedicineB, bool BIsCurrentTherapy,
    InteractionSeverity Severity, string RuleKey, string Effect);

/// <summary>
/// A short, transparent list of well-known interactions between drug groups, matched by name and generic name
/// (Albanian and English spellings, through <see cref="AllergyRules.Key"/>). It is not a full drug database: it warns
/// about the combinations that most often cause harm, and the prescriber or pharmacist decides.
/// </summary>
public static class DrugInteractionRules
{
    private static readonly Dictionary<string, string[]> Groups = new()
    {
        ["warfarin"] = ["warfarin", "varfarin", "acenocoumarol", "acenokumarol", "sintrom"],
        ["nsaid"] = ["aspirin", "acetylsalicyl", "acetilsalicil", "ibuprofen", "diclofenac", "diklofenak", "naproxen", "ketoprofen",
                     "ketorolac", "indomethacin", "meloxicam", "nimesulid", "piroxicam", "dexketoprofen", "etoricoxib", "celecoxib"],
        ["macrolide"] = ["clarithromycin", "klaritromicin", "erythromycin", "eritromicin"],
        ["quinolone"] = ["ciprofloxacin", "ciprofloksacin", "levofloxacin", "levofloksacin", "moxifloxacin", "ofloxacin", "norfloxacin"],
        ["azole"] = ["fluconazol", "flukonazol", "itraconazol", "ketoconazol", "voriconazol"],
        ["metronidazole"] = ["metronidazol"],
        ["acei_arb"] = ["enalapril", "lisinopril", "ramipril", "perindopril", "captopril", "kaptopril", "losartan", "valsartan",
                        "irbesartan", "candesartan", "telmisartan", "olmesartan"],
        ["k_sparing"] = ["spironolacton", "spironolakton", "eplerenon", "amilorid", "triamteren"],
        ["potassium"] = ["kalium klorid", "potassium chlorid", "kcl", "kalium citrat"],
        ["ssri_snri"] = ["fluoxetin", "sertralin", "paroxetin", "citalopram", "escitalopram", "fluvoxamin", "venlafaxin", "duloxetin"],
        ["tramadol"] = ["tramadol"],
        ["maoi"] = ["moclobemid", "selegilin", "rasagilin", "phenelzin", "tranylcypromin"],
        ["triptan"] = ["sumatriptan", "zolmitriptan", "rizatriptan", "eletriptan"],
        ["statin_cyp3a4"] = ["simvastatin", "atorvastatin", "lovastatin"],
        ["digoxin"] = ["digoxin", "digoksin"],
        ["amiodarone"] = ["amiodaron"],
        ["opioid"] = ["codein", "kodein", "tramadol", "morphin", "morfin", "oxycodon", "fentanyl", "pethidin", "hydromorphon", "methadon"],
        ["benzodiazepine"] = ["diazepam", "lorazepam", "alprazolam", "bromazepam", "clonazepam", "klonazepam", "midazolam"],
        ["methotrexate"] = ["methotrexat", "metotreksat"],
        ["cotrimoxazole"] = ["cotrimoxazol", "co-trimoxazol", "sulfamethoxazol", "sulfametoksazol", "trimethoprim", "bactrim"],
        ["lithium"] = ["lithium", "litium"],
        ["nitrate"] = ["nitroglicerin", "nitroglycerin", "isosorbid", "glyceryl trinitrat"],
        ["pde5"] = ["sildenafil", "tadalafil", "vardenafil"],
        ["clopidogrel"] = ["clopidogrel", "klopidogrel"],
        ["ppi_cyp2c19"] = ["omeprazol", "esomeprazol"],
        ["allopurinol"] = ["allopurinol", "alopurinol"],
        ["azathioprine"] = ["azathioprin", "azatioprin", "mercaptopurin"],
        ["doac"] = ["rivaroxaban", "apixaban", "dabigatran", "edoxaban"],
    };

    private sealed record Rule(string A, string B, InteractionSeverity Severity, string Effect);

    /// <summary>Effects are written in Albanian, the language of the staff reading them.</summary>
    private static readonly Rule[] Rules =
    [
        new("warfarin", "nsaid", InteractionSeverity.Major, "rrezik i shtuar gjakderdhjeje"),
        new("doac", "nsaid", InteractionSeverity.Major, "rrezik i shtuar gjakderdhjeje"),
        new("warfarin", "doac", InteractionSeverity.Contraindicated, "dy antikoagulantë bashkë: rrezik i lartë gjakderdhjeje"),
        new("warfarin", "macrolide", InteractionSeverity.Major, "rrit efektin e varfarinës (INR), rrezik gjakderdhjeje"),
        new("warfarin", "quinolone", InteractionSeverity.Major, "rrit efektin e varfarinës (INR), rrezik gjakderdhjeje"),
        new("warfarin", "azole", InteractionSeverity.Major, "rrit efektin e varfarinës (INR), rrezik gjakderdhjeje"),
        new("warfarin", "metronidazole", InteractionSeverity.Major, "rrit efektin e varfarinës (INR), rrezik gjakderdhjeje"),
        new("warfarin", "cotrimoxazole", InteractionSeverity.Major, "rrit efektin e varfarinës (INR), rrezik gjakderdhjeje"),
        new("acei_arb", "k_sparing", InteractionSeverity.Major, "hiperkalemi (kalium i lartë)"),
        new("acei_arb", "potassium", InteractionSeverity.Major, "hiperkalemi (kalium i lartë)"),
        new("k_sparing", "potassium", InteractionSeverity.Major, "hiperkalemi (kalium i lartë)"),
        new("acei_arb", "nsaid", InteractionSeverity.Moderate, "dobëson efektin antihipertensiv dhe rrezikon veshkat"),
        new("ssri_snri", "tramadol", InteractionSeverity.Major, "sindromë serotoninergjike dhe konvulsione"),
        new("ssri_snri", "maoi", InteractionSeverity.Contraindicated, "sindromë serotoninergjike e rëndë"),
        new("ssri_snri", "triptan", InteractionSeverity.Moderate, "sindromë serotoninergjike"),
        new("tramadol", "maoi", InteractionSeverity.Contraindicated, "sindromë serotoninergjike e rëndë"),
        new("ssri_snri", "nsaid", InteractionSeverity.Moderate, "rrezik gjakderdhjeje gastrointestinale"),
        new("statin_cyp3a4", "macrolide", InteractionSeverity.Major, "rrezik miopatie / rabdomiolize"),
        new("statin_cyp3a4", "azole", InteractionSeverity.Major, "rrezik miopatie / rabdomiolize"),
        new("digoxin", "amiodarone", InteractionSeverity.Major, "rrit nivelin e digoksinës (toksicitet)"),
        new("digoxin", "macrolide", InteractionSeverity.Major, "rrit nivelin e digoksinës (toksicitet)"),
        new("opioid", "benzodiazepine", InteractionSeverity.Major, "depresion i frymëmarrjes dhe sedacion i thellë"),
        new("methotrexate", "nsaid", InteractionSeverity.Major, "toksicitet i metotreksatit"),
        new("methotrexate", "cotrimoxazole", InteractionSeverity.Contraindicated, "toksicitet i rëndë i palcës së kockës"),
        new("lithium", "nsaid", InteractionSeverity.Major, "rrit nivelin e litiumit (toksicitet)"),
        new("lithium", "acei_arb", InteractionSeverity.Major, "rrit nivelin e litiumit (toksicitet)"),
        new("nitrate", "pde5", InteractionSeverity.Contraindicated, "rënie e rëndë e tensionit"),
        new("clopidogrel", "ppi_cyp2c19", InteractionSeverity.Moderate, "dobëson efektin e klopidogrelit"),
        new("allopurinol", "azathioprine", InteractionSeverity.Contraindicated, "toksicitet i rëndë i palcës së kockës"),
        new("nsaid", "nsaid", InteractionSeverity.Moderate, "dy antiinflamatorë bashkë: rrezik për stomakun dhe veshkat"),
        new("amiodarone", "quinolone", InteractionSeverity.Major, "zgjatje e QT, aritmi"),
        new("amiodarone", "macrolide", InteractionSeverity.Major, "zgjatje e QT, aritmi"),
    ];

    private static HashSet<string> GroupsOf(string keyedText) =>
        Groups.Where(g => g.Value.Any(m => keyedText.Contains(AllergyRules.Key(m)))).Select(g => g.Key).ToHashSet();

    /// <param name="newMedicines">Medicines being prescribed or dispensed now: (product id, name, generic name).</param>
    /// <param name="currentTherapy">What the patient already takes: (name, generic name). Lines of the same medicine as a new one are ignored.</param>
    public static IReadOnlyList<DrugInteraction> Check(
        IEnumerable<(int ProductId, string Name, string? GenericName)> newMedicines,
        IEnumerable<(string Name, string? GenericName)> currentTherapy)
    {
        var news = newMedicines.Select(m => (m.ProductId, m.Name, Key: AllergyRules.Key($"{m.Name} {m.GenericName}")))
            .Select(m => (m.ProductId, m.Name, m.Key, Groups: GroupsOf(m.Key))).ToList();
        var newKeys = news.Select(n => n.Key).ToHashSet();
        var current = currentTherapy.Select(c => (c.Name, Key: AllergyRules.Key($"{c.Name} {c.GenericName}")))
            .Where(c => !newKeys.Contains(c.Key))
            .DistinctBy(c => c.Key)
            .Select(c => (c.Name, Groups: GroupsOf(c.Key))).ToList();

        var result = new List<DrugInteraction>();
        for (var i = 0; i < news.Count; i++)
        {
            var a = news[i];
            // within the new order: each pair once
            for (var j = i + 1; j < news.Count; j++)
                AddMatches(result, a.ProductId, a.Name, a.Groups, news[j].Name, news[j].Groups, false, samePair: a.ProductId == news[j].ProductId);
            foreach (var c in current)
                AddMatches(result, a.ProductId, a.Name, a.Groups, c.Name, c.Groups, true, samePair: false);
        }
        return result
            .GroupBy(x => (x.ProductA, x.MedicineB, x.RuleKey)).Select(g => g.First())
            .OrderByDescending(x => x.Severity).ThenBy(x => x.MedicineA)
            .ToList();
    }

    private static void AddMatches(List<DrugInteraction> into, int productA, string nameA, HashSet<string> groupsA,
        string nameB, HashSet<string> groupsB, bool bIsCurrent, bool samePair)
    {
        if (samePair) return;
        foreach (var r in Rules)
        {
            var hit = (groupsA.Contains(r.A) && groupsB.Contains(r.B)) || (groupsA.Contains(r.B) && groupsB.Contains(r.A));
            if (hit) into.Add(new DrugInteraction(productA, nameA, nameB, bIsCurrent, r.Severity, $"{r.A}+{r.B}", r.Effect));
        }
    }

    /// <summary>A reason is required to go ahead with Major or Contraindicated combinations.</summary>
    public static bool NeedsReason(InteractionSeverity s) => s >= InteractionSeverity.Major;
}
