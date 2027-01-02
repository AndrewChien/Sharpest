namespace Sharpest.Compiler;

internal sealed partial class LlvmEmitter
{
    private void EmitCommandLineRuntime()
    {
        // Only executable entries taking string[] need the Shell32 parser and UTF-16 conversion.
        // Each nonempty argument owns exactly its UTF-8 bytes; the Main parameter owns the array.
        Line("""
            declare dllimport ptr @GetCommandLineW()
            declare dllimport ptr @CommandLineToArgvW(ptr, ptr)
            declare dllimport ptr @LocalFree(ptr)
            declare dllimport i32 @lstrlenW(ptr)
            declare dllimport i32 @WideCharToMultiByte(i32, i32, ptr, i32, ptr, i32, ptr, ptr)
            define internal %sharpest.array @sharpest_command_line() {
            entry:
              %argc_slot = alloca i32, align 4
              %command = call ptr @GetCommandLineW()
              %argv = call ptr @CommandLineToArgvW(ptr %command, ptr %argc_slot)
              %failed = icmp eq ptr %argv, null
              br i1 %failed, label %panic, label %count
            count:
              %argc = load i32, ptr %argc_slot, align 4
              %valid = icmp sgt i32 %argc, 0
              br i1 %valid, label %prepare, label %panic
            prepare:
              %length = sub i32 %argc, 1
              %empty = icmp eq i32 %length, 0
              br i1 %empty, label %release_empty, label %allocate
            release_empty:
              %freed_empty = call ptr @LocalFree(ptr %argv)
              ret %sharpest.array zeroinitializer
            allocate:
              %wide_length = zext i32 %length to i64
              %bytes = mul nuw i64 %wide_length, 16
              %data = call ptr @sharpest_alloc_uninit(i64 %bytes)
              br label %loop
            loop:
              %index = phi i64 [ 0, %allocate ], [ %next, %store ]
              %argv_index = add nuw i64 %index, 1
              %argv_slot = getelementptr ptr, ptr %argv, i64 %argv_index
              %source = load ptr, ptr %argv_slot, align 8
              %source_length = call i32 @lstrlenW(ptr %source)
              %source_empty = icmp eq i32 %source_length, 0
              br i1 %source_empty, label %store, label %measure
            measure:
              %byte_length = call i32 @WideCharToMultiByte(i32 65001, i32 128, ptr %source, i32 %source_length, ptr null, i32 0, ptr null, ptr null)
              %measured = icmp sgt i32 %byte_length, 0
              br i1 %measured, label %convert, label %panic
            convert:
              %wide_bytes = zext i32 %byte_length to i64
              %buffer = call ptr @sharpest_alloc_uninit(i64 %wide_bytes)
              %written = call i32 @WideCharToMultiByte(i32 65001, i32 128, ptr %source, i32 %source_length, ptr %buffer, i32 %byte_length, ptr null, ptr null)
              %converted = icmp eq i32 %written, %byte_length
              br i1 %converted, label %text, label %panic
            text:
              %with_data = insertvalue %sharpest.string zeroinitializer, ptr %buffer, 0
              %with_length = insertvalue %sharpest.string %with_data, i32 %byte_length, 1
              %value = insertvalue %sharpest.string %with_length, i32 %byte_length, 2
              br label %store
            store:
              %argument = phi %sharpest.string [ zeroinitializer, %loop ], [ %value, %text ]
              %slot = getelementptr %sharpest.string, ptr %data, i64 %index
              store %sharpest.string %argument, ptr %slot, align 8
              %next = add nuw i64 %index, 1
              %done = icmp eq i64 %next, %wide_length
              br i1 %done, label %release, label %loop
            release:
              %freed = call ptr @LocalFree(ptr %argv)
              %array_data = insertvalue %sharpest.array zeroinitializer, ptr %data, 0
              %array = insertvalue %sharpest.array %array_data, i32 %length, 1
              ret %sharpest.array %array
            panic:
              call void @ExitProcess(i32 70)
              unreachable
            }
            """);
    }
}
