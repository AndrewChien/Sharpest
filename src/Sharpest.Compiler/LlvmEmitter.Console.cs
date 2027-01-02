namespace Sharpest.Compiler;

internal sealed partial class LlvmEmitter
{
    private void EmitConsoleWrite(LirConsoleWrite output)
    {
        var type = output.Source.Type;
        var value = Register($"load {Type(type)}, ptr {Address(output.Source)}");
        string data, length;
        if (type == TypeSymbol.String)
        {
            data = Register($"extractvalue %sharpest.string {value}, 0");
            length = Register($"extractvalue %sharpest.string {value}, 1");
        }
        else if (type == TypeSymbol.Bool)
        {
            data = Register($"select i1 {value}, ptr @sharpest_format_true, ptr @sharpest_format_false");
            length = Register($"select i1 {value}, i32 4, i32 5");
        }
        else
        {
            data = "%console_buffer";
            if (type == TypeSymbol.Char)
            {
                value = Register($"zext i16 {value} to i32");
                var surrogate = Register($"sub i32 {value}, 55296");
                PanicIf(Register($"icmp ult i32 {surrogate}, 2048"));
                var ascii = Register($"icmp ult i32 {value}, 128");
                var twoBytes = Register($"icmp ult i32 {value}, 2048");
                var extended = Register($"select i1 {twoBytes}, i32 2, i32 3");
                length = Register($"select i1 {ascii}, i32 1, i32 {extended}");
                EmitInterpolatedChar(data, value);
            }
            else
            {
                var suffix = IntegerTypes.Is64(type) ? "_i64" : "";
                var signed = IntegerTypes.IsUnsigned(type) ? "false" : "true";
                length = Register($"call i32 @sharpest_decimal_length{suffix}({Type(type)} {value}, i1 {signed})");
                Line($"  call void @sharpest_write_decimal{suffix}(ptr {data}, {Type(type)} {value}, i32 {length}, i1 {signed})");
            }
        }
        Line($"  call void @sharpest_console_write(ptr {data}, i32 {length}, i1 {(output.IsError is { } stream ? Read(stream) : "false")})");
    }

