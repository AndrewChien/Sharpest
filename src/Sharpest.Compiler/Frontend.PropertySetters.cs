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
                    if (frontend.ResolveType(access.Expression.ToString(), function.Container, access.Expression) is NamedTypeSymbol owner &&
                        frontend.propertySetters.GetValueOrDefault(Join(owner.FullName, member.Identifier.ValueText)) is { Receiver: null } setter)
                        return PropertyTarget(setter, null, null, syntax);
                }
                else
                {
                    var receiver = BindExpression(access.Expression);
                    if (receiver.Type is NamedTypeSymbol owner &&
                        frontend.propertySetters.GetValueOrDefault(Join(owner.FullName, member.Identifier.ValueText)) is { Receiver: not null, Parameters.Count: 2 } setter)
                        return PropertyTarget(setter, receiver, null, syntax);
                    return BindMember(receiver, access.Name, syntax);
                }
            }
            if (syntax is ElementAccessExpressionSyntax element)
            {
                var receiver = BindExpression(element.Expression);
                if (receiver.Type is NamedTypeSymbol owner &&
                    frontend.propertySetters.GetValueOrDefault(Join(owner.FullName, "Item")) is { Parameters.Count: 3 } setter)
                {
                    var arguments = element.ArgumentList.Arguments;
                    if (arguments.Count != 1 || arguments[0].NameColon is not null || !arguments[0].RefKindKeyword.IsKind(SyntaxKind.None))
                    {
                        frontend.Unsupported(element, "索引器 setter 需要单个无名称/修饰符的 int 下标");
                        return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(syntax));
                    }
                    var index = BindExpression(arguments[0].Expression, TypeSymbol.Int);
                    RequireType(index, TypeSymbol.Int, arguments[0]);
                    return PropertyTarget(setter, receiver, index, syntax);
                }
                return BindIndex(receiver, element.ArgumentList, syntax);
            }
            return BindExpression(syntax);
        }

        private HirPropertyTarget PropertyTarget(FunctionSymbol setter, HirExpression? receiver, HirExpression? index, SyntaxNode syntax, bool initializing = false)
        {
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
                    if (!IsBorrowPlace(receiver)) diagnostics.Report("SHP3004", "用户 setter 接收者需要稳定可写位置；请先保存临时值。", syntax);
                    if (IsReadOnlyPlace(receiver) || IsIterationStorage(receiver))
                        diagnostics.Report("SHP3006", "不能通过只读接收者调用 setter。", syntax);
                }
            }
            return new(setter, receiver, index, SourceLocation.At(syntax));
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
            if (target.Index is not null) arguments.Add(target.Index);
            arguments.Add(value);
            return new HirPropertyWrite(new HirCall(target.Setter, arguments, SourceLocation.At(syntax)), target.Type, SourceLocation.At(syntax));
        }
    }
}
