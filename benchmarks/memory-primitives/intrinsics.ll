target triple = "x86_64-pc-windows-msvc"

declare void @llvm.memset.p0.i64(ptr nocapture writeonly, i8, i64, i1 immarg)
declare void @llvm.memcpy.p0.p0.i64(ptr noalias nocapture writeonly, ptr noalias nocapture readonly, i64, i1 immarg)
declare void @llvm.memmove.p0.p0.i64(ptr nocapture writeonly, ptr nocapture readonly, i64, i1 immarg)

define void @fill(ptr %destination, i32 %value, i32 %length) {
  %count = zext i32 %length to i64
  %byte = trunc i32 %value to i8
  call void @llvm.memset.p0.i64(ptr align 1 %destination, i8 %byte, i64 %count, i1 false)
  ret void
}

define void @copy(ptr %destination, ptr %source, i32 %length) {
  %count = zext i32 %length to i64
  call void @llvm.memcpy.p0.p0.i64(ptr align 1 %destination, ptr align 1 %source, i64 %count, i1 false)
  ret void
}

define void @move(ptr %destination, ptr %source, i32 %length) {
  %count = zext i32 %length to i64
  call void @llvm.memmove.p0.p0.i64(ptr align 1 %destination, ptr align 1 %source, i64 %count, i1 false)
  ret void
}
