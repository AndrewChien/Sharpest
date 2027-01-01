using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private DelegateTypeSymbol? NaturalMethodGroupType(ExpressionSyntax syntax, bool reportErrors = true)
        {
            if (GetMethodGroupInput(syntax) is not { Target: { } target, Value: null } input) return null;
            var group = (input.Rebound ? [target] : MethodGroupOverloads(target, syntax) ?? [target])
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
                first.ReturnType.IsBorrowedValue || first.Parameters.Count > 16 || first.Parameters.Any(parameter => parameter.Type.IsBorrowedValue && parameter.Mode != ParameterMode.Value) ||
                group.Any(method => !SameMethodGroupInput(method, first) || method.ReturnType != first.ReturnType || method.ReturnMode != first.ReturnMode ||
                    !method.Parameters.Select(parameter => parameter.IsScoped).SequenceEqual(first.Parameters.Select(parameter => parameter.IsScoped)) || !SameNaturalDefaults(frontend.GetMethodDefaults(method), frontend.GetMethodDefaults(first))))
                return CannotInfer();
            var types = input.Rebound ? null : input.Arguments?.TypeArgumentList.Arguments
                .Select(type => frontend.BindType(type, false, function.Container)).ToArray();
            foreach (var method in group)
            {
                if (ProjectMethodCandidate(method, types ?? [], syntax) is not { Signature: var signature }) continue;
                if (signature.ReturnType.IsBorrowedValue) return CannotInfer();
                var defaults = frontend.GetMethodDefaults(method).Select((value, index) =>
                    SubstituteParameterDefault(value, signature.Parameters[index].Type)).ToArray();
                return frontend.NaturalDelegate(signature.Parameters, signature.ReturnType, SourceLocation.At(syntax), defaults);
            }
            return CannotInfer();

            DelegateTypeSymbol? CannotInfer()
            {
                if (reportErrors)
                    diagnostics.Report("SHP3058", "自然方法组需要一致的可访问 static 声明签名、默认值及完整类型实参；引用／借用返回请显式声明委托。", syntax);
                return null;
            }
        }
    }
}
