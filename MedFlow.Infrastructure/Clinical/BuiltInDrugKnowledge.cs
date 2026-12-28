using System.Globalization;
using System.Text;
using MedFlow.Core.Interfaces;

namespace MedFlow.Infrastructure.Clinical;

/// <summary>
/// A small, curated list of well-documented interactions and allergy classes (Spanish and English names). It is deliberately
/// PARTIAL: most real interactions are not in it, so "nothing found" never means "safe". It exists so the warning and override
/// flow works end to end; swap in a licensed source by registering another <see cref="IDrugKnowledge"/>.
/// </summary>
public class BuiltInDrugKnowledge : IDrugKnowledge
{
    public string SourceName => "built-in list";
    public bool IsPartial => true;

    // canonical generic name -> classes it belongs to
    private static readonly Dictionary<string, string[]> Classes = new()
    {
        ["warfarin"] = new[] { "vka" }, ["acenocoumarol"] = new[] { "vka" },
        ["ibuprofen"] = new[] { "nsaid" }, ["naproxen"] = new[] { "nsaid" }, ["diclofenac"] = new[] { "nsaid" }, ["ketorolac"] = new[] { "nsaid" },
        ["aspirin"] = new[] { "nsaid", "antiplatelet" }, ["clopidogrel"] = new[] { "antiplatelet" },
        ["enalapril"] = new[] { "acei" }, ["lisinopril"] = new[] { "acei" }, ["ramipril"] = new[] { "acei" }, ["captopril"] = new[] { "acei" },
        ["losartan"] = new[] { "arb" }, ["valsartan"] = new[] { "arb" }, ["candesartan"] = new[] { "arb" },
        ["spironolactone"] = new[] { "kspare" }, ["eplerenone"] = new[] { "kspare" }, ["potassium"] = new[] { "kspare-supp" },
        ["hydrochlorothiazide"] = new[] { "thiazide" },
        ["simvastatin"] = new[] { "statin" }, ["atorvastatin"] = new[] { "statin" },
        ["clarithromycin"] = new[] { "macrolide" }, ["erythromycin"] = new[] { "macrolide" }, ["azithromycin"] = new[] { "macrolide" },
        ["sildenafil"] = new[] { "pde5" }, ["tadalafil"] = new[] { "pde5" },
        ["nitroglycerin"] = new[] { "nitrate" }, ["isosorbide"] = new[] { "nitrate" },
        ["sertraline"] = new[] { "ssri" }, ["fluoxetine"] = new[] { "ssri" }, ["paroxetine"] = new[] { "ssri" }, ["citalopram"] = new[] { "ssri" }, ["escitalopram"] = new[] { "ssri" },
        ["phenelzine"] = new[] { "maoi" }, ["tranylcypromine"] = new[] { "maoi" },
        ["tramadol"] = new[] { "opioid", "serotonergic" }, ["morphine"] = new[] { "opioid" }, ["codeine"] = new[] { "opioid" }, ["oxycodone"] = new[] { "opioid" },
        ["linezolid"] = new[] { "serotonergic" },
        ["diazepam"] = new[] { "benzo" }, ["alprazolam"] = new[] { "benzo" }, ["lorazepam"] = new[] { "benzo" }, ["clonazepam"] = new[] { "benzo" },
        ["methotrexate"] = new[] { "methotrexate" },
        ["cotrimoxazole"] = new[] { "sulfonamide" }, ["sulfamethoxazole"] = new[] { "sulfonamide" },
        ["digoxin"] = new[] { "digoxin" }, ["amiodarone"] = new[] { "amiodarone" }, ["verapamil"] = new[] { "verapamil" },
        ["omeprazole"] = new[] { "ppi" }, ["esomeprazole"] = new[] { "ppi" },
        ["lithium"] = new[] { "lithium" }, ["allopurinol"] = new[] { "allopurinol" }, ["azathioprine"] = new[] { "azathioprine" },
        ["metronidazole"] = new[] { "metronidazole" }, ["fluconazole"] = new[] { "fluconazole" },
        ["penicillin"] = new[] { "penicillin" }, ["amoxicillin"] = new[] { "penicillin" }, ["ampicillin"] = new[] { "penicillin" },
        ["flucloxacillin"] = new[] { "penicillin" }, ["piperacillin"] = new[] { "penicillin" },
        ["cefuroxime"] = new[] { "cephalosporin" }, ["cefalexin"] = new[] { "cephalosporin" }, ["ceftriaxone"] = new[] { "cephalosporin" }, ["cefixime"] = new[] { "cephalosporin" },
        ["ciprofloxacin"] = new[] { "quinolone" }, ["levofloxacin"] = new[] { "quinolone" },
    };

