using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirStatement BindSwitchStatement(SwitchStatementSyntax syntax)
        {
            var input = BindExpression(syntax.Expression);
            IReadOnlyDictionary<ExpressionSyntax, int>? stringLabels = null;
            if (input.Type == TypeSymbol.String)
                input = BindStringDiscriminant(input, syntax.Sections.SelectMany(section => section.Labels)
                    .OfType<CaseSwitchLabelSyntax>().Select(label => label.Value), out stringLabels);
            if (!IsScalar(input.Type))
                diagnostics.Report("SHP3020", "当前 switch 语句的选择值必须为 int、byte、char、bool 或枚举。", syntax.Expression);
            var sections = new List<HirSwitchSection>();
            var constants = new HashSet<int>();
            var hasDefault = false;
            scope = new(scope);
            switchDepth++;
            foreach (var section in syntax.Sections)
            {
                var matches = new List<ScalarPatternRange>();
                var isDefault = false;
                foreach (var label in section.Labels)
                {
                    if (label is DefaultSwitchLabelSyntax)
                    {
                        if (hasDefault) diagnostics.Report("SHP3025", "switch 语句不能重复声明 default 标签。", label);
                        hasDefault = isDefault = true;
                    }
                    else if (label is CaseSwitchLabelSyntax constant)
                    {
                        if (stringLabels is not null)
                        {
                            if (stringLabels.TryGetValue(constant.Value, out var code))
                            {
                                if (!constants.Add(code)) diagnostics.Report("SHP3025", "switch 语句不能重复声明相同内容的字符串 case 标签。", label);
                                matches.Add(new(code, code));
                            }
                        }
                        else if (Constant(constant.Value) is not { } value || !PatternConstantFits(value, input.Type))
                            diagnostics.Report("SHP3020", "case 需要可转换到选择值类型的有效编译期常量；常量运算默认检查溢出。", constant);
                        else
                        {
                            if (!constants.Add(value.Value)) diagnostics.Report("SHP3025", "switch 语句不能重复声明相同值的 case 标签。", label);
                            matches.Add(new(value.Value, value.Value));
                        }
                    }
                    else diagnostics.Report("SHP3025", "switch 语句的模式标签和 when 守卫尚未开放。", label);
                }
                // C# shares the switch declaration space across sections. Until that
                // lifetime model is supported, require explicit blocks for locals.
                foreach (var local in section.Statements.OfType<LocalDeclarationStatementSyntax>())
                    diagnostics.Report("SHP3025", "switch 分支中的局部声明需要显式大括号；跨分支局部作用域尚未开放。", local);
                scope = new(scope);
                var body = new HirBlock(section.Statements.Select(BindStatement).ToArray(), SourceLocation.At(section));
                PopScope();
                sections.Add(new(matches, isDefault, body));
            }
            switchDepth--;
            PopScope();
            var exhaustive = hasDefault || ScalarPatterns.Except([ScalarDomain(input.Type)],
                sections.SelectMany(s => s.Matches).ToArray()).Count == 0;
            return new HirSwitchStatement(input, sections, exhaustive, SourceLocation.At(syntax));
        }
    }
}
