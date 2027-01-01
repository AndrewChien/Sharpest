using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly HashSet<NamedTypeSymbol> boundTypeInterfaces = [];
    private readonly HashSet<NamedTypeSymbol> checkedImplementations = [];
    private readonly HashSet<FunctionSymbol> interfaceMethods = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<(TypeParameterSymbol Parameter, int Method), FunctionSymbol> constraintMethods = [];
    private readonly Dictionary<FunctionSymbol, FunctionSymbol> constraintDeclarations = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<FunctionSymbol, List<FunctionSymbol>> constraintOverloads = new(ReferenceEqualityComparer.Instance);
    private sealed record ConstraintCallBinding(FunctionSymbol Contract, IReadOnlyDictionary<string, TypeSymbol> TypeArguments,
        IReadOnlyList<TypeSymbol>? MethodArguments = null);
    private readonly Dictionary<SyntaxNode, ConstraintCallBinding> constraintCallBindings = [];
    private bool bindingInterfaceType;
    private bool bindingConstraintShape;

    private NamedTypeSymbol? BindInterfaceType(TypeSyntax syntax, string container, string code)
    {
        var previous = bindingInterfaceType;
        bindingInterfaceType = true;
        TypeSymbol type;
        try { type = BindType(syntax, false, container); }
        finally { bindingInterfaceType = previous; }
        if (type is NamedTypeSymbol { IsInterface: true } contract) return contract;
        diagnostics.Report(code, "此处需要已声明的用户接口；class 基类和类型参数依赖约束尚未开放。", syntax);
        return null;
    }

    private void BindInterfaceConstraints(IReadOnlyList<TypeParameterSymbol> parameters,
        IEnumerable<TypeParameterConstraintClauseSyntax> clauses, string container)
    {
        var previous = bindingConstraintShape;
        bindingConstraintShape = true;
        try
        {
            foreach (var parameter in parameters)
            {
                var contracts = new List<NamedTypeSymbol>();
                foreach (var clause in clauses.Where(c => c.Name.Identifier.ValueText == parameter.Name))
                foreach (var constraint in clause.Constraints.OfType<TypeConstraintSyntax>())
                {
                    if (constraint.Type is IdentifierNameSyntax name && name.Identifier.Text == "unmanaged") continue;
                    if (BindInterfaceType(constraint.Type, container, "SHP3038") is not { } contract) continue;
                    if (contracts.Contains(contract)) diagnostics.Report("SHP3038", "重复的接口约束。", constraint);
                    else contracts.Add(contract);
                }
                parameter.Interfaces = contracts;
            }
        }
        finally { bindingConstraintShape = previous; }
        if (typeFieldsReady && !bindingConstraintShape)
            foreach (var contract in parameters.SelectMany(p => p.Interfaces).Where(c => c.TypeArguments.Count != 0))
                CheckGenericArguments(genericTypes[contract.GenericDefinition ?? contract].Parameters, contract.TypeArguments, contract.FullName, clauses.First());
    }

    private NamedTypeSymbol SubstituteInterface(NamedTypeSymbol contract,
        IReadOnlyDictionary<TypeParameterSymbol, TypeSymbol> map, SyntaxNode site)
    {
        // Construct the required nominal identity before checking membership. Rechecking
        // that identity recursively would loop on I<T> where T : I<T>.
        var previous = bindingConstraintShape;
        bindingConstraintShape = true;
        try { return (NamedTypeSymbol)SubstituteType(contract, map, site); }
        finally { bindingConstraintShape = previous; }
    }

    private void EnsureTypeInterfaces(NamedTypeSymbol owner, TypeDeclarationSyntax syntax)
    {
        if (!TypeParts(syntax).Any(part => part.BaseList is not null || part.ConstraintClauses.Count != 0) || !boundTypeInterfaces.Add(owner)) return;
        if (owner.GenericDefinition is { } template) EnsureTypeInterfaces(template, syntax);
        InTypeContext(owner, () =>
        {
            if (owner.GenericDefinition is null && owner.TypeArguments.Count != 0)
            {
                BindInterfaceConstraints(owner.TypeArguments.Cast<TypeParameterSymbol>().ToArray(), TypeConstraints(syntax), owner.FullName);
                CheckPartialConstraints(owner, syntax);
            }
            var contracts = new List<NamedTypeSymbol>();
            foreach (var part in TypeParts(syntax))
            {
                var local = new HashSet<NamedTypeSymbol>();
                foreach (var entry in part.BaseList?.Types ?? default)
                {
                    // Publish the nominal base list before checking recursive self constraints.
                    var previous = bindingConstraintShape;
                    bindingConstraintShape = true;
                    NamedTypeSymbol? contract;
                    try { contract = BindInterfaceType(entry.Type, owner.FullName, "SHP0002"); }
                    finally { bindingConstraintShape = previous; }
                    if (contract is null) continue;
                    if (owner.IsStatic) diagnostics.Report("SHP3040", "静态类不能实现接口。", entry);
                    if (!local.Add(contract)) diagnostics.Report("SHP3040", "重复的接口实现或继承。", entry);
                    if (!contracts.Contains(contract)) contracts.Add(contract);
                }
            }
            owner.Interfaces = contracts;
        });
        if (typeFieldsReady && !bindingConstraintShape)
            foreach (var contract in owner.Interfaces.Where(c => c.TypeArguments.Count != 0))
                CheckGenericArguments(genericTypes[contract.GenericDefinition ?? contract].Parameters, contract.TypeArguments, contract.FullName, syntax);
    }

    private static IReadOnlyList<NamedTypeSymbol> InterfaceClosure(IEnumerable<NamedTypeSymbol> roots)
    {
        var result = roots.Distinct().ToList();
        var seen = result.ToHashSet();
        for (var index = 0; index < result.Count; index++)
            foreach (var parent in result[index].Interfaces)
                if (seen.Add(parent)) result.Add(parent);
        return result;
    }

    private bool Implements(TypeSymbol argument, NamedTypeSymbol contract) => argument switch
    {
        TypeParameterSymbol parameter => InterfaceClosure(parameter.Interfaces).Contains(contract),
        NamedTypeSymbol { IsInterface: false } named => InterfaceClosure(named.Interfaces).Contains(contract),
        _ => false
    };

    private void CheckInterfaceDeclarations()
    {
        foreach (var (type, _) in typeDeclarations)
        {
            if (type.IsInterface && InterfaceClosure(type.Interfaces).Contains(type))
                diagnostics.Report("SHP3040", $"接口 {type} 的继承包含循环。", type.Location);
            if (!type.IsInterface) CheckInterfaceImplementation(type);
        }
    }

    private void CheckInterfaceImplementation(NamedTypeSymbol type)
    {
        if (type.IsInterface || type.Interfaces.Count == 0 || !checkedImplementations.Add(type)) return;
        if (type.IsReadOnlyRecord) DeclareRecordMembers(type);
        foreach (var contract in InterfaceClosure(type.Interfaces))
        foreach (var required in functions.Values.Where(f => f.Container == contract.FullName &&
            (!genericBindings.TryGetValue(f, out var binding) || binding.Definition is null)))
        {
            if (FindInterfaceAutoProperty(type, required) is not null)
            {
                if (required.HasBorrowedResult && !required.MayReturnFrom(0))
                    diagnostics.Report("SHP3044", $"{type} 的自动属性借用来自 this，超出接口 {required.FullName} 声明的来源。", type.Location);
                continue;
            }
            var actual = FindInterfaceImplementation(type, required);
            var valid = actual is not null;
            if (!valid) diagnostics.Report("SHP3041", $"{type} 缺少 {contract}.{required.SourceName} 的 public 实现，或静态／实例、参数、返回、接收者效果不匹配。", type.Location);
            else if (IsResourceDisposal(actual!) && !IsDisposalContract(required))
                diagnostics.Report("SHP3070", "消费式 Dispose 不能实现无原生 IDisposable 契约的普通同名接口方法。", type.Location);
            else if (required.HasBorrowedResult) actual!.BorrowReturnContracts.Add(required);
        }
    }

    private FunctionSymbol? FindInterfaceImplementation(NamedTypeSymbol type, FunctionSymbol required)
    {
        var candidates = methodGroups.GetValueOrDefault(Join(type.FullName, required.SourceName)) ??
            (functions.TryGetValue(Join(type.FullName, required.SourceName), out var member) ? [member] : []);
        if (type.GenericDefinition is { } template && (required.SourceName.StartsWith("<operator:", StringComparison.Ordinal) ||
            required.SourceName.StartsWith("<conversion:", StringComparison.Ordinal) || required.SourceName is "<get_Item>" or "<set_Item>"))
        {
            // A concrete signature may collide with another overload after substitution.
            // Match on the owner's open declaration before selecting its concrete instance.
            var implementations = InterfaceClosure(template.Interfaces)
                .SelectMany(contract => methodGroups.GetValueOrDefault(Join(contract.FullName, required.SourceName)) ?? [])
                .Where(contract => ReferenceEquals(contract.GenericTemplate ?? contract, required.GenericTemplate ?? required))
                .Select(contract => FindInterfaceImplementation(template, contract)).OfType<FunctionSymbol>().ToArray();
            candidates = candidates.Where(actual => implementations.Any(implementation => ReferenceEquals(actual.GenericTemplate, implementation))).ToList();
        }
        return candidates.FirstOrDefault(actual => InterfaceMethodSignatureMatches(actual, required) && CompatibleParameterScopes(actual, required) &&
            (required.Receiver?.Mode != ParameterMode.In || actual.Receiver?.Mode == ParameterMode.In) &&
            (recordFunctions.Any(f => ReferenceEquals(f.Symbol, actual) && actual.IsAccessibleOutsideContainer) ||
             declarations.Any(d => ReferenceEquals(d.Symbol, actual) && d.Syntax.Modifiers.Any(SyntaxKind.PublicKeyword)) ||
             propertyDeclarations.Any(d => ReferenceEquals(d.Symbol, actual) && d.Syntax.Modifiers.Any(SyntaxKind.PublicKeyword) &&
                (!required.SourceName.StartsWith("<set_", StringComparison.Ordinal) ||
                    d.Syntax.AccessorList!.Accessors.Any(accessor => accessor.IsKind(initSetters.Contains(required)
                        ? SyntaxKind.InitAccessorDeclaration : SyntaxKind.SetAccessorDeclaration) && accessor.Modifiers.Count == 0))) ||
             operatorDeclarations.Any(d => ReferenceEquals(d.Symbol, actual) && d.Syntax.Modifiers.Any(SyntaxKind.PublicKeyword)) ||
             conversionDeclarations.Any(d => ReferenceEquals(d.Symbol, actual) && d.Syntax.Modifiers.Any(SyntaxKind.PublicKeyword))));
    }

    private FunctionSymbol? ResolveConstraintImplementation(NamedTypeSymbol type, ConstraintCallBinding binding,
        IReadOnlyDictionary<string, TypeSymbol> context, SyntaxNode site)
    {
        var (required, map) = ConstraintSignature(binding, context, site);
        var implementation = FindInterfaceImplementation(type, required);
        if (implementation is null)
            diagnostics.Report("SHP3041", $"{type} 缺少接口方法 {binding.Contract.SourceName} 的匹配实现。", site);
        return implementation is not null && binding.MethodArguments is { } arguments &&
            genericMethods.TryGetValue(implementation, out var definition)
                ? Instantiate(definition, arguments.Select(argument => SubstituteType(argument, map, site)).ToArray(), site)
                : implementation;
    }

    private (FunctionSymbol Symbol, Dictionary<TypeParameterSymbol, TypeSymbol> Map) ConstraintSignature(ConstraintCallBinding binding,
        IReadOnlyDictionary<string, TypeSymbol> context, SyntaxNode site)
    {
        var map = new Dictionary<TypeParameterSymbol, TypeSymbol>();
        foreach (var (name, original) in binding.TypeArguments)
            if (original is TypeParameterSymbol parameter && context.GetValueOrDefault(name) is { } actual)
                map[parameter] = actual;
        // Method parameters have their own identity; their interface constraints
        // may also mention an enclosing interface/caller type parameter.
        var methodParameters = binding.Contract.TypeArguments.Cast<TypeParameterSymbol>()
            .Select(parameter => new TypeParameterSymbol(parameter.Name, parameter.Constraint)
                { HasConstructorConstraint = parameter.HasConstructorConstraint }).ToArray();
        for (int index = 0; index < methodParameters.Length; index++)
            map[(TypeParameterSymbol)binding.Contract.TypeArguments[index]] = methodParameters[index];
        for (int index = 0; index < methodParameters.Length; index++)
            methodParameters[index].Interfaces = ((TypeParameterSymbol)binding.Contract.TypeArguments[index]).Interfaces
                .Select(contract => SubstituteInterface(contract, map, site)).ToArray();
        var signature = binding.Contract with
        {
            TypeArguments = methodParameters,
            ReturnType = SubstituteType(binding.Contract.ReturnType, map, site),
            Parameters = binding.Contract.Parameters.Select(p => p with { Type = SubstituteType(p.Type, map, site) }).ToArray()
        };
        if (initSetters.Contains(binding.Contract)) initSetters.Add(signature);
        return (signature, map);
    }

    private FunctionSymbol? ResolveConstraintMethod(TypeParameterSymbol parameter, string name, SyntaxNode site, bool? getter = false,
        bool staticMember = false, bool checkedOperators = false)
    {
        var members = InterfaceClosure(parameter.Interfaces).SelectMany(contract =>
            CheckedCandidates((methodGroups.GetValueOrDefault(Join(contract.FullName, name)) ?? [])
                .Concat(checkedOperators ? methodGroups.GetValueOrDefault(Join(contract.FullName, name[..^1] + ":checked>")) ?? [] : []), checkedOperators)
                .Concat(methodGroups.GetValueOrDefault(Join(contract.FullName, "<get_"+name+">")) ??
                    (functions.TryGetValue(Join(contract.FullName, "<get_"+name+">"), out var property) ? [property] : []))
                .Concat(methodGroups.GetValueOrDefault(Join(contract.FullName, "<set_"+name+">")) ??
                    (functions.TryGetValue(Join(contract.FullName, "<set_"+name+">"), out var setter) ? [setter] : []))
                .Select(method => (Contract: contract, Method: method))).ToArray();
        var candidates = members.Where(entry => !members.Any(other => other.Contract != entry.Contract &&
            InterfaceClosure(other.Contract.Interfaces).Contains(entry.Contract))).Select(entry => entry.Method).ToArray();
        if (candidates.Length == 0) return null;
        if (candidates.Select(method => method.Container).Distinct().Count() != 1)
        {
            diagnostics.Report("SHP3042", $"{parameter} 的接口约束中存在多个 {name} 成员；当前调用有歧义。", site);
            return null;
        }
        if (getter is { } isGetter) candidates = candidates.Where(method => isGetter
            ? method.SourceName.StartsWith("<get_", StringComparison.Ordinal)
            : !method.SourceName.StartsWith("<get_", StringComparison.Ordinal) && !method.SourceName.StartsWith("<set_", StringComparison.Ordinal)).ToArray();
        candidates = candidates.Where(method => (method.Receiver is null) == staticMember).ToArray();
        if (candidates.Length == 0) return null;
        var signatures = new List<FunctionSymbol>();
        foreach (var method in candidates)
        {
            var symbol = ConstraintMethod(parameter, method);
            signatures.Add(symbol);
        }
        if (signatures.Count > 1)
            foreach (var signature in signatures) constraintOverloads[signature] = signatures;
        return signatures[0];
    }

    private FunctionSymbol ConstraintMethod(TypeParameterSymbol parameter, FunctionSymbol method)
    {
        var key = (parameter, method.Id);
        if (!constraintMethods.TryGetValue(key, out var symbol))
        {
            var receiver = method.Receiver is { } originalReceiver
                ? new VariableSymbol(nextVariable++, "this", parameter, method.Location, originalReceiver.Mode) : null;
            var arguments = method.Parameters.Select((p, index) => index == 0 && receiver is not null ? receiver :
                new VariableSymbol(nextVariable++, p.Name, p.Type, p.Location, p.Mode) { IsParams = p.IsParams, IsScoped = p.IsScoped }).ToArray();
            symbol = new FunctionSymbol(-1 - constraintMethods.Count, method.Name,
                genericMethods.ContainsKey(method) ? method.Container : "<constraint>", method.ReturnType,
                arguments, method.Location, true, method.ReturnMode)
                { Receiver = receiver, BorrowReturnSources = method.BorrowReturnSources, SourceName = method.SourceName,
                    TypeArguments = method.TypeArguments, IsCheckedOperator = method.IsCheckedOperator };
            constraintMethods.Add(key, symbol);
            constraintDeclarations.Add(symbol, method);
            if (initSetters.Contains(method)) initSetters.Add(symbol);
            if (setterGetters.TryGetValue(method, out var getter))
                setterGetters.Add(symbol, getter is null ? null : ConstraintMethod(parameter, getter));
            if (genericMethods.TryGetValue(method, out var definition))
            {
                genericMethods.Add(symbol, definition with { Symbol = symbol });
                genericBindings.Add(symbol, genericBindings[method]);
                if (optionalMethods.TryGetValue(method, out var optional)) optionalMethods.Add(symbol, optional);
            }
            else methodDefaults.Add(symbol, GetMethodDefaults(method));
        }
        return symbol;
    }

    private sealed partial class BodyBinder
    {
        // Keep lexical slots separate: a method/local type parameter can hide an owner's name.
        private Dictionary<string, TypeSymbol> ConstraintTypeContext()
        {
            var result = new Dictionary<string, TypeSymbol>();
            foreach (var (name, type) in frontend.activeTypeArguments ?? new Dictionary<string, TypeSymbol>())
                result["active:"+name] = type;
            if (frontend.genericTypeOwners.TryGetValue(function.Container, out var owner))
                for (int index = 0; index < owner.TypeArguments.Count; index++) result["owner:"+index] = owner.TypeArguments[index];
            var depth = 0;
            for (var context = declarationContext; context is not null; context = context.Binder.declarationContext, depth++)
                foreach (var (name, type) in context.TypeArguments ?? new Dictionary<string, TypeSymbol>())
                    result[$"outer:{depth}:{name}"] = type;
            return result;
        }
    }
}
