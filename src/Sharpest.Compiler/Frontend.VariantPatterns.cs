using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private static ScalarPatternRange VariantPatternDomain(VariantTypeSymbol type, int tag) => tag == 0 ? new(0, 0)
            : ScalarDomain(tag == 1 ? type.ValueType : type.ErrorType!);

        private IReadOnlyList<VariantPatternCase> BindVariantPattern(PatternSyntax syntax, VariantTypeSymbol type,
            List<VariantPatternBinding> bindings, bool allowOwnedCaptures = true)
        {
            if (type.IsNullable) return BindNullablePattern(syntax, type, bindings, allowOwnedCaptures);
            var tags = type.IsOption ? new[] { 0, 1 } : new[] { 1, 2 };
            return Pattern(syntax, bindings, true);

            TypeSymbol PayloadType(int tag) => tag == 1 ? type.ValueType : tag == 2 ? type.ErrorType! : TypeSymbol.Int;
            IReadOnlyList<ScalarPatternRange> Domain(int tag) => [VariantPatternDomain(type, tag)];
            IReadOnlyList<VariantPatternCase> All() => tags.Select(tag => new VariantPatternCase(tag, Domain(tag))).ToArray();
            IReadOnlyList<VariantPatternCase> Combine(IReadOnlyList<VariantPatternCase> left, IReadOnlyList<VariantPatternCase> right, bool intersect) =>
                tags.Select(tag => new VariantPatternCase(tag, intersect
                    ? ScalarPatterns.Intersect(left.Where(c => c.Tag == tag).SelectMany(c => c.Matches).ToArray(), right.Where(c => c.Tag == tag).SelectMany(c => c.Matches).ToArray())
                    : ScalarPatterns.Union(left.Concat(right).Where(c => c.Tag == tag).SelectMany(c => c.Matches))))
                    .Where(c => c.Matches.Count != 0).ToArray();

            IReadOnlyList<VariantPatternCase> Pattern(PatternSyntax pattern, List<VariantPatternBinding> bindings, bool allowBinding)
            {
                switch (pattern)
                {
                    case DiscardPatternSyntax: return All();
                    case ParenthesizedPatternSyntax parentheses: return Pattern(parentheses.Pattern, bindings, allowBinding);
                    case UnaryPatternSyntax negated when negated.IsKind(SyntaxKind.NotPattern):
                        var excluded = Pattern(negated.Pattern, bindings, false);
                        return tags.Select(tag => new VariantPatternCase(tag, ScalarPatterns.Except(Domain(tag),
                            excluded.Where(c => c.Tag == tag).SelectMany(c => c.Matches).ToArray()))).Where(c => c.Matches.Count != 0).ToArray();
                    case BinaryPatternSyntax binary:
                        var and = binary.IsKind(SyntaxKind.AndPattern);
                        return Combine(Pattern(binary.Left, bindings, allowBinding && and), Pattern(binary.Right, bindings, allowBinding && and), and);
                    case VarPatternSyntax capture:
                        Capture(capture.Designation, type, -1, bindings, allowBinding);
                        return All();
                    case DeclarationPatternSyntax declaration:
                        RequirePatternType(declaration.Type, type);
                        Capture(declaration.Designation, type, -1, bindings, allowBinding);
                        return All();
                    case TypePatternSyntax typed:
                        RequirePatternType(typed.Type, type);
                        return All();
                    case RecursivePatternSyntax recursive when recursive.PositionalPatternClause is null && recursive.PropertyPatternClause is not null:
                        if (recursive.Type is not null) RequirePatternType(recursive.Type, type);
                        if (recursive.Designation is not null) Capture(recursive.Designation, type, -1, bindings, allowBinding);
                        var properties = recursive.PropertyPatternClause.Subpatterns;
                        var remaining = All();
                        var names = new HashSet<string>();
                        foreach (var property in properties)
                        {
                            var name = property.NameColon?.Name.Identifier.ValueText;
                            if (name is null || !names.Add(name))
                                diagnostics.Report("SHP3023", "属性模式需要唯一的内建属性名。", property);
                            if (name is not ("IsSome" or "IsNone" or "IsOk" or "IsErr")) continue;
                            if (type.IsOption ? name is not ("IsSome" or "IsNone") : name is not ("IsOk" or "IsErr"))
                            {
                                diagnostics.Report("SHP3023", "状态属性与 Option/Result 类型不匹配。", property);
                                continue;
                            }
                            if (property.Pattern is not ConstantPatternSyntax status || Constant(status.Expression) is not { Type: var statusType } flag || statusType != TypeSymbol.Bool)
                            {
                                diagnostics.Report("SHP3023", "活动状态属性模式需要 bool 常量。", property);
                                continue;
                            }
                            var positive = name is "IsSome" or "IsOk";
                            var tag = (flag.Value != 0) == positive ? 1 : type.IsOption ? 0 : 2;
                            remaining = remaining.Where(c => c.Tag == tag).ToArray();
                        }
                        foreach (var property in properties)
                        {
                            var name = property.NameColon?.Name.Identifier.ValueText;
                            if (name is "IsSome" or "IsNone" or "IsOk" or "IsErr") continue;
                            var tag = name == "Value" ? 1 : name == "Error" && !type.IsOption ? 2 : -1;
                            if (tag == -1 || remaining.Count != 1 || remaining[0].Tag != tag)
                            {
                                diagnostics.Report("SHP3023", "Value/Error 负载模式需要在同一属性模式中明确唯一且匹配的活动状态。", property);
                                continue;
                            }
                            var payloadType = PayloadType(tag);
                            IReadOnlyList<ScalarPatternRange> matches;
                            if (property.Pattern is ConstantPatternSyntax named && named.Expression is NameSyntax or MemberAccessExpressionSyntax &&
                                frontend.ResolveType(named.Expression.ToString(), function.Container, named.Expression) is { } resolved)
                            {
                                if (resolved is EnumTypeSymbol enumeration) frontend.CheckEnumAccess(enumeration, function.Container, named.Expression);
                                if (resolved != payloadType) diagnostics.Report("SHP3023", "模式类型必须与匹配值类型相同。", property.Pattern);
                                matches = Domain(tag);
                            }
                            else if (IsScalar(payloadType))
                            {
                                var scalarBindings = new List<VariableSymbol>();
                                matches = BindScalarPattern(property.Pattern, payloadType, scalarBindings, allowBinding);
                                bindings.AddRange(scalarBindings.Select(variable => new VariantPatternBinding(variable, null, tag)));
                            }
                            else
                            {
                                matches = Domain(tag);
                                switch (property.Pattern)
                                {
                                    case DiscardPatternSyntax: break;
                                    case VarPatternSyntax captured: Capture(captured.Designation, payloadType, tag, bindings, allowBinding); break;
                                    case DeclarationPatternSyntax declared:
                                        RequirePatternType(declared.Type, payloadType);
                                        Capture(declared.Designation, payloadType, tag, bindings, allowBinding); break;
                                    case TypePatternSyntax payloadPattern: RequirePatternType(payloadPattern.Type, payloadType); break;
                                    default: diagnostics.Report("SHP3023", "当前聚合负载模式支持丢弃或同类型绑定；嵌套属性模式尚未开放。", property.Pattern); break;
                                }
                            }
                            remaining = Combine(remaining, [new(tag, matches)], true);
                        }
                        return remaining;
                    default:
                        diagnostics.Report("SHP3023", "Option/Result 需要状态与负载属性模式、同类型捕获或逻辑组合。", pattern);
                        return [];
                }
            }

            void RequirePatternType(TypeSyntax syntax, TypeSymbol expected)
            {
                if (frontend.BindType(syntax, false, function.Container) != expected)
                    diagnostics.Report("SHP3023", "模式类型必须与匹配值类型相同。", syntax);
            }
            void Capture(VariableDesignationSyntax designation, TypeSymbol capturedType, int tag, List<VariantPatternBinding> bindings, bool allowBinding)
            {
                if (designation is DiscardDesignationSyntax) return;
                if (designation is not SingleVariableDesignationSyntax named)
                {
                    diagnostics.Report("SHP3023", "负载模式解构尚未开放。", designation);
                    return;
                }
                if (!allowBinding) diagnostics.Report("SHP3020", "not/or 模式中不能声明变量。", named);
                if (!capturedType.IsCopy && !allowOwnedCaptures)
                    diagnostics.Report("SHP3029", "Option/Result is 捕获只复制 Copy 值；拥有负载请使用显式消费式匹配。", named);
                var name = named.Identifier.ValueText;
                if (scope.Lookup(name) is not null || scope.Descendants.Contains(name))
                    diagnostics.Report("SHP1003", $"模式变量 {name} 与已有声明空间冲突。", named);
                var variable = new VariableSymbol(frontend.nextVariable++, name, capturedType, SourceLocation.At(named));
                var guardVariable = capturedType.IsCopy ? null : new VariableSymbol(frontend.nextVariable++, name, capturedType, variable.Location, ParameterMode.In);
                scope.Locals.TryAdd(name, variable);
                bindings.Add(new(variable, guardVariable, tag));
            }
        }
    }
}
