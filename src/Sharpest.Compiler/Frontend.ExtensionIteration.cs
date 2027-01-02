using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly Dictionary<SyntaxNode, FunctionSymbol> patternIterationExtensions = [];

    private sealed partial class BodyBinder
    {
        private FunctionSymbol? FindPatternGetEnumerator(HirExpression source, SyntaxNode loop, ExpressionSyntax expression, out bool extension)
        {
            var frozen = frontend.IsConcreteGenericFunction(function) && frontend.patternIterationExtensions.TryGetValue(loop, out var original)
                ? original : null;
            extension = frozen is not null;
            if (!extension && FindPatternMethod(source.Type, "GetEnumerator", loop, reportMissing: false) is { } instance)
                return instance;
            var methods = frozen is null ? FindExtensionMethods("GetEnumerator", source.Type, loop) : [frozen];
            var candidates = new List<MethodCandidate>();
            foreach (var method in methods)
            {
                IReadOnlyList<TypeSymbol> types = [];
                if (frontend.genericMethods.TryGetValue(method, out var definition))
                {
                    var inferred = new Dictionary<TypeParameterSymbol, TypeSymbol>();
                    if (!Matches(method.Parameters[0].Type, source.Type, inferred, method.Parameters[0].Mode == ParameterMode.Value) ||
                        definition.Parameters.Any(parameter => !inferred.ContainsKey(parameter))) continue;
                    types = definition.Parameters.Select(parameter => inferred[parameter]).ToArray();
                }
                if (ProjectMethodCandidate(method, types, loop) is { } candidate &&
                    ArgumentCandidates(candidate.Signature, default, loop, extension: true).Any()) candidates.Add(candidate);
            }
            if (candidates.Count == 0)
            {
                diagnostics.Report("SHP3017", "foreach 需要可用的 public 无参数实例 GetEnumerator 或接收者可推断且满足约束的扩展 GetEnumerator。", loop);
                return null;
            }
            var selected = SelectOverload("GetEnumerator", candidates.Select(candidate => candidate.Signature).ToList(),
                default, loop, [], [], constructor: false, extensionReceiver: source);
            if (selected is null) return null;
            var chosen = candidates.Single(candidate => ReferenceEquals(candidate.Signature, selected));
            if (frontend.IsOpenFunction(function)) frontend.patternIterationExtensions.TryAdd(loop, chosen.Definition);
            extension = true;
            if (selected.Parameters[0].Mode == ParameterMode.Ref)
            {
                diagnostics.Report("SHP3004", "foreach 的隐式扩展 GetEnumerator 不能使用 this ref 接收者；请提供按值或 this in 入口。", expression);
                return null;
            }
            return frontend.genericMethods.TryGetValue(chosen.Definition, out var generic)
                ? frontend.Instantiate(generic, chosen.Types, loop) : chosen.Definition;
        }

        private HirExpression BindExtensionEnumerator(FunctionSymbol target, HirExpression receiver, SyntaxNode loop, ExpressionSyntax expression)
        {
            var parameter = target.Parameters[0];
            if (parameter.Mode == ParameterMode.Value) receiver = ConvertExpression(receiver, expression, parameter.Type);
            RequireType(receiver, parameter.Type, expression);
            var location = SourceLocation.At(loop);
            var arguments = new List<HirExpression>
            {
                parameter.Mode == ParameterMode.Value ? receiver : new HirBorrowArgument(receiver, parameter.Mode, location)
            };
            var defaults = frontend.GetMethodDefaults(target);
            if (frontend.argumentShapes.ContainsKey(loop))
                arguments.AddRange(BindParamsArguments(target, default, loop, defaults, null, null, 1).Values);
            else
                arguments.AddRange(defaults.Skip(1).Select((value, index) => target.Parameters[index + 1].Mode == ParameterMode.Value
                    ? value! : new HirBorrowArgument(value!, target.Parameters[index + 1].Mode, location)));
            return new HirCall(target, arguments, location);
        }
    }
}
