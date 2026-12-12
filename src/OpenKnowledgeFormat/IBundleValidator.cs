namespace OpenKnowledgeFormat;

/// <summary>Severity level of a bundle validation finding (OKF v0.3 §11).</summary>
public enum ValidationSeverity
{
    Info = 0,
    Warning = 1,
    Error = 2,
}

/// <summary>One finding produced by <see cref="IBundleValidator"/>.</summary>
public sealed record ValidationFinding(
    string RelativePath,
    int? Line,
    ValidationSeverity Severity,
    string Code,
    string Message);

/// <summary>Options controlling bundle conformance validation.</summary>
public sealed record BundleValidationOptions
{
    public DateTimeOffset? Now { get; init; }
}

/// <summary>Summary and findings from validating an OKF v0.3 bundle.</summary>
public sealed record BundleValidationResult(
    string BundleRoot,
    string? OkfVersion,
    int FilesChecked,
    int ConceptCount,
    IReadOnlyList<ValidationFinding> Findings)
{
    public int ErrorCount => Findings.Count(f => f.Severity == ValidationSeverity.Error);
    public int WarningCount => Findings.Count(f => f.Severity == ValidationSeverity.Warning);
    public int InfoCount => Findings.Count(f => f.Severity == ValidationSeverity.Info);

    /// <summary>True when there are zero conformance errors (§11.1).</summary>
    public bool IsConformant => ErrorCount == 0;
}

/// <summary>Validates an OKF v0.3 bundle against §3.1, §3.2, §4–§11 rules.</summary>
public interface IBundleValidator
{
    BundleValidationResult Validate(string bundleRoot, BundleValidationOptions? options = null);

    BundleValidationResult Validate(BundleContent bundle, BundleValidationOptions? options = null);
}
