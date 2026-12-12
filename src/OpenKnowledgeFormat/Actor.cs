using System.Text.RegularExpressions;

namespace OpenKnowledgeFormat;

/// <summary>Actor classification per OKF v0.3 §7.</summary>
public enum ActorKind
{
    Unknown = 0,
    AgentOrTool = 1,
    Human = 2,
    Team = 3,
    Process = 4,
    CustomScheme = 5,
}

/// <summary>
/// Parsed OKF v0.3 actor identifier (§7): <c>&lt;producer&gt;/&lt;version&gt;</c> or <c>&lt;scheme&gt;:&lt;id&gt;</c>.
/// Only <c>human:&lt;id&gt;</c> grants <see cref="TrustTier.HumanReviewed"/> (§5.3, §7).
/// </summary>
public readonly partial record struct Actor
{
    private static readonly Regex ActorRegex = CreateActorRegex();

    private Actor(string raw, ActorKind kind, string? scheme, string? identifier)
    {
        Raw = raw;
        Kind = kind;
        Scheme = scheme;
        Identifier = identifier;
    }

    public string Raw { get; }
    public ActorKind Kind { get; }
    public string? Scheme { get; }
    public string? Identifier { get; }

    public bool IsValid => Kind != ActorKind.Unknown;
    public bool IsHuman => Kind == ActorKind.Human;

    public static Actor Parse(string raw)
    {
        if (!TryParse(raw, out var actor))
        {
            throw new ArgumentException(
                $"Invalid OKF actor '{raw}'. Expected '<producer>/<version>' or '<scheme>:<id>'.",
                nameof(raw));
        }

        return actor;
    }

    public static bool TryParse(string? raw, out Actor actor)
    {
        actor = default;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var trimmed = raw.Trim();
        if (!ActorRegex.IsMatch(trimmed))
        {
            return false;
        }

        var colonIndex = trimmed.IndexOf(':');
        if (colonIndex > 0 && trimmed.IndexOf('/') is < 0 || (colonIndex > 0 && colonIndex < trimmed.IndexOf('/')))
        {
            var scheme = trimmed[..colonIndex];
            var id = trimmed[(colonIndex + 1)..];
            var kind = scheme switch
            {
                "human" => ActorKind.Human,
                "team" => ActorKind.Team,
                "process" => ActorKind.Process,
                _ => ActorKind.CustomScheme,
            };

            actor = new Actor(trimmed, kind, scheme, id);
            return true;
        }

        var slashIndex = trimmed.IndexOf('/');
        if (slashIndex > 0 && slashIndex < trimmed.Length - 1)
        {
            actor = new Actor(trimmed, ActorKind.AgentOrTool, null, trimmed);
            return true;
        }

        return false;
    }

    public override string ToString() => Raw ?? string.Empty;

    [GeneratedRegex(@"^([^\s/:]+/\S+|[A-Za-z][A-Za-z0-9+.-]*:\S+)$", RegexOptions.CultureInvariant)]
    private static partial Regex CreateActorRegex();
}
