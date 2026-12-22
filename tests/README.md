# Tests

Test projects you can build and run against the engine in `src/`. None of them is part of the solution build;
build the one you want on its own. Each references `src/OutSmart.DAXon` as a project, so it tests the source in
this tree.

| project | what it checks | time |
|---|---|---|
| [`QT3Test`](QT3Test) | the W3C QT3 (XPath/XQuery 3.1) and XSLT 3.0 conformance corpora, against a fixed baseline of known failures | minutes |
| [`OutSmart.DAXon.SpecTests`](OutSmart.DAXon.SpecTests) | 503 cases whose expected results come from the XPath 3.1, XSLT 3.0 and F&O 3.1 specifications, not from the engine's own output | ~10 s |
| [`OutSmart.DAXon.TwinsTest`](OutSmart.DAXon.TwinsTest) | one shared `Processor` under concurrency: near-identical stylesheets run interleaved and from 16-32 threads, every output compared byte for byte with a fresh `Processor`'s | seconds |
| [`OutSmart.DAXon.TraceTest`](OutSmart.DAXon.TraceTest) | XQuery tracing through the public API: every FLWOR clause (for, let, where...) raises Enter/Leave with a `ClauseInfo`, in push and pull evaluation and inside functions, exactly once per tuple, without changing the result; and the `trace` clause, whose log is compared with Saxon-HE's | seconds |
| [`OutSmart.DAXon.TreeInputTest`](OutSmart.DAXon.TreeInputTest) | `DocumentBuilder.Build` of an `XmlDocument` or `XDocument`: the same tree as its text gives, namespaces of ancestors, names nothing declares, entity references, what is refused, the time and memory limits | seconds |
| [`Smoke`](Smoke) | one transformation against a built DLL, as CI runs it | seconds |

Building the `net472` targets needs Windows with the .NET Framework 4.7.2 targeting pack (Visual Studio or the
Developer Pack); the `net10.0` targets need the .NET 10 SDK. Pick one target with `-f` when you lack the others.
The test executables are x64.

## SpecTests

```
dotnet build tests/OutSmart.DAXon.SpecTests -c Release
tests/OutSmart.DAXon.SpecTests/bin/Release/net472/OutSmart.DAXon.SpecTests.exe
```

The same runs under `net8.0/` and `net10.0/` (`dotnet OutSmart.DAXon.SpecTests.dll` on other systems).
It prints a summary per area and a `TOTAL` line, lists every failure as `[FAIL]`, `[WRONG-ERROR]`, `[ERROR]` or
`[TIMEOUT]` with the expected and actual result, and writes every case to `results.tsv` in the current directory.

- `--filter <text>`: only the cases whose id or area contains the text (`--filter rex-`, `--filter axes-001`).
- `--list`: list the cases instead of running them.
- `--out <file>`: write the results there instead of `results.tsv`.
- `SPEC_STACK=1`: add exception stacks to the report.

Each case has a 15 s budget. The exit code is 0 whenever the run completes, failures or not (99 means the
harness itself failed), so read the `TOTAL` line: all 503 pass on every target. About 50 cases expect a
dynamic error; the engine reports each to stderr as it would to any host, so `Error at ...` lines on the console
are not failures.

Cases live in `Cases/*.cs`, one class per area, each case naming the section of the specification it comes
from (`SpecRef`). Id prefixes: `axes ops seq str1 str2 rex num dt cast map arr hof node tmpl grp ser spec`.

## TwinsTest

```
dotnet build tests/OutSmart.DAXon.TwinsTest -c Release
tests/OutSmart.DAXon.TwinsTest/bin/Release/net472/OutSmart.DAXon.TwinsTest.exe
```

Prints `TWINS-OK` and exits 0, or prints each differing output as `TWINS-FAIL`, `TWINS-MT-FAIL` or
`TWINS-BURST-FAIL` (single thread, staggered threads, bursts) with the expected and actual text, and exits 1.
`TWINS_DUMP=<dir>` writes the stylesheets, the input and the reference outputs there.

## TraceTest

```
dotnet build tests/OutSmart.DAXon.TraceTest -c Release
tests/OutSmart.DAXon.TraceTest/bin/Release/net472/OutSmart.DAXon.TraceTest.exe
```

Compiles an XQuery with `SetCompileWithTracing(true)`, runs it push (serializer) and pull (`Evaluate`) with a
recording `ITraceListener`, and checks the `ClauseInfo` events for each FLWOR clause: clause kind, line,
range variable, one event per tuple (not two), balanced Enter/Leave, and an unchanged result. Prints `TRACE-OK`
and exits 0, or prints each `TRACE-FAIL` and exits 1.

It also runs queries with the `trace` clause (a Saxon extension) and compares their results and log lines with those of
Saxon-HE 12.9. Two of them run into a 1 s time limit on purpose, so an `SXTO0001` on the console is not a failure.

## TreeInputTest

```
dotnet build tests/OutSmart.DAXon.TreeInputTest -c Release
tests/OutSmart.DAXon.TreeInputTest/bin/Release/net472/OutSmart.DAXon.TreeInputTest.exe
```

Prints `TREE-INPUT-OK` and exits 0, or names each failure and exits 1.
