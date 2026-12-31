using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression BindNullableIsPattern(IsPatternExpressionSyntax syntax, HirExpression input, VariantTypeSymbol type)
        {
            var pattern = syntax.Pattern;
            var negated = false;
            while (true)
            {
                if (pattern is ParenthesizedPatternSyntax parentheses) pattern = parentheses.Pattern;
                else if (pattern is UnaryPatternSyntax unary && unary.IsKind(SyntaxKind.NotPattern))
                {
                    negated = !negated;
                    pattern = unary.Pattern;
                }
                else break;
            }
            if (pattern.DescendantNodesAndSelf().OfType<SingleVariableDesignationSyntax>().Any()) CheckIsCaptureScope(syntax);
            var bindings = new List<VariantPatternBinding>();
            var cases = BindNullablePattern(pattern, type, bindings, allowOwnedCaptures: false);
            var impossible = negated ? new[] { 0, 1 }.All(tag => ScalarPatterns.Except(
                [tag == 0 ? new(0, 0) : ScalarDomain(type.ValueType)],
                cases.Where(item => item.Tag == tag).SelectMany(item => item.Matches).ToArray()).Count == 0) : cases.Count == 0;
            if (impossible)
                diagnostics.Report("SHP3022", "is 模式不能匹配输入类型的任何值。", syntax.Pattern);
            outputLocals.AddRange(bindings.Select(binding => binding.Variable));
            var location = SourceLocation.At(syntax);
            HirExpression result = new HirNullableIsPattern(input, cases, bindings, location);
            return negated ? new HirUnary(UnaryOperator.Not, result, TypeSymbol.Bool, location) : result;
        }

        private IReadOnlyList<VariantPatternCase> BindNullablePattern(PatternSyntax pattern, VariantTypeSymbol type,
            List<VariantPatternBinding> bindings, bool allowOwnedCaptures)
        {
            return Pattern(pattern, type, allowBinding: true).Where(item => item.Matches.Count != 0).ToArray();

            IReadOnlyList<ScalarPatternRange> Domain(int tag) => tag == 0 ? [new(0, 0)] : [ScalarDomain(type.ValueType)];
            IReadOnlyList<VariantPatternCase> All() => [new(0, Domain(0)), new(1, Domain(1))];
            IReadOnlyList<VariantPatternCase> Except(IReadOnlyList<VariantPatternCase> excluded) => All()
                .Select(item => new VariantPatternCase(item.Tag, ScalarPatterns.Except(item.Matches,
                    excluded.Where(exclusion => exclusion.Tag == item.Tag).SelectMany(exclusion => exclusion.Matches).ToArray())))
                .Where(item => item.Matches.Count != 0).ToArray();
            IReadOnlyList<VariantPatternCase> Combine(IReadOnlyList<VariantPatternCase> left, IReadOnlyList<VariantPatternCase> right, bool intersect) => All()
                .Select(item => new VariantPatternCase(item.Tag, intersect
                    ? ScalarPatterns.Intersect(left.Where(value => value.Tag == item.Tag).SelectMany(value => value.Matches).ToArray(),
                        right.Where(value => value.Tag == item.Tag).SelectMany(value => value.Matches).ToArray())
                    : ScalarPatterns.Union(left.Concat(right).Where(value => value.Tag == item.Tag).SelectMany(value => value.Matches))))
                .Where(item => item.Matches.Count != 0).ToArray();

            IReadOnlyList<VariantPatternCase> Pattern(PatternSyntax value, TypeSymbol inputType, bool allowBinding)
            {
                switch (value)
                {
                    case ConstantPatternSyntax constant when IsNull(constant.Expression): return [new(0, Domain(0))];
                    case ConstantPatternSyntax constant when TryNullableTypePattern(constant.Expression, type): return [new(1, Domain(1))];
                    case DiscardPatternSyntax: return All();
                    case ParenthesizedPatternSyntax parentheses: return Pattern(parentheses.Pattern, inputType, allowBinding);
                    case UnaryPatternSyntax unary when unary.IsKind(SyntaxKind.NotPattern): return Except(Pattern(unary.Pattern, inputType, false));
                    case BinaryPatternSyntax binary:
                        var and = binary.IsKind(SyntaxKind.AndPattern);
                        return Combine(Pattern(binary.Left, inputType, allowBinding && and),
                            Pattern(binary.Right, and ? Narrowed(binary.Left, inputType) : inputType, allowBinding && and), and);
                    case VarPatternSyntax capture:
                        Capture(capture.Designation, inputType, inputType == type ? -1 : 1, allowBinding);
                        return All();
                    case DeclarationPatternSyntax declaration:
                        RequirePayloadType(declaration.Type);
                        Capture(declaration.Designation, type.ValueType, 1, allowBinding);
                        return [new(1, Domain(1))];
                    case TypePatternSyntax typed:
                        RequirePayloadType(typed.Type);
                        return [new(1, Domain(1))];
                    case RecursivePatternSyntax recursive when recursive.PositionalPatternClause is null &&
                        recursive.PropertyPatternClause is { Subpatterns.Count: 0 }:
                        if (recursive.Type is not null) RequirePayloadType(recursive.Type);
                        if (recursive.Designation is not null) Capture(recursive.Designation, type.ValueType, 1, allowBinding);
                        return [new(1, Domain(1))];
                    case ConstantPatternSyntax or RelationalPatternSyntax when IsScalar(type.ValueType):
                        return [new(1, BindScalarPattern(value, type.ValueType, [], allowBinding: false))];
                    default:
                        diagnostics.Report("SHP3029", "可空匹配支持 null、标量负载、同类型／空属性／var 及逻辑模式；其他负载模式尚未开放。", value);
                        return [];
                }
            }

            TypeSymbol Narrowed(PatternSyntax value, TypeSymbol inputType) => value switch
            {
                ParenthesizedPatternSyntax parentheses => Narrowed(parentheses.Pattern, inputType),
                BinaryPatternSyntax binary when binary.IsKind(SyntaxKind.AndPattern) => Narrowed(binary.Right, Narrowed(binary.Left, inputType)),
                BinaryPatternSyntax binary => Narrowed(binary.Left, inputType) == Narrowed(binary.Right, inputType)
                    ? Narrowed(binary.Left, inputType) : inputType,
                ConstantPatternSyntax constant when !IsNull(constant.Expression) => type.ValueType,
                RelationalPatternSyntax or DeclarationPatternSyntax or TypePatternSyntax or RecursivePatternSyntax => type.ValueType,
                _ => inputType
            };

            void RequirePayloadType(TypeSyntax value)
            {
                if (frontend.BindType(value, false, function.Container) != type.ValueType)
                    diagnostics.Report("SHP3029", "可空模式的负载类型必须与底层类型相同。", value);
            }

            void Capture(VariableDesignationSyntax designation, TypeSymbol capturedType, int tag, bool allowBinding)
            {
                if (designation is DiscardDesignationSyntax) return;
                if (designation is not SingleVariableDesignationSyntax name)
                {
                    diagnostics.Report("SHP3029", "可空模式捕获需要单个变量名。", designation);
                    return;
                }
                if (!allowBinding) diagnostics.Report("SHP3020", "内部 not/or 模式中不能声明变量。", name);
                if (!capturedType.IsCopy && !allowOwnedCaptures)
                    diagnostics.Report("SHP3029", "可空 is 捕获只复制 Copy 值；拥有负载请使用显式消费式匹配。", name);
                var identifier = name.Identifier.ValueText;
                if (scope.Lookup(identifier) is not null || scope.Descendants.Contains(identifier))
                    diagnostics.Report("SHP1003", $"模式变量 {identifier} 与已有声明空间冲突。", name);
                var variable = new VariableSymbol(frontend.nextVariable++, identifier, capturedType, SourceLocation.At(name));
                scope.Locals.TryAdd(identifier, variable);
                var guard = capturedType.IsCopy || !allowOwnedCaptures ? null
                    : new VariableSymbol(frontend.nextVariable++, identifier, capturedType, variable.Location, ParameterMode.In);
                bindings.Add(new(variable, guard, tag));
            }
        }

        private bool TryNullableTypePattern(ExpressionSyntax expression, VariantTypeSymbol type)
        {
            if (expression is not (NameSyntax or MemberAccessExpressionSyntax) ||
                frontend.ResolveType(expression.ToString(), function.Container, expression) is not { } resolved) return false;
            if (resolved is EnumTypeSymbol enumeration) frontend.CheckEnumAccess(enumeration, function.Container, expression);
            if (resolved != type.ValueType)
                diagnostics.Report("SHP3029", "可空模式的负载类型必须与底层类型相同。", expression);
            return true;
        }
    }
}
