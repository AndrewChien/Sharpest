# RFC 0037: Multi-source borrow returns

Date: 2026-12-25
Status: Partial implementation: auxiliary borrowed inputs, candidate inference, and multi-candidate function definitions are implemented; calls with multiple result candidates and dynamic loan lowering remain unavailable. Depends on RFC 0008-0013, 0015, and current LIR/ownership IR.

## Current implementation

Calls currently support multiple in/ref/Span inputs when every return identifies the same input and fixed field path. Nonreturned inputs retain their ordinary call-scoped loans and must satisfy restoration on normal exit. Only the selected source must outlive the result; nonreturned temporary inputs are cleaned at the full-expression boundary. Returning the second input preserves its real pointer and its root-handle ABI.

Inference collects structural candidate sets through aliases, forwarding, and anchored mutual recursion, including parameter permutations. Sets are deduplicated and ordered by parameter index and ordinal field-index path. More than 64 distinct candidates is diagnosed, including recursive path expansion; the compiler never accepts a truncated set. Every candidate argument is checked for temporary escape. Multi-candidate definitions with direct branch returns now lower to LIR and LLVM, including field aliases, readonly class handles/payloads, array/List handles, and Span results. Every potentially returned borrowed parameter loses nocapture. Returned array/List parameters retain their handle-address ABI; a class input that can return its root handle retains its handle address, while field-only sources may use payload ABI. Nonreturned inputs retain their ordinary ABI and capture attributes.

Calls with multiple candidates still report SHP3011 at the call before LIR, including calls inside unused forwarding functions and calls with a constant selector. The single-source accessor deliberately returns no source for such contracts. This stage does not enable executing dynamic candidate calls. Syntactically present returns are currently analyzed conservatively even when later CFG analysis could prove a path unreachable. Reachability refinement and dynamic ownership alternatives belong to the remaining implementation.

The first-stage shared programs cover scalar and owned values, disjoint fields, readonly class handles, auxiliary replacement/restoration, last use, loops, nested calls, swapped recursive inputs, Span slices, and temporary cleanup. Candidate, escape, permission, ABI, and signed-remainder tests accompany them. The expanded Rust primary comparison and its frozen DLL/IR/disassembly evidence are documented in benchmarks/codegen/2026-12-25-multi-input-borrow-returns.md. The final Release gate passed 5,732 tests and 26 native examples (corrected from 27 by counting the script and original successful log). No complete multi-source soundness or performance acceptance is claimed.

The definition stage adds fixed expected LLVM signatures and contract-path assertions for twelve multi-candidate definitions, O0/O2 object generation with test-only external linkage to preserve their bodies, and negative checks for input restoration, local escape, readonly returns, and call-site diagnostics. These object-generation checks do not execute dynamic candidate calls or establish performance. The final Release gate passed 5,739 tests and 26 native examples; the regenerated fixed-source Rust comparison passed 210 outputs and 55 fingerprints, with each implementation retaining its previous .text bytes. This is existing-kernel regression evidence, not dynamic-call or performance acceptance. Logs, TRX, tested-input hashes, and native evidence are recorded in benchmarks/results/2026-12-25-multi-candidate-definitions-win-x64/.

## Goal and terms

Extend ref and Span returns so a result can originate from multiple borrowed inputs and runtime control flow can select the returned place. Existing C# spelling remains. RFC 0013's single-input, fixed-field-path contract is the one-candidate case.

A source candidate is (parameter index, fixed field prefix). A contract is a finite, deduplicated, deterministically ordered set. Field prefixes remain statically known. Dynamic path means runtime selection among candidates and their passed-in places; it does not mean arbitrary pointer arithmetic, escaping array elements, or unknown field offsets.

Merge the source from every reachable normal return. Reject missing sources, owned locals/value parameters, temporary escapes, or unresolvable paths. Substitute aliases and existing borrow-return calls recursively. Recursive functions use an anchored fixed point; reject strongly connected components with no anchor. Diagnose candidate sets over an explicit compiler limit; never truncate.

At each call, verify every candidate argument is a stable place and append the parameter field path to that argument place. The returned address still comes from the callee's actual pointer. The contract supports lifetime, permission, ABI-attribute, and ownership proofs; it does not replace the real address.

## Borrow and alias analysis

The result borrows every possible source place. Reject an access or invalidation that conflicts with any candidate until the result's last use. Compare field-path prefix overlap across candidates. Conservatively reject runtime-exclusive paths when static analysis cannot prove they are exclusive. Never borrow only the first candidate or collapse candidates to a common ancestor that broadens or narrows permissions incorrectly.

When a result comes from an existing alias, preserve its parent-loan chain. Each candidate records shared/exclusive mode, readonly subtree restrictions, and parent loan. Use CFG fixed-point liveness for loops, branches, and early exits; release all candidate permissions after last use. The returning function must restore borrowed input ownership on every normal exit.

LLVM returns remain ptr. Remove nocapture from every borrowed input that may be returned. An exclusive input may retain parameter noalias under the existing checked disjoint-input contract: returning a derived pointer does not by itself contradict that attribute. Do not add result noalias merely because an input was exclusive. Emit readonly and exclusivity attributes only when every candidate path permits them. Root class-handle sources require passing each relevant handle address; field sources may retain payload ABI.

## Implementation order and verification gates

1. Replace BorrowReturnSource with a normalized candidate set. First support multiple fixed-path branch returns; cover disjoint fields of one root, distinct roots, recursive forwarding, and readonly results.
2. Extend LIR's single canonical Place into result address plus candidate source set. Create a loan for every candidate in ownership IR and reject any candidate conflict. Keep the HIR independent executor returning the actual RuntimePlace.
3. Enable conditional ref selection and multiple input calls. Verify branch expressions execute once and the returned pointer identifies the executed branch.
4. Check function/call attributes, root-handle and field ABI, range facts, and definite-assignment invalidation. Negative cases cover temporary escape, readonly bypass, candidate alias conflict, recursion without anchor, partial move, last use in loops, and incorrect nocapture/noalias.

Positive cases must run through shared source, independent HIR resource, and native O0/O2 paths. Direct ownership IR/CFG tests must check every candidate. Compare equivalent Rust multi-input &mut/& control flow using LLVM IR, machine code, output, runtime, allocation, and live memory. Similar disassembly or one passing kernel is not an overall performance result.

## Boundaries

This RFC does not enable ref-local rebinding, storing borrows in owned fields, cross-package contract encoding, pointer arithmetic, dynamic array-element returns, async borrows, or full Rust lifetime features. Ref-local rebinding needs a separate design because the alias source changes within a function's control flow; a return contract propagated only at call edges cannot represent that update.
