namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private static bool SameCheckedSignature(FunctionSymbol first, FunctionSymbol second)
    {
        first = first.GenericTemplate ?? first;
        second = second.GenericTemplate ?? second;
        // Pairing ignores value/in modes; the selected declaration keeps its own mode.
        return first.Container == second.Container && first.ReturnType == second.ReturnType &&
            first.Parameters.Select(parameter => parameter.Type)
                .SequenceEqual(second.Parameters.Select(parameter => parameter.Type));
    }

    private static IEnumerable<FunctionSymbol> CheckedCandidates(IEnumerable<FunctionSymbol> members, bool useChecked)
    {
        if (!useChecked) return members.Where(member => !member.IsCheckedOperator);
        var candidates = members.ToArray();
        return candidates.Where(member => member.IsCheckedOperator ||
            !candidates.Any(other => other.IsCheckedOperator && SameCheckedSignature(member, other)));
    }

    private void CheckCheckedPairs(NamedTypeSymbol owner)
    {
        // Pair declarations before substitution; concrete signatures can collide.
        if (owner.GenericDefinition is not null) return;
        foreach (var group in operators.Where(entry => entry.Key.Owner == owner).Select(entry => entry.Value))
        foreach (var member in group.Where(member => member.IsCheckedOperator))
            if (!group.Any(other => !other.IsCheckedOperator && SameCheckedSignature(member, other)))
                diagnostics.Report("SHP3064", "checked 运算符需要参数类型和返回类型匹配的普通声明。", member.Location);
        var conversions = this.conversions.GetValueOrDefault(owner) ?? [];
        foreach (var (member, _) in conversions.Where(entry => entry.Symbol.IsCheckedOperator))
            if (!conversions.Any(other => !other.Implicit && !other.Symbol.IsCheckedOperator && SameCheckedSignature(member, other.Symbol)))
                diagnostics.Report("SHP3065", "checked 转换需要参数类型和返回类型匹配的普通 explicit 声明。", member.Location);
    }
}
