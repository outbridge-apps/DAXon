using System;
using System.Collections.Generic;
using System.Linq;
using OutSmart.DAXon.Api;
using OutSmart.DAXon.Core;
using OutSmart.DAXon.Expressions;
using OutSmart.DAXon.Expressions.Flwor;
using OutSmart.DAXon.Lib;
using OutSmart.DAXon.Model;
using OutSmart.DAXon.Tracing;
using OutSmart.DAXon.Transformation;

// XQuery tracing of FLWOR clauses, through the public API only (no InternalsVisibleTo), as a debugger
// or profiler hosting DAXon would use it. Saxon's TraceCodeInjector adds a TraceClause after every FLWOR
// clause, so a TraceListener sees an Enter/Leave pair, carrying a ClauseInfo, for every tuple each
// clause delivers. Prints TRACE-OK and exits 0, or prints each TRACE-FAIL and exits 1.
internal static class Program
{
    private static int failures;

    private static void Check(bool ok, string what)
    {
        if (!ok)
        {
            failures++;
            Console.WriteLine("TRACE-FAIL " + what);
        }
    }

    public static int Main()
    {
        // line numbers matter: line 1 = for in local:double, line 2 = for, line 3 = let, line 4 = where,
        // line 5 = order by. $i = 1 is filtered out by the where clause, so only $i = 3 and $i = 2 reach return.
        string flwor =
            "declare function local:double($n as xs:integer) { for $j in 1 to $n return $j * 2 };\n" +
            "for $i in 1 to 3\n" +
            "let $sq := $i * $i\n" +
            "where $sq gt 1\n" +
            "order by $i descending\n" +
            "return ($sq, local:double($i))";

        string untraced = Run(flwor, tracing: false, listener: null);
        var rec = new RecordingListener();
        string traced = Run(flwor, tracing: true, listener: rec);
        var recPull = new RecordingListener();
        string tracedPull = Run(flwor, tracing: true, listener: recPull, pull: true);

        Check(untraced == "9 2 4 6 4 2 4", "untraced result: " + untraced);
        Check(traced == untraced, "traced result differs: " + traced);
        Check(tracedPull == untraced, "traced (pull) result differs: " + tracedPull);

        foreach (var (name, r, pull) in new[] { ("push", rec, false), ("pull", recPull, true) })
        {
            Check(r.Depth == 0, name + ": Enter/Leave unbalanced, depth " + r.Depth);
            Check(r.Mismatched == 0, name + ": Leave did not match Enter " + r.Mismatched + " times");

            var clauses = r.Clauses;
            Check(clauses.Count > 0, name + ": no ClauseInfo events at all (TraceClause missing)");

            var fors = clauses.Where(c => c.Key == Clause.ClauseName.FOR && c.Line == 2).ToList();
            var lets = clauses.Where(c => c.Key == Clause.ClauseName.LET && c.Line == 3).ToList();
            // The optimizer (FLWORExpression.RewriteWhereClause) moves "where $sq gt 1" up to the let clause that
            // binds $sq and gives it that clause's location, so the where clause reports line 3, as Saxon-HE 12
            // (Java) does for this query.
            var wheres = clauses.Where(c => c.Key == Clause.ClauseName.WHERE && c.Line == 3).ToList();
            var fnFors = clauses.Where(c => c.Key == Clause.ClauseName.FOR && c.Line == 1).ToList();

            // These are the counts Saxon-HE 12 (Java) reports for the same query and listener. The for and let
            // clauses deliver 3 tuples and the where clause 2. A push stream reports each tuple once; a pull
            // stream also reports the last NextTuple() call, which returns false, and a where clause is asked
            // for a tuple once per input tuple (3), not per tuple it delivers. local:double runs for $i = 3 and
            // $i = 2, so its for clause delivers 3 + 2 = 5 tuples (push), plus one end of stream per call (pull).
            // A FLWOR injected twice (missing guard in FLWORExpression.InjectCode) reports every tuple twice.
            int forExpected = pull ? 4 : 3, letExpected = pull ? 4 : 3, whereExpected = pull ? 3 : 2, fnForExpected = pull ? 7 : 5;
            Check(fors.Count == forExpected, name + ": for clause events " + fors.Count + " (expected " + forExpected + ")");
            Check(lets.Count == letExpected, name + ": let clause events " + lets.Count + " (expected " + letExpected + ")");
            Check(wheres.Count == whereExpected, name + ": where clause events " + wheres.Count + " (expected " + whereExpected + ")");
            Check(fnFors.Count == fnForExpected, name + ": for clause inside a function: " + fnFors.Count + " events (expected " + fnForExpected + ")");

            Check(fors.All(c => c.Var == "i"), name + ": for clause ObjectName should be $i");
            Check(lets.All(c => c.Var == "sq"), name + ": let clause ObjectName should be $sq");
            Check(fors.All(c => c.PropVar == "$i"), name + ": for clause properties should carry var=$i");
        }

        Check(!Run2(flwor).Any(), "a query compiled without tracing raised ClauseInfo events");

        TraceClauses();

        Console.WriteLine(failures == 0 ? "TRACE-OK" : "TRACE-FAILED " + failures);
        return failures == 0 ? 0 : 1;
    }

