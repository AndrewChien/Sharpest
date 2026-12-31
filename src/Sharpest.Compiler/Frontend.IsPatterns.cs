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
            if (input.Type is VariantTypeSymbol { IsNullable: true }) return BindNullPattern(syntax, input);
            var location = SourceLocation.At(syntax);
            if (!IsScalar(input.Type) && input.Type != TypeSymbol.String)
            {
                diagnostics.Report("SHP3020", "is 模式判断支持 int、byte、char、bool、枚举、string 及已有可空检查。", syntax.Expression);
                return new HirConstant(0, TypeSymbol.Bool, location);
            }
            if (syntax.Pattern.DescendantNodesAndSelf().OfType<SingleVariableDesignationSyntax>().Any())
            {
                diagnostics.Report("SHP3020", "is 模式变量捕获的条件作用域尚未开放；请使用 switch 表达式。", syntax.Pattern);
                return new HirConstant(0, TypeSymbol.Bool, location);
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

        private HirExpression BindIsType(BinaryExpressionSyntax syntax)
        {
            var input = BindExpression(syntax.Left);
            var location = SourceLocation.At(syntax);
            // An unparenthesized name may denote a type or a constant. C# gives
            // a resolvable type precedence, even over a same-named local constant.
            var target = syntax.Right is PredefinedTypeSyntax primitive
                ? frontend.BindType(primitive, false, function.Container)
                : frontend.ResolveType(syntax.Right.ToString(), function.Container, syntax.Right);
            if (target is not null)
            {
                if (target is EnumTypeSymbol enumeration) frontend.CheckEnumAccess(enumeration, function.Container, syntax.Right);
                if ((!IsScalar(input.Type) && input.Type != TypeSymbol.String) || (!IsScalar(target) && target != TypeSymbol.String))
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
            if (constant is HirConstant scalar && IsScalar(input.Type) && PatternConstantFits(scalar, input.Type))
                return PatternTest(input, [new(scalar.Value, scalar.Value)], [ScalarDomain(input.Type)], location);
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
