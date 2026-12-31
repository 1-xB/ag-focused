namespace AgFocused.Api.Sessions;

public static class SessionRuleBlock
{
    public const string StartMarker = "! ag-focused start";
    public const string EndMarker = "! ag-focused end";

    public static IReadOnlyList<string> Append(
        IReadOnlyList<string> existingRules,
        IReadOnlyList<string> sessionRules)
    {
        EnsureNoMarkers(existingRules);
        if (sessionRules.Count == 0)
        {
            return existingRules.ToArray();
        }

        return existingRules
            .Append(StartMarker)
            .Concat(sessionRules)
            .Append(EndMarker)
            .ToArray();
    }

    public static IReadOnlyList<string> Remove(IReadOnlyList<string> rules)
    {
        var startIndices = rules
            .Select((rule, index) => (rule, index))
            .Where(item => item.rule == StartMarker)
            .Select(item => item.index)
            .ToArray();
        var endIndices = rules
            .Select((rule, index) => (rule, index))
            .Where(item => item.rule == EndMarker)
            .Select(item => item.index)
            .ToArray();

        if (startIndices.Length == 0 && endIndices.Length == 0)
        {
            return rules.ToArray();
        }

        if (startIndices.Length != 1
            || endIndices.Length != 1
            || startIndices[0] >= endIndices[0])
        {
            throw new InvalidDataException(
                "The ag-focused rule markers are missing, duplicated, or out of order.");
        }

        return rules
            .Where((_, index) => index < startIndices[0] || index > endIndices[0])
            .ToArray();
    }

    public static void EnsureNoMarkers(IReadOnlyList<string> rules)
    {
        if (rules.Any(rule => rule is StartMarker or EndMarker))
        {
            throw new InvalidOperationException(
                "AdGuard user rules already contain reserved ag-focused markers.");
        }
    }
}
