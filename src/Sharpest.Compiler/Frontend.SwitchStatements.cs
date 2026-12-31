using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private sealed record SwitchJumpTargets(TypeSymbol InputType, IReadOnlyDictionary<int, int> Cases,
            IReadOnlyDictionary<string, int>? Strings, int DefaultSection);
        private readonly Stack<SwitchJumpTargets> switchJumps = [];

        private HirStatement BindSwitchStatement(SwitchStatementSyntax syntax)
        {
            var input = BindExpression(syntax.Expression);
            var inputType = input.Type;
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
            if (!IsScalar(input.Type))
                diagnostics.Report("SHP3020", "当前 switch 语句的选择值必须为 int、byte、char、bool 或枚举。", syntax.Expression);
            var constantMatches = new Dictionary<SwitchLabelSyntax, IReadOnlyList<ScalarPatternRange>>();
            var targets = new Dictionary<int, int>();
            var defaultSection = -1;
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
                        if (stringLabels is not null)
                        {
                            if (stringLabels.TryGetValue(expression, out var code))
                            {
                                if (!targets.TryAdd(code, index)) diagnostics.Report("SHP3025", "switch 语句不能重复声明相同内容的字符串 case 标签。", label);
                                matches.Add(new(code, code));
                            }
                        }
                        else if (Constant(expression) is not { } value || !PatternConstantFits(value, input.Type))
                            diagnostics.Report("SHP3020", "case 需要可转换到选择值类型的有效编译期常量；常量运算默认检查溢出。", label);
                        else
                        {
                            if (!targets.TryAdd(value.Value, index)) diagnostics.Report("SHP3025", "switch 语句不能重复声明相同值的 case 标签。", label);
                            matches.Add(new(value.Value, value.Value));
                        }
                        constantMatches.Add(label, matches);
                    }
                }
            }
            var strings = input is HirStringDiscriminant text
                ? text.Values.Select((value, index) => (Key: Convert.ToHexString(value.Utf8), Code: index + 1))
                    .ToDictionary(value => value.Key, value => value.Code, StringComparer.Ordinal) : null;
            switchJumps.Push(new(inputType, targets, strings, defaultSection));
            var sections = new List<HirSwitchSection>();
            ScalarPatternRange[] domain = input is HirStringDiscriminant discriminant
                ? [new(0, discriminant.Values.Count)] : [ScalarDomain(input.Type)];
            IReadOnlyList<ScalarPatternRange> covered = [];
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
                    var matches = constantMatches.TryGetValue(label, out var constants) ? constants
                        : label is CasePatternSwitchLabelSyntax pattern
                            ? stringLabels is null ? BindScalarPattern(pattern.Pattern, input.Type, bindings, allowBinding: true)
                                : BindStringPattern(pattern.Pattern, stringLabels, domain)
                            : [];
                    if (ScalarPatterns.Except(matches, covered).Count == 0)
                        diagnostics.Report("SHP3022", "switch 标签不可达，模式没有剩余可匹配的选择值。", label);
                    var when = (label as CasePatternSwitchLabelSyntax)?.WhenClause;
                    var guard = BindOutputLocals(() => when is null ? null : BindCondition(when.Condition), out var outputs);
                    if (when is not null && Constant(when.Condition) is { Type: var guardType } constant && guardType == TypeSymbol.Bool)
                        guard = constant;
                    if (guard is null or HirConstant { Value: not 0 }) covered = ScalarPatterns.Union(covered.Concat(matches));
                    locals.AddRange(bindings);
                    locals.AddRange(outputs);
                    labels.Add(new(matches, bindings, guard));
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
            var exhaustive = defaultSection >= 0 || ScalarPatterns.Except(domain, covered).Count == 0;
            return new HirSwitchStatement(input, sections, exhaustive, SourceLocation.At(syntax));

            static ExpressionSyntax? ConstantLabel(SwitchLabelSyntax label)
            {
                if (label is CaseSwitchLabelSyntax constant) return constant.Value;
                if (label is not CasePatternSwitchLabelSyntax { WhenClause: null } pattern) return null;
                var value = pattern.Pattern;
                while (value is ParenthesizedPatternSyntax parentheses) value = parentheses.Pattern;
                return (value as ConstantPatternSyntax)?.Expression;
            }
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
                int code;
                if (context.Strings is not null)
                {
                    if (StringConstant(syntax.Expression!) is not { } text)
                    {
                        diagnostics.Report("SHP3020", "goto case 需要有效的非空引用 UTF-8 字符串常量。", syntax);
                        return new HirEmpty(location);
                    }
                    code = context.Strings.GetValueOrDefault(Convert.ToHexString(text.Utf8), -1);
                }
                else if (Constant(syntax.Expression!) is { } value && PatternConstantFits(value, context.InputType)) code = value.Value;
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
