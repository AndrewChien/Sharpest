namespace Sharpest.Compiler;

// Tuple names describe source access, not a different array buffer or element layout.
internal static class TupleArrayIdentity
{
    public static bool Matches(TypeSymbol source, TypeSymbol target) => source == target ||
        source is ArrayTypeSymbol left && target is ArrayTypeSymbol right && SameElement(left.ElementType, right.ElementType);

    public static bool SameElement(TypeSymbol source, TypeSymbol target)
    {
        if (source == target) return true;
        if (source is ArrayTypeSymbol left && target is ArrayTypeSymbol right)
            return SameElement(left.ElementType, right.ElementType);
        if (source is VariantTypeSymbol { IsNullable: true } first && target is VariantTypeSymbol { IsNullable: true } second)
            return SameElement(first.ValueType, second.ValueType);
        return source is NamedTypeSymbol { IsTuple: true } a && target is NamedTypeSymbol { IsTuple: true } b &&
            a.Fields.Count == b.Fields.Count && a.Fields.Zip(b.Fields).All(pair => SameElement(pair.First.Type, pair.Second.Type));
    }
}
