namespace Sharpest.Compiler;

public sealed class SharpestPanicException(string message) : Exception(message);
public sealed record InterpretationResult(int ExitCode, IReadOnlyList<string> Events, int AllocationCount,
    int DropCount, int PeakLiveObjects, long TotalAllocatedPayloadBytes, long PeakLivePayloadBytes,
    int ReallocationCount, long TotalReallocatedPayloadBytes)
{
    public string StandardOutput { get; init; } = "";
    public string StandardError { get; init; } = "";
}

// Executes HIR directly: it deliberately does not consume LLVM's lowered control-flow graph.
public sealed partial class Interpreter(HirProgram program, int stepLimit = 1_000_000, TextWriter? output = null, TextWriter? error = null, TextReader? input = null)
{
    private readonly System.Text.StringBuilder standardOutput = new();
    public string StandardOutput => standardOutput.ToString();
    private readonly System.Text.StringBuilder standardError = new();
    public string StandardError => standardError.ToString();
    private int remaining = stepLimit;
    private int depth;
    private bool panicking;
    private readonly List<Frame> frames = [];
    private readonly Stack<List<RuntimeValue>> expressionRoots = [];
    private readonly List<string> events = [];
    private int allocations;
    private int drops;
    private int reallocations;
    private long totalReallocatedPayloadBytes;
    private int live;
    private int peakLive;
    private long livePayloadBytes;
    private long totalAllocatedPayloadBytes;
    private long peakLivePayloadBytes;

    private sealed class Cell(RuntimeValue value)
    {
        public RuntimeValue Value { get; set; } = value;
    }

    private sealed record RuntimePlace(Cell Root, IReadOnlyList<int> Fields)
    {
        public RuntimePlace Field(int index) => new(Root, [.. Fields, index]);
        public RuntimeValue Read()
        {
            var value = Root.Value;
            foreach (var field in Fields) value = field == -1 ? value.Variant!.Payload! : value.ReadField(field);
            return value;
        }

        public void Write(RuntimeValue value)
        {
            Root.Value = Update(Root.Value, 0);
            RuntimeValue Update(RuntimeValue current, int depth) => depth == Fields.Count ? value
                : Fields[depth] == -1 ? current with { Variant = new(current.Variant!.Tag, Update(current.Variant.Payload!, depth + 1)) }
                : current.WithField(Fields[depth], Update(current.ReadField(Fields[depth]), depth + 1));
        }
    }

    private sealed record RuntimeArgument(RuntimeValue? Value, RuntimePlace? Reference = null);

    private sealed class Frame
    {
        public List<List<int>> Scopes { get; } = [[]];
        public Dictionary<int, RuntimePlace> Places { get; } = [];
        public HashSet<int> Borrowed { get; } = [];
        public HashSet<int> ReferenceLocals { get; } = [];
        // A local alias adds no root and may outlive its final valid use under NLL.
        public List<RuntimeValue> HiddenOwners { get; } = [];
        public List<OwnedObject> StackBuffers { get; } = [];
        public IEnumerable<RuntimeValue> Values => Places.Where(p => !ReferenceLocals.Contains(p.Key)).Select(p => p.Value.Read()).Concat(HiddenOwners);
        public RuntimeValue this[int id]
        {
            get => Places[id].Read();
            set
            {
                if (Places.TryGetValue(id, out var place)) place.Write(value);
                else Places.Add(id, new(new Cell(value), []));
            }
        }

    }

    private sealed class OwnedObject(int id, TypeSymbol type, RuntimeValue[] fields, long payloadBytes)
    {
        public int Id { get; } = id;
        public TypeSymbol Type { get; } = type;
        public RuntimeValue[] Fields { get; set; } = fields;
        public long PayloadBytes { get; set; } = payloadBytes;
        public bool Alive { get; set; } = true;
    }

    public int Run() => Run([]);

    public int Run(IReadOnlyList<string> arguments)
    {
        try { return RunCore(arguments); }
        finally { ReleaseNativeImports(); }
    }

    private int RunCore(IReadOnlyList<string> arguments)
    {
        var entry = program.EntryPoint ?? throw new InvalidOperationException("库编译没有可执行 Main。");
        if (entry.Parameters.Count == 0) return (int)Call(entry, []).Value!.Scalar;
        var roots = new List<RuntimeValue>();
        expressionRoots.Push(roots);
        try
        {
            var encoding = new System.Text.UTF8Encoding(false, true);
            var values = new RuntimeValue[arguments.Count];
            for (var index = 0; index < values.Length; index++)
            {
                var bytes = encoding.GetBytes(arguments[index]);
                values[index] = bytes.Length == 0 ? RuntimeValue.Default(TypeSymbol.String)
                    : Allocate(TypeSymbol.String, bytes.Select(b => new RuntimeValue(TypeSymbol.Byte, b)).ToArray(), bytes.Length);
            }
            var array = Allocate(entry.Parameters[0].Type, values, (long)values.Length * TargetLayout.Get(TypeSymbol.String).Size);
            foreach (var value in values) Adopt(value);
            return (int)Call(entry, [new(array)]).Value!.Scalar;
        }
        catch (System.Text.EncoderFallbackException)
        {
            throw new SharpestPanicException("命令行参数包含无效的 UTF-16。");
        }
        finally
        {
            expressionRoots.Pop();
            DropTemporaries(roots);
        }
    }

    public InterpretationResult RunWithResources() => RunWithResources([]);

    public InterpretationResult RunWithResources(IReadOnlyList<string> arguments)
    {
        var result = Run(arguments);
        if (live != 0 || livePayloadBytes != 0) throw new InvalidOperationException("参考执行器检测到拥有对象泄漏。");
        return new(result, events.ToArray(), allocations, drops, peakLive, totalAllocatedPayloadBytes, peakLivePayloadBytes,
            reallocations, totalReallocatedPayloadBytes) { StandardOutput = this.StandardOutput, StandardError = this.StandardError };
    }

    private void Step()
    {
        if (--remaining < 0)
        {
            panicking = true;
            throw new SharpestPanicException("参考执行器达到步数限制。");
        }
    }

    private RuntimeArgument Call(FunctionSymbol function, RuntimeArgument[] arguments)
    {
        Step();
        if (function.NativeImport is not null) return new(InvokeNativeImport(function, arguments));
        if (++depth > 256)
        {
            panicking = true;
            throw new SharpestPanicException("参考执行器达到递归深度限制。");
        }
        var frame = new Frame();
        frames.Add(frame);
        try
        {
            for (var i = 0; i < arguments.Length; i++)
            {
                var id = function.Parameters[i].Id;
                if (arguments[i].Reference is { } reference)
                {
                    frame.Places.Add(id, reference);
                    frame.Borrowed.Add(id);
                }
                else
                {
                    var value = arguments[i].Value!;
                    Adopt(value);
                    frame[id] = value;
                }
                frame.Scopes[0].Add(id);
            }
            var body = program.Functions.Single(f => f.Symbol.Id == function.Id).Body;
            var result = Execute(body, frame);
            return new(result.Value ?? RuntimeValue.Default(TypeSymbol.Void), result.Reference);
        }
        finally
        {
            EndScope(frame);
            foreach (var storage in frame.StackBuffers) storage.Alive = false;
            frames.RemoveAt(frames.Count - 1);
            depth--;
        }
    }

    private enum Flow { Normal, Return, Break, Continue, SwitchJump }
    private readonly record struct Completion(Flow Flow, RuntimeValue? Value = null, RuntimePlace? Reference = null, int Section = -1);

    private Completion Execute(HirStatement statement, Frame frame)
    {
        Step();
        switch (statement)
        {
            case HirBlock block:
                if (block.CreatesScope) frame.Scopes.Add([]);
                try
                {
                foreach (var child in block.Statements)
                {
                    var completion = Execute(child, frame);
                    if (completion.Flow != Flow.Normal) return completion;
                }
                return default;
                }
                finally { if (block.CreatesScope) EndScope(frame); }
            case HirDeclare declaration:
                if (declaration.Initializer is HirBorrowArgument reference)
                {
                    frame.Places[declaration.Variable.Id] = FullBorrowExpression(reference.Value, frame);
                    frame.Borrowed.Add(declaration.Variable.Id);
                    frame.ReferenceLocals.Add(declaration.Variable.Id);
                    frame.Scopes[^1].Add(declaration.Variable.Id);
                    return default;
                }
                // A declaration may execute repeatedly inside a loop; an uninitialized local is not its old value.
                frame[declaration.Variable.Id] = RuntimeValue.Uninitialized(declaration.Variable.Type);
                frame.Scopes[^1].Add(declaration.Variable.Id);
                if (declaration.Initializer is not null)
                    FullExpression(declaration.Initializer, frame, install: value =>
                    {
                        Adopt(value);
                        frame[declaration.Variable.Id] = value;
                    });
                return default;
            case HirExpressionStatement expression:
                FullExpression(expression.Expression, frame, consume: false);
                return default;
            case HirReturn { Mode: not ParameterMode.Value } ret:
                return new(Flow.Return, Reference: FullBorrowExpression(ret.Value!, frame));
            case HirReturn ret: return new(Flow.Return, ret.Value is null ? null : FullExpression(ret.Value, frame, escape: true));
            case HirBreak: return new(Flow.Break);
            case HirContinue: return new(Flow.Continue);
            case HirGotoCase jump: return new(Flow.SwitchJump, Section: jump.Section);
            case HirIf branch:
                return FullExpression(branch.Condition, frame).Scalar != 0 ? Execute(branch.Then, frame)
                    : branch.Else is not null ? Execute(branch.Else, frame) : default;
            case HirSwitchStatement selection:
                return ExecuteSwitchStatement(selection, frame);
            case HirWhile loop:
                return ExecuteLoop(null, loop.Condition, [], loop.Body, frame);
            case HirDoWhile loop:
                return ExecuteLoop(null, loop.Condition, [], loop.Body, frame, testAfterBody: true);
            case HirFor loop:
                return ExecuteLoop(loop.Initializer, loop.Condition, loop.Incrementors, loop.Body, frame);
            case HirForEach loop: return ExecuteForEach(loop, frame);
            case HirEmpty: return default;
            default: throw new InvalidOperationException($"Unhandled HIR statement {statement.GetType().Name}.");
        }
    }

