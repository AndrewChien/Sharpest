using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed record ExtensionMethod(FunctionSymbol Symbol, string Namespace);
    private readonly Dictionary<string, List<ExtensionMethod>> extensionMethods = [];
    // Extension lookup is fixed on the checked open body, before concrete members exist.
    private readonly Dictionary<InvocationExpressionSyntax, FunctionSymbol> extensionBindings = [];

    private void RegisterExtensionMethod(FunctionSymbol symbol, MethodDeclarationSyntax syntax)
    {
        if (!extensionMethods.TryGetValue(symbol.Name, out var methods)) extensionMethods.Add(symbol.Name, methods = []);
        methods.Add(new(symbol, string.Join(".", syntax.Ancestors().OfType<BaseNamespaceDeclarationSyntax>()
            .Reverse().Select(ns => ns.Name.ToString()))));
    }

    private sealed partial class BodyBinder
    {
        private FunctionSymbol? ResolveExtensionMethod(InvocationExpressionSyntax invocation, TypeSymbol receiver)
        {
            if (CalledMember(invocation) is not { } member) return null;
            return ResolveExtensionMethod(member.Identifier.ValueText, receiver, invocation,
                (member as GenericNameSyntax)?.TypeArgumentList.Arguments.Count);
        }

        private FunctionSymbol? ResolveExtensionMethod(string name, TypeSymbol receiver, SyntaxNode site, int? explicitArguments = null)
        {
            if (!frontend.extensionMethods.TryGetValue(name, out var methods)) return null;
            var eligible = methods.Where(method =>
                (method.Symbol.IsAccessibleOutsideContainer || method.Symbol.Container == function.Container) &&
                (explicitArguments is null || frontend.genericMethods.TryGetValue(method.Symbol, out var definition) &&
                    definition.Parameters.Count == explicitArguments) &&
                Matches(method.Symbol.Parameters[0].Type, receiver, [])).ToArray();
            var declarations = site.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().ToArray();
            var ns = string.Join(".", declarations.Reverse().Select(declaration => declaration.Name.ToString()));
            while (true)
            {
                var local = eligible.Where(method => method.Namespace == ns).ToArray();
                if (local.Length != 0) return Select(local);
                var declaration = declarations.FirstOrDefault(declaration => string.Join(".", declaration.AncestorsAndSelf()
                    .OfType<BaseNamespaceDeclarationSyntax>().Reverse().Select(parent => parent.Name.ToString())) == ns);
                var usings = declaration?.Usings ?? (ns.Length == 0 ? site.SyntaxTree.GetCompilationUnitRoot().Usings : default);
                var imports = usings.Where(directive => directive.Name is not null)
                    .Select(directive => ImportedNamespace(directive.Name!.ToString(), ns)).ToHashSet();
                var imported = eligible.Where(method => imports.Contains(method.Namespace)).ToArray();
                if (imported.Length != 0) return Select(imported);
                var dot = ns.LastIndexOf('.');
                if (ns.Length == 0) return null;
                ns = dot < 0 ? "" : ns[..dot];
            }

            FunctionSymbol? Select(ExtensionMethod[] candidates)
            {
                if (candidates.Length == 1) return candidates[0].Symbol;
                diagnostics.Report("SHP3054", "存在多个可用的扩展接收者候选；当前不进行完整重载排序，请使用类型限定静态调用。", site);
                return null;
            }

            string ImportedNamespace(string name, string scope)
            {
                if (name.StartsWith("global::", StringComparison.Ordinal)) return name[8..];
                while (true)
                {
                    var qualified = Join(scope, name);
                    if (frontend.types.Keys.Any(type => type.StartsWith(qualified+".", StringComparison.Ordinal))) return qualified;
                    var dot = scope.LastIndexOf('.');
                    if (scope.Length == 0) return name;
                    scope = dot < 0 ? "" : scope[..dot];
                }
            }
        }

        private static bool Matches(TypeSymbol pattern, TypeSymbol actual, Dictionary<TypeParameterSymbol, TypeSymbol> inferred)
        {
            if (pattern is TypeParameterSymbol parameter)
            {
                if (inferred.TryGetValue(parameter, out var prior)) return prior == actual;
                inferred.Add(parameter, actual);
                return true;
            }
            if (pattern == actual) return true;
            if (pattern is DelegateTypeSymbol expectedDelegate && actual is DelegateTypeSymbol actualDelegate && SameDelegateDefinition(expectedDelegate, actualDelegate))
                return expectedDelegate.TypeArguments.Zip(actualDelegate.TypeArguments).All(pair => Matches(pair.First, pair.Second, inferred));
            if (pattern is NamedTypeSymbol { IsTuple: true } expectedTuple && actual is NamedTypeSymbol { IsTuple: true } actualTuple)
                return expectedTuple.Fields.Count == actualTuple.Fields.Count && expectedTuple.Fields.Zip(actualTuple.Fields)
                    .All(pair => Matches(pair.First.Type, pair.Second.Type, inferred));
            if (pattern is NamedTypeSymbol expected && actual is NamedTypeSymbol named && expected.TypeArguments.Count != 0 &&
                (expected.GenericDefinition ?? expected) == (named.GenericDefinition ?? named))
                return expected.TypeArguments.Zip(named.TypeArguments).All(pair => Matches(pair.First, pair.Second, inferred));
            if (pattern is SequenceTypeSymbol sequence && actual is SequenceTypeSymbol input && pattern.GetType() == actual.GetType() &&
                (pattern is not SpanTypeSymbol span || span.ReadOnly == ((SpanTypeSymbol)actual).ReadOnly))
                return Matches(sequence.ElementType, input.ElementType, inferred);
            if (pattern is IteratorTypeSymbol iterator && actual is IteratorTypeSymbol source)
                return Matches(iterator.ElementType, source.ElementType, inferred);
            return pattern is VariantTypeSymbol variant && actual is VariantTypeSymbol value &&
                variant.IsNullable == value.IsNullable && variant.IsOption == value.IsOption &&
                Matches(variant.ValueType, value.ValueType, inferred) &&
                (variant.ErrorType is null || Matches(variant.ErrorType, value.ErrorType!, inferred));
        }
    }
}
