using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly Dictionary<NamedTypeSymbol, List<(FunctionSymbol Symbol, bool Implicit)>> conversions = [];
    private readonly List<(FunctionSymbol Symbol, ConversionOperatorDeclarationSyntax Syntax)> conversionDeclarations = [];
    private readonly Dictionary<(ExpressionSyntax Site, string Path, bool Explicit), ConversionBinding> conversionBindings = [];

    private sealed record ConversionBinding(FunctionSymbol Function, bool Lifted, ConstraintCallBinding? Constraint = null, int Side = -1);

    private static string ConversionSourceName(bool implicitConversion, bool checkedOperator = false) => implicitConversion
        ? "<conversion:implicit>" : checkedOperator ? "<conversion:explicit:checked>" : "<conversion:explicit>";

    private static TypeSymbol ConversionUnderlying(TypeSymbol type) => type is VariantTypeSymbol { IsNullable: true } nullable ? nullable.ValueType : type;

    private void CollectConversion(NamedTypeSymbol owner, ConversionOperatorDeclarationSyntax syntax)
    {
        var isChecked = syntax.CheckedKeyword.IsKind(SyntaxKind.CheckedKeyword);
        var implicitConversion = syntax.ImplicitOrExplicitKeyword.IsKind(SyntaxKind.ImplicitKeyword);
        if (syntax.ExplicitInterfaceSpecifier is not null || syntax.Type is RefTypeSyntax)
        {
            Unsupported(syntax, "显式接口转换或引用返回转换另行定义");
            return;
        }
        if (isChecked && implicitConversion)
        {
            diagnostics.Report("SHP3065", "checked 转换声明必须使用 explicit。", syntax);
            return;
        }
        CheckModifiers(syntax.Modifiers, syntax, owner.IsInterface
            ? [SyntaxKind.PublicKeyword, SyntaxKind.StaticKeyword, SyntaxKind.AbstractKeyword]
            : [SyntaxKind.PublicKeyword, SyntaxKind.StaticKeyword]);
        var (_, noInlining) = BindMemberAttributes(syntax, isStatic: true);
        if (owner.IsInterface && (!syntax.Modifiers.Any(SyntaxKind.StaticKeyword) || !syntax.Modifiers.Any(SyntaxKind.AbstractKeyword) ||
            syntax.Body is not null || syntax.ExpressionBody is not null))
            diagnostics.Report("SHP3065", "接口转换必须声明为无函数体的 static abstract。", syntax);
        if (owner.IsStatic || !owner.IsInterface && (!syntax.Modifiers.Any(SyntaxKind.PublicKeyword) || !syntax.Modifiers.Any(SyntaxKind.StaticKeyword) ||
            syntax.Body is null && syntax.ExpressionBody is null) || syntax.ParameterList.Parameters.Count != 1)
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
        bool IsSelf(TypeSymbol type) => owner.IsInterface
            ? ConversionUnderlying(type) is TypeParameterSymbol parameter && InterfaceClosure(parameter.Interfaces)
                .Any(contract => SameConstructorParameterType(contract, owner))
            : ConversionUnderlying(type) == owner;
        if (owner.GenericDefinition is null && (ConversionUnderlying(source) == ConversionUnderlying(target) || !IsSelf(source) && !IsSelf(target)))
            diagnostics.Report("SHP3065", "转换源与目标须不同，且一端为声明类型或具有接口自身约束的类型参数。", syntax);
        if (!conversions.TryGetValue(owner, out var group)) conversions.Add(owner, group = []);
        if (owner.GenericDefinition is null && group.Any(entry => entry.Symbol.Parameters[0].Type == source && entry.Symbol.ReturnType == target &&
            (entry.Implicit || implicitConversion || entry.Symbol.IsCheckedOperator == isChecked)))
        {
            diagnostics.Report("SHP1003", "转换源和目标重复；implicit／explicit、参数名称及模式不能区分签名。", syntax);
            return;
        }
        var input = new VariableSymbol(nextVariable++, parameter.Identifier.ValueText, source, SourceLocation.At(parameter),
            parameter.Modifiers.Count == 0 ? ParameterMode.Value : ParameterMode.In);
        var symbol = new FunctionSymbol(functions.Count, $"<conversion:{group.Count}>", owner.FullName, target, [input], SourceLocation.At(syntax), true)
            { SourceName = ConversionSourceName(implicitConversion, isChecked), NoInlining = noInlining, IsCheckedOperator = isChecked };
        functions.Add(symbol.FullName, symbol);
        group.Add((symbol, implicitConversion));
        methodGroups[Join(owner.FullName, symbol.SourceName)] = group.Where(entry => entry.Implicit == implicitConversion && entry.Symbol.IsCheckedOperator == isChecked).Select(entry => entry.Symbol).ToList();
        if (owner.IsInterface)
        {
            interfaceMethods.Add(symbol);
            BindBorrowContract(symbol, syntax);
        }
        else conversionDeclarations.Add((symbol, syntax));
        LinkTypeMember(symbol, owner);
    }

    private sealed partial class BodyBinder
    {
        private sealed record UserConversionCandidate(FunctionSymbol Function, TypeSymbol Source, TypeSymbol Target, bool Lifted = false, int Side = -1);
        private readonly Dictionary<HirExpression, (ExpressionSyntax Site, string Path, bool Explicit)> appliedUserConversions = new(ReferenceEqualityComparer.Instance);

        private bool PreserveUserConversion(HirExpression input, ExpressionSyntax syntax, string path = "", bool explicitCast = false)
        {
            var key = (syntax, path, explicitCast);
            return frontend.conversionBindings.ContainsKey(key) &&
                (!appliedUserConversions.TryGetValue(input, out var applied) || applied != key);
        }

        private static bool ConversionValueType(TypeSymbol type) => IsScalar(type) || IsNumeric(type) || type is NamedTypeSymbol { IsStruct: true, IsRefLike: false } or
            TypeParameterSymbol { Constraint: TypeParameterConstraint.Struct or TypeParameterConstraint.Unmanaged };

        private bool HasStandardCast(TypeSymbol source, TypeSymbol target, ExpressionSyntax? syntax)
        {
            if (HasStandardArgumentConversion(source, target, syntax)) return true;
            if (target is VariantTypeSymbol { IsNullable: true } nullableTarget)
                return HasStandardCast(ConversionUnderlying(source), nullableTarget.ValueType, syntax);
            if (source is VariantTypeSymbol { IsNullable: true } nullableSource)
                return HasStandardCast(nullableSource.ValueType, target, syntax);
            return (IsNumeric(source) || source is EnumTypeSymbol) && (IsNumeric(target) || target is EnumTypeSymbol);
        }

        // The pre/post step of a user conversion cannot itself execute user code.
        private bool ConversionStep(TypeSymbol source, TypeSymbol target, ExpressionSyntax? syntax) =>
            (ConversionUnderlying(source) == ConversionUnderlying(target) || ConversionUnderlying(source) is not EnumTypeSymbol && ConversionUnderlying(target) is not EnumTypeSymbol) &&
            HasStandardArgumentConversion(source, target, syntax);

        private List<UserConversionCandidate> UserConversions(TypeSymbol source, TypeSymbol target, ExpressionSyntax? syntax, bool explicitCast, bool interfacesOnly = false)
        {
            var candidates = new List<UserConversionCandidate>();
            var endpoints = new[] { ConversionUnderlying(source), ConversionUnderlying(target) };
            var useChecked = explicitCast && syntax is not null && IsChecked(CastContext(syntax));
            if (!interfacesOnly)
                foreach (var owner in endpoints.OfType<NamedTypeSymbol>().Distinct())
                foreach (var symbol in CheckedCandidates((frontend.conversions.GetValueOrDefault(owner) ?? [])
                    .Where(entry => explicitCast || entry.Implicit).Select(entry => entry.Symbol), useChecked))
                    AddForms(symbol);
            if (candidates.Count != 0) return candidates;
            var seen = new HashSet<FunctionSymbol>(ReferenceEqualityComparer.Instance);
            for (int side = 0; side < endpoints.Length; side++)
            {
                if (endpoints[side] is not TypeParameterSymbol parameter) continue;
                foreach (var owner in side == 0 || explicitCast ? InterfaceClosure(parameter.Interfaces) : parameter.Interfaces)
                foreach (var symbol in CheckedCandidates((frontend.conversions.GetValueOrDefault(owner) ?? [])
                    .Where(entry => explicitCast || entry.Implicit).Select(entry => entry.Symbol), useChecked))
                    if (seen.Add(symbol))
                        AddForms(frontend.ConstraintMethod(parameter, symbol), side);
            }
            return candidates;

            void AddForms(FunctionSymbol symbol, int side = -1)
            {
                Add(new(symbol, symbol.Parameters[0].Type, symbol.ReturnType, Side: side));
                if (source is VariantTypeSymbol { IsNullable: true } && target is VariantTypeSymbol { IsNullable: true } &&
                    ConversionValueType(symbol.Parameters[0].Type) && ConversionValueType(symbol.ReturnType))
                    Add(new(symbol, frontend.VariantOf(symbol.Parameters[0].Type, null, nullable: true),
                        frontend.VariantOf(symbol.ReturnType, null, nullable: true), true, side));
            }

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
            var key = (syntax, path, explicitCast);
            frontend.conversionBindings.TryGetValue(key, out var original);
            UserConversionCandidate? selected;
            var dispatchType = original?.Side == 0 ? ConversionUnderlying(input.Type) : ConversionUnderlying(target);
            if (original?.Constraint is { } binding && dispatchType is NamedTypeSymbol concrete)
            {
                var implementation = frontend.ResolveConstraintImplementation(concrete, binding, ConstraintTypeContext(), syntax);
                if (implementation is null) return input;
                selected = original.Lifted
                    ? new(implementation, frontend.VariantOf(implementation.Parameters[0].Type, null, nullable: true),
                        frontend.VariantOf(implementation.ReturnType, null, nullable: true), true, original.Side)
                    : new(implementation, implementation.Parameters[0].Type, implementation.ReturnType, Side: original.Side);
            }
            else
            {
                var candidates = UserConversions(input.Type, target, syntax, explicitCast, interfacesOnly: original?.Constraint is not null);
                if (candidates.Count == 0 && original is null) return null;
                if (original?.Constraint is { } constraint)
                    selected = candidates.SingleOrDefault(candidate => candidate.Side == original.Side && candidate.Lifted == original.Lifted &&
                        frontend.constraintDeclarations.TryGetValue(candidate.Function, out var contract) &&
                        ReferenceEquals(contract.GenericTemplate ?? contract, constraint.Contract.GenericTemplate ?? constraint.Contract));
                else if (original is not null)
                    selected = candidates.SingleOrDefault(candidate => candidate.Lifted == original.Lifted &&
                        ReferenceEquals(candidate.Function.GenericTemplate ?? candidate.Function, original.Function.GenericTemplate ?? original.Function));
                else selected = SelectUserConversion(input.Type, target, syntax, explicitCast);
            }
            if (selected is null)
            {
                diagnostics.Report("SHP3066", "用户转换没有唯一的匹配声明，或无法保持开放体已选目标。", syntax);
                return input;
            }
            if (frontend.IsOpenFunction(function))
                frontend.conversionBindings.TryAdd(key, new(selected.Function, selected.Lifted,
                    frontend.constraintDeclarations.TryGetValue(selected.Function, out var contract) ? new(contract, ConstraintTypeContext()) : null,
                    selected.Side));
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
            if ((IsNumeric(value.Type) || value.Type is EnumTypeSymbol) && (IsNumeric(target) || target is EnumTypeSymbol))
            {
                var storage = ScalarStorage(target);
                var context = CastContext(syntax);
                if (checkConstant && !IsUnchecked(context) && !IntegerTypes.IsNative(storage) && Constant(syntax, !IsUnchecked(context)) is { } source)
                {
                    bool overflow;
                    if (NumericTypes.IsFloating(source.Type) || NumericTypes.IsFloating(storage))
                    {
                        try { NumericTypes.Convert(source.Value, source.Type, storage, true); overflow = false; }
                        catch (OverflowException) { overflow = true; }
                    }
                    else overflow = !IntegerTypes.Fits(IntegerTypes.Value(source.Value, source.Type), storage);
                    if (overflow) diagnostics.Report("SHP1004", "数值常量转换超出目标底层范围；需要显式 unchecked。", syntax);
                }
                return ConvertScalar(value, target, SourceLocation.At(syntax), IsChecked(context));
            }
            return value;
        }
    }
}