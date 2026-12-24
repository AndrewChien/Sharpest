; Appended to probe.ll for a fresh native process, without a managed host.
declare dllimport void @GetCurrentThreadStackLimits(ptr, ptr)
declare dllimport i64 @VirtualQuery(ptr, ptr, i64)
declare dllimport ptr @GetStdHandle(i32)
declare dllimport i32 @WriteFile(ptr, ptr, i32, ptr, ptr)
declare dllimport void @ExitProcess(i32) noreturn

; Eight fixed-width hexadecimal lines: low, high, queried address, before
; state/protection, after state/protection, result. No CRT formatting dependency.
define internal void @hex(ptr %output, i64 %value) {
entry:
  br label %loop
loop:
  %i = phi i64 [ 0, %entry ], [ %next, %loop ]
  %reverse = sub i64 15, %i
  %shift = mul i64 %reverse, 4
  %shifted = lshr i64 %value, %shift
  %digit64 = and i64 %shifted, 15
  %digit = trunc i64 %digit64 to i8
  %number = add i8 %digit, 48
  %letter = add i8 %digit, 55
  %small = icmp ult i8 %digit, 10
  %character = select i1 %small, i8 %number, i8 %letter
  %position = getelementptr i8, ptr %output, i64 %i
  store i8 %character, ptr %position
  %next = add i64 %i, 1
  %more = icmp ult i64 %next, 16
  br i1 %more, label %loop, label %end
end:
  %newline = getelementptr i8, ptr %output, i64 16
  store i8 10, ptr %newline
  ret void
}

define void @sharpest_entry() noreturn {
entry:
  %low = alloca i64, align 8
  %high = alloca i64, align 8
  %before = alloca [48 x i8], align 8
  %after = alloca [48 x i8], align 8
  %output = alloca [136 x i8], align 1
  %written = alloca i32, align 4
  call void @GetCurrentThreadStackLimits(ptr %low, ptr %high)
  %hi = load i64, ptr %high
  %top = sub i64 %hi, 131072
  %address = inttoptr i64 %top to ptr
  %n1 = call i64 @VirtualQuery(ptr %address, ptr %before, i64 48)
  %result = call i32 @probe(i32 123456789, i32 2, i32 3, i32 5, i32 7, i32 11)
  %n2 = call i64 @VirtualQuery(ptr %address, ptr %after, i64 48)
  %query1 = icmp eq i64 %n1, 48
  %query2 = icmp eq i64 %n2, 48
  %queries = and i1 %query1, %query2
  br i1 %queries, label %observe, label %fail
observe:
  %lo = load i64, ptr %low
  %stateptr1 = getelementptr i8, ptr %before, i64 32
  %stateptr2 = getelementptr i8, ptr %after, i64 32
  %protectptr1 = getelementptr i8, ptr %before, i64 36
  %protectptr2 = getelementptr i8, ptr %after, i64 36
  %state1 = load i32, ptr %stateptr1, align 4
  %state2 = load i32, ptr %stateptr2, align 4
  %protect1 = load i32, ptr %protectptr1, align 4
  %protect2 = load i32, ptr %protectptr2, align 4
  %statewide1 = zext i32 %state1 to i64
  %statewide2 = zext i32 %state2 to i64
  %protectwide1 = zext i32 %protect1 to i64
  %protectwide2 = zext i32 %protect2 to i64
  call void @hex(ptr %output, i64 %lo)
  %p1 = getelementptr i8, ptr %output, i64 17
  call void @hex(ptr %p1, i64 %hi)
  %p2 = getelementptr i8, ptr %output, i64 34
  call void @hex(ptr %p2, i64 %top)
  %p3 = getelementptr i8, ptr %output, i64 51
  call void @hex(ptr %p3, i64 %statewide1)
  %p4 = getelementptr i8, ptr %output, i64 68
  call void @hex(ptr %p4, i64 %protectwide1)
  %p5 = getelementptr i8, ptr %output, i64 85
  call void @hex(ptr %p5, i64 %statewide2)
  %p6 = getelementptr i8, ptr %output, i64 102
  call void @hex(ptr %p6, i64 %protectwide2)
  %p7 = getelementptr i8, ptr %output, i64 119
  %wide = zext i32 %result to i64
  call void @hex(ptr %p7, i64 %wide)
  %stdout = call ptr @GetStdHandle(i32 -11)
  %write = call i32 @WriteFile(ptr %stdout, ptr %output, i32 136, ptr %written, ptr null)
  %count = load i32, ptr %written
  %writeok = icmp ne i32 %write, 0
  %countok = icmp eq i32 %count, 136
  %outputok = and i1 %writeok, %countok
  %reserved = icmp eq i32 %state1, 8192
  %committed = icmp eq i32 %state2, 4096
  %readwrite = icmp eq i32 %protect2, 4
  %changed = and i1 %reserved, %committed
  %grew = and i1 %changed, %readwrite
  %correct = icmp eq i32 %result, 123457072
  %valid = and i1 %grew, %correct
  %ok = and i1 %valid, %outputok
  br i1 %ok, label %pass, label %fail
pass:
  call void @ExitProcess(i32 0)
  unreachable
fail:
  call void @ExitProcess(i32 1)
  unreachable
}
