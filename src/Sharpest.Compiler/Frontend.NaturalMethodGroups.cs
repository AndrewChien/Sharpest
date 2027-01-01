using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private DelegateTypeSymbol? NaturalMethodGroupType(ExpressionSyntax syntax, bool reportErrors = true)
        {
            if (GetMethodGroupInput(syntax) is not { Target: { } target, Value: null } input) return null;
            var group = (input.Rebound ? [target] : frontend.MethodOverloads(target) ?? [target])
                .Where(method => method.IsAccessibleOutsideContainer || frontend.SameTypeDefinition(function.Container, method.Container)).ToArray();
            if (!input.Rebound)
            {
                if (input.Arguments is { } explicitName)
                    group = group.Where(method => frontend.genericMethods.TryGetValue(method, out var definition) &&
                        definition.Parameters.Count == explicitName.TypeArgumentList.Arguments.Count).ToArray();
                else if (group.Any(frontend.genericMethods.ContainsKey)) return CannotInfer();
            }
            var first = group.FirstOrDefault();
            // C#12 compares the declaration signatures before explicit method type substitution.
            if (first is null || first.Receiver is not null || first.ReturnMode != ParameterMode.Value ||
                first.ReturnType.IsBorrowedValue || first.Parameters.Count > 16 || first.Parameters.Any(p => p.Mode != ParameterMode.Value) ||
                group.Any(method => !SameMethodGroupInput(method, first) || method.ReturnType != first.ReturnType || method.ReturnMode != first.ReturnMode ||
                    frontend.GetMethodDefaults(method).Any(value => value is not null)))
                return CannotInfer();
            var types = input.Rebound ? null : input.Arguments?.TypeArgumentList.Arguments
                .Select(type => frontend.BindType(type, false, function.Container)).ToArray();
            foreach (var method in group)
            {
                if (ProjectMethodCandidate(method, types ?? [], syntax) is not { Signature: var signature }) continue;
                if (signature.ReturnType.IsBorrowedValue) return CannotInfer();
                var arguments = signature.Parameters.Select(parameter => parameter.Type).ToArray();
                return frontend.BuiltinDelegate(signature.ReturnType == TypeSymbol.Void,
                    signature.ReturnType == TypeSymbol.Void ? arguments : [..arguments, signature.ReturnType], SourceLocation.At(syntax));
            }
            return CannotInfer();

            DelegateTypeSymbol? CannotInfer()
            {
                if (reportErrors)
                    diagnostics.Report("SHP3058", "自然方法组需要一致的可访问 static 声明签名及完整类型实参；仅支持按值 Func／Action，请为其他签名显式声明委托。", syntax);
                return null;
            }
        }
    }
}
