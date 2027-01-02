namespace Sharpest.Compiler;

internal sealed partial class LlvmEmitter
{
    private void EmitConsoleReadLine(LirConsoleReadLine input)
    {
        var value = Register("call %sharpest.string @sharpest_console_read_line()");
        var length = Register($"extractvalue %sharpest.string {value}, 1");
        var present = Register($"icmp sge i32 {length}, 0");
        var type = (VariantTypeSymbol)input.Target.Type;
        var niche = TargetLayout.GetVariant(type).Niche;
        Store(input.Target, "zeroinitializer");
        if (niche is not null) StoreNiche($"%v{input.Target.Id}", niche.Scalar);
        var id = guard++;
        Line($"  br i1 {present}, label %input_value{id}, label %input_done{id}");
        Line($"input_value{id}:");
        StoreAt(TypeSymbol.String, VariantPayload(type, $"%v{input.Target.Id}", 1), value);
        if (niche is null) Line($"  store i8 1, ptr %v{input.Target.Id}");
        Line($"  br label %input_done{id}");
        Line($"input_done{id}:");
    }

    private void EmitConsoleInputRuntime(bool commandLine)
    {
        if (!commandLine)
            Line("declare dllimport i32 @WideCharToMultiByte(i32, i32, ptr, i32, ptr, i32, ptr, ptr)");
        // The fixed input window belongs to this module. Only returned lines own heap storage.
        // A CR delays swallowing a possible LF until the next call, so CR alone never peeks.
        Line("""
            declare dllimport i32 @ReadFile(ptr, ptr, i32, ptr, ptr)
            declare dllimport i32 @ReadConsoleW(ptr, ptr, i32, ptr, ptr)
            declare dllimport i32 @GetLastError()
            @sharpest_input_buffer = internal global [4096 x i8] zeroinitializer, align 2
            @sharpest_input_position = internal global i32 0, align 4
            @sharpest_input_length = internal global i32 0, align 4
            @sharpest_input_eof = internal global i1 false
            @sharpest_input_skip_lf = internal global i1 false
            @sharpest_input_high = internal global i16 0, align 2
            define internal i1 @sharpest_input_refill() {
            entry:
              %mode = alloca i32, align 4
              %count_slot = alloca i32, align 4
              %wide = alloca [1025 x i16], align 2
              %eof = load i1, ptr @sharpest_input_eof
              br i1 %eof, label %empty, label %handle
            handle:
              %stdin = call ptr @GetStdHandle(i32 -10)
              %missing = icmp eq ptr %stdin, null
              %invalid = icmp eq ptr %stdin, inttoptr (i64 -1 to ptr)
              %bad_handle = or i1 %missing, %invalid
              br i1 %bad_handle, label %panic, label %mode_check
            mode_check:
              %query = call i32 @GetConsoleMode(ptr %stdin, ptr %mode)
              %console = icmp ne i32 %query, 0
              br i1 %console, label %console_input, label %file_input
            file_input:
              store i32 0, ptr %count_slot, align 4
              %read_file = call i32 @ReadFile(ptr %stdin, ptr @sharpest_input_buffer, i32 4096, ptr %count_slot, ptr null)
              %file_ok = icmp ne i32 %read_file, 0
              br i1 %file_ok, label %file_count, label %file_error
            file_error:
              %error = call i32 @GetLastError()
              %broken_pipe = icmp eq i32 %error, 109
              %handle_eof = icmp eq i32 %error, 38
              %ended = or i1 %broken_pipe, %handle_eof
              br i1 %ended, label %end, label %panic
            file_count:
              %bytes = load i32, ptr %count_slot, align 4
              %file_within = icmp ule i32 %bytes, 4096
              br i1 %file_within, label %file_progress, label %panic
            file_progress:
              %file_empty = icmp eq i32 %bytes, 0
              br i1 %file_empty, label %end, label %install
            console_input:
              %high = load i16, ptr @sharpest_input_high, align 2
              %has_high = icmp ne i16 %high, 0
              %prefix = zext i1 %has_high to i32
              store i16 %high, ptr %wide, align 2
              %destination = getelementptr i16, ptr %wide, i32 %prefix
              store i32 0, ptr %count_slot, align 4
              %read_console = call i32 @ReadConsoleW(ptr %stdin, ptr %destination, i32 1024, ptr %count_slot, ptr null)
              %console_ok = icmp ne i32 %read_console, 0
              %characters = load i32, ptr %count_slot, align 4
              %console_within = icmp ule i32 %characters, 1024
              %valid_console = and i1 %console_ok, %console_within
              br i1 %valid_console, label %console_progress, label %panic
            console_progress:
              %console_empty = icmp eq i32 %characters, 0
              br i1 %console_empty, label %end, label %console_text
            console_text:
              %total = add nuw i32 %characters, %prefix
              %first = load i16, ptr %wide, align 2
              %control_z = icmp eq i16 %first, 26
              br i1 %control_z, label %end, label %console_boundary
            console_boundary:
              %last_index = sub nuw i32 %total, 1
              %last_slot = getelementptr i16, ptr %wide, i32 %last_index
              %last = load i16, ptr %last_slot, align 2
              %surrogate_bits = and i16 %last, -1024
              %trailing_high = icmp eq i16 %surrogate_bits, -10240
              %pending = select i1 %trailing_high, i16 %last, i16 0
              store i16 %pending, ptr @sharpest_input_high, align 2
              %units = select i1 %trailing_high, i32 %last_index, i32 %total
              %only_high = icmp eq i32 %units, 0
              br i1 %only_high, label %console_input, label %console_convert
            console_convert:
              %converted = call i32 @WideCharToMultiByte(i32 65001, i32 128, ptr %wide, i32 %units, ptr @sharpest_input_buffer, i32 4096, ptr null, ptr null)
              %converted_ok = icmp sgt i32 %converted, 0
              br i1 %converted_ok, label %install, label %panic
            install:
              %length = phi i32 [ %bytes, %file_progress ], [ %converted, %console_convert ]
              store i32 0, ptr @sharpest_input_position, align 4
              store i32 %length, ptr @sharpest_input_length, align 4
              ret i1 true
            end:
              %pending_high = load i16, ptr @sharpest_input_high, align 2
              %incomplete = icmp ne i16 %pending_high, 0
              br i1 %incomplete, label %panic, label %mark_eof
            mark_eof:
              store i1 true, ptr @sharpest_input_eof
              br label %empty
            empty:
              ret i1 false
            panic:
              call void @ExitProcess(i32 70)
              unreachable
            }
            define internal %sharpest.string @sharpest_console_read_line() {
            entry:
              %line = alloca %sharpest.string, align 8
              store %sharpest.string zeroinitializer, ptr %line, align 8
              br label %ensure
            ensure:
              %position = load i32, ptr @sharpest_input_position, align 4
              %length = load i32, ptr @sharpest_input_length, align 4
              %available = icmp ult i32 %position, %length
              br i1 %available, label %check_skip, label %refill
            refill:
              %more = call i1 @sharpest_input_refill()
              br i1 %more, label %ensure, label %eof
            check_skip:
              %skip = load i1, ptr @sharpest_input_skip_lf
              store i1 false, ptr @sharpest_input_skip_lf
              %first_slot = getelementptr i8, ptr @sharpest_input_buffer, i32 %position
              %first = load i8, ptr %first_slot, align 1
              %first_lf = icmp eq i8 %first, 10
              %skip_first = and i1 %skip, %first_lf
              br i1 %skip_first, label %skipped, label %scan
            skipped:
              %after_lf = add nuw i32 %position, 1
              store i32 %after_lf, ptr @sharpest_input_position, align 4
              br label %ensure
            scan:
              %index = phi i32 [ %position, %check_skip ], [ %next, %advance ]
              %at_end = icmp eq i32 %index, %length
              br i1 %at_end, label %append, label %inspect
            inspect:
              %slot = getelementptr i8, ptr @sharpest_input_buffer, i32 %index
              %byte = load i8, ptr %slot, align 1
              %cr = icmp eq i8 %byte, 13
              %lf = icmp eq i8 %byte, 10
              %separator = or i1 %cr, %lf
              br i1 %separator, label %append, label %advance
            advance:
              %next = add nuw i32 %index, 1
              br label %scan
            append:
              %complete = phi i1 [ false, %scan ], [ true, %inspect ]
              %carriage_return = phi i1 [ false, %scan ], [ %cr, %inspect ]
              %count = sub nuw i32 %index, %position
              %chunk_data = insertvalue %sharpest.string zeroinitializer, ptr %first_slot, 0
              %chunk = insertvalue %sharpest.string %chunk_data, i32 %count, 1
              call void @sharpest_append_string(ptr %line, %sharpest.string %chunk)
              %past = add nuw i32 %index, 1
              %consumed = select i1 %complete, i32 %past, i32 %index
              store i32 %consumed, ptr @sharpest_input_position, align 4
              store i1 %carriage_return, ptr @sharpest_input_skip_lf
              br i1 %complete, label %finish, label %ensure
            eof:
              %partial = load %sharpest.string, ptr %line, align 8
              %partial_length = extractvalue %sharpest.string %partial, 1
              %has_partial = icmp ne i32 %partial_length, 0
              br i1 %has_partial, label %finish, label %missing
            missing:
              ret %sharpest.string { ptr null, i32 -1, i32 0 }
            finish:
              %value = load %sharpest.string, ptr %line, align 8
              %data = extractvalue %sharpest.string %value, 0
              %bytes = extractvalue %sharpest.string %value, 1
              %empty = icmp eq i32 %bytes, 0
              br i1 %empty, label %done, label %validate
            validate:
              %characters = call i32 @MultiByteToWideChar(i32 65001, i32 8, ptr %data, i32 %bytes, ptr null, i32 0)
              %valid = icmp sgt i32 %characters, 0
              br i1 %valid, label %done, label %panic
            done:
              ret %sharpest.string %value
            panic:
              call void @ExitProcess(i32 70)
              unreachable
            }
            """);
    }
}