    // The "trace" clause of a FLWOR, a Saxon extension: the answers and the log are those of Saxon-HE 12.9 (Java).
    // Pulled or pushed, it failed with a NullReferenceException.
    private static void TraceClauses()
    {
        const string One = ": xs:integer: ";
        TraceClause("for $x in 1 to 3 trace $x return $x * 2", "2 4 6", "1/1" + One + "1", "2/1" + One + "2", "3/1" + One + "3");
        TraceClause("for $x in 1 to 5 where $x mod 2 = 1 trace $x order by -$x return $x", "5 3 1", "1/1" + One + "1", "2/1" + One + "3", "3/1" + One + "5");
        TraceClause("let $a := (1,2,3) trace $a return sum($a)", "6", "1/1" + One + "1", "1/2" + One + "2", "1/3" + One + "3");
        TraceClause("for $x at $p in ('a','b') trace map{'p': $p} return $x", "a b", "1/1: map{\"p\":1}", "2/1: map{\"p\":2}");
        TraceClause("for $x in 1 to 2 trace $x[. gt 1] return $x", "1 2", "2/1" + One + "2");
        TraceClause("for $x in 1 to 2 trace $x let $y := $x + 1 trace $y return $y", "2 3", "1/1" + One + "1", "1/1" + One + "2", "2/1" + One + "2", "2/1" + One + "3");
        TraceClause("for $x in 1 to 2 trace error() return $x", "ERR FOER0000");
        TraceClause("for $x in 1 to 3 let $trace := $x return $trace", "1 2 3");
        TraceClause("declare function local:f($n) { for $x in $n trace local:f($x + 1) return $x }; local:f(1)", "ERR SXLM0001");
        TraceClause("for $x in 1 to 3 let $s := 1 to 2000000000 trace $s[. lt 0] return $x", "ERR SXTO0001");
        TraceClause("for $x in 1 to 2000000000 trace $x[. lt 0] return ()", "ERR SXTO0001");
    }

    private static void TraceClause(string query, string expected, params string[] log)
    {
        foreach (bool pull in new[] { true, false })
        {
            foreach (bool listening in new[] { true, false })
            {
                string where = (pull ? "pull: " : "push: ") + (listening ? "" : "no destination: ") + query;
                var lines = new LineLogger();
                string got = null;
                var thread = new System.Threading.Thread(() => got = Answer(query, pull, listening ? lines : null), 1 << 20) { IsBackground = true };
                thread.Start();
                if (!thread.Join(20000))
                {
                    Check(false, where + ": still running after 20 s");
                    continue;
                }

                string arrow = pull ? "FLWOR<- " : "FLWOR-> ";
                Check(got == expected, where + ": " + got + " (expected " + expected + ")");
                Check(lines.Lines.SequenceEqual(listening ? log.Select(l => arrow + l) : new string[0]), where + ": log " + string.Join(" | ", lines.Lines.Take(9)));
            }
        }
    }

