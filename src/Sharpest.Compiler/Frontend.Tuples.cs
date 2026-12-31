using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed record TupleKey(IReadOnlyList<TypeSymbol> Elements, IReadOnlyList<string?> Names);
    private sealed class TupleKeyComparer : IEqualityComparer<TupleKey>
    {
        public bool Equals(TupleKey? left, TupleKey? right) => left is not null && right is not null &&
            left.Elements.SequenceEqual(right.Elements) && left.Names.SequenceEqual(right.Names);
        public int GetHashCode(TupleKey key)
        {
            var hash = new HashCode();
            foreach (var type in key.Elements) hash.Add(type);
            foreach (var name in key.Names) hash.Add(name);
            return hash.ToHashCode();
        }
    }
    private readonly Dictionary<TupleKey, NamedTypeSymbol> tuples = new(new TupleKeyComparer());

    private NamedTypeSymbol TupleOf(IReadOnlyList<TypeSymbol> elements, IReadOnlyList<string?> names, SourceLocation location)
    {
        var key = new TupleKey(elements, names);
        if (tuples.TryGetValue(key, out var existing)) return existing;
        var display = "(" + string.Join(", ", elements.Select((t, i) => t + (names[i] is { } name ? " " + name : ""))) + ")";
        var type = new NamedTypeSymbol(types.Count, display, display, true, false, location)
            { TupleNames = names, TypeArguments = elements };
        type.Fields = elements.Select((t, i) => new FieldSymbol(i, "Item" + (i + 1), t, type, true, location)).ToArray();
        tuples.Add(key, type);
        types.Add($"<tuple:{type.Id}>", type);
        return type;
    }

    private NamedTypeSymbol BindTupleType(TupleTypeSyntax syntax, string container)
    {
        var elements = syntax.Elements.Select(e => BindType(e.Type, false, container)).ToArray();
        if (elements.Any(t => t.IsBorrowedValue)) diagnostics.Report("SHP3052", "元组不能存储借用视图或 ref struct。", syntax);
        var names = TupleNames(syntax.Elements.Select(e => e.Identifier.ValueText is "" ? null : e.Identifier.ValueText).ToArray(),
            syntax.Elements.Select(e => !e.Identifier.IsKind(SyntaxKind.None)).ToArray(), syntax);
        return TupleOf(elements, names, SourceLocation.At(syntax));
    }

    private IReadOnlyList<string?> TupleNames(IReadOnlyList<string?> names, IReadOnlyList<bool> explicitNames, SyntaxNode syntax)
    {
        var result = names.ToArray();
        for (var i = 0; i < result.Length; i++)
        {
            if (result[i] is not { } name) continue;
            var numbered = name.StartsWith("Item", StringComparison.Ordinal) && int.TryParse(name.AsSpan(4), out var number) && name == "Item" + number;
            if (name is "Rest" or "ToString" or "Equals" or "GetHashCode" or "Deconstruct" || numbered)
            {
                if (explicitNames[i] && (!numbered || name != "Item" + (i + 1)))
                    diagnostics.Report("SHP3052", $"元组元素名 {name} 是保留名称或与位置不符。", syntax);
                result[i] = null;
            }
        }
        foreach (var group in Enumerable.Range(0, result.Length).Where(i => result[i] is not null).GroupBy(i => result[i]))
        {
            var indices = group.ToArray();
            if (indices.Length < 2) continue;
            var specified = indices.Where(i => explicitNames[i]).ToArray();
            if (specified.Length > 1) diagnostics.Report("SHP3052", $"元组元素名 {group.Key} 重复。", syntax);
            foreach (var index in indices.Where(i => !explicitNames[i])) result[index] = null;
        }
        return result;
    }

    private IReadOnlyList<string?> TupleNames(TupleExpressionSyntax syntax) => TupleNames(
        syntax.Arguments.Select(a => a.NameColon?.Name.Identifier.ValueText ?? (a.Expression switch
        {
            IdentifierNameSyntax name => name.Identifier.ValueText,
            MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
            _ => null
        })).ToArray(), syntax.Arguments.Select(a => a.NameColon is not null).ToArray(), syntax);

    private sealed partial class BodyBinder
    {
        private HirExpression BindTupleLiteral(TupleExpressionSyntax syntax, TypeSymbol? expected,
            Func<ExpressionSyntax, TypeSymbol?, HirExpression>? bindElement = null)
        {
            if (expected is VariantTypeSymbol { IsNullable: true } nullable) expected = nullable.ValueType;
            var target = expected as NamedTypeSymbol;
            if (target is not { IsTuple: true }) target = null;
            if (target is not null && target.Fields.Count != syntax.Arguments.Count)
                diagnostics.Report("SHP3052", "元组的元素数量与目标类型不一致。", syntax);
            bindElement ??= BindExpression;
            var values = syntax.Arguments.Select((a, i) => bindElement(a.Expression,
                target is not null && i < target.Fields.Count ? target.Fields[i].Type : null)).ToArray();
            var names = frontend.TupleNames(syntax);
            if (values.Any(v => v.Type.IsBorrowedValue || v.Type == TypeSymbol.Void)) diagnostics.Report("SHP3052", "元组不能存储 void、借用视图或 ref struct。", syntax);
            var type = target is not null && target.Fields.Count == values.Length ? target
                : frontend.TupleOf(values.Select(v => v.Type).ToArray(), names, SourceLocation.At(syntax));
            foreach (var pair in values.Zip(type.Fields)) RequireType(pair.First, pair.Second.Type, syntax);
            return new HirNewStruct(type, values.Select((v, i) => new HirFieldInitializer(type.Fields[i], v)).ToArray(), SourceLocation.At(syntax));
        }

        private HirExpression ConvertTuple(HirExpression input, NamedTypeSymbol target, ExpressionSyntax syntax, string path = "")
        {
            var source = (NamedTypeSymbol)input.Type;
            if (source.Fields.Count != target.Fields.Count)
            {
                diagnostics.Report("SHP3052", "元组转换需要相同的元素数量。", syntax);
                return input;
            }
            var location = SourceLocation.At(syntax);
            var snapshot = new VariableSymbol(frontend.nextVariable++, "<tuple>", input.Type, location);
            var fields = source.Fields.Select((field, i) =>
            {
                var value = ConvertExpression(new HirField(new HirVariable(snapshot, location), field, location), syntax, target.Fields[i].Type, path + "/" + i);
                RequireType(value, target.Fields[i].Type, syntax);
                return new HirFieldInitializer(target.Fields[i], value);
            }).ToArray();
            return new HirTupleConvert(input, snapshot, new HirNewStruct(target, fields, location), location);
        }

        private bool IsTupleDeclaration(ExpressionSyntax expression) => expression switch
        {
            DeclarationExpressionSyntax { Designation: ParenthesizedVariableDesignationSyntax } => true,
            TupleExpressionSyntax tuple => tuple.Arguments.Any(a => a.Expression is DeclarationExpressionSyntax || IsTupleDeclaration(a.Expression)) &&
                tuple.Arguments.All(a => a.Expression is DeclarationExpressionSyntax || IsTupleDeclaration(a.Expression) ||
                    a.Expression is IdentifierNameSyntax { Identifier.ValueText: "_" } discard && scope.Lookup("_") is null &&
                    ImplicitField("_") is null && frontend.FindMemberConstant("_", function.Container, discard) is null),
            _ => false
        };

        private HirStatement BindTupleDeclaration(AssignmentExpressionSyntax syntax)
        {
            var location = SourceLocation.At(syntax);
            if (syntax.Ancestors().TakeWhile(n => n is not BlockSyntax and not ForStatementSyntax).Any(n => n is SwitchSectionSyntax))
                diagnostics.Report("SHP3025", "switch 分支中的解构声明需要显式大括号。", syntax);
            if (!syntax.IsKind(SyntaxKind.SimpleAssignmentExpression)) diagnostics.Report("SHP3052", "解构声明需要简单赋值。", syntax);
            var input = ExpandDeconstruction(BindInput(syntax.Left, syntax.Right), syntax.Left);
            var snapshot = new VariableSymbol(frontend.nextVariable++, "<deconstruct>", input.Type, location);
            var declarations = new List<HirStatement>();
            var assignments = new List<HirStatement>();
            BindTarget(syntax.Left, new HirVariable(snapshot, location));
            return new HirBlock([.. declarations, new HirBlock([new HirDeclare(snapshot, input, location), .. assignments], location)],
                location, CreatesScope: false);

            HirExpression BindInput(ExpressionSyntax left, ExpressionSyntax right)
            {
                if (left is TupleExpressionSyntax pattern && right is TupleExpressionSyntax literal && pattern.Arguments.Count == literal.Arguments.Count)
                {
                    var values = pattern.Arguments.Zip(literal.Arguments).Select(p => BindInput(p.First.Expression, p.Second.Expression)).ToArray();
                    if (values.Any(v => v.Type.IsBorrowedValue || v.Type == TypeSymbol.Void)) diagnostics.Report("SHP3052", "元组不能存储 void、借用视图或 ref struct。", right);
                    var type = frontend.TupleOf(values.Select(v => v.Type).ToArray(), frontend.TupleNames(literal), location);
                    return new HirNewStruct(type, values.Select((v, i) => new HirFieldInitializer(type.Fields[i], v)).ToArray(), location);
                }
                var expected = left is DeclarationExpressionSyntax { Type.IsVar: false } declaration
                    ? frontend.BindType(declaration.Type, false, function.Container) : null;
                return BindExpression(right, expected);
            }

            void BindTarget(ExpressionSyntax left, HirExpression value)
            {
                if (left is DeclarationExpressionSyntax declaration)
                {
                    if (declaration.Designation is ParenthesizedVariableDesignationSyntax parent)
                        BindElements(parent.Variables, value, (part, item) => BindDesignation(part, item, declaration.Type));
                    else BindDesignation(declaration.Designation, value, declaration.Type);
                }
                else if (left is TupleExpressionSyntax tuple)
                    BindElements(tuple.Arguments, value, (part, item) => BindTarget(part.Expression, item));
                else if (left is IdentifierNameSyntax { Identifier.ValueText: "_" }) scope.NonlocalUses.Add("_");
            }

            void BindElements<T>(IReadOnlyList<T> parts, HirExpression value, Action<T, HirExpression> bind)
            {
                if (value.Type is not NamedTypeSymbol { IsTuple: true } type || type.Fields.Count != parts.Count)
                {
                    diagnostics.Report("SHP3052", "声明解构需要数量一致的元组或 Deconstruct 展开结果。", syntax);
                    return;
                }
                for (var i = 0; i < parts.Count; i++) bind(parts[i], new HirField(value, type.Fields[i], location));
            }

            void BindDesignation(VariableDesignationSyntax designation, HirExpression value, TypeSyntax typeSyntax)
            {
                if (designation is ParenthesizedVariableDesignationSyntax nested)
                {
                    BindElements(nested.Variables, value, (part, item) => BindDesignation(part, item, typeSyntax));
                    return;
                }
                if (designation is not SingleVariableDesignationSyntax name) return;
                var type = typeSyntax.IsVar ? value.Type : frontend.BindType(typeSyntax, false, function.Container);
                var identifier = name.Identifier.ValueText;
                if (scope.Declares(identifier) || scope.Descendants.Contains(identifier))
                    diagnostics.Report("SHP1003", $"局部变量 {identifier} 与当前或嵌套声明空间冲突。", name);
                if (scope.NonlocalUses.Contains(identifier)) diagnostics.Report("SHP1002", $"局部变量 {identifier} 不能在声明前使用。", name);
                var variable = new VariableSymbol(frontend.nextVariable++, identifier, type, SourceLocation.At(name));
                scope.Locals.TryAdd(identifier, variable);
                declarations.Add(new HirDeclare(variable, null, variable.Location));
                var converted = ConvertExpression(value, syntax.Right, type, "/declaration/" + name.SpanStart);
                RequireType(converted, type, syntax);
                assignments.Add(new HirExpressionStatement(new HirAssign(new HirVariable(variable, variable.Location), converted, location), location));
            }
        }
    }
}