    // spoken / brand / Spanish names -> canonical (matched on folded words or two-word phrases)
    private static readonly Dictionary<string, string> Aliases = new()
    {
        ["warfarina"] = "warfarin", ["coumadin"] = "warfarin", ["acenocumarol"] = "acenocoumarol", ["sintrom"] = "acenocoumarol",
        ["ibuprofeno"] = "ibuprofen", ["neobrufen"] = "ibuprofen", ["dalsy"] = "ibuprofen", ["naproxeno"] = "naproxen", ["diclofenaco"] = "diclofenac", ["voltaren"] = "diclofenac",
        ["ketorolaco"] = "ketorolac", ["aspirina"] = "aspirin", ["acetilsalicilico"] = "aspirin", ["adiro"] = "aspirin", ["acetylsalicylic"] = "aspirin",
        ["clopidogrel"] = "clopidogrel", ["plavix"] = "clopidogrel",
        ["enalapril"] = "enalapril", ["lisinopril"] = "lisinopril", ["ramipril"] = "ramipril", ["captopril"] = "captopril",
        ["losartan"] = "losartan", ["valsartan"] = "valsartan", ["candesartan"] = "candesartan",
        ["espironolactona"] = "spironolactone", ["aldactone"] = "spironolactone", ["eplerenona"] = "eplerenone", ["potasio"] = "potassium", ["cloruro potasico"] = "potassium",
        ["hidroclorotiazida"] = "hydrochlorothiazide",
        ["simvastatina"] = "simvastatin", ["atorvastatina"] = "atorvastatin",
        ["claritromicina"] = "clarithromycin", ["eritromicina"] = "erythromycin", ["azitromicina"] = "azithromycin", ["zitromax"] = "azithromycin",
        ["sildenafilo"] = "sildenafil", ["viagra"] = "sildenafil", ["tadalafilo"] = "tadalafil", ["cialis"] = "tadalafil",
        ["nitroglicerina"] = "nitroglycerin", ["isosorbida"] = "isosorbide",
        ["sertralina"] = "sertraline", ["fluoxetina"] = "fluoxetine", ["paroxetina"] = "paroxetine", ["citalopram"] = "citalopram", ["escitalopram"] = "escitalopram",
        ["fenelzina"] = "phenelzine", ["tranilcipromina"] = "tranylcypromine",
        ["tramadol"] = "tramadol", ["morfina"] = "morphine", ["codeina"] = "codeine", ["oxicodona"] = "oxycodone", ["linezolid"] = "linezolid",
        ["diazepam"] = "diazepam", ["valium"] = "diazepam", ["alprazolam"] = "alprazolam", ["lorazepam"] = "lorazepam", ["clonazepam"] = "clonazepam",
        ["metotrexato"] = "methotrexate", ["cotrimoxazol"] = "cotrimoxazole", ["septrin"] = "cotrimoxazole", ["bactrim"] = "cotrimoxazole", ["sulfametoxazol"] = "sulfamethoxazole",
        ["digoxina"] = "digoxin", ["amiodarona"] = "amiodarone", ["trangorex"] = "amiodarone", ["verapamilo"] = "verapamil",
        ["omeprazol"] = "omeprazole", ["esomeprazol"] = "esomeprazole", ["litio"] = "lithium", ["alopurinol"] = "allopurinol", ["azatioprina"] = "azathioprine",
        ["metronidazol"] = "metronidazole", ["fluconazol"] = "fluconazole",
        ["penicilina"] = "penicillin", ["amoxicilina"] = "amoxicillin", ["augmentine"] = "amoxicillin", ["clavulanico"] = "amoxicillin", ["ampicilina"] = "ampicillin",
        ["flucloxacilina"] = "flucloxacillin", ["piperacilina"] = "piperacillin",
        ["cefuroxima"] = "cefuroxime", ["cefalexina"] = "cefalexin", ["ceftriaxona"] = "ceftriaxone", ["cefixima"] = "cefixime",
        ["ciprofloxacino"] = "ciprofloxacin", ["levofloxacino"] = "levofloxacin",
    };

