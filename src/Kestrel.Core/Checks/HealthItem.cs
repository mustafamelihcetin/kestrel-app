namespace Kestrel.Core.Checks;

public enum HealthState { Good, Info, Warn, Bad, Unknown }

/// <summary>One line of the health page: what it is, how it is, one plain sentence, and where to fix it.</summary>
public sealed record HealthItem(string Name, HealthState State, string Detail, string? ActionText = null, string? ActionTarget = null);
