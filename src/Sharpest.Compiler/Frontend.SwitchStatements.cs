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
                    .OfType<CaseSwitchLabelSyntax>().Select(label => label.Value), out stringLabels);
            if (!IsScalar(input.Type))
                diagnostics.Report("SHP3020", "当前 switch 语句的选择值必须为 int、byte、char、bool 或枚举。", syntax.Expression);
            var labels = new List<(IReadOnlyList<ScalarPatternRange> Matches, bool IsDefault)>();
            var targets = new Dictionary<int, int>();
            var defaultSection = -1;
            for (var index = 0; index < syntax.Sections.Count; index++)
            {
                var section = syntax.Sections[index];
                var matches = new List<ScalarPatternRange>();
                var isDefault = false;
                foreach (var label in section.Labels)
                {
                    if (label is DefaultSwitchLabelSyntax)
                    {
                        if (defaultSection >= 0) diagnostics.Report("SHP3025", "switch 语句不能重复声明 default 标签。", label);
                        defaultSection = index;
                        isDefault = true;
                    }
                    else if (label is CaseSwitchLabelSyntax constant)
                    {
                        if (stringLabels is not null)
                        {
                            if (stringLabels.TryGetValue(constant.Value, out var code))
                            {
                                if (!targets.TryAdd(code, index)) diagnostics.Report("SHP3025", "switch 语句不能重复声明相同内容的字符串 case 标签。", label);
                                matches.Add(new(code, code));
                            }
                        }
                        else if (Constant(constant.Value) is not { } value || !PatternConstantFits(value, input.Type))
                            diagnostics.Report("SHP3020", "case 需要可转换到选择值类型的有效编译期常量；常量运算默认检查溢出。", constant);
                        else
                        {
                            if (!targets.TryAdd(value.Value, index)) diagnostics.Report("SHP3025", "switch 语句不能重复声明相同值的 case 标签。", label);
                            matches.Add(new(value.Value, value.Value));
                        }
                    }
                    else diagnostics.Report("SHP3025", "switch 语句的模式标签和 when 守卫尚未开放。", label);
                }
                labels.Add((matches, isDefault));
            }
            var strings = input is HirStringDiscriminant text
                ? text.Values.Select((value, index) => (Key: Convert.ToHexString(value.Utf8), Code: index + 1))
                    .ToDictionary(value => value.Key, value => value.Code, StringComparer.Ordinal) : null;
            switchJumps.Push(new(inputType, targets, strings, defaultSection));
            var sections = new List<HirSwitchSection>();
            scope = new(scope);
            switchDepth++;
            for (var index = 0; index < syntax.Sections.Count; index++)
            {
                var section = syntax.Sections[index];
                // C# shares the switch declaration space across sections. Until that
                // lifetime model is supported, require explicit blocks for locals.
                foreach (var local in section.Statements.OfType<LocalDeclarationStatementSyntax>())
                    diagnostics.Report("SHP3025", "switch 分支中的局部声明需要显式大括号；跨分支局部作用域尚未开放。", local);
                scope = new(scope);
                var body = new HirBlock(section.Statements.Select(BindStatement).ToArray(), SourceLocation.At(section));
                PopScope();
                sections.Add(new(labels[index].Matches, labels[index].IsDefault, body));
            }
            switchDepth--;
            PopScope();
            switchJumps.Pop();
            var exhaustive = defaultSection >= 0 || ScalarPatterns.Except([ScalarDomain(input.Type)],
                sections.SelectMany(s => s.Matches).ToArray()).Count == 0;
            return new HirSwitchStatement(input, sections, exhaustive, SourceLocation.At(syntax));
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
