using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirStatement BindPatternForEach(CommonForEachStatementSyntax loop, HirExpression source)
        {
            var location = SourceLocation.At(loop);
            if (!loop.AwaitKeyword.IsKind(SyntaxKind.None)) frontend.Unsupported(loop, "await foreach");
            if (loop is ForEachStatementSyntax { Type: RefTypeSyntax })
                diagnostics.Report("SHP3017", "用户枚举模式当前仅支持按值 foreach；ref Current 尚未开放。", loop);
            if (source.Type is not NamedTypeSymbol { IsInterface: false, IsRefLike: false } owner)
                return Invalid("用户枚举模式需要非接口、非借用聚合的命名类型。");
            var getEnumerator = FindPatternMethod(owner, "GetEnumerator", loop);
            if (getEnumerator is null) return new HirEmpty(location);
            if (getEnumerator.HasBorrowedResult || getEnumerator.ReturnType is not NamedTypeSymbol { IsInterface: false, IsRefLike: false } enumeratorType)
                return Invalid("GetEnumerator 必须按值返回非接口、非借用聚合的枚举器。");
            var moveNext = FindPatternMethod(enumeratorType, "MoveNext", loop);
            if (moveNext is null) return new HirEmpty(location);
            if (moveNext.HasBorrowedResult || moveNext.ReturnType != TypeSymbol.Bool)
                return Invalid("枚举器 MoveNext 必须按值返回 bool。");

            var statements = new List<HirStatement>();
            // Writable struct methods must keep using the same storage. Only rvalues
            // need a new owner; borrowing an existing variable must not consume it.
            if (!IsBorrowPlace(source))
            {
                var temporary = new VariableSymbol(frontend.nextVariable++, "<enumerable>", source.Type, location);
                statements.Add(new HirDeclare(temporary, source, location));
                source = new HirVariable(temporary, location);
            }
            var enumerator = new VariableSymbol(frontend.nextVariable++, "<enumerator>", enumeratorType, location);
            statements.Add(new HirDeclare(enumerator, ReadInstanceProperty(getEnumerator, source, [], loop.Expression), location));
            var receiver = new HirVariable(enumerator, location);
            HirExpression current;
            if (enumeratorType.Fields.FirstOrDefault(field => field.Name == "Current" && field.IsAutoProperty) is { } property &&
                frontend.typeDeclarations.SelectMany(item => frontend.TypeMembers(item.Syntax)).OfType<PropertyDeclarationSyntax>()
                    .Any(syntax => SourceLocation.At(syntax) == property.Location && syntax.Modifiers.Any(SyntaxKind.PublicKeyword)))
            {
                if (!property.Type.IsCopy)
                    return Invalid("Current 自动属性不能按值移出拥有字段；请用 getter 显式创建新的拥有结果。");
                current = ReadField(receiver, property, location);
            }
            else if (frontend.instanceProperties.GetValueOrDefault(Join(enumeratorType.FullName, "Current")) is { } getter &&
                frontend.propertyDeclarations.Any(item => item.Symbol.Location == getter.Location && item.Syntax.Modifiers.Any(SyntaxKind.PublicKeyword)))
            {
                if (getter.HasBorrowedResult) return Invalid("枚举器 Current 当前须按值返回，不能返回引用或借用值。");
                current = ReadInstanceProperty(getter, receiver, [], loop);
            }
            else return Invalid("枚举器需要 public 可读实例属性 Current；字段不能替代该属性。");
            if (current.Type == TypeSymbol.Void || current.Type.IsBorrowedValue)
                return Invalid("枚举器 Current 当前须返回非借用值。");
            var (variable, body) = loop is ForEachStatementSyntax simple
                ? BindForEachBody(simple, current.Type, ParameterMode.Value)
                : BindTupleForEachBody((ForEachVariableStatementSyntax)loop, current.Type, ParameterMode.Value);
            statements.Add(new HirWhile(ReadInstanceProperty(moveNext, receiver, [], loop),
                new HirBlock([new HirDeclare(variable, current, location), body], location), location));
            // Ordinary scope cleanup covers exhaustion, break and return, including
            // an owning class enumerator's IDisposable hook and remaining fields.
            return new HirBlock(statements, location);

            HirStatement Invalid(string message)
            {
                diagnostics.Report("SHP3017", message, loop);
                return new HirEmpty(location);
            }
        }

        private FunctionSymbol? FindPatternMethod(NamedTypeSymbol owner, string name, SyntaxNode site)
        {
            var target = frontend.functions.GetValueOrDefault(Join(owner.FullName, name));
            var candidates = target is null ? [] : (frontend.MethodOverloads(target) ?? [target])
                .Where(method => method.Receiver is not null && method.Parameters.Count == 1 &&
                    !frontend.genericMethods.ContainsKey(method) && frontend.declarations.Any(item =>
                        item.Symbol.Location == method.Location && item.Syntax.Modifiers.Any(SyntaxKind.PublicKeyword))).ToArray();
            if (candidates.Length == 1) return candidates[0];
            diagnostics.Report("SHP3017", $"枚举模式需要唯一的 public 无显式参数、非泛型实例方法 {owner}.{name}。", site);
            return null;
        }
    }
}
