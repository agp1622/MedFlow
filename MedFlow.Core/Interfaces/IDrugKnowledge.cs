namespace MedFlow.Core.Interfaces;

public enum InteractionSeverity { Moderate = 0, Major = 1, Contraindicated = 2 }

/// <summary>One thing worth the prescriber's attention. Kind is "Allergy", "Interaction" or "Duplicate"; messages come in both languages.</summary>
public record DrugFinding(string Kind, InteractionSeverity Severity, string Drug, string With, string MessageEs, string MessageEn);

/// <summary>
/// Where drug knowledge comes from. The built-in implementation is a small, partial list; a licensed source (RxNorm, a commercial
/// interaction API) replaces it by implementing this interface and being registered instead. An empty result only means this
/// source knows of nothing, never that the combination is safe, and callers must say so.
/// </summary>
public interface IDrugKnowledge
{
    /// <summary>Short name shown to the user, e.g. "built-in list".</summary>
    string SourceName { get; }
    /// <summary>True when the source covers only part of what exists, so a clean result must not be read as reassurance.</summary>
    bool IsPartial { get; }

    Task<IReadOnlyList<DrugFinding>> CheckAsync(string drug, IReadOnlyCollection<string> allergySubstances, IReadOnlyCollection<string> otherDrugs);
}
