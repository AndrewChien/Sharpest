namespace Sharpest.Compiler;

public class TypeSymbol
{
    public static readonly TypeSymbol Int = new("int");
    public static readonly TypeSymbol UInt = new("uint");
    public static readonly TypeSymbol Long = new("long");
    public static readonly TypeSymbol ULong = new("ulong");
    public static readonly TypeSymbol NInt = new("nint");
    public static readonly TypeSymbol NUInt = new("nuint");
    public static readonly TypeSymbol Float = new("float");
    public static readonly TypeSymbol Double = new("double");
    public static readonly TypeSymbol Byte = new("byte");
    public static readonly TypeSymbol SByte = new("sbyte");
    public static readonly TypeSymbol Short = new("short");
    public static readonly TypeSymbol UShort = new("ushort");
    public static readonly TypeSymbol Char = new("char");
    public static readonly TypeSymbol Bool = new("bool");
    public static readonly StringTypeSymbol String = new();
    public static readonly TypeSymbol Void = new("void");
    public string Name { get; }
    public virtual bool IsCopy => this != Void;
    public virtual bool HasDefaultValue => this != Void;
    public bool IsBorrowedValue => this is SpanTypeSymbol or NamedTypeSymbol { IsRefLike: true };

    protected TypeSymbol(string name) => Name = name;
    public override string ToString() => Name;
}

internal enum TypeParameterConstraint { Any, Class, Struct, Unmanaged }

// struct alone does not imply Copy: Sharpest structs can own resources.
internal sealed class TypeParameterSymbol(string name, TypeParameterConstraint constraint) : TypeSymbol(name)
{
    public TypeParameterConstraint Constraint { get; } = constraint;
    public bool HasConstructorConstraint { get; init; }
    // Embedded array algorithm bodies get these proofs; the call binder checks actual elements.
    internal bool HasRuntimeCopyProof { get; set; }
    internal bool HasRuntimeDefaultValueProof { get; set; }
    public bool CanConstruct => HasConstructorConstraint || Constraint is TypeParameterConstraint.Struct or TypeParameterConstraint.Unmanaged;
    public IReadOnlyList<NamedTypeSymbol> Interfaces { get; set; } = [];
    public override bool IsCopy => HasRuntimeCopyProof || Constraint == TypeParameterConstraint.Unmanaged;
    public override bool HasDefaultValue => HasRuntimeDefaultValueProof || Constraint == TypeParameterConstraint.Unmanaged;
}

public sealed class NamedTypeSymbol(int id, string name, string fullName, bool isStruct, bool isStatic,
    SourceLocation location) : TypeSymbol(name)
{
    public int Id { get; } = id;
    public string FullName { get; } = fullName;
    public IReadOnlyList<TypeSymbol> TypeArguments { get; init; } = [];
    public IReadOnlyList<string?>? TupleNames { get; init; }
    public bool IsTuple => TupleNames is not null;
    internal NamedTypeSymbol? GenericDefinition { get; init; }
    public bool IsStruct { get; } = isStruct;
    public bool IsInterface { get; init; }
    public IReadOnlyList<NamedTypeSymbol> Interfaces { get; internal set; } = [];
    public bool IsStatic { get; } = isStatic;
    public bool IsReadOnlyRecord { get; init; }
    public bool IsReadOnlyStruct { get; init; }
    public bool IsRefLike { get; init; }
    public bool IsReadOnly => IsReadOnlyStruct || IsReadOnlyRecord;
    public bool HasSequentialNativeLayout { get; internal set; }
    public SourceLocation Location { get; } = location;
    public IReadOnlyList<FieldSymbol> Fields { get; internal set; } = [];
    public FunctionSymbol? Disposer { get; internal set; }
    public override bool IsCopy => Disposer is null && IsStruct && Fields.All(f => f.Type.IsCopy);
    public override bool HasDefaultValue => IsStruct && !IsRefLike && Fields.All(f => f.Type.HasDefaultValue);
    public override string ToString() => FullName;
}

public sealed class EnumTypeSymbol(string name, string fullName, TypeSymbol underlyingType,
    string? owner, bool isAccessibleOutsideType, SourceLocation location) : TypeSymbol(name)
{
    public string FullName { get; } = fullName;
    public TypeSymbol UnderlyingType { get; } = underlyingType;
    public string? Owner { get; } = owner;
    public bool IsAccessibleOutsideType { get; } = isAccessibleOutsideType;
    public SourceLocation Location { get; } = location;
    public IReadOnlyList<EnumMemberSymbol> Members { get; internal set; } = [];
    public override string ToString() => FullName;
}