    private void EmitConsoleRuntime()
    {
        // Redirected output is UTF-8 without a BOM. Console output uses bounded UTF-16
        // stack storage so Unicode display does not depend on the active console code page.
        Line("""
            declare dllimport ptr @GetStdHandle(i32)
            declare dllimport i32 @GetConsoleMode(ptr, ptr)
            declare dllimport i32 @WriteFile(ptr, ptr, i32, ptr, ptr)
            declare dllimport i32 @WriteConsoleW(ptr, ptr, i32, ptr, ptr)
            declare dllimport i32 @MultiByteToWideChar(i32, i32, ptr, i32, ptr, i32)
            define internal void @sharpest_console_write(ptr %data, i32 %length, i1 %is_error) {
            entry:
              %mode = alloca i32, align 4
              %empty = icmp eq i32 %length, 0
              br i1 %empty, label %done, label %handle
            handle:
              %stream = select i1 %is_error, i32 -12, i32 -11
              %stdout = call ptr @GetStdHandle(i32 %stream)
              %missing = icmp eq ptr %stdout, null
              %invalid = icmp eq ptr %stdout, inttoptr (i64 -1 to ptr)
              %bad_handle = or i1 %missing, %invalid
              br i1 %bad_handle, label %panic, label %mode_check
            mode_check:
              %query = call i32 @GetConsoleMode(ptr %stdout, ptr %mode)
              %console = icmp ne i32 %query, 0
              br i1 %console, label %console_output, label %file_output
            console_output:
              call void @sharpest_write_console(ptr %stdout, ptr %data, i32 %length)
              br label %done
            file_output:
              call void @sharpest_write_file(ptr %stdout, ptr %data, i32 %length)
              br label %done
            done:
              ret void
            panic:
              call void @ExitProcess(i32 70)
              unreachable
            }
            define internal void @sharpest_write_file(ptr %handle, ptr %data, i32 %length) {
            entry:
              %written_slot = alloca i32, align 4
              br label %write
            write:
              %offset = phi i32 [ 0, %entry ], [ %next, %advance ]
              %remaining = sub i32 %length, %offset
              %buffer = getelementptr i8, ptr %data, i32 %offset
              store i32 0, ptr %written_slot, align 4
              %result = call i32 @WriteFile(ptr %handle, ptr %buffer, i32 %remaining, ptr %written_slot, ptr null)
              %written = load i32, ptr %written_slot, align 4
              %success = icmp ne i32 %result, 0
              %progress = icmp ne i32 %written, 0
              %within = icmp ule i32 %written, %remaining
              %valid_count = and i1 %progress, %within
              %valid = and i1 %success, %valid_count
              br i1 %valid, label %advance, label %panic
            advance:
              %next = add i32 %offset, %written
              %complete = icmp eq i32 %next, %length
              br i1 %complete, label %done, label %write
            done:
              ret void
            panic:
              call void @ExitProcess(i32 70)
              unreachable
            }
            define internal void @sharpest_write_console(ptr %handle, ptr %data, i32 %length) {
            entry:
              %scratch = alloca [1024 x i16], align 2
              %written_slot = alloca i32, align 4
              br label %chunk
            chunk:
              %offset = phi i32 [ 0, %entry ], [ %next_chunk, %advance_chunk ]
              %remaining = sub i32 %length, %offset
              %large = icmp ugt i32 %remaining, 1024
              %proposed = select i1 %large, i32 1024, i32 %remaining
              br i1 %large, label %boundary, label %convert
            boundary:
              %width = phi i32 [ 1024, %chunk ], [ %reduced, %backtrack ]
              %end = add i32 %offset, %width
              %edge = getelementptr i8, ptr %data, i32 %end
              %edge_byte = load i8, ptr %edge, align 1
              %prefix = and i8 %edge_byte, -64
              %continuation = icmp eq i8 %prefix, -128
              br i1 %continuation, label %backtrack, label %convert
            backtrack:
              %reduced = sub i32 %width, 1
              br label %boundary
            convert:
              %bytes = phi i32 [ %proposed, %chunk ], [ %width, %boundary ]
              %source = getelementptr i8, ptr %data, i32 %offset
              %characters = call i32 @MultiByteToWideChar(i32 65001, i32 8, ptr %source, i32 %bytes, ptr %scratch, i32 1024)
              %converted = icmp sgt i32 %characters, 0
              br i1 %converted, label %write, label %panic
            write:
              %position = phi i32 [ 0, %convert ], [ %next_position, %advance ]
              %to_write = sub i32 %characters, %position
              %buffer = getelementptr i16, ptr %scratch, i32 %position
              store i32 0, ptr %written_slot, align 4
              %result = call i32 @WriteConsoleW(ptr %handle, ptr %buffer, i32 %to_write, ptr %written_slot, ptr null)
              %written = load i32, ptr %written_slot, align 4
              %success = icmp ne i32 %result, 0
              %progress = icmp ne i32 %written, 0
              %within = icmp ule i32 %written, %to_write
              %valid_count = and i1 %progress, %within
              %valid = and i1 %success, %valid_count
              br i1 %valid, label %advance, label %panic
            advance:
              %next_position = add i32 %position, %written
              %chunk_complete = icmp eq i32 %next_position, %characters
              br i1 %chunk_complete, label %advance_chunk, label %write
            advance_chunk:
              %next_chunk = add i32 %offset, %bytes
              %complete = icmp eq i32 %next_chunk, %length
              br i1 %complete, label %done, label %chunk
            done:
              ret void
            panic:
              call void @ExitProcess(i32 70)
              unreachable
            }
            """);
    }
}
