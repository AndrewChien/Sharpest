using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression BindTupleAssignment(AssignmentExpressionSyntax syntax, TupleExpressionSyntax pattern)
        {
            var location = SourceLocation.At(syntax);
            if (!syntax.IsKind(SyntaxKind.SimpleAssignmentExpression) || pattern.DescendantNodes().OfType<DeclarationExpressionSyntax>().Any())
            {
                diagnostics.Report("SHP3052", "赋值解构需要简单赋值与已有目标；已有目标和新声明混用尚未开放。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            var places = new Dictionary<ExpressionSyntax, HirExpression?>();
            BindTargets(pattern);
            var input = ExpandDeconstruction(BindInput(pattern, syntax.Right), pattern);
            var snapshot = new VariableSymbol(frontend.nextVariable++, "<deconstruct>", input.Type, location);
            var targets = new List<HirExpression?>();
            var values = new List<HirDeclare>();
            var result = BuildResult(pattern, new HirVariable(snapshot, location));
            if (!result.Type.IsCopy && !IsDiscarded(syntax))
                diagnostics.Report("SHP3052", "拥有值解构赋值只能丢弃表达式结果；不能隐式复制已存入各目标的拥有值。", syntax);
            return new HirTupleAssignment(targets, new HirDeclare(snapshot, input, location), values, result, location);

            void BindTargets(TupleExpressionSyntax tuple)
            {
                foreach (var argument in tuple.Arguments)
                {
                    var expression = argument.Expression;
                    if (argument.NameColon is not null) diagnostics.Report("SHP3052", "解构目标不能带元素名称。", argument);
                    if (expression is TupleExpressionSyntax nested) { BindTargets(nested); continue; }
                    if (expression is IdentifierNameSyntax { Identifier.ValueText: "_" } discard && scope.Lookup("_") is null &&
                        ImplicitField("_") is null && frontend.FindMemberConstant("_", function.Container, discard) is null)
                    {
                        scope.NonlocalUses.Add("_");
                        places.Add(expression, null);
                        continue;
                    }
                    var target = BindPlace(expression);
                    if (target.Type.IsBorrowedValue) diagnostics.Report("SHP3013", "赋值解构不能重新绑定借用值句柄。", expression);
                    places.Add(expression, target);
                }
            }

            HirExpression BindInput(ExpressionSyntax left, ExpressionSyntax right)
            {
                if (left is TupleExpressionSyntax tuple && right is TupleExpressionSyntax literal && tuple.Arguments.Count == literal.Arguments.Count)
                {
                    var elements = tuple.Arguments.Zip(literal.Arguments).Select(p => BindInput(p.First.Expression, p.Second.Expression)).ToArray();
                    if (elements.Any(e => e.Type.IsBorrowedValue || e.Type == TypeSymbol.Void))
                        diagnostics.Report("SHP3052", "元组不能存储 void、借用视图或 ref struct。", right);
                    var type = frontend.TupleOf(elements.Select(e => e.Type).ToArray(), frontend.TupleNames(literal), location);
                    return new HirNewStruct(type, elements.Select((e, i) => new HirFieldInitializer(type.Fields[i], e)).ToArray(), location);
                }
                return BindExpression(right, places.GetValueOrDefault(left)?.Type);
            }

            HirNewStruct BuildResult(TupleExpressionSyntax tuple, HirExpression value)
            {
                if (value.Type is not NamedTypeSymbol { IsTuple: true } type || type.Fields.Count != tuple.Arguments.Count)
                {
                    diagnostics.Report("SHP3052", "赋值解构需要数量一致的元组或 Deconstruct 展开结果。", tuple);
                    var invalid = frontend.TupleOf([TypeSymbol.Int, TypeSymbol.Int], [null, null], location);
                    return new HirNewStruct(invalid, [], location);
                }
                var elements = new List<HirExpression>();
                for (var i = 0; i < tuple.Arguments.Count; i++)
                {
                    var expression = tuple.Arguments[i].Expression;
                    var field = new HirField(value, type.Fields[i], location);
                    if (expression is TupleExpressionSyntax nested) { elements.Add(BuildResult(nested, field)); continue; }
                    var target = places[expression];
                    var converted = target is null ? field : ConvertExpression(field, syntax.Right, target.Type);
                    if (target is not null) RequireType(converted, target.Type, expression);
                    var variable = new VariableSymbol(frontend.nextVariable++, "<element>", converted.Type, location);
                    targets.Add(target);
                    values.Add(new HirDeclare(variable, converted, location));
                    elements.Add(new HirVariable(variable, location));
                }
                var resultNames = frontend.TupleNames(tuple).ToArray();
                for (var i = 0; i < resultNames.Length; i++)
                    if (tuple.Arguments[i].Expression is not TupleExpressionSyntax && places[tuple.Arguments[i].Expression] is null)
                        resultNames[i] = null;
                var resultType = frontend.TupleOf(elements.Select(e => e.Type).ToArray(), resultNames, location);
                return new HirNewStruct(resultType, elements.Select((e, i) => new HirFieldInitializer(resultType.Fields[i], e)).ToArray(), location);
            }
        }

        private static bool IsDiscarded(ExpressionSyntax expression)
        {
            while (expression.Parent is ParenthesizedExpressionSyntax parent) expression = parent;
            return expression.Parent is ExpressionStatementSyntax || expression.Parent is ForStatementSyntax loop &&
                (loop.Initializers.Contains(expression) || loop.Incrementors.Contains(expression));
        }
    }
}
