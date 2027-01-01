using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression BindIsPattern(IsPatternExpressionSyntax syntax)
        {
            var input = BindExpression(syntax.Expression);
            if (UsesRecursiveQuery(input.Type, syntax.Pattern))
                return BindPositionalIsPattern(syntax, input);
            if (input.Type is VariantTypeSymbol variant) return BindVariantIsPattern(syntax, input, variant);
            var location = SourceLocation.At(syntax);
            if (!IsPatternScalar(input.Type) && input.Type != TypeSymbol.String)
            {
                diagnostics.Report("SHP3020", "is 模式判断支持已开放的数值、bool、枚举、string、显式可空值及 Option/Result。", syntax.Expression);
                return new HirConstant(0, TypeSymbol.Bool, location);
            }
            if (syntax.Pattern.DescendantNodesAndSelf().OfType<SingleVariableDesignationSyntax>().Any())
            {
                if (!IsPatternScalar(input.Type))
                {
                    diagnostics.Report("SHP3020", "is 捕获支持 Copy 标量；字符串拥有捕获尚未开放。", syntax.Pattern);
                    return new HirConstant(0, TypeSymbol.Bool, location);
                }
                return BindCapturingIsPattern(syntax, input);
            }
            ScalarPatternRange[] domain;
            IReadOnlyList<ScalarPatternRange> matches;
            if (input.Type == TypeSymbol.String)
            {
                var text = BindStringDiscriminant(input, syntax.Pattern.DescendantNodesAndSelf()
                    .OfType<ConstantPatternSyntax>().Select(pattern => pattern.Expression), out var labels);
                domain = [new(0, text.Values.Count)];
                matches = BindStringPattern(syntax.Pattern, labels, domain);
                input = text;
            }
            else
            {
                domain = [ScalarDomain(input.Type)];
                matches = BindScalarPattern(syntax.Pattern, input.Type, [], allowBinding: false);
            }
            if (matches.Count == 0)
                diagnostics.Report("SHP3022", "is 模式不能匹配输入类型的任何值。", syntax.Pattern);
            return PatternTest(input, matches, domain, location);
        }

        private HirExpression BindCapturingIsPattern(IsPatternExpressionSyntax syntax, HirExpression input)
        {
            var pattern = syntax.Pattern;
            var negated = false;
            // Leading not reverses the success edge and its assignment facts.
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
            CheckIsCaptureScope(syntax);
            var bindings = new List<VariableSymbol>();
            var matches = BindScalarPattern(pattern, input.Type, bindings, allowBinding: true);
            ScalarPatternRange[] domain = [ScalarDomain(input.Type)];
            var complement = ScalarPatterns.Except(domain, matches);
            if ((negated ? complement : matches).Count == 0)
                diagnostics.Report("SHP3022", "is 模式不能匹配输入类型的任何值。", syntax.Pattern);
            outputLocals.AddRange(bindings);
            var location = SourceLocation.At(syntax);
            HirExpression result = new HirIsPattern(input, matches, bindings, complement.Count == 0, location);
            return negated ? new HirUnary(UnaryOperator.Not, result, TypeSymbol.Bool, location) : result;
        }

        private void CheckIsCaptureScope(IsPatternExpressionSyntax syntax)
        {
            if (syntax.Ancestors().TakeWhile(node => node is not BlockSyntax and not WhileStatementSyntax and not DoStatementSyntax and
                    not ForStatementSyntax and not ForEachStatementSyntax and not SwitchExpressionArmSyntax and not WhenClauseSyntax)
                .Any(node => node is SwitchSectionSyntax))
                diagnostics.Report("SHP3025", "switch 分支中的 is 捕获声明需要显式大括号。", syntax);
            foreach (var name in syntax.Pattern.DescendantNodesAndSelf().OfType<SingleVariableDesignationSyntax>())
                if (scope.NonlocalUses.Contains(name.Identifier.ValueText))
                    diagnostics.Report("SHP1002", $"模式变量 {name.Identifier.ValueText} 不能在声明之前使用。", name);
        }

        private HirExpression BindIsType(BinaryExpressionSyntax syntax)
        {
            var input = BindExpression(syntax.Left);
            var location = SourceLocation.At(syntax);
            // An unparenthesized name may denote a type or a constant. C# gives
            // a resolvable type precedence, even over a same-named local constant.
            var target = frontend.VariantName(syntax.Right) is { } variantName ? frontend.BindVariant(variantName, function.Container)
                : syntax.Right is PredefinedTypeSyntax primitive ? frontend.BindType(primitive, false, function.Container)
                : frontend.ResolveType(syntax.Right.ToString(), function.Container, syntax.Right);
            if (input.Type is VariantTypeSymbol { IsNullable: true } nullable)
            {
                IReadOnlyList<VariantPatternCase> cases = [];
                if (target is not null)
                {
                    if (target is EnumTypeSymbol enumeration) frontend.CheckEnumAccess(enumeration, function.Container, syntax.Right);
                    if (target == nullable.ValueType) cases = [new(1, [ScalarDomain(nullable.ValueType)])];
                    else if (!IsPatternScalar(target) || !IsPatternScalar(nullable.ValueType))
                        diagnostics.Report("SHP3029", "可空 is 类型判断支持同类型负载与静态标量类型；其他引用类型测试尚未开放。", syntax.Right);
                }
                else if (IsPatternScalar(nullable.ValueType) && ResolveConstantValue(syntax.Right) is HirConstant value && PatternConstantFits(value, nullable.ValueType))
                    cases = [new(1, [new(ScalarPatterns.ConstantKey(value, nullable.ValueType), ScalarPatterns.ConstantKey(value, nullable.ValueType))])];
                else diagnostics.Report("SHP3029", "可空 is 判断需要受支持的负载类型或标量常量。", syntax.Right);
                return new HirVariantIsPattern(input, cases, [], location);
            }
            if (input.Type is VariantTypeSymbol variant)
            {
                if (target != variant)
                    diagnostics.Report("SHP3023", "Option/Result is 类型判断需要相同的整个分支值类型；负载查询请使用状态与负载属性模式。", syntax.Right);
                var tags = variant.IsOption ? new[] { 0, 1 } : new[] { 1, 2 };
                return new HirVariantIsPattern(input, tags.Select(tag => new VariantPatternCase(tag,
                    [VariantPatternDomain(variant, tag)])).ToArray(), [], location);
            }
            if (target is not null)
            {
                if (target is EnumTypeSymbol enumeration) frontend.CheckEnumAccess(enumeration, function.Container, syntax.Right);
                if ((!IsPatternScalar(input.Type) && input.Type != TypeSymbol.String) || (!IsPatternScalar(target) && target != TypeSymbol.String))
                {
                    diagnostics.Report("SHP3020", "is 类型判断支持标量与 string；引用类型测试与装箱尚未开放。", syntax.Right);
                    return new HirConstant(0, TypeSymbol.Bool, location);
                }
                var sameType = input.Type == target;
                if (input.Type == TypeSymbol.String) input = BindStringDiscriminant(input, [], out _);
                ScalarPatternRange[] domain = [input is HirStringDiscriminant ? new(0, 0) : ScalarDomain(input.Type)];
                return PatternTest(input, sameType ? domain : [], domain, location);
            }
            var constant = ResolveConstantValue(syntax.Right);
            if (constant is HirConstant scalar && IsPatternScalar(input.Type) && PatternConstantFits(scalar, input.Type))
                return PatternTest(input, [new(ScalarPatterns.ConstantKey(scalar, input.Type), ScalarPatterns.ConstantKey(scalar, input.Type))], [ScalarDomain(input.Type)], location);
            if (constant is HirStringLiteral text && input.Type == TypeSymbol.String)
                return PatternTest(new HirStringDiscriminant(input, [text],
                    frontend.functions["Sharpest.CompilerRuntime.Text.Operations.Equal"], location), [new(1, 1)], [new(0, 1)], location);
            diagnostics.Report("SHP3020", "is 判断需要受支持的类型或可转换到输入类型的编译期常量。", syntax.Right);
            return new HirConstant(0, TypeSymbol.Bool, location);
        }

        private HirSwitch PatternTest(HirExpression input, IReadOnlyList<ScalarPatternRange> matches,
            ScalarPatternRange[] domain, SourceLocation location)
        {
            var snapshot = new VariableSymbol(frontend.nextVariable++, "<is>", input.Type, location);
            var arms = new List<HirSwitchArm>();
            if (matches.Count != 0) arms.Add(new(matches, [], null, new HirConstant(1, TypeSymbol.Bool, location)));
            var remaining = ScalarPatterns.Except(domain, matches);
            if (remaining.Count != 0) arms.Add(new(remaining, [], null, new HirConstant(0, TypeSymbol.Bool, location)));
            return new(input, snapshot, arms, TypeSymbol.Bool, location);
        }
    }
}
