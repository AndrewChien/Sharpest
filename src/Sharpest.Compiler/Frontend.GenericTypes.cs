using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed record GenericType(NamedTypeSymbol Symbol, TypeDeclarationSyntax Syntax,
        IReadOnlyList<TypeParameterSymbol> Parameters);
    private sealed record GenericTypeKey(GenericType Definition, IReadOnlyList<TypeSymbol> Arguments);
    private sealed class GenericTypeKeyComparer : IEqualityComparer<GenericTypeKey>
    {
        public bool Equals(GenericTypeKey? left, GenericTypeKey? right) => left is not null && right is not null &&
            ReferenceEquals(left.Definition, right.Definition) && left.Arguments.SequenceEqual(right.Arguments);
        public int GetHashCode(GenericTypeKey key)
        {
            var hash=new HashCode();hash.Add(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(key.Definition));
            foreach(var argument in key.Arguments) hash.Add(argument);
            return hash.ToHashCode();
        }
    }
    private readonly Dictionary<NamedTypeSymbol, GenericType> genericTypes=[];
    private readonly Dictionary<GenericTypeKey, NamedTypeSymbol> genericTypeInstances=new(new GenericTypeKeyComparer());
    private readonly Dictionary<string, NamedTypeSymbol> genericTypeOwners=new(StringComparer.Ordinal);
    private readonly HashSet<NamedTypeSymbol> collectedFields=[];
    private readonly HashSet<NamedTypeSymbol> collectedMethods=[];
    private readonly HashSet<NamedTypeSymbol> collectedGetters=[];
    private readonly HashSet<NamedTypeSymbol> collectedConstructors=[];
    private bool genericMembersReady;
    private bool typeFieldsReady;
    private int genericTypeDepth;

    private IReadOnlyList<TypeParameterSymbol> CollectTypeParameters(TypeParameterListSyntax list,
        IEnumerable<TypeParameterConstraintClauseSyntax> constraints)
    {
        var parameters = new List<TypeParameterSymbol>();
        foreach (var parameter in list.Parameters)
        {
            var clauses = constraints.Where(c => c.Name.Identifier.ValueText == parameter.Identifier.ValueText).ToArray();
            var kind = TypeParameterConstraint.Any;
            var constructor = false;
            if (clauses.Length > 1 || parameter.AttributeLists.Count != 0 || !parameter.VarianceKeyword.IsKind(SyntaxKind.None))
                diagnostics.Report("SHP3038", "重复的约束子句、参数属性和变型尚未开放。", parameter);
            if (clauses.Length == 1)
                for (var index = 0; index < clauses[0].Constraints.Count; index++)
                {
                    var entry = clauses[0].Constraints[index];
                    if (entry is ConstructorConstraintSyntax)
                    {
                        if (constructor || index != clauses[0].Constraints.Count - 1 || kind is TypeParameterConstraint.Struct or TypeParameterConstraint.Unmanaged)
                            diagnostics.Report("SHP3038", "new() 约束只能出现一次、必须位于末尾，且不能与 struct 或 unmanaged 同时声明。", entry);
                        constructor = true;
                        continue;
                    }
                    var category = entry switch
                    {
                        ClassOrStructConstraintSyntax c when c.ClassOrStructKeyword.IsKind(SyntaxKind.ClassKeyword) && c.QuestionToken.IsKind(SyntaxKind.None) => TypeParameterConstraint.Class,
                        ClassOrStructConstraintSyntax c when c.ClassOrStructKeyword.IsKind(SyntaxKind.StructKeyword) => TypeParameterConstraint.Struct,
                        TypeConstraintSyntax { Type: IdentifierNameSyntax n } when n.Identifier.Text == "unmanaged" => TypeParameterConstraint.Unmanaged,
                        _ => TypeParameterConstraint.Any
                    };
                    if (category != TypeParameterConstraint.Any)
                    {
                        if (index != 0) diagnostics.Report("SHP3038", "class、struct、unmanaged 类别约束只能出现一次且位于首位。", entry);
                        else kind = category;
                    }
                    else if (entry is not TypeConstraintSyntax)
                        diagnostics.Report("SHP3038", "当前支持类别约束、用户接口约束和 new()；其他约束尚未开放。", entry);
                }
            if (parameters.Any(p => p.Name == parameter.Identifier.ValueText)) diagnostics.Report("SHP1003", "泛型类型参数名称重复。", parameter);
            else parameters.Add(new(parameter.Identifier.ValueText, kind) { HasConstructorConstraint = constructor });
        }
        foreach (var clause in constraints)
            if (!parameters.Any(p => p.Name == clause.Name.Identifier.ValueText)) diagnostics.Report("SHP3038", "约束需要引用本声明的类型参数。", clause);
        return parameters;
    }

    private void InTypeContext(NamedTypeSymbol owner, Action action)
    {
        var previous=activeTypeArguments;
        if(owner.TypeArguments.Count!=0)
        {
            var definition=genericTypes[owner.GenericDefinition??owner];
            activeTypeArguments=definition.Parameters.Zip(owner.TypeArguments).ToDictionary(p=>p.First.Name,p=>p.Second);
        }
        try { action(); } finally { activeTypeArguments=previous; }
    }

    private void InFunctionContext(FunctionSymbol function, Action action)
    {
        var previous=bindingOpenTemplate;bindingOpenTemplate=IsOpenFunction(function);
        try
        {
            if(genericTypeOwners.TryGetValue(function.Container,out var owner)) InTypeContext(owner,action);
            else action();
        }
        finally { bindingOpenTemplate=previous; }
    }

    private void EnsureFields(NamedTypeSymbol owner, TypeDeclarationSyntax syntax)
    {
        if(!collectedFields.Add(owner)) return;
        CollectMemberConstants(owner,syntax);
        EnsureTypeInterfaces(owner,syntax);
        InTypeContext(owner,()=>CollectFields(owner,syntax));
    }

    private void EnsureMembers(NamedTypeSymbol owner, TypeDeclarationSyntax syntax)
    {
        InTypeContext(owner,()=>
        {
            if(collectedMethods.Add(owner))
                foreach(var method in TypeMembers(syntax).OfType<MethodDeclarationSyntax>()) CollectMethod(method,owner);
            CollectOperators(owner,syntax);
            if(collectedGetters.Add(owner))
                foreach(var property in TypeMembers(syntax).OfType<BasePropertyDeclarationSyntax>()) CollectGetter(property,owner);
            if(collectedConstructors.Add(owner))
                foreach(var constructor in TypeMembers(syntax).OfType<ConstructorDeclarationSyntax>()) CollectConstructor(constructor,owner);
        });
        CollectDisposer(owner);
        CollectMemberInitializers(owner);
        if(genericMembersReady) CheckInterfaceImplementation(owner);
        if(recordMembersReady && owner.IsReadOnlyRecord)
        {
            BindRecordDefaults(owner,(RecordDeclarationSyntax)syntax);
            DeclareRecordMembers(owner);
        }
    }

    private NamedTypeSymbol InstantiateType(GenericType definition, IReadOnlyList<TypeSymbol> arguments, SyntaxNode site)
    {
        if(!CheckGenericArguments(definition.Parameters,arguments,definition.Symbol.FullName,site)) return definition.Symbol;
        var key=new GenericTypeKey(definition,arguments);
        if(genericTypeInstances.TryGetValue(key,out var existing)) return existing;
        if(genericTypeDepth>=64 || genericTypeInstances.Count>=4096)
        {
            diagnostics.Report("SHP3039","泛型类型超过64层新实例依赖或4096个实例；请检查不断扩张的递归。",site);
            return definition.Symbol;
        }
        var template=definition.Symbol;
        var prefix=template.FullName[..template.FullName.IndexOf('<')];
        var fullName=prefix+"<"+string.Join(",",arguments)+">";
        // A concrete type can have the same display name as a template parameter.
        // The instance cache uses symbol identity; owner/member keys must stay distinct too.
        if(arguments.Any(ContainsTypeParameter) || genericTypeOwners.ContainsKey(fullName)) fullName+="#"+types.Count;
        var symbol=new NamedTypeSymbol(types.Count,template.Name,fullName,template.IsStruct,template.IsStatic,template.Location)
        {
            IsInterface=template.IsInterface,IsReadOnlyStruct=template.IsReadOnlyStruct,IsRefLike=template.IsRefLike,
            IsReadOnlyRecord=template.IsReadOnlyRecord,
            GenericDefinition=template,TypeArguments=arguments
        };
        genericTypeInstances.Add(key,symbol);types.Add(fullName,symbol);genericTypeOwners.Add(fullName,symbol);
        typeDeclarations.Add((symbol,definition.Syntax));
        genericTypeDepth++;
        try
        {
            EnsureFields(symbol,definition.Syntax);
            if(typeFieldsReady) EnsureRecordEqualityInterface(symbol,site);
            if(genericMembersReady) EnsureMembers(symbol,definition.Syntax);
        }
        finally { genericTypeDepth--; }
        return symbol;
    }

    private TypeSymbol? ResolveGenericType(string name, string container, SyntaxNode site)
    {
        if(!name.Contains('<')) return null;
        var syntax=site is NameSyntax original && original.ToString()==name ? original : SyntaxFactory.ParseName(name);
        var generic=syntax as GenericNameSyntax??(syntax as QualifiedNameSyntax)?.Right as GenericNameSyntax??(syntax as AliasQualifiedNameSyntax)?.Name as GenericNameSyntax;
        if(site is MemberAccessExpressionSyntax {Name:GenericNameSyntax member} && site.ToString()==name) generic=member;
        if(generic is null) return null;
        var prefix=syntax is QualifiedNameSyntax qualified?qualified.Left+".":syntax is AliasQualifiedNameSyntax alias?alias.Alias+"::":"";
        var key=prefix+generic.Identifier.ValueText+"`"+generic.TypeArgumentList.Arguments.Count;
        var template=ResolveType(key,container,site);
        if(template is DelegateTypeSymbol callable && genericDelegates.TryGetValue(callable,out var delegateDefinition))
            return InstantiateDelegate(delegateDefinition,generic.TypeArgumentList.Arguments.Select(t=>BindType(t,false,container)).ToArray(),site);
        if(template is not NamedTypeSymbol named || !genericTypes.TryGetValue(named,out var definition)) return null;
        var arguments=generic.TypeArgumentList.Arguments.Select(t=>BindType(t,false,container)).ToArray();
        return InstantiateType(definition,arguments,site);
    }

    private bool IsOpenFunction(FunctionSymbol function) => genericBindings.TryGetValue(function,out var binding) && binding.IsOpen ||
        genericTypeOwners.TryGetValue(function.Container,out var owner) && ContainsTypeParameter(owner);

    private bool IsConcreteGenericFunction(FunctionSymbol function) => !IsOpenFunction(function) &&
        (genericBindings.ContainsKey(function) || genericTypeOwners.ContainsKey(function.Container));

    private void LinkTypeMember(FunctionSymbol function, NamedTypeSymbol owner)
    {
        if(owner.GenericDefinition is not { } template) return;
        var definition=genericTypes[template];EnsureMembers(template,definition.Syntax);
        function.GenericTemplate=functions.GetValueOrDefault(Join(template.FullName,function.Name));
    }

    private bool SameTypeDefinition(string left, string right) => left==right ||
        genericTypeOwners.TryGetValue(left,out var first) && genericTypeOwners.TryGetValue(right,out var second) &&
        (first.GenericDefinition??first)==(second.GenericDefinition??second);

    private void CheckTypeArguments()
    {
        foreach(var (key,_) in genericTypeInstances.ToArray())
            CheckGenericArguments(key.Definition.Parameters,key.Arguments,key.Definition.Symbol.FullName,key.Definition.Syntax);
        foreach(var (key,_) in genericDelegateInstances.ToArray())
            CheckGenericArguments(key.Definition.Parameters,key.Arguments,key.Definition.Symbol.FullName,key.Definition.Syntax);
    }

    private void CheckTypeLayouts()
    {
        foreach(var (symbol,_) in typeDeclarations)
        {
            if(symbol.IsInterface) continue;
            try
            {
                if(genericTypes.Count!=0) CheckInline(symbol,[]);
                if(ContainsTypeParameter(symbol)) continue;
                _=symbol.IsStruct?TargetLayout.Get(symbol):symbol.IsStatic?null:TargetLayout.GetObjectPayload(symbol);
            }
            catch(Exception error) when(error is ArgumentException or OverflowException)
            { diagnostics.Report("SHP3002",$"无法计算 {symbol} 的有限布局：{error.Message}",symbol.Location); }
        }
        static void CheckInline(NamedTypeSymbol type, HashSet<NamedTypeSymbol> active)
        {
            if(!active.Add(type)) throw new ArgumentException("递归的内嵌布局。");
            foreach(var field in type.Fields) Check(field.Type,active);
            active.Remove(type);
        }
        static void Check(TypeSymbol type, HashSet<NamedTypeSymbol> active)
        {
            if(type is NamedTypeSymbol {IsStruct:true} named) CheckInline(named,active);
            if(type is VariantTypeSymbol variant)
            {
                Check(variant.ValueType,active);
                if(variant.ErrorType is { } error) Check(error,active);
            }
        }
    }
}