    // Class and drug names an allergy entry can be written as (folded)
    private static readonly Dictionary<string, string> AllergyClassWords = new()
    {
        ["penicilina"] = "penicillin", ["penicilinas"] = "penicillin", ["penicillin"] = "penicillin", ["betalactamicos"] = "penicillin",
        ["cefalosporina"] = "cephalosporin", ["cefalosporinas"] = "cephalosporin", ["cephalosporin"] = "cephalosporin",
        ["sulfamida"] = "sulfonamide", ["sulfamidas"] = "sulfonamide", ["sulfonamida"] = "sulfonamide", ["sulfonamidas"] = "sulfonamide", ["sulfa"] = "sulfonamide", ["sulfonamide"] = "sulfonamide",
        ["aines"] = "nsaid", ["antiinflamatorios"] = "nsaid", ["nsaid"] = "nsaid", ["nsaids"] = "nsaid",
        ["macrolidos"] = "macrolide", ["macrolide"] = "macrolide", ["quinolonas"] = "quinolone", ["quinolone"] = "quinolone",
        ["opioides"] = "opioid", ["opioid"] = "opioid",
    };

    private sealed record Rule(string A, string B, InteractionSeverity Severity, string Es, string En);

    private static readonly Rule[] Rules =
    {
        new("vka", "nsaid", InteractionSeverity.Major, "Aumenta el riesgo de hemorragia.", "Increases the risk of bleeding."),
        new("vka", "metronidazole", InteractionSeverity.Major, "Potencia el efecto anticoagulante (riesgo de hemorragia).", "Potentiates the anticoagulant effect (bleeding risk)."),
        new("vka", "fluconazole", InteractionSeverity.Major, "Potencia el efecto anticoagulante (riesgo de hemorragia).", "Potentiates the anticoagulant effect (bleeding risk)."),
        new("vka", "sulfonamide", InteractionSeverity.Major, "Potencia el efecto anticoagulante (riesgo de hemorragia).", "Potentiates the anticoagulant effect (bleeding risk)."),
        new("nsaid", "nsaid", InteractionSeverity.Moderate, "Dos antiinflamatorios a la vez aumentan el riesgo gastrointestinal y renal sin más beneficio.", "Two anti-inflammatories together raise gastrointestinal and kidney risk with no added benefit."),
        new("acei", "kspare", InteractionSeverity.Major, "Riesgo de hiperpotasemia.", "Risk of high potassium (hyperkalaemia)."),
        new("arb", "kspare", InteractionSeverity.Major, "Riesgo de hiperpotasemia.", "Risk of high potassium (hyperkalaemia)."),
        new("acei", "kspare-supp", InteractionSeverity.Moderate, "Riesgo de hiperpotasemia.", "Risk of high potassium (hyperkalaemia)."),
        new("acei", "nsaid", InteractionSeverity.Moderate, "Puede reducir el efecto antihipertensivo y dañar el riñón.", "May reduce the blood pressure effect and harm the kidneys."),
        new("arb", "nsaid", InteractionSeverity.Moderate, "Puede reducir el efecto antihipertensivo y dañar el riñón.", "May reduce the blood pressure effect and harm the kidneys."),
        new("simvastatin", "macrolide", InteractionSeverity.Major, "Riesgo de rabdomiólisis (daño muscular grave).", "Risk of rhabdomyolysis (severe muscle damage)."),
        new("pde5", "nitrate", InteractionSeverity.Contraindicated, "Caída grave de la tensión arterial: combinación contraindicada.", "Severe drop in blood pressure: contraindicated combination."),
        new("maoi", "ssri", InteractionSeverity.Contraindicated, "Riesgo de síndrome serotoninérgico: combinación contraindicada.", "Risk of serotonin syndrome: contraindicated combination."),
        new("ssri", "serotonergic", InteractionSeverity.Major, "Riesgo de síndrome serotoninérgico.", "Risk of serotonin syndrome."),
        new("maoi", "serotonergic", InteractionSeverity.Contraindicated, "Riesgo de síndrome serotoninérgico: combinación contraindicada.", "Risk of serotonin syndrome: contraindicated combination."),
        new("methotrexate", "sulfonamide", InteractionSeverity.Major, "Aumenta la toxicidad del metotrexato.", "Increases methotrexate toxicity."),
        new("methotrexate", "nsaid", InteractionSeverity.Moderate, "Puede aumentar la toxicidad del metotrexato.", "May increase methotrexate toxicity."),
        new("digoxin", "amiodarone", InteractionSeverity.Major, "Aumenta los niveles de digoxina (riesgo de toxicidad).", "Raises digoxin levels (toxicity risk)."),
        new("digoxin", "verapamil", InteractionSeverity.Major, "Aumenta los niveles de digoxina (riesgo de toxicidad).", "Raises digoxin levels (toxicity risk)."),
        new("opioid", "benzo", InteractionSeverity.Major, "Riesgo de depresión respiratoria y sedación profunda.", "Risk of respiratory depression and profound sedation."),
        new("clopidogrel", "ppi", InteractionSeverity.Moderate, "Los inhibidores de la bomba de protones (sobre todo omeprazol y esomeprazol) pueden reducir el efecto del clopidogrel.", "Proton pump inhibitors (especially omeprazole and esomeprazole) can reduce the effect of clopidogrel."),
        new("lithium", "nsaid", InteractionSeverity.Major, "Aumenta los niveles de litio (riesgo de toxicidad).", "Raises lithium levels (toxicity risk)."),
        new("lithium", "acei", InteractionSeverity.Major, "Aumenta los niveles de litio (riesgo de toxicidad).", "Raises lithium levels (toxicity risk)."),
        new("lithium", "thiazide", InteractionSeverity.Major, "Aumenta los niveles de litio (riesgo de toxicidad).", "Raises lithium levels (toxicity risk)."),
        new("allopurinol", "azathioprine", InteractionSeverity.Major, "Aumenta la toxicidad de la azatioprina (supresión de la médula ósea).", "Increases azathioprine toxicity (bone marrow suppression)."),
    };

