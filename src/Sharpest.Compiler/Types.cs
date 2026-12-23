namespace Sharpest.Compiler;

public class TypeSymbol
{
    public static readonly TypeSymbol Int = new("int");
    public static readonly TypeSymbol Bool = new("bool");
    public static readonly TypeSymbol Void = new("void");
    public string Name { get; }
    public virtual bool IsCopy => this != Void;
    public virtual bool HasDefaultValue => this != Void;

    protected TypeSymbol(string name) => Name = name;
    public override string ToString() => Name;
}

public sealed class NamedTypeSymbol(int id, string name, string fullName, bool isStruct, bool isStatic,
    SourceLocation location) : TypeSymbol(name)
{
    public int Id { get; } = id;
    public string FullName { get; } = fullName;
    public bool IsStruct { get; } = isStruct;
    public bool IsStatic { get; } = isStatic;
    public SourceLocation Location { get; } = location;
    public IReadOnlyList<FieldSymbol> Fields { get; internal set; } = [];
    public override bool IsCopy => IsStruct && Fields.All(f => f.Type.IsCopy);
    public override bool HasDefaultValue => IsStruct && Fields.All(f => f.Type.HasDefaultValue);
    public override string ToString() => FullName;
}

public sealed record FieldSymbol(int Index, string Name, TypeSymbol Type, NamedTypeSymbol DeclaringType,
    bool IsAccessibleOutsideType, SourceLocation Location);

public abstract class SequenceTypeSymbol(string name, TypeSymbol elementType) : TypeSymbol(name)
{
    public TypeSymbol ElementType { get; } = elementType;
}

public sealed class SpanTypeSymbol(TypeSymbol elementType, bool readOnly)
    : SequenceTypeSymbol((readOnly ? "ReadOnlySpan<" : "Span<") + elementType + ">", elementType)
{
    public bool ReadOnly { get; } = readOnly;
    public override bool IsCopy => ReadOnly;
    public override bool HasDefaultValue => false;
}

public sealed class ArrayTypeSymbol(TypeSymbol elementType) : SequenceTypeSymbol(elementType + "[]", elementType)
{
    public override bool IsCopy => false;
    public override bool HasDefaultValue => false;
}

public sealed class ListTypeSymbol(TypeSymbol elementType) : SequenceTypeSymbol("List<" + elementType + ">", elementType)
{
    public override bool IsCopy => false;
    public override bool HasDefaultValue => false;
}

public sealed class IteratorTypeSymbol(TypeSymbol elementType) : TypeSymbol("OwnedIterator<" + elementType + ">")
{
    public TypeSymbol ElementType { get; } = elementType;
    public override bool IsCopy => false;
    public override bool HasDefaultValue => false;
}

public sealed record FieldLayout(FieldSymbol Field, int Offset);
public sealed record TypeLayout(int Size, int Alignment, IReadOnlyList<FieldLayout> Fields);

// Current target is Windows x64. No packing, explicit layout or field reordering is implied.
public static class TargetLayout
{
    public static TypeLayout Get(TypeSymbol type)
    {
        if (type == TypeSymbol.Int) return new(4, 4, []);
        if (type == TypeSymbol.Bool) return new(1, 1, []);
        if (type is SequenceTypeSymbol or IteratorTypeSymbol) return new(16, 8, []);
        if (type is NamedTypeSymbol { IsStruct: false, IsStatic: false }) return new(8, 8, []);
        if (type is NamedTypeSymbol { IsStruct: true } named) return Aggregate(named, []);
        throw new ArgumentException($"类型 {type} 没有值布局。", nameof(type));
    }

    public static TypeLayout GetObjectPayload(NamedTypeSymbol type)
    {
        if (type.IsStruct || type.IsStatic) throw new ArgumentException("需要非静态 class。", nameof(type));
        return Aggregate(type, []);
    }

    private static TypeLayout Aggregate(NamedTypeSymbol type, HashSet<NamedTypeSymbol> active)
    {
        if (!active.Add(type)) throw new ArgumentException($"类型 {type} 包含递归的内嵌布局。");
        try
        {
            var size = 0;
            var alignment = 1;
            var fields = new List<FieldLayout>();
            foreach (var field in type.Fields)
            {
                var layout = field.Type is NamedTypeSymbol { IsStruct: true } child ? Aggregate(child, active) : Get(field.Type);
                size = Align(size, layout.Alignment);
                fields.Add(new(field, size));
                size = checked(size + layout.Size);
                alignment = Math.Max(alignment, layout.Alignment);
            }
            return new(Math.Max(1, Align(size, alignment)), alignment, fields);
        }
        finally { active.Remove(type); }
    }

    private static int Align(int value, int alignment) => checked((value + alignment - 1) / alignment * alignment);
}
