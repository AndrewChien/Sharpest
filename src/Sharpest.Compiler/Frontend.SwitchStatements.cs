using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private sealed record SwitchJumpTargets(TypeSymbol InputType, IReadOnlyDictionary<Int128, int> Cases,
            IReadOnlyDictionary<string, int>? Strings, int DefaultSection, int NullSection);
        private readonly Stack<SwitchJumpTargets> switchJumps = [];

        private HirStatement BindSwitchStatement(SwitchStatementSyntax syntax)
        {
            var input = BindExpression(syntax.Expression);
            if (IsPositionalSwitch(input.Type, syntax.Sections.SelectMany(section => section.Labels)
                .OfType<CasePatternSwitchLabelSyntax>().Select(label => label.Pattern)))
                return BindPositionalSwitchStatement(syntax, input);
            var inputType = input.Type;
            var variant = inputType as VariantTypeSymbol;
            var nullable = inputType is VariantTypeSymbol { IsNullable: true } nullableType ? nullableType : null;
            IReadOnlyDictionary<ExpressionSyntax, int>? stringLabels = null;
            if (input.Type == TypeSymbol.String)
                input = BindStringDiscriminant(input, syntax.Sections.SelectMany(section => section.Labels)
                    .SelectMany(label => label switch
                    {
                        CaseSwitchLabelSyntax constant => new[] { constant.Value },
                        CasePatternSwitchLabelSyntax pattern => pattern.Pattern.DescendantNodesAndSelf()
                            .OfType<ConstantPatternSyntax>().Select(constant => constant.Expression),
                        _ => []
                    }), out stringLabels);
            if (!IsPatternScalar(input.Type) && variant is null)
                diagnostics.Report("SHP3020", "当前 switch 语句的选择值必须为标量、非空 string、显式可空值或 Option/Result。", syntax.Expression);
            var constantMatches = new Dictionary<SwitchLabelSyntax, IReadOnlyList<ScalarPatternRange>>();
            var targets = new Dictionary<Int128, int>();
            var defaultSection = -1;
            var nullSection = -1;
            for (var index = 0; index < syntax.Sections.Count; index++)
            {
                var section = syntax.Sections[index];
                foreach (var label in section.Labels)
                {
                    if (label is DefaultSwitchLabelSyntax)
                    {
                        if (defaultSection >= 0) diagnostics.Report("SHP3025", "switch 语句不能重复声明 default 标签。", label);
                        defaultSection = index;
                    }
                    else if (ConstantLabel(label) is { } expression)
                    {
                        var matches = new List<ScalarPatternRange>();
                        if (nullable is not null && IsNull(expression))
                        {
                            if (nullSection >= 0) diagnostics.Report("SHP3025", "switch 语句不能重复声明 null case 标签。", label);
                            nullSection = index;
                            matches.Add(new(0, 0));
                        }
                        else if (nullable is not null && TryNullableTypePattern(expression, nullable))
                            matches.Add(ScalarDomain(nullable.ValueType));
                        else if (stringLabels is not null)
                        {
                            if (stringLabels.TryGetValue(expression, out var code))
                            {
                                if (!targets.TryAdd(code, index)) diagnostics.Report("SHP3025", "switch 语句不能重复声明相同内容的字符串 case 标签。", label);
                                matches.Add(new(code, code));
                            }
                        }
                        else if (Constant(expression) is not { } value || !PatternConstantFits(value, nullable?.ValueType ?? input.Type))
                            diagnostics.Report("SHP3020", "case 需要可转换到选择值类型的有效编译期常量；常量运算默认检查溢出。", label);
                        else
                        {
                            if (!targets.TryAdd(ScalarPatterns.ConstantKey(value, nullable?.ValueType ?? input.Type), index)) diagnostics.Report("SHP3025", "switch 语句不能重复声明相同值的 case 标签。", label);
                            matches.Add(new(ScalarPatterns.ConstantKey(value, nullable?.ValueType ?? input.Type), ScalarPatterns.ConstantKey(value, nullable?.ValueType ?? input.Type)));
                        }
                        constantMatches.Add(label, matches);
                    }
                }
            }
            var strings = input is HirStringDiscriminant text
                ? text.Values.Select((value, index) => (Key: Convert.ToHexString(value.Utf8), Code: index + 1))
                    .ToDictionary(value => value.Key, value => value.Code, StringComparer.Ordinal) : null;
            switchJumps.Push(new(inputType, targets, strings, defaultSection, nullSection));
            var sections = new List<HirSwitchSection>();
            ScalarPatternRange[] domain = input is HirStringDiscriminant discriminant
                ? [new(0, discriminant.Values.Count)] : [ScalarDomain(nullable?.ValueType ?? input.Type)];
            IReadOnlyList<ScalarPatternRange> covered = [];
            var tags = variant is null ? [] : variant.IsOption ? new[] { 0, 1 } : new[] { 1, 2 };
            var variantCovered = tags.ToDictionary(tag => tag, _ => (IReadOnlyList<ScalarPatternRange>)[]);
            scope = new(scope);
            switchDepth++;
            for (var index = 0; index < syntax.Sections.Count; index++)
            {
                var section = syntax.Sections[index];
                scope = new(scope);
                var labels = new List<HirSwitchLabel>();
                var locals = new List<VariableSymbol>();
                foreach (var label in section.Labels.Where(label => label is not DefaultSwitchLabelSyntax))
                {
                    var bindings = new List<VariableSymbol>();
                    var variantBindings = new List<VariantPatternBinding>();
                    IReadOnlyList<VariantPatternCase> cases = [];
                    var matches = variant is not null ? [] : constantMatches.TryGetValue(label, out var constants) ? constants
                        : label is CasePatternSwitchLabelSyntax pattern
                            ? stringLabels is null ? BindScalarPattern(pattern.Pattern, input.Type, bindings, allowBinding: true)
                                : BindStringPattern(pattern.Pattern, stringLabels, domain)
                            : [];
                    if (variant is not null)
                        cases = nullable is not null && constantMatches.TryGetValue(label, out var values)
                            ? values.Count == 0 ? [] : [new(IsNull(ConstantLabel(label)!) ? 0 : 1, values)]
                            : label is CasePatternSwitchLabelSyntax variantPattern
                                ? BindVariantPattern(variantPattern.Pattern, variant, variantBindings) : [];
                    if (variant is null ? ScalarPatterns.Except(matches, covered).Count == 0
                        : cases.All(item => ScalarPatterns.Except(item.Matches, variantCovered[item.Tag]).Count == 0))
                        diagnostics.Report("SHP3022", "switch 标签不可达，模式没有剩余可匹配的选择值。", label);
                    if (variantBindings.Count(binding => !binding.Variable.Type.IsCopy) > 1 ||
                        variant is { IsCopy: false } && variantBindings.Any(binding => binding.Tag == -1) && variantBindings.Count > 1)
                        diagnostics.Report("SHP3023", "同一拥有负载不能在一个模式中绑定多个拥有者。", label);
                    foreach (var binding in variantBindings.Where(binding => binding.GuardVariable is not null))
                        scope.Locals[binding.Variable.Name] = binding.GuardVariable!;
                    var when = (label as CasePatternSwitchLabelSyntax)?.WhenClause;
                    var guard = BindOutputLocals(() => when is null ? null : BindCondition(when.Condition), out var outputs);
                    foreach (var binding in variantBindings) scope.Locals[binding.Variable.Name] = binding.Variable;
                    if (when is not null && Constant(when.Condition) is { Type: var guardType } constant && guardType == TypeSymbol.Bool)
                        guard = constant;
                    if (guard is null or HirConstant { Value: not 0 })
                    {
                        covered = ScalarPatterns.Union(covered.Concat(matches));
                        foreach (var item in cases)
                            variantCovered[item.Tag] = ScalarPatterns.Union(variantCovered[item.Tag].Concat(item.Matches));
                    }
                    locals.AddRange(bindings);
                    foreach (var binding in variantBindings)
                    {
                        locals.Add(binding.Variable);
                        if (binding.GuardVariable is not null) locals.Add(binding.GuardVariable);
                    }
                    locals.AddRange(outputs);
                    labels.Add(new(matches, bindings, guard) { VariantCases = cases, VariantBindings = variantBindings });
                }
                // C# shares the switch declaration space across sections. Until that
                // lifetime model is supported, require explicit blocks for locals.
                foreach (var local in section.Statements.OfType<LocalDeclarationStatementSyntax>())
                    diagnostics.Report("SHP3025", "switch 分支中的局部声明需要显式大括号；跨分支局部作用域尚未开放。", local);
                var body = new HirBlock(section.Statements.Select(BindStatement).ToArray(), SourceLocation.At(section));
                PopScope();
                sections.Add(new(labels, section.Labels.Any(label => label is DefaultSwitchLabelSyntax), body) { Locals = locals });
            }
            switchDepth--;
            PopScope();
            switchJumps.Pop();
            var exhaustive = defaultSection >= 0 || (variant is null ? ScalarPatterns.Except(domain, covered).Count == 0
                : tags.All(tag => ScalarPatterns.Except([VariantPatternDomain(variant, tag)], variantCovered[tag]).Count == 0));
            return new HirSwitchStatement(input, sections, exhaustive, SourceLocation.At(syntax));

        }

        private static ExpressionSyntax? ConstantLabel(SwitchLabelSyntax label)
        {
            if (label is CaseSwitchLabelSyntax constant) return constant.Value;
            if (label is not CasePatternSwitchLabelSyntax { WhenClause: null } pattern) return null;
            var value = pattern.Pattern;
            while (value is ParenthesizedPatternSyntax parentheses) value = parentheses.Pattern;
            return (value as ConstantPatternSyntax)?.Expression;
        }

        private HirStatement BindGotoCase(GotoStatementSyntax syntax)
        {
            var location = SourceLocation.At(syntax);
            if (!switchJumps.TryPeek(out var context))
            {
                diagnostics.Report("SHP1005", "goto case/default 只能用于 switch 语句内。", syntax);
                return new HirEmpty(location);
            }
            var target = context.DefaultSection;
            if (syntax.IsKind(SyntaxKind.GotoCaseStatement))
            {
                Int128 code;
                if (context.InputType is VariantTypeSymbol { IsNullable: true } && IsNull(syntax.Expression!))
                {
                    target = context.NullSection;
                    if (target < 0) diagnostics.Report("SHP3025", "最近的 switch 语句中没有对应的 null case 标签。", syntax);
                    return target < 0 ? new HirEmpty(location) : new HirGotoCase(target, location);
                }
                if (context.Strings is not null)
                {
                    if (StringConstant(syntax.Expression!) is not { } text)
                    {
                        diagnostics.Report("SHP3020", "goto case 需要有效的非空引用 UTF-8 字符串常量。", syntax);
                        return new HirEmpty(location);
                    }
                    code = context.Strings.GetValueOrDefault(Convert.ToHexString(text.Utf8), -1);
                }
                else if (Constant(syntax.Expression!) is { } value &&
                    PatternConstantFits(value, context.InputType is VariantTypeSymbol { IsNullable: true } type ? type.ValueType : context.InputType)) code = ScalarPatterns.ConstantKey(value, context.InputType is VariantTypeSymbol { IsNullable: true } nullableInput ? nullableInput.ValueType : context.InputType);
                else
                {
                    diagnostics.Report("SHP3020", "goto case 需要可转换到选择值类型的有效编译期常量。", syntax);
                    return new HirEmpty(location);
                }
                target = context.Cases.GetValueOrDefault(code, -1);
            }
            if (target < 0)
            {
                diagnostics.Report("SHP3025", "最近的 switch 语句中没有对应的 case/default 标签。", syntax);
                return new HirEmpty(location);
            }
            return new HirGotoCase(target, location);
        }
    }
}