public sealed class EnumMemberSymbol(string name, EnumTypeSymbol declaringType, SourceLocation location)
{
    public string Name { get; } = name;
    public EnumTypeSymbol DeclaringType { get; } = declaringType;
    public SourceLocation Location { get; } = location;
    public long Value { get; internal set; }
}

public sealed record FieldSymbol(int Index, string Name, TypeSymbol Type, NamedTypeSymbol DeclaringType,
    bool IsAccessibleOutsideType, SourceLocation Location, bool IsInitOnlyProperty = false, bool IsReadOnly = false)
{
    public bool HasSetter { get; init; }
    public bool HasInitSetter { get; init; }
    public bool IsSetterAccessibleOutsideType { get; init; }
    public bool IsAutoProperty => IsInitOnlyProperty || HasSetter || HasInitSetter;
}

public sealed class StringTypeSymbol() : TypeSymbol("string")
{
    public override bool IsCopy => false;
}

public sealed class DelegateTypeSymbol(string name, string fullName) : TypeSymbol(name)
{
    public string FullName { get; } = fullName;
    public FunctionSymbol Invoke { get; internal set; } = null!;
    public IReadOnlyList<TypeSymbol> TypeArguments { get; init; } = [];
    internal bool IsBuiltin { get; init; }
    internal bool IsPredicate { get; init; }
    internal bool IsConverter { get; init; }
    internal bool IsComparison { get; init; }
    internal bool IsSynthesized { get; init; }
    internal IReadOnlyList<HirExpression?> ParameterDefaults { get; init; } = [];
    internal DelegateTypeSymbol? GenericDefinition { get; init; }
    internal string? Owner { get; init; }
    internal bool IsAccessibleOutsideOwner { get; init; }
    public override bool HasDefaultValue => false;
    public override string ToString() => FullName;
}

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

public sealed class VariantTypeSymbol(int id, TypeSymbol valueType, TypeSymbol? errorType, bool isNullable = false)
    : TypeSymbol(isNullable ? $"{valueType}?" : errorType is null ? $"Option<{valueType}>" : $"Result<{valueType},{errorType}>")
{
    public int Id { get; } = id;
    public TypeSymbol ValueType { get; } = valueType;
    public TypeSymbol? ErrorType { get; } = errorType;
    public bool IsNullable { get; } = isNullable;
    public bool IsOption => ErrorType is null;
    public bool UsesNullNiche => IsOption && ValueType is (DelegateTypeSymbol or NamedTypeSymbol { IsStruct: false, IsStatic: false });
    public override bool IsCopy
    {
        get
        {
            // Deeply nested Option constructors already consume binder stack space.
            // Skip their single payload iteratively before checking the terminal type.
            TypeSymbol value = ValueType;
            while (value is VariantTypeSymbol { ErrorType: null } option) value = option.ValueType;
            return value.IsCopy && (ErrorType?.IsCopy ?? true);
        }
    }
    public override bool HasDefaultValue => IsOption;
}

internal static class TypeClosure
{
    public static IReadOnlyList<TypeSymbol> Expand(IEnumerable<TypeSymbol> roots)
    {
        // Keep direct roots first, preserving helper numbering in existing modules.
        var result = roots.Distinct().ToList();
        var seen = result.ToHashSet();
        for (var i = 0; i < result.Count; i++)
        {
            IEnumerable<TypeSymbol> children = result[i] switch
            {
                NamedTypeSymbol named => named.Fields.Select(f => f.Type),
                DelegateTypeSymbol callable => callable.Invoke.Parameters.Select(p => p.Type).Append(callable.Invoke.ReturnType).Where(t => t != TypeSymbol.Void),
                SequenceTypeSymbol sequence => [sequence.ElementType],
                IteratorTypeSymbol iterator => [iterator.ElementType],
                VariantTypeSymbol variant => variant.ErrorType is { } error ? [variant.ValueType, error] : [variant.ValueType],
                _ => []
            };
            foreach (var child in children) if (seen.Add(child)) result.Add(child);
        }
        return result;
    }
}

// Invalid scalar representations guaranteed by the language, never padding bytes.
public sealed record ValueNiche(int Offset, int Bytes, int Value, int Count);
public sealed record VariantNiche(int DataTag, ValueNiche Scalar, int OtherOffset);
public sealed record VariantLayout(int TailBytes, int PayloadOffset, int PayloadSize, int Alignment, VariantNiche? Niche = null);
public sealed record FieldLayout(FieldSymbol Field, int Offset);
public sealed record TypeLayout(int Size, int Alignment, IReadOnlyList<FieldLayout> Fields, ValueNiche? Niche = null);

// Current target is Windows x64. No packing, explicit layout or field reordering is implied.
public static class TargetLayout
{
    public static TypeLayout Get(TypeSymbol type) => Get(type, []);