    private Completion ExecuteSwitchStatement(HirSwitchStatement selection, Frame frame)
    {
        var input = FullExpression(selection.Input, frame, escape: true);
        if (selection.Variable is not null)
        {
            if (selection.PreservesCopyReceiver) frame.Places[selection.Variable.Id] = BorrowPlace(selection.Input, frame);
            else frame[selection.Variable.Id] = input;
        }
        var ownsInput = !input.Type.IsCopy;
        if (ownsInput)
        {
            Adopt(input);
            frame.HiddenOwners.Add(input);
        }
        try
        {
        var fallback = Array.FindIndex(selection.Sections.ToArray(), section => section.IsDefault);
        var index = 0;
        var jumping = false;
        while (index < selection.Sections.Count)
        {
            var section = selection.Sections[index];
            frame.Scopes.Add([]);
            Completion completion;
            try
            {
                foreach (var local in section.Locals)
                {
                    Execute(new HirDeclare(local, null, local.Location), frame);
                    if (local.Mode == ParameterMode.In) frame.Borrowed.Add(local.Id);
                }
                var accepted = jumping;
                foreach (var label in section.Labels)
                {
                    if (accepted) break;
                    if (label.Test is not null)
                    {
                        if (FullExpression(label.Test, frame).Scalar == 0) continue;
                    }
                    else if (input.Variant is { } active)
                    {
                        var scalar = active.Payload is { } payload ? ScalarPatterns.Value(payload.Scalar, payload.Type) : 0;
                        if (!label.VariantCases.Any(item => item.Tag == active.Tag && item.Matches.Any(range => scalar >= range.Min && scalar <= range.Max))) continue;
                    }
                    else if (!label.Matches.Any(range => ScalarPatterns.Value(input.Scalar, input.Type) >= range.Min && ScalarPatterns.Value(input.Scalar, input.Type) <= range.Max)) continue;
                    foreach (var binding in label.Bindings) frame[binding.Id] = input;
                    foreach (var binding in label.VariantBindings)
                        frame[(binding.GuardVariable ?? binding.Variable).Id] = binding.Tag == -1 ? input : input.Variant!.Payload!;
                    accepted = label.Guard is null || FullExpression(label.Guard, frame).Scalar != 0;
                    if (accepted)
                        foreach (var binding in label.VariantBindings.Where(binding => binding.GuardVariable is not null))
                        {
                            frame[binding.Variable.Id] = binding.Tag == -1 ? input : input.Variant!.Payload!;
                            frame.HiddenOwners.Remove(input);
                            ownsInput = false;
                        }
                }
                if (!accepted)
                {
                    index++;
                    if (index == selection.Sections.Count && fallback >= 0) { index = fallback; jumping = true; }
                    continue;
                }
                // Guard observations end before the body can consume its owners.
                foreach (var local in section.Locals.Where(local => local.Mode == ParameterMode.In))
                    frame[local.Id] = RuntimeValue.Uninitialized(local.Type);
                completion = Execute(section.Body, frame);
            }
            finally { EndScope(frame); }
            if (completion.Flow != Flow.SwitchJump) return completion.Flow == Flow.Break ? default : completion;
            index = completion.Section;
            jumping = true;
        }
        return default;
        }
        finally
        {
            if (selection.Variable is not null) frame.Places.Remove(selection.Variable.Id);
            if (ownsInput)
            {
                frame.HiddenOwners.Remove(input);
                DropValue(input);
            }
        }
    }

    private Completion ExecuteLoop(HirStatement? initializer, HirExpression? condition,
        IReadOnlyList<HirExpression> incrementors, HirStatement body, Frame frame, bool testAfterBody = false)
    {
        frame.Scopes.Add([]);
        try
        {
        if (initializer is not null) Execute(initializer, frame);
        var enterBody = testAfterBody;
        while (enterBody || condition is null || FullExpression(condition, frame).Scalar != 0)
        {
            enterBody = false;
            Step();
            var completion = Execute(body, frame);
            if (completion.Flow is Flow.Return or Flow.SwitchJump) return completion;
            if (completion.Flow == Flow.Break) break;
            foreach (var incrementor in incrementors) FullExpression(incrementor, frame, consume: false);
        }
        return default;
        }
        finally { EndScope(frame); }
    }

    private Completion ExecuteForEach(HirForEach loop, Frame frame)
    {
        if (loop.Source.Type is SpanTypeSymbol) return ExecuteBorrowedForEach(loop, frame);
        var value = FullExpression(loop.Source, frame, escape: true);
        Adopt(value);
        frame.HiddenOwners.Add(value);
        var iterator = value.Iterator!;
        try
        {
            while (iterator.Next < iterator.Length)
            {
                Step();
                var element = iterator.Buffer.ReadField(iterator.Next++).RequireInitialized();
                frame.Scopes.Add([]);
                frame[loop.Variable.Id] = element;
                frame.Scopes[^1].Add(loop.Variable.Id);
                Completion completion;
                try { completion = Execute(loop.Body, frame); }
                finally { EndScope(frame); }
                if (completion.Flow is Flow.Return or Flow.SwitchJump) return completion;
                if (completion.Flow == Flow.Break) break;
            }
            return default;
        }
        finally
        {
            frame.HiddenOwners.Remove(value);
            DropValue(value);
        }
    }

    private Completion ExecuteBorrowedForEach(HirForEach loop, Frame frame)
    {
        var roots = new List<RuntimeValue>();
        var owners = new List<RuntimeValue>();
        RuntimeView view;
        expressionRoots.Push(roots);
        try
        {
            view = Evaluate(loop.Source, frame, consume: false).View!;
            owners.AddRange(roots.Where(root => ContainsStorage(root, view.Storage)));
            frame.HiddenOwners.AddRange(owners);
        }
        finally
        {
            expressionRoots.Pop();
            DropTemporaries(roots);
        }
        try
        {
            for (var index = 0; index < view.Length; index++)
            {
                Step();
                frame.Scopes.Add([]);
                var place = new RuntimePlace(new Cell(view.Storage), []).Field(view.Offset + index);
                if (loop.Variable.Mode == ParameterMode.Value) frame[loop.Variable.Id] = place.Read().RequireInitialized();
                else
                {
                    frame.Places[loop.Variable.Id] = place;
                    frame.Borrowed.Add(loop.Variable.Id);
                    frame.ReferenceLocals.Add(loop.Variable.Id);
                }
                frame.Scopes[^1].Add(loop.Variable.Id);
                Completion completion;
                try { completion = Execute(loop.Body, frame); }
                finally { EndScope(frame); }
                if (completion.Flow is Flow.Return or Flow.SwitchJump) return completion;
                if (completion.Flow == Flow.Break) break;
            }
            return default;
        }
        finally
        {
            foreach (var owner in owners.AsEnumerable().Reverse())
            {
                frame.HiddenOwners.Remove(owner);
                DropValue(owner);
            }
        }
    }

    private static bool ContainsStorage(RuntimeValue owner, RuntimeValue storage)
    {
        if (SameOwner(owner, storage)) return true;
        if (owner.Variant?.Payload is { } payload) return ContainsStorage(payload, storage);
        if (owner.List is { } list)
            return (list.Buffer.Object?.Fields ?? []).Take(list.Count).Any(field => ContainsStorage(field, storage));
        return (owner.Object?.Fields ?? owner.Fields ?? []).Any(field => ContainsStorage(field, storage));
    }

    private void EndScope(Frame frame)
    {
        foreach (var id in frame.Scopes[^1].AsEnumerable().Reverse())
        {
            if (!frame.Borrowed.Remove(id)) DropValue(frame[id]);
            frame.Places.Remove(id);
            frame.ReferenceLocals.Remove(id);
        }
        frame.Scopes.RemoveAt(frame.Scopes.Count - 1);
    }

    private RuntimeValue FullExpression(HirExpression expression, Frame frame, bool consume = true,
        bool escape = false, Action<RuntimeValue>? install = null)
    {
        // Discarded assignments keep their targets; an owned place used directly still moves.
        while (!consume && expression is HirDiscardAssignment discarded)
        {
            expression = discarded.Value;
            if (expression is HirVariable or HirField or HirIndex) consume = true;
        }
        var roots = new List<RuntimeValue>();
        expressionRoots.Push(roots);
        RuntimeValue? result = null;
        try
        {
            result = !consume && expression is HirAssign { IsPostfix: true } update
                ? Assign(update, frame, discard: true).Read() : Evaluate(expression, frame, consume);
            install?.Invoke(result);
            return result;
        }
        catch (SharpestPanicException) { panicking = true; throw; }
        finally
        {
            expressionRoots.Pop();
            DropTemporaries(roots, escape ? result : null);
        }
    }

    private RuntimePlace FullBorrowExpression(HirExpression expression, Frame frame)
    {
        var roots = new List<RuntimeValue>();
        expressionRoots.Push(roots);
        try { return BorrowPlace(expression, frame); }
        catch (SharpestPanicException) { panicking = true; throw; }
        finally
        {
            expressionRoots.Pop();
            DropTemporaries(roots);
        }
    }

    private void DropTemporaries(List<RuntimeValue> roots, RuntimeValue? escaping = null)
    {
        foreach (var value in roots.AsEnumerable().Reverse()) DropTemporary(value);
        void DropTemporary(RuntimeValue value)
        {
            if ((value.Iterator?.Buffer.Object ?? value.List?.Buffer.Object ?? value.Object) is { } resource)
            {
                if ((escaping is null || !Reaches(escaping, resource, [])) &&
                    !frames.Any(f => f.Values.Any(v => Reaches(v, resource, [])))) Drop(resource, value.Iterator?.Length ?? value.List?.Count, value.Iterator?.Next ?? 0);
            }
            else if (value.Variant?.Payload is { } payload) DropTemporary(payload);
            else if (value.Fields is { } fields)
                foreach (var field in fields) DropTemporary(field);
        }
    }

