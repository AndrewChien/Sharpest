using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    // Concrete bodies retain the names checked on the open template's interface contract.
    private readonly Dictionary<InvocationExpressionSyntax,int[]> namedArgumentOrders = [];

    private sealed partial class BodyBinder
    {
        private bool BindNamedArgumentOrder(FunctionSymbol target,InvocationExpressionSyntax invocation,out int[]? order,bool extension = false)
        {
            order=null;
            if (frontend.argumentShapes.TryGetValue(invocation, out var shape)) { order = shape.Positions; return true; }
            if(frontend.IsConcreteGenericFunction(function) && frontend.namedArgumentOrders.TryGetValue(invocation,out var original))
            {
                order=original;return true;
            }
            if(!BindNamedArgumentOrder(target,invocation.ArgumentList.Arguments,invocation,out order,extension))return false;
            if(order is not null && frontend.IsOpenFunction(function))frontend.namedArgumentOrders.TryAdd(invocation,order);
            return true;
        }

        private bool BindNamedArgumentOrder(FunctionSymbol target,SeparatedSyntaxList<ArgumentSyntax> supplied,SyntaxNode context,out int[]? order,bool extension = false,bool reportErrors = true,bool expanded = false)
        {
            order=null;
            int offset=target.Receiver is not null || extension?1:0;
            if(!expanded && !supplied.Any(a=>a.NameColon is not null) && supplied.Count==target.Parameters.Count-offset)return true;
            if(!expanded && supplied.Count>target.Parameters.Count-offset)
            {
                if(reportErrors)diagnostics.Report("SHP1004",$"{target.FullName} 需要 {target.Parameters.Count-offset} 个参数。",context);
                return false;
            }
            var positions=new int[supplied.Count];var used=new bool[target.Parameters.Count-offset];bool reordered=false;
            for(int i=0;i<supplied.Count;i++)
            {
                var name=supplied[i].NameColon?.Name.Identifier.ValueText;
                int position=expanded ? Math.Min(i, used.Length-1) : i;
                if(name is not null)
                {
                    position=-1;
                    for(int p=offset;p<target.Parameters.Count;p++)
                        if(target.Parameters[p].Name==name){position=p-offset;break;}
                }
                if(position<0 || position>=used.Length || used[position] && !(expanded && position==used.Length-1 && name is null) || name is null && reordered || expanded && name is not null && position==used.Length-1)
                {
                    if(reportErrors)diagnostics.Report("SHP3049","具名实参必须匹配未使用的形参；乱序具名实参之后不能出现位置实参。",supplied[i]);
                    return false;
                }
                positions[i]=position;used[position]=true;
                if(name is not null && position!=i)reordered=true;
            }
            var defaults=frontend.GetMethodDefaults(target);
            if(used.Where((present,index)=>!present && !(expanded && index==used.Length-1) && defaults[index+offset] is null).Any())
            {
                if(reportErrors)diagnostics.Report("SHP1004",$"{target.FullName} 缺少必需参数。",context);
                return false;
            }
            order=positions;return true;
        }
    }
}