    private static readonly Dictionary<string, (string Es, string En)> ClassNames = new()
    {
        ["vka"] = ("anticoagulante antivitamina K", "vitamin K anticoagulant"), ["nsaid"] = ("antiinflamatorio (AINE)", "anti-inflammatory (NSAID)"),
        ["acei"] = ("IECA", "ACE inhibitor"), ["arb"] = ("ARA-II", "ARB"), ["kspare"] = ("diurético ahorrador de potasio", "potassium-sparing diuretic"),
        ["kspare-supp"] = ("suplemento de potasio", "potassium supplement"), ["thiazide"] = ("tiazida", "thiazide"), ["macrolide"] = ("macrólido", "macrolide"),
        ["pde5"] = ("inhibidor de la PDE5", "PDE5 inhibitor"), ["nitrate"] = ("nitrato", "nitrate"), ["maoi"] = ("IMAO", "MAOI"), ["ssri"] = ("ISRS", "SSRI"),
        ["serotonergic"] = ("fármaco serotoninérgico", "serotonergic drug"), ["opioid"] = ("opioide", "opioid"), ["benzo"] = ("benzodiacepina", "benzodiazepine"),
        ["sulfonamide"] = ("sulfamida", "sulfonamide"), ["ppi"] = ("inhibidor de la bomba de protones", "proton pump inhibitor"),
        ["penicillin"] = ("penicilina", "penicillin"), ["cephalosporin"] = ("cefalosporina", "cephalosporin"), ["quinolone"] = ("quinolona", "quinolone"),
    };

    public Task<IReadOnlyList<DrugFinding>> CheckAsync(string drug, IReadOnlyCollection<string> allergySubstances, IReadOnlyCollection<string> otherDrugs)
    {
        var findings = new List<DrugFinding>();
        var main = Recognise(drug);
        if (main != null)
        {
            // Allergies
            foreach (var allergy in allergySubstances)
            {
                var f = AllergyFinding(drug, main, allergy);
                if (f != null) findings.Add(f);
            }

            // Duplicate therapy and interactions with what the patient already takes
            foreach (var other in otherDrugs)
            {
                var o = Recognise(other);
                if (o == null) continue;
                if (o == main)
                {
                    findings.Add(new DrugFinding("Duplicate", InteractionSeverity.Moderate, drug, other,
                        "El paciente ya toma este medicamento.", "The patient is already taking this drug."));
                    continue;
                }
                foreach (var rule in Rules)
                {
                    if (!Matches(rule, main, o)) continue;
                    findings.Add(new DrugFinding("Interaction", rule.Severity, drug, other, rule.Es, rule.En));
                }
            }
        }

        // One entry per (kind, with), keeping the most serious
        var result = findings.GroupBy(f => (f.Kind, f.With.ToLowerInvariant()))
            .Select(g => g.OrderByDescending(f => f.Severity).First())
            .OrderByDescending(f => f.Severity).ToList();
        return Task.FromResult<IReadOnlyList<DrugFinding>>(result);
    }

