namespace OutcomeCases;

/// <summary>
/// Compatibility value for legacy endpoints that return a unit success outcome.
/// </summary>
public readonly struct Unit
{
    public static Unit Value => default;
}
