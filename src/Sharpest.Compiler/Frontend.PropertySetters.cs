using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression BindMutationExpression(ExpressionSyntax syntax)
        {
            while (syntax is ParenthesizedExpressionSyntax parent) syntax = parent.Expression;
            if (syntax is IdentifierNameSyntax name && scope.Lookup(name.Identifier.ValueText) is null &&
                ResolveConstantValue(name) is null && ImplicitField(name.Identifier.ValueText) is null)
            {
                var setter = frontend.propertySetters.GetValueOrDefault(Join(function.Container, name.Identifier.ValueText));
                setter ??= frontend.ImportedStaticValue(name.Identifier.ValueText, function.Container, name) is
                    { Owner: { } owner, Property: { } property }
                    ? frontend.propertySetters.GetValueOrDefault(Join(owner.FullName, property.Identifier.ValueText)) : null;
                if (setter is not null && setter.Parameters.Count == (setter.Receiver is null ? 1 : 2))
                {
                    scope.NonlocalUses.Add(name.Identifier.ValueText);
                    HirExpression? receiver = setter.Receiver is null || Receiver is null ? null : new HirVariable(Receiver, SourceLocation.At(name));
                    return PropertyTarget(setter, receiver, null, syntax);
                }
            }
            if (syntax is MemberAccessExpressionSyntax { Name: IdentifierNameSyntax member } access)
            {
                if (!IsValueReceiver(access.Expression))
                {
                    if (ResolveStaticConstraintMember(access, syntax, out var constrained, out _, setter: true))
                    {
                        if (constrained is null) return BindExpression(syntax);
                        RecordConstraintSetter(constrained, syntax);
                        return PropertyTarget(constrained, null, null, syntax);
                    }
                    if (frontend.ResolveType(access.Expression.ToString(), function.Container, access.Expression) is NamedTypeSymbol owner &&
                        frontend.propertySetters.GetValueOrDefault(Join(owner.FullName, member.Identifier.ValueText)) is { Receiver: null } setter)
                        return PropertyTarget(setter, null, null, syntax);
                }
                else
                {
                    var receiver = BindExpression(access.Expression);
                    if (receiver.Type is ListTypeSymbol list && member.Identifier.ValueText == "Capacity")
                        return PropertyTarget(frontend.ListCapacitySetter(list, SourceLocation.At(syntax)), receiver, null, syntax);
                    if (RebindConstraintSetter(receiver, syntax) is { } rebound) return rebound;
                    if (receiver.Type is TypeParameterSymbol parameter &&
                        frontend.ResolveConstraintSetter(parameter, member.Identifier.ValueText, syntax) is { } constrained)
                    {
                        RecordConstraintSetter(constrained, syntax);
                        return PropertyTarget(constrained, receiver, null, syntax);
                    }
                    if (receiver.Type is NamedTypeSymbol owner && !frontend.constraintCallBindings.ContainsKey(syntax) &&
                        frontend.propertySetters.GetValueOrDefault(Join(owner.FullName, member.Identifier.ValueText)) is { Receiver: not null, Parameters.Count: 2 } setter)
                        return PropertyTarget(setter, receiver, null, syntax);
                    return BindMember(receiver, access.Name, syntax);
                }
            }
            if (syntax is ElementAccessExpressionSyntax element)
            {
                var receiver = BindExpression(element.Expression);
                if (RebindConstraintSetter(receiver, element.ArgumentList, element.ArgumentList) is { } rebound) return rebound;
                if (receiver.Type is TypeParameterSymbol parameter)
                {
                    var overloads = frontend.ConstraintIndexers(parameter, element.ArgumentList);
                    if (BindIndexer(overloads, element.ArgumentList, constrained: true) is not { } selected)
                        return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(syntax));
                    if (selected.Symbol.Setter is { } constrained)
                    {
                        RecordConstraintSetter(constrained, element.ArgumentList);
                        return PropertyTarget(constrained, receiver, selected.Values, syntax, indexEvaluationOrder: selected.Order);
                    }
                    if (selected.Symbol.Getter is { } getter) RecordConstraintBinding(getter, element.ArgumentList);
                    return ReadIndexer(selected.Symbol.Getter, receiver, (selected.Values, selected.Order), syntax);
                }
                if (receiver.Type is NamedTypeSymbol owner && frontend.indexers.ContainsKey(owner) &&
                    !(frontend.IsConcreteGenericFunction(function) && frontend.constraintCallBindings.ContainsKey(element.ArgumentList)))
                {
                    if (BindIndexer(owner, element.ArgumentList) is not { } selected)
                        return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(syntax));
                    return selected.Symbol.Setter is { } setter
                        ? PropertyTarget(setter, receiver, selected.Values, syntax, indexEvaluationOrder: selected.Order)
                        : ReadIndexer(selected.Symbol.Getter, receiver, (selected.Values, selected.Order), syntax);
                }
                return BindIndex(receiver, element.ArgumentList, syntax);
            }
            return BindExpression(syntax);
        }

        private HirPropertyTarget PropertyTarget(FunctionSymbol setter, HirExpression? receiver, IReadOnlyList<HirExpression>? indices,
            SyntaxNode syntax, bool initializing = false, IReadOnlyList<int>? indexEvaluationOrder = null)
        {
            if (frontend.interfaceMethods.Contains(setter))
                diagnostics.Report("SHP3040", "静态抽象接口属性只能通过受接口约束的类型参数写入。", syntax);
            if (!setter.IsAccessibleOutsideContainer && !frontend.SameTypeDefinition(setter.Container, function.Container))
                diagnostics.Report("SHP1006", $"无法访问私有 setter {setter.FullName}。", syntax);
            if (frontend.initSetters.Contains(setter) && !initializing &&
                !(InitializationReceiver is { } current && receiver is HirVariable variable && variable.Variable == current &&
                    frontend.SameTypeDefinition(setter.Container, function.Container)))
                diagnostics.Report("SHP3051", "init 访问器只能在对象初始化器、本类型构造函数或 init 体的直接 this 目标中赋值。", syntax);
            if (setter.Receiver is not null)
            {
                if (receiver is null)
                    diagnostics.Report("SHP1004", "实例 setter 需要对象接收者。", syntax);
                else
                {
                    if (!IsBorrowPlace(receiver) && receiver.Type is not ListTypeSymbol) diagnostics.Report("SHP3004", "用户 setter 接收者需要稳定可写位置；请先保存临时值。", syntax);
                    if (IsReadOnlyPlace(receiver) || IsIterationStorage(receiver))
                        diagnostics.Report("SHP3006", "不能通过只读接收者调用 setter。", syntax);
                }
            }
            return new(setter, receiver, indices ?? [], SourceLocation.At(syntax)) { IndexEvaluationOrder = indexEvaluationOrder };
        }

        private HirExpression BindPropertyWrite(HirPropertyTarget target, AssignmentExpressionSyntax syntax, bool discardResult = false)
        {
            if (!syntax.IsKind(SyntaxKind.SimpleAssignmentExpression))
                return BindPropertyUpdate(target, syntax, local => BindAssignmentTarget(syntax, local));
            var value = BindExpression(syntax.Right, target.Type);
            RequireType(value, target.Type, syntax.Right);
            if (!target.Type.IsCopy && !discardResult && !IsDiscarded(syntax))
                diagnostics.Report("SHP3014", "拥有值已转交用户 setter；赋值结果只能丢弃，不能隐式复制。", syntax);
            var arguments = new List<HirExpression>();
            if (target.Receiver is not null) arguments.Add(new HirBorrowArgument(target.Receiver, ParameterMode.Ref, target.Location));
            arguments.AddRange(target.Indices);
            arguments.Add(value);
            var call = new HirCall(target.Setter, arguments, SourceLocation.At(syntax))
            {
                ArgumentEvaluationOrder = target.IndexEvaluationOrder is { } order
                    ? new[] { 0 }.Concat(order.Select(index => index + 1)).Append(arguments.Count - 1).ToArray() : null
            };
            return new HirPropertyWrite(call, target.Type, SourceLocation.At(syntax));
        }
    }
}
