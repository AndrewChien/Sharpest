using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly Dictionary<FunctionSymbol,BaseMethodDeclarationSyntax> optionalMethods = new(ReferenceEqualityComparer.Instance);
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
        var syntax=optionalMethods.GetValueOrDefault(symbol) ??
            (symbol.GenericTemplate is { } template?optionalMethods.GetValueOrDefault(template):null);
        if(syntax is null) return values;
        var previous=activeTypeArguments;
        activeTypeArguments=null;
        try
        {
            InFunctionContext(symbol,()=>
            {
                if(syntax is MethodDeclarationSyntax method && genericBindings.TryGetValue(symbol,out var binding))
                {
                    var map=activeTypeArguments is null?new Dictionary<string,TypeSymbol>():new(activeTypeArguments);
                    foreach(var pair in method.TypeParameterList!.Parameters.Zip(binding.Arguments))
                        map[pair.First.Identifier.ValueText]=pair.Second;
                    activeTypeArguments=map;
                }
                var context=new FunctionSymbol(-1,"<defaults>",symbol.Container,TypeSymbol.Void,[],symbol.Location);
                var binder=new BodyBinder(this,diagnostics,context);
                int offset=symbol.Receiver is null?0:1;
                for(int index=0;index<syntax.ParameterList.Parameters.Count;index++)
                    if(syntax.ParameterList.Parameters[index].Default is { } fallback)
                        values[index+offset]=binder.BindParameterDefault(symbol.Parameters[index+offset].Type,fallback.Value);
            });
        }
        finally { activeTypeArguments=previous; }
        return values;
    }

    private HirExpression?[] GetCallDefaults(FunctionSymbol target,InvocationExpressionSyntax invocation,FunctionSymbol caller)
    {
        if(IsConcreteGenericFunction(caller) && callDefaults.TryGetValue(invocation,out var original))
            return original.Select((value,index)=>value is null || value.Type==target.Parameters[index].Type?value:
                value switch
                {
                    HirDefault fallback=>new HirDefault(target.Parameters[index].Type,fallback.Location),
                    HirVariant { Payload:null } variant=>new HirVariant((VariantTypeSymbol)target.Parameters[index].Type,variant.Tag,null,variant.Location),
                    _=>throw new InvalidOperationException("Only type-dependent default/empty values require substitution.")
                }).ToArray();
        var values=GetMethodDefaults(target);
        if(IsOpenFunction(caller)) callDefaults.TryAdd(invocation,values);
        return values;
    }
}
