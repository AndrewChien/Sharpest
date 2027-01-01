using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly List<HirFunction> recordFunctions = [];
    private readonly Dictionary<NamedTypeSymbol, FunctionSymbol> recordEquality = [];
    private readonly Dictionary<FieldSymbol, HirExpression> recordDefaults = [];
    private readonly HashSet<NamedTypeSymbol> declaredRecords = [];
    private readonly HashSet<NamedTypeSymbol> explicitRecordDeconstructs = [];
    private bool recordMembersReady;
    private static readonly HashSet<string> RecordReservedNames = ["Equals", "GetHashCode", "Deconstruct", "ToString", "PrintMembers"];

    private void CollectRecord(RecordDeclarationSyntax syntax, string prefix)
    {
        var parts = TypeParts(syntax);
        if (parts[0] != syntax) return;
        // Keep the positional declaration's original imports, defaults and unsafe context.
        syntax = parts.OfType<RecordDeclarationSyntax>().FirstOrDefault(part => part.ParameterList is not null) ?? syntax;
        if (!syntax.ClassOrStructKeyword.IsKind(SyntaxKind.StructKeyword) || !TypeHasModifier(syntax, SyntaxKind.ReadOnlyKeyword))
        {
            diagnostics.Report("SHP3028", "当前记录支持 readonly record struct；可写记录与 record class 尚未开放。", syntax);
            return;
        }
        foreach (var part in parts)
        {
            CheckModifiers(part.Modifiers, part, SyntaxKind.PublicKeyword, SyntaxKind.InternalKeyword, SyntaxKind.ReadOnlyKeyword);
            if (part.AttributeLists.Count != 0) Unsupported(part, "记录类型属性");
            if (part.TypeParameterList is null && part.ConstraintClauses.Count != 0)
                diagnostics.Report("SHP3038", "非泛型记录不能声明类型参数约束。", part);
            if (part != syntax && part.TypeParameterList is not null)
                _ = CollectTypeParameters(part.TypeParameterList, part.ConstraintClauses);
            if (part.BaseList?.Types.Any(t => t is not SimpleBaseTypeSyntax) == true)
                Unsupported(part.BaseList, "记录接口基表不能包含构造实参");
        }
        var name = syntax.Identifier.ValueText;
        var parameters = syntax.TypeParameterList is null ? [] : CollectTypeParameters(syntax.TypeParameterList, TypeConstraints(syntax));
        var fullName = Join(prefix, name) + (parameters.Count == 0 ? "" : "<" + string.Join(",", parameters) + ">");
        var type = new NamedTypeSymbol(types.Count, name, fullName, true, false, SourceLocation.At(syntax))
            { IsReadOnlyRecord = true, TypeArguments = parameters };
        var key = Join(prefix, name) + (parameters.Count == 0 ? "" : "`" + parameters.Count);
        if (!types.TryAdd(key, type)) diagnostics.Report("SHP1003", $"重复的类型 {fullName}。", syntax);
        else
        {
            typeDeclarations.Add((type, syntax));
            if (parameters.Count != 0)
            {
                var definition = new GenericType(type, syntax, parameters);
                genericTypes.Add(type, definition); genericTypeOwners.Add(fullName, type);
                genericTypeInstances.Add(new(definition, parameters), type);
                if (TypeMembers(syntax).OfType<EnumDeclarationSyntax>().Any()) Unsupported(syntax, "泛型记录内的嵌套枚举");
            }
        }
        foreach (var nested in TypeMembers(syntax).OfType<EnumDeclarationSyntax>()) CollectEnum(nested, type.FullName, nested: true);
    }

    private static bool IsRecordToString(MethodDeclarationSyntax method) =>
        method.Identifier.ValueText == "ToString" && method.ReturnType is PredefinedTypeSyntax type && type.Keyword.IsKind(SyntaxKind.StringKeyword) &&
        method.ParameterList.Parameters.Count == 0 && method.TypeParameterList is null && method.ExplicitInterfaceSpecifier is null &&
        method.Modifiers.Count == 2 && method.Modifiers.Any(SyntaxKind.PublicKeyword) && method.Modifiers.Any(SyntaxKind.OverrideKeyword);

    private static bool CanCompareRecord(TypeSymbol type) => !ContainsTypeParameter(type) &&
        (type == TypeSymbol.String || type.IsCopy ||
        type is NamedTypeSymbol { IsStruct: true } named && named.Fields.All(field => CanCompareRecord(field.Type)));

    private void EnsureRecordEqualityInterface(NamedTypeSymbol type, SyntaxNode site)
    {
        if (!type.IsReadOnlyRecord || !type.IsCopy || !CanCompareRecord(type) ||
            types.GetValueOrDefault("System.IEquatable`1") is not NamedTypeSymbol { IsInterface: true } contract ||
            !genericTypes.TryGetValue(contract, out var definition)) return;
        var implementation = InstantiateType(definition, [type], site);
        if (!InterfaceClosure(type.Interfaces).Contains(implementation))
            type.Interfaces = [.. type.Interfaces, implementation];
    }

    private static bool ReplacesRecordMember(NamedTypeSymbol type, MethodDeclarationSyntax method,
        IReadOnlyList<VariableSymbol> parameters) => method.TypeParameterList is null && method.Identifier.ValueText switch
    {
        "Equals" => parameters.Count == 1 && parameters[0].Type == type &&
            (parameters[0].Mode == ParameterMode.Value || !type.IsCopy),
        "GetHashCode" => parameters.Count == 0,
        "ToString" => parameters.Count == 0 && !IsRecordToString(method),
        _ => false
    };

    private static bool MatchesRecordDeconstruct(NamedTypeSymbol type, MethodDeclarationSyntax method,
        IReadOnlyList<VariableSymbol> parameters) => method.Identifier.ValueText == "Deconstruct" &&
        method.TypeParameterList is null && type.Fields.Count != 0 && parameters.Count == type.Fields.Count &&
        parameters.Zip(type.Fields).All(pair => pair.First.Mode != ParameterMode.Value && pair.First.Type == pair.Second.Type);

    private void CollectRecordProperties(NamedTypeSymbol type, RecordDeclarationSyntax syntax)
    {
        var fields = new List<FieldSymbol>();
        var names = new HashSet<string>(RecordReservedNames, StringComparer.Ordinal);
        names.UnionWith(memberConstants[type].Keys);
        bool optional = false;
        foreach (var parameter in syntax.ParameterList?.Parameters ?? default)
        {
            if (parameter.AttributeLists.Count != 0 || parameter.Modifiers.Count != 0)
                Unsupported(parameter, "位置记录参数的属性或修饰符");
            if (optional && parameter.Default is null)
                diagnostics.Report("SHP3032", "必需位置参数不能跟在可选参数之后。", parameter);
            optional |= parameter.Default is not null;
            var name = parameter.Identifier.ValueText;
            if (name == type.Name || !names.Add(name)) diagnostics.Report("SHP1003", "记录属性与类型或已有成员同名。", parameter);
            var fieldType = BindType(parameter.Type!, false, type.FullName);
            if (fieldType.IsBorrowedValue) diagnostics.Report("SHP3013", "记录不能存储借用视图。", parameter);
            fields.Add(new(fields.Count, name, fieldType, type, true, SourceLocation.At(parameter), IsInitOnlyProperty: true));
        }
        var methodNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var member in TypeMembers(syntax))
        {
            if (IsConstantField(member)) continue;
            var name = member switch { MethodDeclarationSyntax method => method.Identifier.ValueText,
                EnumDeclarationSyntax enumeration => enumeration.Identifier.ValueText,
                PropertyDeclarationSyntax property => property.Identifier.ValueText, _ => null };
            if (member is OperatorDeclarationSyntax or ConversionOperatorDeclarationSyntax) continue;
            if (name is null) Unsupported(member, "位置记录中的显式字段、属性或构造函数");
            else if (member is MethodDeclarationSyntax)
            {
                if (methodNames.Add(name) && !RecordReservedNames.Contains(name) && !names.Add(name))
                    diagnostics.Report("SHP1003", "记录方法名称与属性或其他成员冲突。", member);
            }
            else if (!names.Add(name)) diagnostics.Report("SHP1003", "记录成员重复或覆盖当前合成成员。", member);
        }
        type.Fields = fields;
    }

    private FunctionSymbol RecordFunction(NamedTypeSymbol type, string name, TypeSymbol result,
        IReadOnlyList<VariableSymbol> parameters, VariableSymbol? receiver = null)
    {
        List<FunctionSymbol>? group = null;
        if (receiver is not null && !methodGroups.TryGetValue(Join(type.FullName, name), out group))
            methodGroups.Add(Join(type.FullName, name), group = []);
        var internalName = group is { Count: > 0 } ? $"<overload:{name}:{group.Count}>" : name;
        var function = new FunctionSymbol(functions.Count, internalName, type.FullName, result, parameters, type.Location,
            IsAccessibleOutsideContainer: receiver is not null) { Receiver = receiver, SourceName = name };
        functions.Add(function.FullName, function);
        if (group is not null)
        {
            group.Add(function);
            if (group.Count > 1) foreach (var member in group) member.IsOverloaded = true;
            LinkTypeMember(function, type);
        }
        return function;
    }

    private VariableSymbol RecordParameter(string name, TypeSymbol type, SourceLocation location, ParameterMode mode = ParameterMode.Value) =>
        new(nextVariable++, name, type, location, mode);

    private void DeclareRecordMembers()
    {
        recordMembersReady = true;
        for (var index = 0; index < typeDeclarations.Count; index++)
        {
            var (type, syntax) = typeDeclarations[index];
            if (!type.IsReadOnlyRecord) continue;
            BindRecordDefaults(type, (RecordDeclarationSyntax)syntax);
            DeclareRecordMembers(type);
        }
    }

    private void DeclareRecordMembers(NamedTypeSymbol type)
    {
        if (!declaredRecords.Add(type)) return;
        if (type.GenericDefinition is { } template) DeclareRecordMembers(template);
        var location = type.Location;
        var receiver = RecordParameter("this", type, location, ParameterMode.In);
        // unmanaged proves Copy, not structural equality or hashing for an opaque T.
        if (CanCompareRecord(type))
        {
            var mode = type.IsCopy ? ParameterMode.Value : ParameterMode.In;
            var left = RecordParameter("left", type, location, mode);
            var right = RecordParameter("right", type, location, mode);
            var implementation = RecordFunction(type, "<Equals>", TypeSymbol.Bool, [left, right]);
            recordEquality.Add(type, implementation);
            recordFunctions.Add(new(implementation, new([new HirReturn(RecordEqual(Value(left), Value(right)), location)], location)));

            var other = RecordParameter("other", type, location, mode);
            var equals = RecordFunction(type, "Equals", TypeSymbol.Bool, [receiver, other], receiver);
            var inputs = type.IsCopy ? new HirExpression[] { Value(receiver), Value(other) }
                : [new HirBorrowArgument(Value(receiver), ParameterMode.In, location), new HirBorrowArgument(Value(other), ParameterMode.In, location)];
            recordFunctions.Add(new(equals, new([new HirReturn(new HirCall(implementation, inputs, location), location)], location)));
            var hash = RecordFunction(type, "GetHashCode", TypeSymbol.Int, [receiver], receiver);
            recordFunctions.Add(new(hash, new([new HirReturn(RecordHash(Value(receiver)), location)], location)));
        }
        if (!type.IsCopy || type.Fields.Count == 0 || explicitRecordDeconstructs.Contains(type.GenericDefinition ?? type)) return;
        var outputs = type.Fields.Select(f => RecordParameter(f.Name, f.Type, f.Location, ParameterMode.Out)).ToArray();
        var deconstruct = RecordFunction(type, "Deconstruct", TypeSymbol.Void, [receiver, .. outputs], receiver);
        var statements = type.Fields.Select((field, index) => (HirStatement)new HirExpressionStatement(
            new HirAssign(Value(outputs[index]), new HirField(Value(receiver), field, location), location), location)).ToArray();
        recordFunctions.Add(new(deconstruct, new(statements, location)));
        static HirVariable Value(VariableSymbol variable) => new(variable, variable.Location);
    }

    private HirExpression RecordEqual(HirExpression left, HirExpression right)
    {
        var location = left.Location;
        if (left.Type == TypeSymbol.String)
            return new HirCall(functions["Sharpest.CompilerRuntime.Text.Operations.Equal"],
                [new HirBorrowArgument(left, ParameterMode.In, location), new HirBorrowArgument(right, ParameterMode.In, location)], location);
        if (left.Type is NamedTypeSymbol named)
            return named.Fields.Aggregate((HirExpression)new HirConstant(1, TypeSymbol.Bool, location), (result, field) =>
                new HirBinary(result, BinaryOperator.LogicalAnd, RecordEqual(new HirField(left, field, location),
                    new HirField(right, field, location)), TypeSymbol.Bool, location));
        if (left.Type is VariantTypeSymbol variant)
        {
            var first = new HirVariantTest(left, 1, location);
            var second = new HirVariantTest(right, 1, location);
            var sameTag = new HirBinary(first, BinaryOperator.Equal, second, TypeSymbol.Bool, location);
            var payload = RecordEqual(new HirVariantUnwrap(left, 1, location), new HirVariantUnwrap(right, 1, location));
            var alternative = variant.IsOption ? (HirExpression)new HirConstant(1, TypeSymbol.Bool, location)
                : RecordEqual(new HirVariantUnwrap(left, 2, location), new HirVariantUnwrap(right, 2, location));
            return new HirBinary(sameTag, BinaryOperator.LogicalAnd, new HirConditional(first, payload, alternative, location), TypeSymbol.Bool, location);
        }
        var equal = new HirBinary(left, BinaryOperator.Equal, right, TypeSymbol.Bool, location);
        if (NumericTypes.IsFloating(left.Type))
            return new HirBinary(equal, BinaryOperator.LogicalOr,
                new HirBinary(new HirUnary(UnaryOperator.FloatIsNaN, left, TypeSymbol.Bool, location), BinaryOperator.LogicalAnd,
                    new HirUnary(UnaryOperator.FloatIsNaN, right, TypeSymbol.Bool, location), TypeSymbol.Bool, location), TypeSymbol.Bool, location);
        return equal;
    }

    private HirExpression RecordHash(HirExpression value)
    {
        var location = value.Location;
        if (value.Type == TypeSymbol.String)
            return new HirCall(functions["Sharpest.CompilerRuntime.Text.Operations.Hash"], [new HirBorrowArgument(value, ParameterMode.In, location)], location);
        HirExpression Number(int n) => new HirConstant(n, TypeSymbol.Int, location);
        HirExpression Combine(HirExpression first, HirExpression second) => new HirBinary(
            new HirBinary(first, BinaryOperator.Multiply, Number(-1521134295), TypeSymbol.Int, location),
            BinaryOperator.Add, second, TypeSymbol.Int, location);
        if (value.Type is NamedTypeSymbol named)
        {
            var hashes = named.Fields.Select(f => RecordHash(new HirField(value, f, location))).ToArray();
            return hashes.Length == 0 ? Number(0) : hashes.Skip(1).Aggregate(hashes[0], Combine);
        }
        if (value.Type is VariantTypeSymbol variant)
            return new HirConditional(new HirVariantTest(value, 1, location), Combine(Number(1), RecordHash(new HirVariantUnwrap(value, 1, location))),
                variant.IsOption ? Number(0) : Combine(Number(2), RecordHash(new HirVariantUnwrap(value, 2, location))), location);
        if (value.Type is EnumTypeSymbol enumeration)
            value = new HirUnary(UnaryOperator.Identity, value, enumeration.UnderlyingType, location);
        if (NumericTypes.IsFloating(value.Type)) return new HirUnary(UnaryOperator.FloatHash, value, TypeSymbol.Int, location);
        if (value.Type == TypeSymbol.Bool) return new HirConditional(value, Number(1), Number(0), location);
        if (IntegerTypes.Is64(value.Type))
            return new HirUnary(UnaryOperator.ToInt32, new HirBinary(value, BinaryOperator.BitXor,
                new HirBinary(value, BinaryOperator.ShiftRight, Number(32), value.Type, location), value.Type, location), TypeSymbol.Int, location);
        if (value.Type == TypeSymbol.UInt) return new HirUnary(UnaryOperator.ToInt32, value, TypeSymbol.Int, location);
        if (IntegerTypes.IsNarrow(value.Type) && value.Type != TypeSymbol.Char)
            return new HirUnary(IntegerTypes.Widen(value.Type), value, TypeSymbol.Int, location);
        if (value.Type == TypeSymbol.Char)
        {
            var character = new HirUnary(UnaryOperator.WidenChar, value, TypeSymbol.Int, location);
            return new HirBinary(character, BinaryOperator.BitOr, new HirBinary(character, BinaryOperator.ShiftLeft, Number(16), TypeSymbol.Int, location), TypeSymbol.Int, location);
        }
        return value;
    }

    private sealed partial class BodyBinder
    {
        // Copy properties produce snapshots; owning properties expose only read access to their source.
        private static HirExpression ReadField(HirExpression receiver, FieldSymbol field, SourceLocation location)
        {
            var value = new HirField(receiver, field, location);
            return field.IsAutoProperty && field.Type.IsCopy ? new HirUnary(UnaryOperator.Identity, value, field.Type, location) : value;
        }

        private HirExpression BindRecordConstruction(NamedTypeSymbol type, ArgumentListSyntax? arguments,
            InitializerExpressionSyntax? initializer, SyntaxNode context)
        {
            var fields = new List<HirFieldInitializer>();
            var supplied = arguments?.Arguments ?? default;
            var assigned = new HashSet<int>();
            bool outOfOrder = false;
            for (int i = 0; i < supplied.Count; i++)
            {
                var argument = supplied[i];
                var field = argument.NameColon is { } name ? type.Fields.FirstOrDefault(f => f.Name == name.Name.Identifier.ValueText)
                    : i < type.Fields.Count ? type.Fields[i] : null;
                if (field is null)
                {
                    diagnostics.Report("SHP3028", "记录构造参数过多或名称不存在。", argument);
                    continue;
                }
                if (!argument.RefKindKeyword.IsKind(SyntaxKind.None) || argument.NameColon is null && outOfOrder)
                    diagnostics.Report("SHP3028", "记录构造需要按值参数；乱序命名之后不能跟位置参数。", argument);
                if (argument.NameColon is not null && field.Index != i) outOfOrder = true;
                if (!assigned.Add(field.Index)) diagnostics.Report("SHP1003", "记录构造参数重复。", argument);
                var value = BindExpression(argument.Expression, field.Type);
                RequireType(value, field.Type, argument);
                fields.Add(new(field, value));
            }
            if (supplied.Count != 0)
                foreach (var field in type.Fields.Where(f => !assigned.Contains(f.Index)))
                    if (frontend.recordDefaults.TryGetValue(field, out var fallback)) fields.Add(new(field, fallback));
                    else diagnostics.Report("SHP3028", $"位置记录构造缺少必需参数 {field.Name}。", context);
            fields.AddRange(BindRecordInitializers(type, initializer));
            if (supplied.Count == 0 && type.Fields.Any(f => !f.Type.HasDefaultValue && fields.All(v => v.Field != f)))
                diagnostics.Report("SHP3005", "该记录必须初始化没有默认值的属性，请提供位置参数或初始化器。", context);
            return new HirNewStruct(type, fields, SourceLocation.At(context));
        }

        private IReadOnlyList<HirFieldInitializer> BindRecordInitializers(NamedTypeSymbol type, InitializerExpressionSyntax? initializer)
        {
            var fields = new List<HirFieldInitializer>();
            var assigned = new HashSet<int>();
            foreach (var item in initializer?.Expressions ?? default)
            {
                if (item is not AssignmentExpressionSyntax assignment || !assignment.IsKind(SyntaxKind.SimpleAssignmentExpression) ||
                    assignment.Left is not IdentifierNameSyntax name)
                {
                    frontend.Unsupported(item, "记录初始化需要简单属性赋值");
                    continue;
                }
                var field = type.Fields.FirstOrDefault(f => f.Name == name.Identifier.ValueText);
                if (field is null)
                {
                    diagnostics.Report("SHP3003", $"记录 {type} 没有属性 {name}。", item);
                    continue;
                }
                if (!assigned.Add(field.Index))
                {
                    diagnostics.Report("SHP1003", "记录初始化属性重复。", item);
                    continue;
                }
                var value = BindExpression(assignment.Right, field.Type);
                RequireType(value, field.Type, assignment.Right);
                fields.Add(new(field, value));
            }
            return fields;
        }

        private HirExpression BindRecordWith(WithExpressionSyntax syntax)
        {
            var source = BindExpression(syntax.Expression);
            if (source.Type is not NamedTypeSymbol { IsReadOnlyRecord: true, IsCopy: true } type)
            {
                diagnostics.Report("SHP3028", "当前 with 支持 Copy 的只读位置记录。", syntax);
                return source;
            }
            var updates = BindRecordInitializers(type, syntax.Initializer);
            var location = SourceLocation.At(syntax);
            var snapshot = frontend.RecordParameter("source", type, location);
            var parameters = updates.Select(f => frontend.RecordParameter(f.Field.Name, f.Field.Type, location)).ToArray();
            var function = frontend.RecordFunction(type, "<with"+frontend.recordFunctions.Count+">", type, [snapshot, .. parameters]);
            var replacement = updates.Select((f, i) => (f.Field, Value: (HirExpression)new HirVariable(parameters[i], location))).ToDictionary(f => f.Field, f => f.Value);
            var result = new HirNewStruct(type, type.Fields.Select(f => new HirFieldInitializer(f, replacement.GetValueOrDefault(f) ??
                new HirField(new HirVariable(snapshot, location), f, location))).ToArray(), location);
            frontend.recordFunctions.Add(new(function, new([new HirReturn(result, location)], location)));
            return new HirCall(function, [source, .. updates.Select(f => f.Value)], location);
        }
    }
}
