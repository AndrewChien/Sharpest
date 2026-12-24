namespace Sharpest.Variants;
struct Layouts
{
    public Option<int> Scalar;
    public Option<bool> Boolean;
    public Option<Option<bool>> NestedBoolean;
    public Option<Option<Node>> NestedNode;
    public Option<Flags> FlagFields;
    public Result<Flags,int> FlagResult;
    public Option<Result<Flags,int>> NestedFlagResult;
    public Option<Result<Node,Node>> NestedNodeResult;
    public Result<Node,Owner> Reverse;
    public Option<Node> Niche;
    public Option<Point> Fields;
    public Option<Owner> Embedded;
    public Result<Owner,Node> Both;
    public Result<System.Collections.Generic.List<Node>,int> Owned;
}
static class Layout { static int Main() => 0; }
