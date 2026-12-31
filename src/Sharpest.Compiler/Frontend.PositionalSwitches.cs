using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private static bool IsPositionalSwitch(TypeSymbol type, IEnumerable<PatternSyntax> patterns) =>
            type is NamedTypeSymbol or TypeParameterSymbol || type is VariantTypeSymbol { IsNullable: true } &&
            patterns.Any(pattern => pattern.DescendantNodesAndSelf().OfType<RecursivePatternSyntax>().Any(item => item.PositionalPatternClause is not null));

        private static bool PreserveSwitchReceiver(HirExpression input) => input is HirVariable { Variable.Mode: ParameterMode.Value,
            Variable.IsIterationVariable: false, Type: NamedTypeSymbol { IsCopy: true, IsTuple: false } };

        private HirExpression? BindPatternGuard(WhenClauseSyntax? when)
        {
            if (when is null) return null;
            var guard = BindCondition(when.Condition);
            return Constant(when.Condition) is { Type: var type } constant && type == TypeSymbol.Bool ? constant : guard;
        }

        private HirExpression BindPositionalSwitch(SwitchExpressionSyntax syntax, HirExpression input, TypeSymbol? expectedType)
        {
            var location = SourceLocation.At(syntax);
            var snapshot = new VariableSymbol(frontend.nextVariable++, "<switch>", input.Type, location);
            var arms = new List<HirSwitchArm>();
            var coverage = new PatternCoverage(PatternDomain(input.Type));
            var resultType = expectedType;
            foreach (var arm in syntax.Arms)
            {
                scope = new(scope);
                var previous = outputLocals;
                outputLocals = [];
                var test = BindPositionalPattern(arm.Pattern, new HirVariable(snapshot, location));
                var guard = BindPatternGuard(arm.WhenClause);
                AddPatternCoverage(coverage, arm.Pattern, input.Type, test, guard);
                var value = BindExpression(arm.Expression, resultType);
                resultType ??= value.Type;
                RequireType(value, resultType, arm.Expression);
                if (value.Type.IsBorrowedValue) diagnostics.Report("SHP3013", "switch 借用值结果的动态来源合并尚未开放。", arm.Expression);
                if (value.Type == TypeSymbol.Void) diagnostics.Report("SHP1004", "switch 表达式不能返回 void。", arm.Expression);
                arms.Add(new([], [], guard, value) { Test = test, OutputLocals = outputLocals.ToArray() });
                outputLocals = previous;
                PopScope();
            }
            if (!coverage.Exhaustive)
                diagnostics.Report("SHP3021", "switch 位置分支必须覆盖所有选择值；无法证明时请增加无守卫兜底。", syntax);
            return new HirSwitch(input, snapshot, arms, resultType ?? TypeSymbol.Int, location) { PreservesCopyReceiver = PreserveSwitchReceiver(input) };
        }

        private HirStatement BindPositionalSwitchStatement(SwitchStatementSyntax syntax, HirExpression input)
        {
            var location = SourceLocation.At(syntax);
            var snapshot = new VariableSymbol(frontend.nextVariable++, "<switch>", input.Type, location);
            var fallback = -1;
            var nullSection = -1;
            for (var i = 0; i < syntax.Sections.Count; i++)
                foreach (var label in syntax.Sections[i].Labels)
                    if (label is DefaultSwitchLabelSyntax)
                    {
                        if (fallback >= 0) diagnostics.Report("SHP3025", "switch 不能重复声明 default。", label);
                        fallback = i;
                    }
                    else if (ConstantLabel(label) is { } constant && IsNull(constant))
                    {
                        if (nullSection >= 0) diagnostics.Report("SHP3025", "switch 不能重复声明 null case。", label);
                        nullSection = i;
                    }
            switchJumps.Push(new(input.Type, new Dictionary<int, int>(), null, fallback, nullSection));
            var sections = new List<HirSwitchSection>();
            var coverage = new PatternCoverage(PatternDomain(input.Type));
            scope = new(scope);
            switchDepth++;
            foreach (var section in syntax.Sections)
            {
                scope = new(scope);
                var labels = new List<HirSwitchLabel>();
                var locals = new List<VariableSymbol>();
                foreach (var label in section.Labels.Where(label => label is not DefaultSwitchLabelSyntax))
                {
                    var pattern = label switch
                    {
                        CasePatternSwitchLabelSyntax matched => matched.Pattern,
                        CaseSwitchLabelSyntax constant => Microsoft.CodeAnalysis.CSharp.SyntaxFactory.ConstantPattern(constant.Value),
                        _ => throw new InvalidOperationException()
                    };
                    var test = BindOutputLocals(() => BindPositionalPattern(pattern, new HirVariable(snapshot, location)), out var captures);
                    var guard = BindOutputLocals(() => BindPatternGuard((label as CasePatternSwitchLabelSyntax)?.WhenClause), out var outputs);
                    AddPatternCoverage(coverage, pattern, input.Type, test, guard);
                    locals.AddRange(captures);
                    locals.AddRange(outputs);
                    labels.Add(new([], [], guard) { Test = test });
                }
                foreach (var local in section.Statements.OfType<LocalDeclarationStatementSyntax>())
                    diagnostics.Report("SHP3025", "switch 分支中的局部声明需要显式大括号。", local);
                var body = new HirBlock(section.Statements.Select(BindStatement).ToArray(), SourceLocation.At(section));
                PopScope();
                sections.Add(new(labels, section.Labels.Any(label => label is DefaultSwitchLabelSyntax), body) { Locals = locals });
            }
            switchDepth--;
            PopScope();
            switchJumps.Pop();
            return new HirSwitchStatement(input, sections, fallback >= 0 || coverage.Exhaustive, location)
                { Variable = snapshot, PreservesCopyReceiver = PreserveSwitchReceiver(input) };
        }
    }
}