    private static string Answer(string query, bool pull, Logger log)
    {
        try
        {
            var processor = new Processor(new ProcessorOptions { TransformTimeout = TimeSpan.FromSeconds(1) });
            XQueryCompiler compiler = processor.NewXQueryCompiler();
            XQueryEvaluator eval = compiler.Compile(query).Load();
            eval.SetErrorReporter(new Silence());
            if (log != null)
            {
                eval.SetTraceFunctionDestination(log);
            }

            if (pull)
            {
                var parts = new List<string>();
                foreach (XdmItem item in eval.Evaluate())
                {
                    parts.Add(item.GetStringValue());
                }

                return string.Join(" ", parts);
            }

            var writer = new System.IO.StringWriter();
            Serializer serializer = processor.NewSerializer(writer);
            serializer.SetOutputProperty(Serializer.Property.METHOD, "text");
            eval.Run(serializer);
            return writer.ToString().Trim();
        }
        catch (DAXonApiException e)
        {
            return "ERR " + e.GetErrorCode()?.LocalName;
        }
        catch (Exception e)
        {
            return "RAW " + e.GetType().Name;
        }
    }

    private sealed class Silence : IErrorReporter
    {
        public void Report(IXmlProcessingError error)
        {
        }
    }

    private sealed class LineLogger : Logger
    {
        public readonly List<string> Lines = new List<string>();

        public override void Println(string message, int severity) => Lines.Add(message);
    }

    private static string Run(string query, bool tracing, ITraceListener listener, bool pull = false)
    {
        var processor = new Processor();
        var compiler = processor.NewXQueryCompiler();
        compiler.SetCompileWithTracing(tracing);
        XQueryExecutable exe = compiler.Compile(query);
        XQueryEvaluator eval = exe.Load();
        if (listener != null)
        {
            eval.SetTraceListener(listener);
        }
        if (pull)
        {
            // pull: the FLWOR is evaluated through TuplePull streams
            var parts = new List<string>();
            foreach (XdmItem item in eval.Evaluate())
            {
                parts.Add(item.GetStringValue());
            }
            return string.Join(" ", parts);
        }
        // push: the FLWOR writes straight to the serializer through TuplePush streams
        var sw = new System.IO.StringWriter();
        Serializer serializer = processor.NewSerializer(sw);
        serializer.SetOutputProperty(Serializer.Property.METHOD, "text");
        eval.Run(serializer);
        return sw.ToString().Trim();
    }

    private static IEnumerable<ClauseEvent> Run2(string query)
    {
        var rec = new RecordingListener();
        var processor = new Processor();
        var compiler = processor.NewXQueryCompiler();
        XQueryEvaluator eval = compiler.Compile(query).Load();
        eval.SetTraceListener(rec);
        foreach (XdmItem item in eval.Evaluate()) { }
        return rec.Clauses;
    }

    private sealed class ClauseEvent
    {
        public Clause.ClauseName Key;
        public int Line;
        public string Var;
        public string PropVar;
    }

    private sealed class RecordingListener : ITraceListener
    {
        public readonly List<ClauseEvent> Clauses = new List<ClauseEvent>();
        private readonly Stack<ITraceable> stack = new Stack<ITraceable>();
        public int Depth => stack.Count;
        public int Mismatched;

        public void Enter(ITraceable instruction, Dictionary<string, object> properties, IXPathContext context)
        {
            stack.Push(instruction);
            if (instruction is ClauseInfo info)
            {
                Clauses.Add(new ClauseEvent
                {
                    Key = info.Clause.ClauseKey,
                    Line = info.GetLocation().GetLineNumber(),
                    Var = info.GetObjectName()?.GetLocalPart(),
                    PropVar = properties != null && properties.TryGetValue("var", out object v) ? v?.ToString() : null,
                });
            }
        }

        public void Leave(ITraceable instruction)
        {
            if (stack.Count == 0 || !ReferenceEquals(stack.Pop(), instruction))
            {
                Mismatched++;
            }
        }

        public void SetOutputDestination(Logger stream) { }
        public void Open(Controller controller) { }
        public void Close() { }
        public void StartCurrentItem(IItem currentItem) { }
        public void EndCurrentItem(IItem currentItem) { }
        public object Checkpoint() => null;
        public void Recover(object checkpoint, XPathException err) { }
        public void StartRuleSearch() { }
        public void EndRuleSearch(object rule, Mode mode, IItem item) { }
        public void Dispose() { }
    }
}