    private static bool Matches(Rule rule, string a, string b) => (Is(rule.A, a) && Is(rule.B, b)) || (Is(rule.A, b) && Is(rule.B, a));

    private static bool Is(string selector, string drug) =>
        selector == drug || (Classes.TryGetValue(drug, out var cs) && cs.Contains(selector));

    private static DrugFinding? AllergyFinding(string drug, string canonical, string allergy)
    {
        var folded = Fold(allergy);
        var drugClasses = Classes.TryGetValue(canonical, out var cs) ? cs : Array.Empty<string>();

        // Allergic to this very drug (by canonical or alias name)
        var allergyDrug = Recognise(allergy);
        if (allergyDrug == canonical)
            return new DrugFinding("Allergy", InteractionSeverity.Contraindicated, drug, allergy,
                "El paciente tiene registrada alergia a este medicamento.", "The patient has a recorded allergy to this drug.");

        // Allergic to a class the drug belongs to (written as a class word or as another member of the class)
        var allergyClass = AllergyClassWords.Where(kv => ContainsWord(folded, kv.Key)).Select(kv => kv.Value).FirstOrDefault()
            ?? (allergyDrug != null && Classes.TryGetValue(allergyDrug, out var ac) ? ac.FirstOrDefault(c => ClassNames.ContainsKey(c)) : null);
        if (allergyClass == null) return null;

        if (drugClasses.Contains(allergyClass))
        {
            var name = ClassNames.TryGetValue(allergyClass, out var n) ? n : (allergyClass, allergyClass);
            return new DrugFinding("Allergy", InteractionSeverity.Major, drug, allergy,
                $"Pertenece a la misma clase que la alergia registrada ({name.Item1}).", $"Belongs to the same class as the recorded allergy ({name.Item2}).");
        }

        // Penicillin allergy and cephalosporins: a small but real cross-reaction
        if (allergyClass == "penicillin" && drugClasses.Contains("cephalosporin"))
            return new DrugFinding("Allergy", InteractionSeverity.Moderate, drug, allergy,
                "Alergia a penicilinas registrada: las cefalosporinas pueden dar reacción cruzada (poco frecuente).", "Penicillin allergy recorded: cephalosporins can cross-react (uncommon).");
        if (allergyClass == "cephalosporin" && drugClasses.Contains("penicillin"))
            return new DrugFinding("Allergy", InteractionSeverity.Moderate, drug, allergy,
                "Alergia a cefalosporinas registrada: las penicilinas pueden dar reacción cruzada (poco frecuente).", "Cephalosporin allergy recorded: penicillins can cross-react (uncommon).");
        return null;
    }

    /// <summary>The canonical generic name a free-text drug entry refers to, or null when the list does not know it.</summary>
    internal static string? Recognise(string text)
    {
        var words = Fold(text).Split(new[] { ' ', ',', ';', '/', '+', '-', '(', ')', '.', ':' }, StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < words.Length; i++)
        {
            if (i + 1 < words.Length && Aliases.TryGetValue($"{words[i]} {words[i + 1]}", out var two)) return two;
            if (Aliases.TryGetValue(words[i], out var c)) return c;
            if (Classes.ContainsKey(words[i])) return words[i];
        }
        return null;
    }

    private static bool ContainsWord(string folded, string word) =>
        folded.Split(new[] { ' ', ',', ';', '/', '+', '(', ')', '.', ':' }, StringSplitOptions.RemoveEmptyEntries).Contains(word);

    private static string Fold(string s)
    {
        var d = s.Trim().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var c in d)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(c));
        return sb.ToString();
    }
}
