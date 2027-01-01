using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private static bool HasTupleDeclarations(ExpressionSyntax expression) => expression is DeclarationExpressionSyntax ||
            expression is TupleExpressionSyntax tuple && tuple.Arguments.Any(a => HasTupleDeclarations(a.Expression));

        private HirStatement BindMixedTupleDeclaration(AssignmentExpressionSyntax syntax)
        {
            if (syntax.Ancestors().TakeWhile(n => n is not BlockSyntax and not ForStatementSyntax).Any(n => n is SwitchSectionSyntax))
                diagnostics.Report("SHP3025", "switch 分支中的解构声明需要显式大括号。", syntax);
            var declarations = new List<HirStatement>();
            var value = BindTupleAssignment(syntax, (TupleExpressionSyntax)syntax.Left, declarations);
            return new HirBlock([.. declarations, new HirExpressionStatement(value, SourceLocation.At(syntax))],
                SourceLocation.At(syntax), CreatesScope: false);
        }

        private HirExpression BindTupleAssignment(AssignmentExpressionSyntax syntax, TupleExpressionSyntax pattern,
            List<HirStatement>? declarations = null)
        {
            var location = SourceLocation.At(syntax);
            if (!syntax.IsKind(SyntaxKind.SimpleAssignmentExpression) || declarations is null && HasTupleDeclarations(pattern))
            {
                diagnostics.Report("SHP3052", "解构需要简单赋值；包含新声明的混合解构须作为独立语句或 for 初始化器。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            var places = new Dictionary<SyntaxNode, HirExpression?>();
            var declaredTargets = new Dictionary<SyntaxNode, (VariableDesignationSyntax Name, TypeSyntax Type)>();
            BindTargets(pattern);
            var input = ExpandDeconstruction(BindInput(pattern, syntax.Right), pattern);
            var snapshot = new VariableSymbol(frontend.nextVariable++, "<deconstruct>", input.Type, location);
            var targets = new List<HirExpression?>();
            var values = new List<HirDeclare>();
            var result = BuildResult(pattern, new HirVariable(snapshot, location));
            if (!result.Type.IsCopy && !IsDiscarded(syntax))
                diagnostics.Report("SHP3052", "拥有值解构赋值只能丢弃表达式结果；不能隐式复制已存入各目标的拥有值。", syntax);
            return new HirTupleAssignment(targets, new HirDeclare(snapshot, input, location), values, result, location);

            void BindTargets(SyntaxNode node, TypeSyntax? declaredType = null)
            {
                if (node is DeclarationExpressionSyntax declaration) declaredType = declaration.Type;
                if (DeconstructionParts(node) is { } parts)
                {
                    if (node is TupleExpressionSyntax tuple)
                        foreach (var argument in tuple.Arguments.Where(a => a.NameColon is not null))
                            diagnostics.Report("SHP3052", "解构目标不能带元素名称。", argument);
                    foreach (var part in parts) BindTargets(part, declaredType);
                    return;
                }
                if (declaredType is not null)
                {
                    var name = node is DeclarationExpressionSyntax leaf ? leaf.Designation : (VariableDesignationSyntax)node;
                    declaredTargets.Add(node, (name, declaredType));
                    places.Add(node, null);
                    return;
                }
                var expression = (ExpressionSyntax)node;
                if (expression is IdentifierNameSyntax { Identifier.ValueText: "_" } discard && scope.Lookup("_") is null &&
                    ImplicitField("_") is null && frontend.FindMemberConstant("_", function.Container, discard) is null)
                {
                    scope.NonlocalUses.Add("_");
                    places.Add(expression, null);
                    return;
                }
                var target = BindPlace(expression);
                if (target.Type.IsBorrowedValue) diagnostics.Report("SHP3013", "赋值解构不能重新绑定借用值句柄。", expression);
                places.Add(expression, target);
            }

            HirExpression BindInput(SyntaxNode left, ExpressionSyntax right)
            {
                if (DeconstructionParts(left) is { } parts && right is TupleExpressionSyntax literal && parts.Count == literal.Arguments.Count)
                {
                    var elements = parts.Zip(literal.Arguments).Select(p => BindInput(p.First, p.Second.Expression)).ToArray();
                    if (elements.Any(e => e.Type.IsBorrowedValue || e.Type == TypeSymbol.Void))
                        diagnostics.Report("SHP3052", "元组不能存储 void、借用视图或 ref struct。", right);
                    var type = frontend.TupleOf(elements.Select(e => e.Type).ToArray(), frontend.TupleNames(literal), location);
                    return new HirNewStruct(type, elements.Select((e, i) => new HirFieldInitializer(type.Fields[i], e)).ToArray(), location);
                }
                var expected = declaredTargets.TryGetValue(left, out var declared) && !declared.Type.IsVar
                    ? frontend.BindType(declared.Type, false, function.Container) : places.GetValueOrDefault(left)?.Type;
                return BindExpression(right, expected);
            }

            HirNewStruct BuildResult(SyntaxNode patternNode, HirExpression value, string path = "")
            {
                var parts = DeconstructionParts(patternNode)!;
                if (value.Type is not NamedTypeSymbol { IsTuple: true } type || type.Fields.Count != parts.Count)
                {
                    diagnostics.Report("SHP3052", "赋值解构需要数量一致的元组或 Deconstruct 展开结果。", patternNode);
                    var invalid = frontend.TupleOf([TypeSymbol.Int, TypeSymbol.Int], [null, null], location);
                    return new HirNewStruct(invalid, [], location);
                }
                var elements = new List<HirExpression>();
                for (var i = 0; i < parts.Count; i++)
                {
                    var expression = parts[i];
                    var field = new HirField(value, type.Fields[i], location);
                    if (DeconstructionParts(expression) is not null) { elements.Add(BuildResult(expression, field, path + "/" + i)); continue; }
                    var target = places[expression];
                    var targetType = target?.Type;
                    if (declaredTargets.TryGetValue(expression, out var declared))
                    {
                        targetType = declared.Type.IsVar ? field.Type : frontend.BindType(declared.Type, false, function.Container);
                        if (declared.Name is SingleVariableDesignationSyntax name)
                        {
                            var identifier = name.Identifier.ValueText;
                            if (scope.Declares(identifier) || scope.Descendants.Contains(identifier))
                                diagnostics.Report("SHP1003", $"局部变量 {identifier} 与当前或嵌套声明空间冲突。", name);
                            if (scope.NonlocalUses.Contains(identifier)) diagnostics.Report("SHP1002", $"局部变量 {identifier} 不能在声明前使用。", name);
                            var local = new VariableSymbol(frontend.nextVariable++, identifier, targetType, SourceLocation.At(name));
                            scope.Locals.TryAdd(identifier, local);
                            declarations!.Add(new HirDeclare(local, null, local.Location));
                            target = places[expression] = new HirVariable(local, local.Location);
                        }
                    }
                    var converted = targetType is null ? field : ConvertExpression(field, syntax.Right, targetType, path + "/" + i);
                    if (targetType is not null) RequireType(converted, targetType, expression);
                    var variable = new VariableSymbol(frontend.nextVariable++, "<element>", converted.Type, location);
                    if (target is HirPropertyTarget property)
                    {
                        var receiver = property.Receiver is null ? null : new VariableSymbol(frontend.nextVariable++,
                            "<receiver>", property.Receiver.Type, location, ParameterMode.Ref);
                        var indices = property.Indices.Select(index => new HirDeclare(
                            new VariableSymbol(frontend.nextVariable++, "<index>", index.Type, location), index, location)).ToArray();
                        var arguments = new List<HirExpression>();
                        if (receiver is not null) arguments.Add(new HirBorrowArgument(new HirVariable(receiver, location), ParameterMode.Ref, location));
                        arguments.AddRange(indices.Select(index => (HirExpression)new HirVariable(index.Variable, location)));
                        arguments.Add(new HirVariable(variable, location));
                        target = new HirTuplePropertyTarget(property, receiver, indices, new HirCall(property.Setter, arguments, location), location);
                    }
                    targets.Add(target);
                    values.Add(new HirDeclare(variable, converted, location));
                    elements.Add(new HirVariable(variable, location));
                }
                var resultNames = patternNode is TupleExpressionSyntax tuple ? frontend.TupleNames(tuple).ToArray() : new string?[parts.Count];
                for (var i = 0; i < resultNames.Length; i++)
                    if (DeconstructionParts(parts[i]) is null && places[parts[i]] is null)
                        resultNames[i] = null;
                var resultType = frontend.TupleOf(elements.Select(e => e.Type).ToArray(), resultNames, location);
                return new HirNewStruct(resultType, elements.Select((e, i) => new HirFieldInitializer(resultType.Fields[i], e)).ToArray(), location);
            }
        }

        private bool IsDiscarded(ExpressionSyntax expression)
        {
            while (true)
            {
                if (expression.Parent is ParenthesizedExpressionSyntax parent) expression = parent;
                else if (expression.Parent is AssignmentExpressionSyntax assignment && assignment.Right == expression && IsDiscardAssignment(assignment))
                    expression = assignment;
                else break;
            }
            return expression.Parent is ExpressionStatementSyntax || expression.Parent is ForStatementSyntax loop &&
                (loop.Initializers.Contains(expression) || loop.Incrementors.Contains(expression)) ||
                function.ReturnType == TypeSymbol.Void && expression.Parent is ArrowExpressionClauseSyntax or AnonymousFunctionExpressionSyntax;
        }
    }
}
