using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly Dictionary<NamedTypeSymbol, List<(FunctionSymbol Symbol, bool Implicit)>> conversions = [];
    private readonly List<(FunctionSymbol Symbol, ConversionOperatorDeclarationSyntax Syntax)> conversionDeclarations = [];
    private readonly Dictionary<(ExpressionSyntax Site, string Path, bool Explicit), ConversionBinding> conversionBindings = [];

    private sealed record ConversionBinding(FunctionSymbol Function, bool Lifted);

    private static TypeSymbol ConversionUnderlying(TypeSymbol type) => type is VariantTypeSymbol { IsNullable: true } nullable ? nullable.ValueType : type;

    private void CollectConversion(NamedTypeSymbol owner, ConversionOperatorDeclarationSyntax syntax)
    {
        if (owner.IsInterface || syntax.ExplicitInterfaceSpecifier is not null || !syntax.CheckedKeyword.IsKind(SyntaxKind.None) ||
            syntax.Type is RefTypeSyntax)
        {
            Unsupported(syntax, "接口／checked 转换或引用返回转换另行定义");
            return;
        }
        CheckModifiers(syntax.Modifiers, syntax, SyntaxKind.PublicKeyword, SyntaxKind.StaticKeyword);
        BindMemberAttributes(syntax, isStatic: true);
        if (owner.IsStatic || !syntax.Modifiers.Any(SyntaxKind.PublicKeyword) || !syntax.Modifiers.Any(SyntaxKind.StaticKeyword) ||
            syntax.Body is null && syntax.ExpressionBody is null || syntax.ParameterList.Parameters.Count != 1)
        {
            diagnostics.Report("SHP3065", "用户转换需要非静态 class/struct 中带函数体的 public static 声明及一个输入。", syntax);
            return;
        }
        var parameter = syntax.ParameterList.Parameters[0];
        if (parameter.Type is null || parameter.Default is not null || parameter.AttributeLists.Count != 0 ||
            parameter.Modifiers.Count != 0 && !(parameter.Modifiers.Count == 1 && parameter.Modifiers[0].IsKind(SyntaxKind.InKeyword)))
            diagnostics.Report("SHP3065", "转换输入只允许无默认值的按值／in 参数。", parameter);
        var source = parameter.Type is null ? TypeSymbol.Int : BindType(parameter.Type, false, owner.FullName);
        var target = BindType(syntax.Type, false, owner.FullName);
        if (source.IsBorrowedValue && parameter.Modifiers.Count != 0)
            diagnostics.Report("SHP3013", "借用值参数按值重借用；in 借用句柄尚未开放。", parameter);
        if (owner.GenericDefinition is null && (ConversionUnderlying(source) == ConversionUnderlying(target) || ConversionUnderlying(source) != owner && ConversionUnderlying(target) != owner))
            diagnostics.Report("SHP3065", "转换源与目标须不同，且至少一端精确为声明它的类型。", syntax);
        if (!conversions.TryGetValue(owner, out var group)) conversions.Add(owner, group = []);
        if (owner.GenericDefinition is null && group.Any(entry => entry.Symbol.Parameters[0].Type == source && entry.Symbol.ReturnType == target))
        {
            diagnostics.Report("SHP1003", "转换源和目标重复；implicit／explicit、参数名称及模式不能区分签名。", syntax);
            return;
        }
        var input = new VariableSymbol(nextVariable++, parameter.Identifier.ValueText, source, SourceLocation.At(parameter),
            parameter.Modifiers.Count == 0 ? ParameterMode.Value : ParameterMode.In);
        var symbol = new FunctionSymbol(functions.Count, $"<conversion:{group.Count}>", owner.FullName, target, [input], SourceLocation.At(syntax), true);
        functions.Add(symbol.FullName, symbol);
        group.Add((symbol, syntax.ImplicitOrExplicitKeyword.IsKind(SyntaxKind.ImplicitKeyword)));
        conversionDeclarations.Add((symbol, syntax));
        LinkTypeMember(symbol, owner);
    }

    private sealed partial class BodyBinder
    {
        private sealed record UserConversionCandidate(FunctionSymbol Function, TypeSymbol Source, TypeSymbol Target, bool Lifted = false);
        private readonly Dictionary<HirExpression, (ExpressionSyntax Site, string Path, bool Explicit)> appliedUserConversions = new(ReferenceEqualityComparer.Instance);

        private bool PreserveUserConversion(HirExpression input, ExpressionSyntax syntax, string path = "", bool explicitCast = false)
        {
            var key = (syntax, path, explicitCast);
            return frontend.conversionBindings.ContainsKey(key) &&
                (!appliedUserConversions.TryGetValue(input, out var applied) || applied != key);
        }

        private static bool ConversionValueType(TypeSymbol type) => IsScalar(type) || type is NamedTypeSymbol { IsStruct: true, IsRefLike: false } or
            TypeParameterSymbol { Constraint: TypeParameterConstraint.Struct or TypeParameterConstraint.Unmanaged };

        private bool HasStandardCast(TypeSymbol source, TypeSymbol target, ExpressionSyntax? syntax)
        {
            if (HasStandardArgumentConversion(source, target, syntax)) return true;
            if (target is VariantTypeSymbol { IsNullable: true } nullableTarget)
                return HasStandardCast(ConversionUnderlying(source), nullableTarget.ValueType, syntax);
            if (source is VariantTypeSymbol { IsNullable: true } nullableSource)
                return HasStandardCast(nullableSource.ValueType, target, syntax);
            return (IsInteger(source) || source is EnumTypeSymbol) && (IsInteger(target) || target is EnumTypeSymbol);
        }

        // The pre/post step of a user conversion cannot itself execute user code.
        private bool ConversionStep(TypeSymbol source, TypeSymbol target, ExpressionSyntax? syntax) =>
            (ConversionUnderlying(source) == ConversionUnderlying(target) || ConversionUnderlying(source) is not EnumTypeSymbol && ConversionUnderlying(target) is not EnumTypeSymbol) &&
            HasStandardArgumentConversion(source, target, syntax);

        private List<UserConversionCandidate> UserConversions(TypeSymbol source, TypeSymbol target, ExpressionSyntax? syntax, bool explicitCast)
        {
            var candidates = new List<UserConversionCandidate>();
            foreach (var owner in new[] { ConversionUnderlying(source), ConversionUnderlying(target) }.OfType<NamedTypeSymbol>().Distinct())
            foreach (var (symbol, implicitConversion) in frontend.conversions.GetValueOrDefault(owner) ?? [])
            {
                if (!explicitCast && !implicitConversion) continue;
                Add(new(symbol, symbol.Parameters[0].Type, symbol.ReturnType));
                if (source is VariantTypeSymbol { IsNullable: true } && target is VariantTypeSymbol { IsNullable: true } &&
                    ConversionValueType(symbol.Parameters[0].Type) && ConversionValueType(symbol.ReturnType))
                    Add(new(symbol, frontend.VariantOf(symbol.Parameters[0].Type, null, nullable: true),
                        frontend.VariantOf(symbol.ReturnType, null, nullable: true), true));
            }
            return candidates;

            void Add(UserConversionCandidate candidate)
            {
                if ((ConversionStep(source, candidate.Source, syntax) || explicitCast && ConversionStep(candidate.Source, source, null)) &&
                    (ConversionStep(candidate.Target, target, null) || explicitCast && ConversionStep(target, candidate.Target, null)))
                    candidates.Add(candidate);
            }
        }

        private UserConversionCandidate? SelectUserConversion(TypeSymbol source, TypeSymbol target, ExpressionSyntax? syntax, bool explicitCast)
        {
            var candidates = UserConversions(source, target, syntax, explicitCast);
            if (candidates.Count == 0) return null;
            var sources = candidates.Select(candidate => candidate.Source).Distinct().ToArray();
            var targets = candidates.Select(candidate => candidate.Target).Distinct().ToArray();
            var forwardSources = sources.Where(type => ConversionStep(source, type, syntax)).ToArray();
            var forwardTargets = targets.Where(type => ConversionStep(type, target, null)).ToArray();
            var bestSource = sources.Contains(source) ? source : forwardSources.Length != 0
                ? Unique(forwardSources, (first, second) => ConversionStep(first, second, null))
                : Unique(sources, (first, second) => ConversionStep(second, first, null));
            var bestTarget = targets.Contains(target) ? target : forwardTargets.Length != 0
                ? Unique(forwardTargets, (first, second) => ConversionStep(second, first, null))
                : Unique(targets, (first, second) => ConversionStep(first, second, null));
            var best = candidates.Where(candidate => candidate.Source == bestSource && candidate.Target == bestTarget).ToArray();
            var unlifted = best.Where(candidate => !candidate.Lifted).ToArray();
            return unlifted.Length == 1 ? unlifted[0] : unlifted.Length == 0 && best.Length == 1 ? best[0] : null;

            static TypeSymbol? Unique(TypeSymbol[] types, Func<TypeSymbol, TypeSymbol, bool> better) =>
                types.SingleOrDefault(first => types.All(second => first == second || better(first, second)));
        }

        private HirExpression? BindUserConversion(HirExpression input, TypeSymbol target, ExpressionSyntax syntax,
            bool explicitCast = false, string path = "")
        {
            var candidates = UserConversions(input.Type, target, syntax, explicitCast);
            if (candidates.Count == 0 && !frontend.conversionBindings.ContainsKey((syntax, path, explicitCast))) return null;
            UserConversionCandidate? selected;
            var key = (syntax, path, explicitCast);
            if (frontend.conversionBindings.TryGetValue(key, out var original))
                selected = candidates.SingleOrDefault(candidate => candidate.Lifted == original.Lifted &&
                    ReferenceEquals(candidate.Function.GenericTemplate ?? candidate.Function, original.Function.GenericTemplate ?? original.Function));
            else selected = SelectUserConversion(input.Type, target, syntax, explicitCast);
            if (selected is null)
            {
                diagnostics.Report("SHP3066", "用户转换没有唯一的匹配声明，或无法保持开放体已选目标。", syntax);
                return input;
            }
            if (frontend.IsOpenFunction(function)) frontend.conversionBindings.TryAdd(key, new(selected.Function, selected.Lifted));
            var argument = explicitCast ? ConvertStandardCast(input, selected.Source, syntax)
                : ConvertExpression(input, syntax, selected.Source, path, userConversions: false);
            RequireType(argument, selected.Source, syntax);
            var result = selected.Lifted
                ? MapNullableConversion(argument, (VariantTypeSymbol)selected.Target, syntax, Call) : Call(argument);
            result = explicitCast ? ConvertStandardCast(result, target, syntax, checkConstant: false)
                : ConvertExpression(result, syntax, target, path, userConversions: false);
            appliedUserConversions[result] = key;
            return result;

            HirExpression Call(HirExpression value)
            {
                if (selected.Function.Parameters[0].Mode == ParameterMode.In)
                    value = new HirBorrowArgument(value, ParameterMode.In, value.Location);
                return new HirCall(selected.Function, [value], SourceLocation.At(syntax));
            }
        }

        private HirExpression MapNullableConversion(HirExpression input, VariantTypeSymbol target, ExpressionSyntax syntax,
            Func<HirExpression, HirExpression> convert)
        {
            var location = SourceLocation.At(syntax);
            var snapshot = new VariableSymbol(frontend.nextVariable++, "<conversion>", input.Type, location);
            var value = new HirVariable(snapshot, location);
            var payload = convert(new HirVariantUnwrap(value, 1, location));
            RequireType(payload, target.ValueType, syntax);
            return new HirLiftedOperation([new(snapshot, input, location)], new HirConditional(new HirVariantTest(value, 1, location),
                new HirVariant(target, 1, payload, location),
                new HirVariant(target, 0, null, location), location), location);
        }

        private HirExpression ConvertStandardCast(HirExpression value, TypeSymbol target, ExpressionSyntax syntax, bool checkConstant = true)
        {
            if (value.Type == target) return value;
            if (target is VariantTypeSymbol { IsNullable: true } nullableTarget)
                return value.Type is VariantTypeSymbol { IsNullable: true }
                    ? MapNullableConversion(value, nullableTarget, syntax, payload => ConvertStandardCast(payload, nullableTarget.ValueType, syntax, checkConstant))
                    : new HirVariant(nullableTarget, 1, ConvertStandardCast(value, nullableTarget.ValueType, syntax, checkConstant), value.Location);
            if (value.Type is VariantTypeSymbol { IsNullable: true })
                return ConvertStandardCast(new HirVariantUnwrap(value, 1, SourceLocation.At(syntax)), target, syntax, checkConstant);
            if (HasStandardArgumentConversion(value.Type, target, syntax))
                return ConvertExpression(value, syntax, target, userConversions: false);
            if ((IsInteger(value.Type) || value.Type is EnumTypeSymbol) && (IsInteger(target) || target is EnumTypeSymbol))
            {
                var storage = ScalarStorage(target);
                if (checkConstant && !IsUnchecked(syntax) && Constant(syntax) is { } source &&
                    (storage == TypeSymbol.Byte && source.Value is < 0 or > 255 || storage == TypeSymbol.Char && source.Value is < 0 or > 65535))
                    diagnostics.Report("SHP1004", "数值常量转换超出目标底层范围；需要显式 unchecked。", syntax);
                return ConvertScalar(value, target, SourceLocation.At(syntax));
            }
            return value;
        }
    }
}