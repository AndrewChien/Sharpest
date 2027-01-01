using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private FunctionSymbol? ListPatternMember(TypeSymbol type, string name, SyntaxNode site, bool getter) => type switch
        {
            NamedTypeSymbol named => (getter ? frontend.instanceProperties : frontend.functions).GetValueOrDefault(Join(named.FullName, name)),
            TypeParameterSymbol parameter => frontend.ResolveConstraintMethod(parameter, name, site, getter),
            _ => null
        };

        private HirExpression BindListPatternLength(HirExpression source, SyntaxNode site)
        {
            if (source.Type is SequenceTypeSymbol) return new HirArrayLength(source, SourceLocation.At(site));
            if (source.Type == TypeSymbol.String)
                diagnostics.Report("SHP3024", "string 列表模式的 UTF-16 元素语义需要迁移；请使用显式 UTF-16 类型或 AsBytes 视图。", site);
            var indexer = ListPatternIndexer(source.Type, site);
            if (indexer is null) diagnostics.Report("SHP3055", "列表模式需要可用的 int 实例索引器，包括空模式与丢弃模式。", site);
            else if (indexer.Container != function.Container && !indexer.IsAccessibleOutsideContainer)
                diagnostics.Report("SHP1006", "列表模式不能使用私有索引器。", site);
            var length = Length("Length") ?? Length("Count");
            if (length?.Type == TypeSymbol.Int) return length;
            diagnostics.Report("SHP3055", "列表模式需要数组／List／Span，或 int Length/Count 实例 getter。", site);
            return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(site));

            HirExpression? Length(string name)
            {
                if (source.Type is NamedTypeSymbol named && named.Fields.FirstOrDefault(field => field.Name == name && field.IsAutoProperty) is { } property)
                {
                    CheckFieldAccessibility(property, site);
                    return ReadField(source, property, SourceLocation.At(site));
                }
                var getter = ListPatternMember(source.Type, name, site, getter: true);
                return getter is { Parameters.Count: 1, ReturnMode: ParameterMode.Value } ? ReadInstanceProperty(getter, source, [], site) : null;
            }
        }

        private FunctionSymbol? ListPatternIndexer(TypeSymbol type, SyntaxNode site)
        {
            if (frontend.IsConcreteGenericFunction(function) && type is NamedTypeSymbol implementation &&
                frontend.constraintCallBindings.TryGetValue(site, out var binding))
                return frontend.ResolveConstraintImplementation(implementation, binding, ConstraintTypeContext(), site);
            var candidates = type switch
            {
                NamedTypeSymbol named => (frontend.indexers.GetValueOrDefault(named) ?? [])
                    .Select(indexer => indexer.Getter).OfType<FunctionSymbol>().ToList(),
                TypeParameterSymbol parameter => frontend.ResolveConstraintMethod(parameter, "Item", site, getter: true) is { } member
                    ? frontend.MethodOverloads(member) ?? [member] : [],
                _ => new List<FunctionSymbol>()
            };
            if (!(frontend.IsConcreteGenericFunction(function) && frontend.overloadBindings.ContainsKey(site)))
                candidates = candidates.Where(candidate => candidate.Parameters.Count == 2 &&
                    candidate.Parameters[1].Type == TypeSymbol.Int).ToList();
            if (candidates.Count == 0) return null;
            var supplied = SyntaxFactory.SingletonSeparatedList(SyntaxFactory.Argument(SyntaxFactory.LiteralExpression(
                SyntaxKind.NumericLiteralExpression, SyntaxFactory.Literal(0))));
            var getter = SelectOverload("this[int]", candidates, supplied, site,
                new() { [0] = new HirConstant(0, TypeSymbol.Int, SourceLocation.At(site)) }, [], constructor: false);
            if (getter is not null && frontend.IsOpenFunction(function))
            {
                RecordConstraintBinding(getter, site);
                if (!frontend.constraintDeclarations.ContainsKey(getter)) frontend.overloadBindings.TryAdd(site, getter.Name);
            }
            return getter;
        }

        private HirExpression BindListPatternElement(HirExpression source, HirExpression index, SyntaxNode site)
        {
            if (source.Type is SequenceTypeSymbol) return new HirIndex(source, index, SourceLocation.At(site));
            var getter = ListPatternIndexer(source.Type, site);
            if (getter is { Parameters.Count: 2 }) return ReadInstanceProperty(getter, source, [index], site);
            diagnostics.Report("SHP3055", "列表元素查询需要可用的 int 实例索引器。", site);
            return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(site));
        }

        private HirExpression BindListPatternSlice(HirExpression source, HirExpression start, HirExpression count, SyntaxNode site)
        {
            var location = SourceLocation.At(site);
            if (source.Type is SequenceTypeSymbol sequence)
            {
                var view = new HirView(frontend.SpanOf(sequence.ElementType, source.Type is not SpanTypeSymbol { ReadOnly: false } || IsReadOnlyPlace(source)), source, start, count, location);
                if (source.Type is SpanTypeSymbol) return view;
                if (!sequence.ElementType.IsCopy)
                    diagnostics.Report("SHP3055", "数组／List 切片结果仅复制 Copy 元素；拥有元素不能隐式克隆，可使用裸 ..。", site);
                return source.Type is ArrayTypeSymbol array ? new HirSpanToArray(array, view, location)
                    : new HirListSlice((ListTypeSymbol)source.Type, view, location);
            }
            FunctionSymbol? method;
            if (frontend.IsConcreteGenericFunction(function) && source.Type is NamedTypeSymbol implementation &&
                frontend.constraintCallBindings.TryGetValue(site, out var binding))
                method = frontend.ResolveConstraintImplementation(implementation, binding, ConstraintTypeContext(), site);
            else
            {
                var target = ListPatternMember(source.Type, "Slice", site, getter: false);
                var candidates = (target is null ? [] : frontend.MethodOverloads(target) ?? [target])
                    .Where(candidate => candidate.Receiver is not null && candidate.TypeArguments.Count == 0 &&
                        candidate.Parameters.Count == 3 && candidate.Parameters.Skip(1).All(parameter =>
                            parameter.Mode == ParameterMode.Value && parameter.Type == TypeSymbol.Int)).ToList();
                if (candidates.Count == 0) method = null;
                else
                {
                    // Slice patterns look for the exact non-generic (int,int) shape.
                    // Synthetic arguments carry typed values and never enter name binding.
                    var supplied = SyntaxFactory.SeparatedList(new[]
                    {
                        SyntaxFactory.Argument(SyntaxFactory.IdentifierName("start")),
                        SyntaxFactory.Argument(SyntaxFactory.IdentifierName("count"))
                    });
                    method = SelectOverload("Slice", candidates, supplied, site,
                        new() { [0] = start, [1] = count }, [], constructor: false);
                    if (method is null) return new HirConstant(0, TypeSymbol.Int, location);
                    if (frontend.IsOpenFunction(function))
                    {
                        if (frontend.constraintDeclarations.TryGetValue(method, out var contract))
                            frontend.constraintCallBindings.TryAdd(site, new(contract, ConstraintTypeContext()));
                        else frontend.overloadBindings.TryAdd(site, method.Name);
                    }
                }
            }
            if (method is not null && method.ReturnType != TypeSymbol.Void)
                return ReadInstanceProperty(method, source, [start, count], site);
            diagnostics.Report("SHP3055", "带子模式的切片需要数组／List／Span 或 Slice(int start,int length) 实例方法。", site);
            return new HirConstant(0, TypeSymbol.Int, location);
        }
    }
}
