using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly Dictionary<FunctionSymbol,(ParameterListSyntax Parameters, LocalFunctionContext? Local)> optionalMethods = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<FunctionSymbol,HirExpression?[]> methodDefaults = new(ReferenceEqualityComparer.Instance);
    // An interface contract can differ from the implementation selected during concrete rebinding.
    private readonly Dictionary<InvocationExpressionSyntax,HirExpression?[]> callDefaults = [];

    private void BindMethodDefaults()
    {
        // Binding a default can discover a generic owner and its members.
        while(optionalMethods.Keys.Any(symbol=>!methodDefaults.ContainsKey(symbol)))
            foreach(var symbol in optionalMethods.Keys.ToArray()) GetMethodDefaults(symbol);
    }

    private HirExpression?[] GetMethodDefaults(FunctionSymbol symbol)
    {
        if(methodDefaults.TryGetValue(symbol,out var existing)) return existing;
        var values=new HirExpression?[symbol.Parameters.Count];
        methodDefaults.Add(symbol,values);
        if(!optionalMethods.TryGetValue(symbol,out var declaration) &&
            !(symbol.GenericTemplate is { } template && optionalMethods.TryGetValue(template,out declaration))) return values;
        var (parameters,local)=declaration;
        var previous=activeTypeArguments;
        activeTypeArguments=null;
        try
        {
            InFunctionContext(symbol,()=>
            {
                if(local is not null) activeTypeArguments=local.TypeArguments;
                if(parameters.Parent is DelegateDeclarationSyntax { TypeParameterList: { } delegateParameters })
                    activeTypeArguments=delegateParameters.Parameters.Zip(symbol.TypeArguments)
                        .ToDictionary(pair=>pair.First.Identifier.ValueText,pair=>pair.Second);
                var typeParameters=parameters.Parent switch
                {
                    MethodDeclarationSyntax method=>method.TypeParameterList,
                    LocalFunctionStatementSyntax function=>function.TypeParameterList,
                    _=>null
                };
                if(typeParameters is not null && genericBindings.TryGetValue(symbol,out var binding))
                {
                    var map=activeTypeArguments is null?new Dictionary<string,TypeSymbol>():new(activeTypeArguments);
                    foreach(var pair in typeParameters.Parameters.Zip(binding.Arguments))
                        map[pair.First.Identifier.ValueText]=pair.Second;
                    activeTypeArguments=map;
                }
                var context=new FunctionSymbol(-1,"<defaults>",symbol.Container,TypeSymbol.Void,[],symbol.Location);
                var binder=local is null?new BodyBinder(this,diagnostics,context):local.Binder.CreateLocalDefaultBinder(local,context);
                int offset=symbol.Receiver is null?0:1;
                for(int index=0;index<parameters.Parameters.Count;index++)
                    if(parameters.Parameters[index].Default is { } fallback)
                        values[index+offset]=binder.BindParameterDefault(symbol.Parameters[index+offset].Type,fallback.Value);
            });
        }
        finally { activeTypeArguments=previous; }
        return values;
    }

    private HirExpression?[] GetCallDefaults(FunctionSymbol target,InvocationExpressionSyntax invocation,FunctionSymbol caller)
    {
        if(IsConcreteGenericFunction(caller) && callDefaults.TryGetValue(invocation,out var original))
            return original.Select((value,index)=>SubstituteParameterDefault(value,target.Parameters[index].Type)).ToArray();
        var values=GetMethodDefaults(target);
        if(IsOpenFunction(caller)) callDefaults.TryAdd(invocation,values);
        return values;
    }

    private static HirExpression? SubstituteParameterDefault(HirExpression? value, TypeSymbol type) => value is null || value.Type == type ? value :
        value switch
        {
            HirDefault fallback => new HirDefault(type, fallback.Location),
            HirVariant { Payload: null } variant => new HirVariant((VariantTypeSymbol)type, variant.Tag, null, variant.Location),
            _ => throw new InvalidOperationException("Only type-dependent default/empty values require substitution.")
        };
}
