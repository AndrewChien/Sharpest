namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly Dictionary<ListTypeSymbol, FunctionSymbol> listCapacitySetters = [];
    private readonly List<HirFunction> listCapacityFunctions = [];

    private FunctionSymbol ListCapacitySetter(ListTypeSymbol list, SourceLocation location)
    {
        if (listCapacitySetters.TryGetValue(list, out var existing)) return existing;
        var read = new VariableSymbol(nextVariable++, "this", list, location, ParameterMode.In);
        var getter = new FunctionSymbol(functions.Count, $"<get_Capacity:{functions.Count}>", "<ListCapacity>",
            TypeSymbol.Int, [read], location, IsAccessibleOutsideContainer: true) { Receiver = read };
        functions.Add(getter.FullName, getter);
        var write = new VariableSymbol(nextVariable++, "this", list, location, ParameterMode.Ref);
        var value = new VariableSymbol(nextVariable++, "value", TypeSymbol.Int, location);
        var setter = new FunctionSymbol(functions.Count, $"<set_Capacity:{functions.Count}>", "<ListCapacity>",
            TypeSymbol.Void, [write, value], location, IsAccessibleOutsideContainer: true) { Receiver = write };
        functions.Add(setter.FullName, setter);
        listCapacitySetters.Add(list, setter);
        setterGetters.Add(setter, getter);
        // Open callers check the signatures; concrete rebinding requests concrete bodies.
        if (!ContainsTypeParameter(list))
        {
            listCapacityFunctions.Add(new(getter, new HirBlock([
                new HirReturn(new HirListCapacity(new HirVariable(read, location), location), location)
            ], location)));
            listCapacityFunctions.Add(new(setter, new HirBlock([
                new HirExpressionStatement(new HirListSetCapacity(new HirVariable(write, location), new HirVariable(value, location), location), location),
                new HirReturn(null, location)
            ], location)));
        }
        return setter;
    }
}
