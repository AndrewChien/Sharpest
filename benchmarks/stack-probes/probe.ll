target triple = "x86_64-pc-windows-msvc"

declare dllimport void @GetSystemTimeAsFileTime(ptr)

; The external API receives the buffer address, keeping the large frame at O2.
; Only the first FILETIME bytes and the two explicitly written i32s are read.
define i32 @probe(i32 %seed, i32 %a, i32 %b, i32 %c, i32 %d, i32 %e) noinline {
entry:
  %buffer = alloca [262144 x i8], align 16
  %middle = getelementptr i8, ptr %buffer, i64 131072
  %last = getelementptr i8, ptr %buffer, i64 262140
  store i32 7, ptr %middle, align 4
  store i32 %seed, ptr %last, align 4
  call void @GetSystemTimeAsFileTime(ptr %buffer)
  %m = load i32, ptr %middle, align 4
  %s = load i32, ptr %last, align 4
  %a3 = mul i32 %a, 3
  %b5 = mul i32 %b, 5
  %c7 = mul i32 %c, 7
  %d11 = mul i32 %d, 11
  %e13 = mul i32 %e, 13
  %r0 = add i32 %s, %m
  %r1 = add i32 %r0, %a3
  %r2 = add i32 %r1, %b5
  %r3 = add i32 %r2, %c7
  %r4 = add i32 %r3, %d11
  %r5 = add i32 %r4, %e13
  ret i32 %r5
}