    private static TypeLayout Get(TypeSymbol type, HashSet<NamedTypeSymbol> active)
    {
        if (type is VariantTypeSymbol variant)
        {
            var payload = GetVariant(variant, active);
            var available = payload.Niche?.Scalar;
            var remaining = available is { Count: > 1 }
                ? available with { Value = available.Value + 1, Count = available.Count - 1 } : null;
            return new(checked(payload.PayloadOffset + payload.PayloadSize), payload.Alignment, [],
                payload.Niche is null ? new(0, 1, variant.IsOption ? 2 : 3, variant.IsOption ? 254 : 253) : remaining);
        }
        // C# enums permit every underlying bit pattern, including unnamed values.
        if (type is EnumTypeSymbol enumeration) return Get(enumeration.UnderlyingType, active);
        if (type == TypeSymbol.Int || type == TypeSymbol.UInt || type == TypeSymbol.Float) return new(4, 4, []);
        if (IntegerTypes.Is64(type) || type == TypeSymbol.Double) return new(8, 8, []);
        if (type == TypeSymbol.Byte || type == TypeSymbol.SByte) return new(1, 1, []);
        if (type == TypeSymbol.Char || type == TypeSymbol.Short || type == TypeSymbol.UShort) return new(2, 2, []);
        if (type == TypeSymbol.Bool) return new(1, 1, [], new(0, 1, 2, 254));
        if (type is DelegateTypeSymbol) return new(8, 8, [], new(0, 8, 0, 1));
        if (type is SequenceTypeSymbol or IteratorTypeSymbol or StringTypeSymbol) return new(16, 8, []);
        if (type is NamedTypeSymbol { IsInterface: true }) throw new ArgumentException("静态接口契约没有值布局。", nameof(type));
        if (type is NamedTypeSymbol { IsStruct: false, IsStatic: false }) return new(8, 8, [], new(0, 8, 0, 1));
        if (type is NamedTypeSymbol { IsStruct: true } named) return Aggregate(named, active);
        throw new ArgumentException($"类型 {type} 没有值布局。", nameof(type));
    }

    public static TypeLayout GetObjectPayload(NamedTypeSymbol type)
    {
        if (type.IsStruct || type.IsStatic || type.IsInterface) throw new ArgumentException("需要非静态 class。", nameof(type));
        return Aggregate(type, []);
    }

    public static VariantLayout GetVariant(VariantTypeSymbol type) => GetVariant(type, []);

    private static VariantLayout GetVariant(VariantTypeSymbol type, HashSet<NamedTypeSymbol> active)
    {
        var value = Get(type.ValueType, active);
        var error = type.ErrorType is { } arm ? Get(arm, active) : new TypeLayout(0, 1, []);
        var alignment = Math.Max(value.Alignment, error.Alignment);
        var size = Align(Math.Max(value.Size, error.Size), alignment);
        // The other arm must fit wholly before or after the discriminant scalar.
        // A byte carrier preserves every arm's bits, including inactive bool niches.
        var niche = Fit(value, error, 1) ?? (type.IsOption ? null : Fit(error, value, 2));
        return new(Math.Max(0, size - alignment), niche is null ? Align(1, alignment) : 0, size, alignment, niche);

        VariantNiche? Fit(TypeLayout data, TypeLayout other, int tag)
        {
            if (data.Niche is not { } scalar) return null;
            var offset = other.Size <= scalar.Offset ? 0 : Align(scalar.Offset + scalar.Bytes, other.Alignment);
            return offset <= size - other.Size ? new(tag, scalar, offset) : null;
        }
    }

    private static TypeLayout Aggregate(NamedTypeSymbol type, HashSet<NamedTypeSymbol> active)
    {
        if (!active.Add(type)) throw new ArgumentException($"类型 {type} 包含递归的内嵌布局。");
        try
        {
            var size = 0;
            var alignment = 1;
            var fields = new List<FieldLayout>();
            ValueNiche? niche = null;
            foreach (var field in type.Fields)
            {
                var layout = Get(field.Type, active);
                size = Align(size, layout.Alignment);
                fields.Add(new(field, size));
                if (layout.Niche is { } scalar && (niche is null || scalar.Count > niche.Count))
                    niche = scalar with { Offset = checked(size + scalar.Offset) };
                size = checked(size + layout.Size);
                alignment = Math.Max(alignment, layout.Alignment);
            }
            return new(Math.Max(type.IsStruct ? 0 : 1, Align(size, alignment)), alignment, fields, niche);
        }
        finally { active.Remove(type); }
    }

    private static int Align(int value, int alignment) => checked((value + alignment - 1) / alignment * alignment);
}