    private static string FormatTextScalar(RuntimeValue value)
    {
        if (value.Type == TypeSymbol.Char && value.Scalar is >= 0xD800 and <= 0xDFFF)
            throw new SharpestPanicException("字符文本输出不能将 UTF-16 代理码元编码为有效 UTF-8。");
        return value.Type == TypeSymbol.Bool ? (value.Scalar != 0 ? "True" : "False")
            : value.Type == TypeSymbol.Char ? ((char)value.Scalar).ToString()
            : IntegerTypes.Value(value.Scalar, value.Type).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private RuntimeValue Interpolate(HirStringInterpolation expression, Frame frame)
    {
        var bytes = new List<byte>();
        var values = expression.Parts.Select(part => part.Type == TypeSymbol.String
            ? BorrowPlace(part, frame).Read().RequireInitialized() : Evaluate(part, frame)).ToArray();
        for (int i = 0; i < expression.Parts.Count; i++)
        {
            var part = expression.Parts[i];
            byte[] added;
            if (part.Type == TypeSymbol.String)
            {
                var text = values[i];
                added = (text.Object?.Fields ?? text.Fields!).Take(SequenceLength(text)).Select(b => (byte)b.Scalar).ToArray();
            }
            else
            {
                added = new System.Text.UTF8Encoding(false, true).GetBytes(FormatTextScalar(values[i]));
            }
            if ((long)bytes.Count + added.Length > int.MaxValue)
                throw new SharpestPanicException("字符串插值长度溢出。");
            bytes.AddRange(added);
        }
        var fields = bytes.Select(b => new RuntimeValue(TypeSymbol.Byte, b)).ToArray();
        return fields.Length == 0 ? new(TypeSymbol.String, Fields: []) : Allocate(TypeSymbol.String, fields, fields.Length);
    }

    private RuntimeValue Evaluate(HirExpression expression, Frame frame, bool consume = true)
    {
        var value = EvaluateCore(expression, frame, consume);
        if (!value.Type.IsCopy && value.Type is not SpanTypeSymbol && !expressionRoots.Peek().Any(root => SameOwner(root, value)))
            expressionRoots.Peek().Add(value);
        return value;
    }

    private RuntimeValue EvaluateCore(HirExpression expression, Frame frame, bool consume)
    {
        Step();
        switch (expression)
        {
            case HirDiscardAssignment discarded: return Evaluate(discarded.Value, frame);
            case HirConstant constant: return new(constant.Type, constant.Value);
            case HirSizeOf size: return new(TypeSymbol.Int, TargetLayout.Get(size.OperandType).Size);
            case HirFunctionAddress address: return new(address.Type, Callable: address.Function);
            case HirCollection collection: return EvaluateCollection(collection, frame);
            case HirStringLiteral literal:
                return new(TypeSymbol.String, Fields: literal.Utf8.Select(b => new RuntimeValue(TypeSymbol.Byte, b)).ToArray());
            case HirConsoleReadLine line: return ReadConsoleLine(line);
            case HirConsoleWrite write:
                var consoleValue = BorrowPlace(write.Value, frame).Read().RequireInitialized();
                var consoleContent = consoleValue.Type == TypeSymbol.String
                    ? new System.Text.UTF8Encoding(false, true).GetString((consoleValue.Object?.Fields ?? consoleValue.Fields!)
                        .Take(SequenceLength(consoleValue)).Select(b => (byte)b.Scalar).ToArray())
                    : FormatTextScalar(consoleValue);
                if (consoleContent.Length == 0) return RuntimeValue.Default(TypeSymbol.Void);
                var isError = write.IsError is { } stream && Evaluate(stream, frame).Scalar != 0;
                try { (isError ? error : output)?.Write(consoleContent); }
                catch (IOException failure) { throw new SharpestPanicException($"{(isError ? "标准错误" : "标准输出")}写入失败：{failure.Message}"); }
                (isError ? standardError : standardOutput).Append(consoleContent);
                return RuntimeValue.Default(TypeSymbol.Void);
            case HirStringInterpolation text: return Interpolate(text, frame);
            case HirStringFromUtf8 text:
                var utf8Buffer = Evaluate(text.Bytes, frame);
                Adopt(utf8Buffer);
                var utf8 = (utf8Buffer.Object?.Fields ?? utf8Buffer.Fields!).Select(b => (byte)b.Scalar).ToArray();
                var utf8Offset = 0;
                while (utf8Offset < utf8.Length)
                {
                    if (System.Text.Rune.DecodeFromUtf8(utf8.AsSpan(utf8Offset), out _, out var used) != System.Buffers.OperationStatus.Done)
                    {
                        DropValue(utf8Buffer);
                        return new(text.Type, Variant: new(2, new(TypeSymbol.Int, utf8Offset)));
                    }
                    utf8Offset += used;
                }
                return new(text.Type, Variant: new(1, new(TypeSymbol.String, Fields: utf8Buffer.Fields, Object: utf8Buffer.Object)));
            case HirVariable variable:
                var variableValue = frame[variable.Variable.Id].RequireInitialized();
                if (consume && !variable.Type.IsCopy && variable.Type is not SpanTypeSymbol) frame[variable.Variable.Id] = RuntimeValue.Uninitialized(variable.Type);
                return variableValue;
            case HirField field:
                var fieldPlace = BorrowPlace(field, frame);
                var takenField = fieldPlace.Read().RequireInitialized();
                if (consume && !field.Type.IsCopy)
                    fieldPlace.Write(RuntimeValue.Uninitialized(field.Type));
                return takenField;
            case HirIndex index:
                return BorrowPlace(index, frame).Read().RequireInitialized();
            case HirArrayLength length:
                var array = BorrowPlace(length.Receiver, frame).Read().RequireInitialized();
                return new(TypeSymbol.Int, SequenceLength(array));
            case HirEmptyView empty:
                return new(empty.Type, View: new(new(empty.Type, Fields: []), 0, 0));
            case HirStaticView data:
                var staticElements = data.Initializers.Select(value => Evaluate(value, frame)).ToArray();
                return new(data.Type, View: new(new(data.Type, Fields: staticElements), 0, staticElements.Length));
            case HirRange range:
                var rangeSource = BorrowPlace(range.Receiver, frame).Read().RequireInitialized();
                var rangeStart = range.Start is null ? 0 : (int)Evaluate(range.Start, frame).Scalar;
                if (range.Receiver.Type is ArrayTypeSymbol && !range.StartEncoded && rangeStart < 0)
                    throw new SharpestPanicException("数组范围端点不能为负数。");
                var rangeEnd = range.End is null ? SequenceLength(rangeSource) : (int)Evaluate(range.End, frame).Scalar;
                if (range.Receiver.Type is ArrayTypeSymbol && !range.EndEncoded && rangeEnd < 0)
                    throw new SharpestPanicException("数组范围端点不能为负数。");
                if (range.RangeValue is { } argument)
                {
                    var value = Evaluate(argument, frame);
                    rangeStart = (int)value.ReadField(0).ReadField(0).Scalar;
                    rangeEnd = (int)value.ReadField(1).ReadField(0).Scalar;
                }
                var rangeCount = SequenceLength(rangeSource);
                if (range.StartFromEnd) rangeStart = unchecked(rangeCount - rangeStart);
                if (range.EndFromEnd) rangeEnd = unchecked(rangeCount - rangeEnd);
                if (range.StartEncoded || range.RangeValue is not null) rangeStart = IndexOffset(rangeStart, rangeCount);
                if (range.EndEncoded || range.RangeValue is not null) rangeEnd = IndexOffset(rangeEnd, rangeCount);
                if ((uint)rangeStart > (uint)rangeCount || (uint)rangeEnd > (uint)rangeCount || rangeEnd < rangeStart)
                    throw new SharpestPanicException("切片范围越界。");
                return new(range.Type, View: new(rangeSource.View?.Storage ?? rangeSource,
                    (rangeSource.View?.Offset ?? 0) + rangeStart, rangeEnd - rangeStart));
            case HirView view:
                var source = BorrowPlace(view.Receiver, frame).Read().RequireInitialized();
                var viewLength = view.LengthFirst ? (int)Evaluate(view.Length!, frame).Scalar : 0;
                var start = view.Start is null ? 0 : (int)Evaluate(view.Start, frame).Scalar;
                if (!view.LengthFirst)
                    viewLength = view.Length is null ? SequenceLength(source) - start : (int)Evaluate(view.Length, frame).Scalar;
                if ((uint)start > (uint)SequenceLength(source) || (uint)viewLength > (uint)(SequenceLength(source) - start))
                    throw new SharpestPanicException("切片范围越界。");
                var storage = source.View?.Storage ?? source;
                var offset = (source.View?.Offset ?? 0) + start;
                return new(view.Type, View: new(storage, offset, viewLength));
            case HirNewList creation:
                var capacity = (int)Evaluate(creation.Capacity, frame).Scalar;
                if (capacity < 0) throw new SharpestPanicException("List 容量不能为负数。");
                var initializedList = new RuntimeValue(creation.Type, List: new(AllocateListBuffer(creation.ListType, capacity)));
                // Keep the initialized prefix owned while later elements are evaluated.
                expressionRoots.Peek().Add(initializedList);
                foreach (var initializer in creation.Initializers)
                    AddToList(creation.ListType, initializedList.List!, Evaluate(initializer, frame));
                return initializedList;
            case HirListCapacity listCapacity:
                return new(TypeSymbol.Int, ListCapacity(BorrowPlace(listCapacity.Receiver, frame).Read().RequireInitialized().List!));
            case HirListInsert insert:
                var insertList = BorrowPlace(insert.Receiver, frame).Read().RequireInitialized().List!;
                var insertFirst = Evaluate(insert.ItemFirst ? insert.Item : insert.Index, frame);
                var insertSecond = Evaluate(insert.ItemFirst ? insert.Index : insert.Item, frame);
                var insertIndex = (insert.ItemFirst ? insertSecond : insertFirst).Scalar;
                var insertItem = insert.ItemFirst ? insertFirst : insertSecond;
                var insertCount = insertList.Count;
                if ((uint)insertIndex > (uint)insertCount) throw new SharpestPanicException("List 插入下标越界。");
                AddToList((ListTypeSymbol)insert.Receiver.Type, insertList, insertItem);
                for (var i = insertCount; i > insertIndex; i--) insertList.Buffer.Object!.Fields[i] = insertList.Buffer.Object.Fields[i - 1];
                insertList.Buffer.Object!.Fields[insertIndex] = insertItem;
                return new(TypeSymbol.Void);
            case HirListRemoveRange removeRange:
                var rangeList = BorrowPlace(removeRange.Receiver, frame).Read().RequireInitialized().List!;
                var rangeFirst = (int)Evaluate(removeRange.CountFirst ? removeRange.Count : removeRange.Index, frame).Scalar;
                var rangeSecond = (int)Evaluate(removeRange.CountFirst ? removeRange.Index : removeRange.Count, frame).Scalar;
                var rangeIndex = removeRange.CountFirst ? rangeSecond : rangeFirst;
                var removedRangeCount = removeRange.CountFirst ? rangeFirst : rangeSecond;
                if ((uint)rangeIndex > (uint)rangeList.Count || (uint)removedRangeCount > (uint)(rangeList.Count - rangeIndex))
                    throw new SharpestPanicException("List 删除范围越界。");
                if (removedRangeCount == 0) return new(TypeSymbol.Void);
                var rangeFields = rangeList.Buffer.Object!.Fields;
                for (var i = rangeIndex; i < rangeIndex + removedRangeCount; i++) DropValue(rangeFields[i]);
                var rangeRemaining = rangeList.Count - removedRangeCount;
                for (var i = rangeIndex; i < rangeRemaining; i++) rangeFields[i] = rangeFields[i + removedRangeCount];
                for (var i = rangeRemaining; i < rangeList.Count; i++)
                    rangeFields[i] = RuntimeValue.Uninitialized(((ListTypeSymbol)removeRange.Receiver.Type).ElementType);
                rangeList.Count = rangeRemaining;
                return new(TypeSymbol.Void);
            case HirListGetRange copy: return GetRangeFromList(copy, frame);
            case HirListCopyTo copy: return CopyListToArray(copy, frame);
            case HirArrayCopy copy: return CopyArray(copy, frame);
            case HirArrayReverse reverse: return ReverseArray(reverse, frame);
            case HirSequenceForEach traversal: return ForEachSequence(traversal, frame);
            case HirListReverse reverse: return ReverseList(reverse, frame);
            case HirListConvertAll conversion: return ConvertAllInList(conversion, frame);
            case HirListPredicateQuery query: return QueryList(query, frame);
            case HirListRemoveAll remove: return RemoveAllFromList(remove, frame);
            case HirListRemove remove: return RemoveFromList(remove, frame);
            case HirListRemoveAt remove:
                var shortened = BorrowPlace(remove.Receiver, frame).Read().RequireInitialized().List!;
                var removedIndex = Evaluate(remove.Index, frame).Scalar;
                if ((uint)removedIndex >= (uint)shortened.Count) throw new SharpestPanicException("List 删除下标越界。");
                var removedFields = shortened.Buffer.Object!.Fields;
                DropValue(removedFields[removedIndex]);
                for (var i = removedIndex; i < shortened.Count - 1; i++) removedFields[i] = removedFields[i + 1];
                shortened.Count--;
                removedFields[shortened.Count] = RuntimeValue.Uninitialized(((ListTypeSymbol)remove.Receiver.Type).ElementType);
                return new(TypeSymbol.Void);
            case HirListClear clear:
                var cleared = BorrowPlace(clear.Receiver, frame).Read().RequireInitialized().List!;
                var clearedCount = cleared.Count;
                cleared.Count = 0;
                for (var i = 0; i < clearedCount; i++)
                {
                    DropValue(cleared.Buffer.Object!.Fields[i]);
                    cleared.Buffer.Object.Fields[i] = RuntimeValue.Uninitialized(((ListTypeSymbol)clear.Receiver.Type).ElementType);
                }
                return new(TypeSymbol.Void);
            case HirListEnsureCapacity reserve:
                var reserved = BorrowPlace(reserve.Receiver, frame).Read().RequireInitialized().List!;
                var requested = (int)Evaluate(reserve.Capacity, frame).Scalar;
                if (requested < 0) throw new SharpestPanicException("List 容量不能为负数。");
                ReserveList((ListTypeSymbol)reserve.Receiver.Type, reserved, requested);
                return new(TypeSymbol.Int, ListCapacity(reserved));
            case HirListSetCapacity setCapacity:
                var capacityList = BorrowPlace(setCapacity.Receiver, frame).Read().RequireInitialized().List!;
                var exactCapacity = (int)Evaluate(setCapacity.Capacity, frame).Scalar;
                if (exactCapacity < capacityList.Count) throw new SharpestPanicException("List 容量不能小于 Count。");
                if (exactCapacity != ListCapacity(capacityList))
                {
                    var capacityType = (ListTypeSymbol)setCapacity.Receiver.Type;
                    if (exactCapacity == 0)
                    {
                        Drop(capacityList.Buffer.Object, 0);
                        capacityList.Buffer = new(capacityType, Fields: []);
                    }
                    else if (ListCapacity(capacityList) == 0) capacityList.Buffer = AllocateListBuffer(capacityType, exactCapacity);
                    else ResizeBuffer(capacityList.Buffer, exactCapacity, capacityType.ElementType);
                }
                return new(TypeSymbol.Void);
            case HirListTrimExcess trim:
                var trimmed = BorrowPlace(trim.Receiver, frame).Read().RequireInitialized().List!;
                if (trimmed.Count < (long)ListCapacity(trimmed) * 9 / 10)
                {
                    var trimmedType = (ListTypeSymbol)trim.Receiver.Type;
                    if (trimmed.Count == 0)
                    {
                        Drop(trimmed.Buffer.Object, 0);
                        trimmed.Buffer = new(trimmedType, Fields: []);
                    }
                    else ResizeBuffer(trimmed.Buffer, trimmed.Count, trimmedType.ElementType);
                }
                return new(TypeSymbol.Void);
            case HirListAddRange add: return EvaluateListAddRange(add, frame);
            case HirPatternListRange add: return EvaluatePatternListRange(add, frame);
            case HirListInsertRange insert: return EvaluateListInsertRange(insert, frame);
            case HirListAdd add:
                var destination = BorrowPlace(add.Receiver, frame).Read().RequireInitialized().List!;
                var added = Evaluate(add.Value, frame);
                AddToList((ListTypeSymbol)add.Receiver.Type, destination, added);
                return new(TypeSymbol.Void);
            case HirVariant variant:
                var payload = variant.Payload is null ? null : Evaluate(variant.Payload, frame);
                if (payload is not null) Adopt(payload);
                return new(variant.Type, Variant: new(variant.Tag, payload));
            case HirVariantTest test:
                var tested = BorrowPlace(test.Receiver, frame).Read().RequireInitialized();
                return new(TypeSymbol.Bool, tested.Variant!.Tag == test.Tag ? 1 : 0);
            case HirVariantPeek peek:
                return VariantPeekPlace(peek, frame).Read().RequireInitialized();
            case HirVariantUnwrap unwrap:
                var consumedVariant = Evaluate(unwrap.Receiver, frame);
                if (consumedVariant.Variant!.Tag != unwrap.Tag) throw new SharpestPanicException("失败值分支与解包操作不匹配。");
                Adopt(consumedVariant);
                return consumedVariant.Variant.Payload!;
            case HirIntoIterator iteration:
                var iterated = Evaluate(iteration.Receiver, frame);
                Adopt(iterated);
                return new(iteration.Type, Iterator: new(iterated.List?.Buffer ?? iterated, SequenceLength(iterated)));
            case HirBinarySearch search: return BinarySearch(search, frame);
            case HirIndexOfAny search: return IndexOfAny(search, frame);
            case HirListIndexSearch search: return SearchListIndex(search, frame);
            case HirIndexOfAnyValues search: return IndexOfAnyValues(search, frame);
            case HirSequenceEqual equal: return SequenceEqual(equal, frame);
            case HirSort sort: return Sort(sort, frame);
            case HirSpanReverse reverse:
                var reverseView = BorrowPlace(reverse.Receiver, frame).Read().RequireInitialized().View!;
                for (var i = 0; i < reverseView.Length / 2; i++)
                {
                    var first = reverseView.Offset + i;
                    var last = reverseView.Offset + reverseView.Length - 1 - i;
                    var saved = reverseView.Storage.ReadField(first);
                    reverseView.Storage.WithField(first, reverseView.Storage.ReadField(last));
                    reverseView.Storage.WithField(last, saved);
                }
                return new(TypeSymbol.Void);
            case HirSpanFill { Receiver.Type: ArrayTypeSymbol } fill: return FillArray(fill, frame);
            case HirSpanFill fill:
                var fillView = BorrowPlace(fill.Receiver, frame).Read().RequireInitialized().View!;
                var filledValue = Evaluate(fill.Value, frame);
                for (var i = 0; i < fillView.Length; i++)
                    fillView.Storage.WithField(fillView.Offset + i, filledValue);
                return new(TypeSymbol.Void);
            case HirSpanCopy copy:
                var transferSource = BorrowPlace(copy.Receiver, frame).Read().RequireInitialized().View!;
                var transferTarget = BorrowPlace(copy.Target, frame).Read().RequireInitialized().View!;
                var fits = transferSource.Length <= transferTarget.Length;
                if (!fits && !copy.Try) throw new SharpestPanicException("复制目标容量不足。");
                if (fits)
                {
                    // Snapshot before writes gives memmove semantics for permitted aliases.
                    var values = Enumerable.Range(0, transferSource.Length).Select(i => transferSource.Storage.ReadField(transferSource.Offset + i)).ToArray();
                    for (var i = 0; i < values.Length; i++)
                        transferTarget.Storage.WithField(transferTarget.Offset + i, values[i]);
                }
                return new(copy.Type, fits ? 1 : 0);
            case HirSpanToArray copy:
                var copiedFrom = BorrowPlace(copy.Receiver, frame).Read().RequireInitialized();
                var copiedStorage = copiedFrom.View!.Storage;
                var copiedElements = Enumerable.Range(0, copiedFrom.View.Length)
                    .Select(i => copiedStorage.ReadField(copiedFrom.View.Offset + i)).ToArray();
                return copiedElements.Length == 0 ? new(copy.Type, Fields: [])
                    : Allocate(copy.Type, copiedElements, (long)copiedElements.Length * TargetLayout.Get(copy.ArrayType.ElementType).Size);
            case HirListSlice copy:
                var listSource = BorrowPlace(copy.Receiver, frame).Read().RequireInitialized().View!;
                var copiedList = new RuntimeList(AllocateListBuffer(copy.ListType, listSource.Length));
                for (var i = 0; i < listSource.Length; i++) AddToList(copy.ListType, copiedList, listSource.Storage.ReadField(listSource.Offset + i));
                return new(copy.Type, List: copiedList);
            case HirIntoArray conversion:
                var consumed = Evaluate(conversion.Receiver, frame);
                Adopt(consumed);
                var converted = consumed.List!;
                if (converted.Count == ListCapacity(converted))
                    return new(conversion.Type, Fields: converted.Buffer.Fields, Object: converted.Buffer.Object);
                if (converted.Count == 0)
                {
                    Drop(converted.Buffer.Object, 0);
                    return new(conversion.Type, Fields: []);
                }
                ResizeBuffer(converted.Buffer, converted.Count, conversion.ArrayType.ElementType);
                return new(conversion.Type, Object: converted.Buffer.Object);
            case HirStackAlloc stack:
                var stackCount = (int)Evaluate(stack.Length, frame).Scalar;
                if (stackCount < 0) throw new SharpestPanicException("stackalloc 长度不能为负数。");
                var stackElements = Enumerable.Range(0, stackCount).Select(_ => RuntimeValue.Default(stack.ViewType.ElementType)).ToArray();
                var stackStorage = new OwnedObject(0, stack.Type, stackElements, 0);
                frame.StackBuffers.Add(stackStorage);
                for (var i = 0; i < stack.Initializers.Count; i++) stackElements[i] = Evaluate(stack.Initializers[i], frame);
                return new(stack.Type, View: new(new(stack.Type, Object: stackStorage), 0, stackCount));
            case HirNewArray creation:
                var count = (int)Evaluate(creation.Length, frame).Scalar;
                if (count < 0) throw new SharpestPanicException("数组长度不能为负数。");
                var elements = Enumerable.Range(0, count).Select(_ => RuntimeValue.Default(creation.ArrayType.ElementType)).ToArray();
                var arrayValue = count == 0 ? new RuntimeValue(creation.Type, Fields: elements)
                    : Allocate(creation.Type, elements, (long)count * TargetLayout.Get(creation.ArrayType.ElementType).Size);
                for (var i = 0; i < creation.Initializers.Count; i++)
                {
                    var element = Evaluate(creation.Initializers[i], frame);
                    Adopt(element);
                    elements[i] = element;
                }
                return arrayValue;
            case HirDefault value: return RuntimeValue.Default(value.Type);
            case HirTupleAssignment tuple:
                return EvaluateTupleAssignment(tuple, frame, consume);
            case HirDeconstruction deconstruction:
                return EvaluateDeconstruction(deconstruction, frame);
            case HirTupleConvert tuple:
                var tupleInput = Evaluate(tuple.Input, frame);
                frame.Scopes.Add([tuple.Snapshot.Id]);
                frame[tuple.Snapshot.Id] = tupleInput;
                Adopt(tupleInput);
                try { return Evaluate(tuple.Result, frame); }
                finally { EndScope(frame); }
            case HirNewStruct creation:
                var created = creation.Constructor is null ? RuntimeValue.Default(creation.Type) : Evaluate(creation.Constructor, frame);
                Adopt(created);
                foreach (var initializer in creation.Initializers)
                {
                    var fieldValue = Evaluate(initializer.Value, frame);
                    Adopt(fieldValue);
                    DropValue(created.ReadField(initializer.Field.Index));
                    created = created.WithField(initializer.Field.Index, fieldValue);
                }
                return created;
            case HirNewObject creation:
                var objectValue = creation.Constructor is null
                    ? Allocate(creation.Type, creation.ObjectType.Fields.Select(f => RuntimeValue.Default(f.Type)).ToArray(),
                        TargetLayout.GetObjectPayload(creation.ObjectType).Size)
                    : Evaluate(creation.Constructor, frame);
                if (creation.Constructor is not null) Adopt(objectValue);
                var resource = objectValue.Object!;
                foreach (var initializer in creation.Initializers)
                {
                    var fieldValue = Evaluate(initializer.Value, frame);
                    Adopt(fieldValue);
                    DropValue(resource.Fields[initializer.Field.Index]);
                    resource.Fields[initializer.Field.Index] = fieldValue;
                }
                return objectValue;
            case HirAssign assignment:
                var assignedPlace = Assign(assignment, frame);
                var assigned = assignedPlace.Read().RequireInitialized();
                if (consume && !assignment.Type.IsCopy)
                    assignedPlace.Write(RuntimeValue.Uninitialized(assignment.Type));
                return assigned;
            case HirCoalesceAssign coalescing:
                var coalescedPlace = CoalesceAssign(coalescing, frame);
                var coalesced = coalescedPlace.Read().RequireInitialized();
                if (consume && !coalescing.Type.IsCopy)
                    coalescedPlace.Write(RuntimeValue.Uninitialized(coalescing.Target.Type));
                return coalescing.Type == coalescing.Target.Type ? coalesced : coalesced.Variant!.Payload!;
            case HirConditionalAccess access:
                return EvaluateConditionalAccess(access, frame);
            case HirNullableDefault nullableDefault:
                var defaultSource = BorrowPlace(nullableDefault.Receiver, frame);
                defaultSource.Read().RequireInitialized();
                var defaultValue = Evaluate(nullableDefault.Fallback, frame);
                var defaultReceiver = defaultSource.Read().RequireInitialized();
                if (!nullableDefault.Receiver.Type.IsCopy) defaultSource.Write(RuntimeValue.Uninitialized(nullableDefault.Receiver.Type));
                if (defaultReceiver.Variant!.Tag == 0) return defaultValue;
                Adopt(defaultReceiver);
                return defaultReceiver.Variant.Payload!;
            case HirNullableUpdate update:
                var updatePlace = BorrowPlace(update.Target, frame);
                var previous = updatePlace.Read().RequireInitialized();
                frame.Scopes.Add([update.Previous.Id]);
                frame[update.Previous.Id] = previous;
                try
                {
                    var updated = Evaluate(update.Value, frame);
                    Assign(updatePlace, updated);
                    return update.IsPostfix ? previous : updated;
                }
                finally { EndScope(frame); }
            case HirTupleComparison comparison:
                return EvaluateTupleComparison(comparison, frame);
            case HirLiftedOperation lifted:
                return EvaluateSnapshots(lifted.Snapshots, lifted.Result, frame);
            case HirIncrement increment:
                var incrementedPlace = BorrowPlace(increment.Target, frame);
                var old = incrementedPlace.Read().RequireInitialized();
                var incrementType = IntegerTypes.Storage(increment.Type);
                var nextScalar = EvaluateBinary(old.Scalar, increment.Delta > 0 ? BinaryOperator.Add : BinaryOperator.Subtract,
                    NumericTypes.One(incrementType), increment.IsChecked, incrementType);
                if (increment.IsChecked) nextScalar = CheckedScalar(IntegerTypes.Value(nextScalar, increment.Type), increment.Type);
                var next = new RuntimeValue(increment.Type, IntegerTypes.Truncate(nextScalar, increment.Type is EnumTypeSymbol enumeration ? enumeration.UnderlyingType : increment.Type));
                Assign(incrementedPlace, next);
                return increment.IsPostfix ? old : next;
            case HirObjectInitialization initialization:
                return EvaluateObjectInitialization(initialization, frame);
            case HirDispose dispose:
                var disposed = Evaluate(dispose.Value, frame);
                Adopt(disposed);
                DropValue(disposed);
                return new RuntimeValue(TypeSymbol.Void);
            case HirPropertyUpdate update:
                return EvaluatePropertyUpdate(update, frame);
            case HirPropertyWrite write:
                Invoke(write.Call, frame, out var setterValue);
                return write.Type.IsCopy ? setterValue! : RuntimeValue.Default(TypeSymbol.Void);
            case HirCall call:
                if (call.Function.IsErasedPartial) return new(TypeSymbol.Void);
                var called = Invoke(call, frame);
                if (called.Reference is not { } returnedPlace) return called.Value!;
                var returnedValue = returnedPlace.Read().RequireInitialized();
                if (consume && !call.Type.IsCopy) returnedPlace.Write(RuntimeValue.Uninitialized(call.Type));
                return returnedValue;
            case HirVariantSwitch variantSelection:
                return EvaluateVariantSwitch(variantSelection, frame);
            case HirVariantIsPattern variantPattern:
                var variantInput = BorrowPlace(variantPattern.Input, frame).Read().RequireInitialized();
                var variantActive = variantInput.Variant!;
                var variantScalar = variantActive.Payload is { } patternPayload ? ScalarPatterns.Value(patternPayload.Scalar, patternPayload.Type) : 0;
                var variantMatched = variantPattern.Cases.Any(item => item.Tag == variantActive.Tag &&
                    item.Matches.Any(range => variantScalar >= range.Min && variantScalar <= range.Max));
                if (variantMatched)
                    foreach (var binding in variantPattern.Bindings)
                        frame[binding.Variable.Id] = binding.Tag == -1 ? variantInput : variantActive.Payload!;
                return new(TypeSymbol.Bool, variantMatched ? 1 : 0);
            case HirPatternQuery query:
                return EvaluatePatternQuery(query, frame);
            case HirIsPattern pattern:
                var patternValue = Evaluate(pattern.Input, frame).Scalar;
                var patternMatched = pattern.Matches.Any(range => ScalarPatterns.Value(patternValue, pattern.Input.Type) >= range.Min && ScalarPatterns.Value(patternValue, pattern.Input.Type) <= range.Max);
                if (patternMatched)
                    foreach (var binding in pattern.Bindings) frame[binding.Id] = new(binding.Type, patternValue);
                return new(TypeSymbol.Bool, patternMatched ? 1 : 0);
            case HirSwitch selection:
                return EvaluateSwitch(selection, frame);
            case HirStringDiscriminant text:
                var selectedText = BorrowPlace(text.Input, frame).Read().RequireInitialized();
                var selectedBytes = (selectedText.Object?.Fields ?? selectedText.Fields!).Take(SequenceLength(selectedText)).Select(value => (byte)value.Scalar).ToArray();
                for (var index = 0; index < text.Values.Count; index++)
                    if (selectedBytes.AsSpan().SequenceEqual(text.Values[index].Utf8)) return new(TypeSymbol.Int, index + 1);
                return new(TypeSymbol.Int, 0);
            case HirConditionalReference choice:
                var selectedPlace = BorrowPlace(choice, frame);
                var selectedValue = selectedPlace.Read().RequireInitialized();
                if (consume && !choice.Type.IsCopy) selectedPlace.Write(RuntimeValue.Uninitialized(choice.Type));
                return selectedValue;
            case HirConditional conditional:
                return Evaluate(conditional.Condition, frame).Scalar != 0
                    ? Evaluate(conditional.WhenTrue, frame) : Evaluate(conditional.WhenFalse, frame);
            case HirUnary { Operator: UnaryOperator.BitCast } bitcast:
                var rawBits = Evaluate(bitcast.Operand, frame).Scalar;
                return new(bitcast.Type, bitcast.Type == TypeSymbol.Int ? unchecked((int)rawBits)
                    : bitcast.Type == TypeSymbol.UInt || bitcast.Type == TypeSymbol.Float ? rawBits & uint.MaxValue : rawBits);
            case HirUnary { Operator: UnaryOperator.FloatConvert } conversion:
                try { return new(conversion.Type, NumericTypes.Convert(Evaluate(conversion.Operand, frame).Scalar, conversion.Operand.Type, conversion.Type, conversion.IsChecked)); }
                catch (OverflowException) { throw new SharpestPanicException("浮点到整数转换溢出。"); }
            case HirUnary unary:
                if (unary.Operator == UnaryOperator.Identity)
                    return Evaluate(unary.Operand, frame) with { Type = unary.Type };
                var operand = Evaluate(unary.Operand, frame).Scalar;
                var operandNumber = IntegerTypes.Value(operand, unary.Operand.Type);
                var unaryResult = unary.Operator switch
                {
                    var operation when IntegerBitOperations.CountIntrinsic(operation) is not null => IntegerBitOperations.Count(operation, operand, unary.Operand.Type),
                    UnaryOperator.FloatIsNaN => double.IsNaN(NumericTypes.Decode(operand, unary.Operand.Type)) ? 1 : 0,
                    UnaryOperator.FloatIsFinite => double.IsFinite(NumericTypes.Decode(operand, unary.Operand.Type)) ? 1 : 0,
                    UnaryOperator.FloatIsInfinity => double.IsInfinity(NumericTypes.Decode(operand, unary.Operand.Type)) ? 1 : 0,
                    UnaryOperator.FloatHash => NumericTypes.Hash(operand, unary.Operand.Type),
                    UnaryOperator.FloatIsNegative => (operand & (unary.Operand.Type == TypeSymbol.Float ? 0x80000000L : long.MinValue)) != 0 ? 1 : 0,
                    var operation when FloatingMath.IsOperation(operation) => FloatingMath.Evaluate(operation, operand, unary.Operand.Type),
                    UnaryOperator.Negate when NumericTypes.IsFloating(unary.Type) => NumericTypes.Negate(operand, unary.Type),
                    UnaryOperator.Identity => operand, UnaryOperator.Negate => EvaluateBinary(0, BinaryOperator.Subtract, operand, unary.IsChecked, unary.Type),
                    UnaryOperator.Not => operand == 0 ? 1 : 0, UnaryOperator.Complement => ~operand,
                    UnaryOperator.PanicIfTrue => operand == 0 ? 0 : throw new SharpestPanicException("数值范围的下界不能大于上界。"),
                    UnaryOperator.ToInt64 or UnaryOperator.ToUInt64 => unary.IsChecked ? CheckedScalar(operandNumber, unary.Type) : IntegerTypes.Truncate(operandNumber, IntegerTypes.Storage(unary.Type)),
                    UnaryOperator.ToUInt32 or UnaryOperator.ToInt32 => unary.IsChecked ? CheckedScalar(operandNumber, unary.Type) : unchecked((int)operand),
                    UnaryOperator.WidenByte => operand, UnaryOperator.NarrowByte => unary.IsChecked ? CheckedScalar(operandNumber, TypeSymbol.Byte) : operand & 255,
                    UnaryOperator.WidenSByte or UnaryOperator.WidenShort or UnaryOperator.WidenUShort => operand,
                    UnaryOperator.NarrowSByte => unary.IsChecked ? CheckedScalar(operandNumber, TypeSymbol.SByte) : unchecked((sbyte)operand),
                    UnaryOperator.NarrowShort => unary.IsChecked ? CheckedScalar(operandNumber, TypeSymbol.Short) : unchecked((short)operand),
                    UnaryOperator.NarrowUShort => unary.IsChecked ? CheckedScalar(operandNumber, TypeSymbol.UShort) : unchecked((ushort)operand),
                    UnaryOperator.WidenChar => operand, UnaryOperator.NarrowChar => unary.IsChecked ? CheckedScalar(operandNumber, TypeSymbol.Char) : operand & 65535,
                    _ => throw new InvalidOperationException()
                };
                return new(unary.Type, unaryResult);
            case HirBinary { Type: StringTypeSymbol } binary when StringConcatenation.Chain(binary) is { } chain:
                var joinedValues = chain.Select(part => BorrowPlace(part, frame).Read().RequireInitialized()).ToArray();
                long joinedLength = 0;
                foreach (var part in joinedValues)
                {
                    joinedLength += SequenceLength(part);
                    if (joinedLength > int.MaxValue) throw new SharpestPanicException("字符串拼接长度溢出。");
                }
                var joinedBytes = joinedValues.SelectMany(part => (part.Object?.Fields ?? part.Fields!).Take(SequenceLength(part))).ToArray();
                return joinedLength == 0 ? new(TypeSymbol.String, Fields: []) : Allocate(TypeSymbol.String, joinedBytes, joinedLength);
            case HirBinary { Type: StringTypeSymbol } binary:
                var textLeft = BorrowPlace(binary.Left, frame).Read().RequireInitialized();
                var textRight = BorrowPlace(binary.Right, frame).Read().RequireInitialized();
                var textLength = (long)SequenceLength(textLeft) + SequenceLength(textRight);
                if (textLength > int.MaxValue) throw new SharpestPanicException("字符串拼接长度溢出。");
                var textBytes = (textLeft.Object?.Fields ?? textLeft.Fields!).Take(SequenceLength(textLeft))
                    .Concat((textRight.Object?.Fields ?? textRight.Fields!).Take(SequenceLength(textRight))).ToArray();
                return textLength == 0 ? new(TypeSymbol.String, Fields: [])
                    : Allocate(TypeSymbol.String, textBytes, textLength);
            case HirBinary binary:
                var left = Evaluate(binary.Left, frame).Scalar;
                if (binary.Operator == BinaryOperator.LogicalAnd && left == 0) return new(TypeSymbol.Bool, 0);
                if (binary.Operator == BinaryOperator.LogicalOr && left != 0) return new(TypeSymbol.Bool, 1);
                var right = Evaluate(binary.Right, frame).Scalar;
                return new(binary.Type, EvaluateBinary(left, binary.Operator, right, binary.IsChecked, binary.Left.Type));
            default: throw new InvalidOperationException($"Unhandled HIR expression {expression.GetType().Name}.");
        }
    }

    private RuntimeValue EvaluateConditionalAccess(HirConditionalAccess access, Frame frame)
    {
        var source = BorrowPlace(access.Input, frame);
        var input = source.Read().RequireInitialized();
        var nullable = access.Input.Type is VariantTypeSymbol { IsNullable: true };
        if (nullable && input.Variant!.Tag == 0)
            return access.Type == TypeSymbol.Void ? new(TypeSymbol.Void) : new(access.Type, Variant: new(0, null));
        frame.Scopes.Add([access.Receiver.Id]);
        if (access.Receiver.Type.IsCopy) frame[access.Receiver.Id] = input.Variant!.Payload!;
        else
        {
            frame.Places.Add(access.Receiver.Id, nullable ? source.Field(-1) : source);
            frame.Borrowed.Add(access.Receiver.Id);
        }
        try
        {
            var value = Evaluate(access.Access, frame);
            if (access.Type == access.Access.Type) return value;
            Adopt(value);
            return new(access.Type, Variant: new(1, value));
        }
        finally { EndScope(frame); }
    }

    private RuntimeValue EvaluateVariantSwitch(HirVariantSwitch selection, Frame frame)
    {
        var input = Evaluate(selection.Input, frame);
        frame.Scopes.Add([]);
        frame[selection.Variable.Id] = input;
        frame.Scopes[^1].Add(selection.Variable.Id);
        Adopt(input);
        try
        {
            foreach (var arm in selection.Arms)
            {
                var active = input.Variant!;
                var scalar = active.Payload is { } payload ? ScalarPatterns.Value(payload.Scalar, payload.Type) : 0;
                if (!arm.Cases.Any(c => c.Tag == active.Tag && c.Matches.Any(r => scalar >= r.Min && scalar <= r.Max))) continue;
                frame.Scopes.Add([]);
                try
                {
                    foreach (var local in arm.OutputLocals) Execute(new HirDeclare(local, null, local.Location), frame);
                    foreach (var binding in arm.Bindings)
                    {
                        var variable = binding.GuardVariable ?? binding.Variable;
                        frame[variable.Id] = binding.Tag == -1 ? input : active.Payload!;
                        frame.Scopes[^1].Add(variable.Id);
                        if (binding.GuardVariable is not null) frame.Borrowed.Add(variable.Id);
                    }
                    if (arm.Guard is not null && Evaluate(arm.Guard, frame).Scalar == 0) continue;
                    foreach (var binding in arm.Bindings.Where(b => b.GuardVariable is not null))
                    {
                        frame[binding.Variable.Id] = binding.Tag == -1 ? input : active.Payload!;
                        frame.Scopes[^1].Add(binding.Variable.Id);
                        frame[selection.Variable.Id] = RuntimeValue.Uninitialized(input.Type);
                    }
                    return Evaluate(arm.Value, frame);
                }
                finally { EndScope(frame); }
            }
            throw new InvalidOperationException("Exhaustive variant switch had no matching arm.");
        }
        finally { EndScope(frame); }
    }

    private RuntimeValue EvaluateSwitch(HirSwitch selection, Frame frame)
    {
        if (selection.Arms.Any(arm => arm.Test is not null)) return EvaluatePositionalSwitch(selection, frame);
        var input = Evaluate(selection.Input, frame);
        foreach (var arm in selection.Arms)
        {
            if (!arm.Matches.Any(range => ScalarPatterns.Value(input.Scalar, input.Type) >= range.Min && ScalarPatterns.Value(input.Scalar, input.Type) <= range.Max)) continue;
            frame.Scopes.Add([]);
            try
            {
                foreach (var local in arm.OutputLocals) Execute(new HirDeclare(local, null, local.Location), frame);
                foreach (var binding in arm.Bindings)
                {
                    frame[binding.Id] = input;
                    frame.Scopes[^1].Add(binding.Id);
                }
                if (arm.Guard is not null && Evaluate(arm.Guard, frame).Scalar == 0) continue;
                return Evaluate(arm.Value, frame);
            }
            finally { EndScope(frame); }
        }
        throw new InvalidOperationException("Exhaustive switch had no matching arm.");
    }

    private RuntimeArgument Invoke(HirCall call, Frame frame) => Invoke(call, frame, out _);

    private RuntimeArgument Invoke(HirCall call, Frame frame, out RuntimeValue? lastArgument)
    {
        var target = call.Callable is null ? call.Function : Evaluate(call.Callable, frame).Callable!;
        var arguments = new RuntimeArgument[call.Arguments.Count];
        for (var index = 0; index < arguments.Length; index++)
        {
            var position = call.ArgumentEvaluationOrder?[index] ?? index;
            var argument = call.Arguments[position];
            arguments[position] = argument is HirBorrowArgument borrowed
                ? new RuntimeArgument(null, BorrowPlace(borrowed.Value, frame))
                : new RuntimeArgument(Evaluate(argument, frame));
        }
        for (var i = 0; i < arguments.Length; i++)
            if (call.Function.Parameters[i].Mode == ParameterMode.Out)
                Assign(arguments[i].Reference!, RuntimeValue.Uninitialized(call.Function.Parameters[i].Type));
        lastArgument = arguments.LastOrDefault()?.Value;
        var result = Call(target, arguments);
        for (var i = 0; i < arguments.Length; i++)
            if (call.Arguments[i] is HirBorrowArgument { Value: HirVariable { Variable.IsDiscard: true } } && !call.Arguments[i].Type.IsCopy)
                expressionRoots.Peek().Add(arguments[i].Reference!.Read());
        return result;
    }

    private RuntimePlace BorrowPlace(HirExpression expression, Frame frame) => expression switch
    {
        HirVariable { Variable.IsDiscard: true } variable => new(new Cell(RuntimeValue.Uninitialized(variable.Type)), []),
        HirVariable variable => frame.Places[variable.Variable.Id],
        HirUnary { Operator: UnaryOperator.Identity, Type: ArrayTypeSymbol } identity => BorrowPlace(identity.Operand, frame),
        HirField field => BorrowPlace(field.Receiver, frame).Field(field.Field.Index),
        HirVariantPeek peek => VariantPeekPlace(peek, frame),
        HirIndex index => ArrayElement(index, frame),
        HirConditionalReference choice => BorrowPlace(Evaluate(choice.Condition, frame).Scalar != 0 ? choice.WhenTrue : choice.WhenFalse, frame),
        HirCall { Function.ReturnMode: not ParameterMode.Value } call => Invoke(call, frame).Reference!,
        HirAssign { Type.IsCopy: false } assignment => Assign(assignment, frame),
        HirCoalesceAssign { Type.IsCopy: false } assignment => CoalesceResultPlace(assignment, frame),
        _ => new(new Cell(Evaluate(expression, frame, consume: false)), [])
    };

    private RuntimePlace ArrayElement(HirIndex index, Frame frame)
    {
        var source = BorrowPlace(index.Receiver, frame);
        var value = source.Read().RequireInitialized();
        var offset = (int)Evaluate(index.Index, frame).Scalar;
        var count = SequenceLength(value);
        if (index.FromEnd) offset = unchecked(count - offset);
        if (index.EncodedIndex) offset = IndexOffset(offset, count);
        if ((uint)offset >= (uint)count) throw new SharpestPanicException("数组索引越界。");
        return value.View is { } view ? new RuntimePlace(new Cell(view.Storage), []).Field(view.Offset + offset) : source.Field(offset);
    }

    private static int SequenceLength(RuntimeValue value) => value.Iterator is { } iterator ? iterator.Length - iterator.Next
        : value.View?.Length ?? value.List?.Count ?? value.TextLength ?? value.Object?.Fields.Length ?? value.Fields!.Length;
    private static int IndexOffset(int encoded, int length) => encoded < 0 ? unchecked(length + encoded + 1) : encoded;
    private sealed class RuntimeList(RuntimeValue buffer)
    {
        public RuntimeValue Buffer { get; set; } = buffer;
        public int Count { get; set; }
    }
    private static int ListCapacity(RuntimeList list) => list.Buffer.Object?.Fields.Length ?? 0;

    private RuntimeValue AllocateListBuffer(ListTypeSymbol type, int capacity)
    {
        var fields = Enumerable.Range(0, capacity).Select(_ => RuntimeValue.Uninitialized(type.ElementType)).ToArray();
        var buffer = capacity == 0 ? new RuntimeValue(type, Fields: fields)
            : Allocate(type, fields, (long)capacity * TargetLayout.Get(type.ElementType).Size);
        Adopt(buffer);
        return buffer;
    }

    private void AddToList(ListTypeSymbol type, RuntimeList list, RuntimeValue value)
    {
        var capacity = ListCapacity(list);
        if (list.Count == capacity)
        {
            if (capacity == int.MaxValue) throw new SharpestPanicException("List 元素数超过上限。");
            var nextCapacity = capacity == 0 ? 4 : capacity > int.MaxValue / 2 ? int.MaxValue : capacity * 2;
            if (capacity == 0) list.Buffer = AllocateListBuffer(type, nextCapacity);
            else ResizeBuffer(list.Buffer, nextCapacity, type.ElementType);
        }
        Adopt(value);
        list.Buffer.Object!.Fields[list.Count++] = value;
    }
    private void ResizeBuffer(RuntimeValue buffer, int capacity, TypeSymbol element)
    {
        var resource = buffer.Object!;
        var bytes = (long)capacity * TargetLayout.Get(element).Size;
        var fields = Enumerable.Range(0, capacity).Select(i => i < resource.Fields.Length
            ? resource.Fields[i] : RuntimeValue.Uninitialized(element)).ToArray();
        if (bytes == 0)
        {
            resource.Fields = fields;
            return;
        }
        events.Add($"resize:{resource.Type}#{resource.Id}:{resource.PayloadBytes}->{bytes}");
        reallocations++;
        totalReallocatedPayloadBytes += bytes;
        livePayloadBytes += bytes - resource.PayloadBytes;
        peakLivePayloadBytes = Math.Max(peakLivePayloadBytes, livePayloadBytes);
        resource.Fields = fields;
        resource.PayloadBytes = bytes;
    }

    private sealed class RuntimeIterator(RuntimeValue buffer, int length)
    {
        public RuntimeValue Buffer { get; } = buffer;
        public int Length { get; } = length;
        public int Next { get; set; }
    }
    private sealed record RuntimeView(RuntimeValue Storage, int Offset, int Length);

    private RuntimeValue Allocate(TypeSymbol type, RuntimeValue[] fields, long bytes)
    {
        // The reference executor still materializes logical elements; zero-byte buffers
        // carry ownership/liveness without claiming a native heap allocation.
        if (bytes == 0)
        {
            var zero = new RuntimeValue(type, Object: new(0, type, fields, 0));
            expressionRoots.Peek().Add(zero);
            return zero;
        }
        var resource = new OwnedObject(++allocations, type, fields, bytes);
        events.Add($"allocate:{type}#{resource.Id}");
        peakLive = Math.Max(peakLive, ++live);
        totalAllocatedPayloadBytes += bytes;
        livePayloadBytes += bytes;
        peakLivePayloadBytes = Math.Max(peakLivePayloadBytes, livePayloadBytes);
        var value = new RuntimeValue(type, Object: resource);
        expressionRoots.Peek().Add(value);
        return value;
    }

    private RuntimePlace CoalesceAssign(HirCoalesceAssign assignment, Frame frame)
    {
        var place = BorrowPlace(assignment.Target, frame);
        if (place.Read().RequireInitialized().Variant!.Tag == 0)
            Assign(place, Evaluate(assignment.Value, frame));
        return place;
    }

    private RuntimePlace CoalesceResultPlace(HirCoalesceAssign assignment, Frame frame)
    {
        var place = CoalesceAssign(assignment, frame);
        return assignment.Type == assignment.Target.Type ? place
            : new(new Cell(place.Read().RequireInitialized().Variant!.Payload!), []);
    }

    private RuntimePlace Assign(HirAssign assignment, Frame frame, bool discard = false)
    {
        var place = BorrowPlace(assignment.Target, frame);
        if (assignment.Type == TypeSymbol.String && assignment.CompoundOperator == BinaryOperator.Add)
        {
            var prefix = place.Read().RequireInitialized();
            var suffix = BorrowPlace(assignment.Value, frame).Read().RequireInitialized();
            var prefixLength = SequenceLength(prefix);
            var suffixBytes = (suffix.Object?.Fields ?? suffix.Fields!).Take(SequenceLength(suffix)).ToArray();
            var required = (long)prefixLength + suffixBytes.Length;
            if (required > int.MaxValue) throw new SharpestPanicException("字符串追加长度溢出。");
            if (suffixBytes.Length == 0) return place;
            var capacity = prefix.Object?.Fields.Length ?? 0;
            var storage = prefix;
            if (required > capacity)
            {
                var grown = (int)Math.Min(int.MaxValue, Math.Max(8, Math.Max(required, (long)capacity * 2)));
                if (capacity == 0)
                {
                    storage = Allocate(TypeSymbol.String, Enumerable.Range(0, grown).Select(_ => RuntimeValue.Uninitialized(TypeSymbol.Byte)).ToArray(), grown);
                    Array.Copy(prefix.Fields!, storage.Object!.Fields, prefixLength);
                }
                else ResizeBuffer(storage, grown, TypeSymbol.Byte);
            }
            Array.Copy(suffixBytes, 0, storage.Object!.Fields, prefixLength, suffixBytes.Length);
            Assign(place, storage with { TextLength = (int)required });
            return place;
        }
        var previous = assignment.CompoundOperator is null ? null : place.Read().RequireInitialized();
        RuntimePlace? postfix = assignment.IsPostfix && !discard && assignment.Type.IsCopy
            ? new(new Cell(place.Read().RequireInitialized()), []) : null;
        if (assignment.Previous is { } input)
            frame.Places.Add(input.Id, place);
        RuntimeValue value;
        try { value = Evaluate(assignment.Value, frame); }
        finally { if (assignment.Previous is { } saved) frame.Places.Remove(saved.Id); }
        if (assignment.IsPostfix && !discard && !assignment.Type.IsCopy)
        {
            var old = place.Read().RequireInitialized();
            place.Write(RuntimeValue.Uninitialized(assignment.Type));
            postfix = new(new Cell(old), []);
            expressionRoots.Peek().Add(old);
        }
        if (assignment.CompoundOperator is { } op)
        {
            var scalar = EvaluateBinary(previous!.Scalar, op, value.Scalar, assignment.IsChecked, assignment.Type);
            if (assignment.IsChecked) scalar = CheckedScalar(IntegerTypes.Value(scalar, assignment.Type), assignment.Type);
            value = new RuntimeValue(assignment.Type, IntegerTypes.Truncate(scalar, assignment.Type is EnumTypeSymbol enumeration ? enumeration.UnderlyingType : assignment.Type));
        }
        Assign(place, value);
        return postfix ?? place;
    }

    private void Assign(RuntimePlace place, RuntimeValue value)
    {
        var old = place.Read();
        if (!SameOwner(old, value)) DropValue(old);
        Adopt(value);
        place.Write(value);
    }

    private void Adopt(RuntimeValue value)
    {
        if (value.Type.IsCopy) return;
        foreach (var roots in expressionRoots) roots.RemoveAll(root => SameOwner(root, value));
    }

    private static bool SameOwner(RuntimeValue left, RuntimeValue right) => TupleArrayIdentity.Matches(left.Type, right.Type) &&
        (left.Variant is { } variant ? ReferenceEquals(variant, right.Variant) : left.Iterator is { } iterator ? ReferenceEquals(iterator, right.Iterator) : left.List is { } list ? ReferenceEquals(list, right.List) : left.Object is { } resource ? resource == right.Object : ReferenceEquals(left.Fields, right.Fields));

    private void DropValue(RuntimeValue value)
    {
        if (value.Variant?.Payload is { } payload) DropValue(payload);
        else if (value.Iterator is { } iterator) Drop(iterator.Buffer.Object, iterator.Length, iterator.Next);
        else if (value.List is { } list) Drop(list.Buffer.Object, list.Count);
        else if (value.Object is { } resource) Drop(resource);
        else if (value.Fields is { } fields)
            foreach (var field in fields) DropValue(field);
    }

    private void Drop(OwnedObject? resource, int? initializedCount = null, int start = 0)
    {
        if (resource is null || !resource.Alive) return;
        if (!panicking && resource.Type is NamedTypeSymbol { Disposer: { } disposer } && resource.Fields.All(field => field.Initialized))
        {
            events.Add($"dispose:{resource.Type}#{resource.Id}");
            Call(disposer, [new RuntimeArgument(null, new RuntimePlace(new Cell(new RuntimeValue(resource.Type, Object: resource)), []))]);
        }
        resource.Alive = false;
        foreach (var field in resource.Fields.Skip(start).Take((initializedCount ?? resource.Fields.Length) - start)) DropValue(field);
        if (resource.Id == 0) return;
        drops++;
        live--;
        livePayloadBytes -= resource.PayloadBytes;
        events.Add($"drop:{resource.Type}#{resource.Id}");
    }

    private static bool Reaches(RuntimeValue value, OwnedObject target, HashSet<OwnedObject> visited)
    {
        if (value.Variant is { } variant) return variant.Payload is { } payload && Reaches(payload, target, visited);
        if (value.Iterator is { } iterator)
        {
            if (iterator.Buffer.Object is not { } buffer || !visited.Add(buffer)) return false;
            return buffer == target || buffer.Fields.Skip(iterator.Next).Take(iterator.Length - iterator.Next)
                .Any(field => Reaches(field, target, visited));
        }
        if (value.List is { } list) return Reaches(list.Buffer, target, visited);
        if (value.Object is not { } resource)
            return value.Fields is { } fields && fields.Any(field => Reaches(field, target, visited));
        if (!visited.Add(resource)) return false;
        if (resource == target) return true;
        return resource.Fields.Any(field => Reaches(field, target, visited));
    }

    private sealed record RuntimeVariant(int Tag, RuntimeValue? Payload);

    // Aggregate snapshots remain immutable; their unique objects have separately tracked payloads and liveness.
    private sealed record RuntimeValue(TypeSymbol Type, long Scalar = 0, RuntimeValue[]? Fields = null, bool Initialized = true,
        OwnedObject? Object = null, RuntimeView? View = null, RuntimeList? List = null, RuntimeIterator? Iterator = null, RuntimeVariant? Variant = null, int? TextLength = null, FunctionSymbol? Callable = null)
    {
        public static RuntimeValue Default(TypeSymbol type)
        {
            if (type == TypeSymbol.String) return new(type, Fields: []);
            if (type is VariantTypeSymbol variant) return new(type, Initialized: variant.IsOption, Variant: new(0, null));
            if (type is SequenceTypeSymbol or IteratorTypeSymbol or NamedTypeSymbol { IsStruct: false }) return new(type, Initialized: false);
            var fields = type is NamedTypeSymbol named ? named.Fields.Select(f => Default(f.Type)).ToArray() : null;
            return new(type, Fields: fields, Initialized: fields is null || fields.All(f => f.Initialized));
        }

        public static RuntimeValue Uninitialized(TypeSymbol type)
        {
            if (type is VariantTypeSymbol) return new(type, Initialized: false, Variant: new(0, null));
            if (type is SequenceTypeSymbol or IteratorTypeSymbol or NamedTypeSymbol { IsStruct: false }) return new(type, Initialized: false);
            var fields = type is NamedTypeSymbol named ? named.Fields.Select(f => Uninitialized(f.Type)).ToArray() : null;
            return new(type, Fields: fields, Initialized: fields is not null && fields.All(f => f.Initialized));
        }

        public RuntimeValue WithField(int index, RuntimeValue value)
        {
            if (List is { } list)
            {
                RequireInitialized();
                list.Buffer.Object!.Fields[index] = value;
                return this;
            }
            if (Object is { } resource)
            {
                RequireInitialized();
                resource.Fields[index] = value;
                return this;
            }
            var fields = (RuntimeValue[])Fields!.Clone();
            fields[index] = value;
            return this with { Fields = fields, Initialized = fields.All(f => f.Initialized) };
        }

        public RuntimeValue ReadField(int index) => List is { } list ? list.Buffer.Object!.Fields[index] : Object is { } resource
            ? RequireInitialized().Object!.Fields[index] : Fields![index];

        public RuntimeValue RequireInitialized() => Initialized && Object is not { Alive: false } ? this :
            throw new InvalidOperationException("参考执行器检测到未初始化值读取。");
    }

    private static long CheckedScalar(Int128 value, TypeSymbol type)
    {
        var storage = type is EnumTypeSymbol enumeration ? enumeration.UnderlyingType : type;
        if (!IntegerTypes.Fits(value, storage)) throw new SharpestPanicException("整数运算或转换溢出。");
        return IntegerTypes.Truncate(value, storage);
    }

    private static long EvaluateBinary(long left, BinaryOperator op, long right, bool checkOverflow = false, TypeSymbol? type = null)
    {
        type ??= TypeSymbol.Int;
        if (NumericTypes.IsFloating(type)) return NumericTypes.Evaluate(left, op, right, type);
        if ((op is BinaryOperator.Divide or BinaryOperator.Remainder) && !IntegerTypes.IsUnsigned(type) &&
            left == IntegerTypes.Minimum(IntegerTypes.Storage(type)) && right == -1)
            throw new SharpestPanicException("整数除法或余数运算溢出。");
        try { return IntegerArithmetic.Evaluate(left, op, right, type, checkOverflow); }
        catch (OverflowException) { throw new SharpestPanicException("整数运算溢出。"); }
        catch (DivideByZeroException) { throw new SharpestPanicException("整数除数为零。"); }
    }
}
