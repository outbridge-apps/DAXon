// DocumentBuilder.Build(XmlNode) and Build(XContainer): a tree the host holds gives the document its text would give, and
// what only a tree can hold (names nothing declares, entity references, names no parser lets through) is made XML or refused.
// Prints TREE-INPUT-OK and exits with 0, or names each failure and exits with 1.
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Xml;
using System.Xml.Linq;
using OutSmart.DAXon.Api;

internal static class Program
{
    private static readonly Processor Proc = new Processor();
    private static int checks;
    private static int failures;

    private static int Main()
    {
        SameAsText();
        PartsOfTrees();
        NamesNothingDeclares();
        Entities();
        Settings();
        Refusals();
        Limits();
        InUse();
        Console.WriteLine(failures == 0 ? "TREE-INPUT-OK: " + checks + " checks" : "TREE-INPUT-FAILED: " + failures + " of " + checks);
        return failures == 0 ? 0 : 1;
    }

    private static void SameAsText()
    {
        string[] documents =
        {
            "<a/>",
            "<?xml version='1.0' encoding='utf-8'?>\n<!--c-->\n<?p d e?>\n<a>x</a>\n<!--end-->\n",
            "<a xmlns='urn:d' xmlns:p='urn:p' p:x='1' y='2'><p:b>t &amp; u</p:b> <b/>\n<?pi d?><c><![CDATA[<z>]]> tail</c></a>",
            "<a xmlns='urn:d'><b xmlns=''><c xmlns='urn:e'/></b></a>",
            "<p:a xmlns:p='urn:1'><p:a xmlns:p='urn:2' p:x='1'/><p:b/></p:a>",
            "<a xmlns='urn:d' xmlns:d='urn:d' d:x='1'><b/><d2 xmlns:d='urn:e'><c d:y='2'/></d2></a>",
            "<a xml:lang='en' xml:space='preserve' xml:id='i1'> <b xml:base='http://b.example/d/'/> </a>",
            "<a>  \n\t </a>",
            "<a>\u00e9\u4e2d\U0001F600&#13;&#9;</a>",
            "<a x='&#10;&#13;&quot;&lt;'/>",
            "<!DOCTYPE a [<!ELEMENT a ANY><!ATTLIST a k ID #IMPLIED d CDATA 'dflt'>]><a k='one'><a k='two'/></a>",
        };
        foreach (string xml in documents)
        {
            string want = Shape(Proc.NewDocumentBuilder().Build(new StringReader(xml)));
            Check("XmlDocument " + xml, Shape(Proc.NewDocumentBuilder().Build(Dom(xml))), want);
            Check("XDocument " + xml, Shape(Proc.NewDocumentBuilder().Build(Linq(xml))), want);
        }

        string withIds = "<!DOCTYPE a [<!ATTLIST b k ID #IMPLIED>]><a><b k='one'/><b k='two'>2</b></a>";
        Check("id, XmlDocument", Eval(Proc.NewDocumentBuilder().Build(Dom(withIds)), "string(id('two'))"), "2");
        Check("id, XDocument", Eval(Proc.NewDocumentBuilder().Build(Linq(withIds)), "string(id('two'))"), "2");
        string prefixedIds = "<!DOCTYPE p:a [<!ATTLIST p:b k ID #IMPLIED p:j ID #IMPLIED>]><p:a xmlns:p='urn:p'><p:b k='one'>1</p:b><p:b p:j='two'>2</p:b></p:a>";
        Check("id of prefixed names, XmlDocument", Eval(Proc.NewDocumentBuilder().Build(Dom(prefixedIds)), "string-join(id(('one', 'two')))"), "12");
        Check("id of prefixed names, XDocument", Eval(Proc.NewDocumentBuilder().Build(Linq(prefixedIds)), "string-join(id(('one', 'two')))"), "12");
    }

    private static void PartsOfTrees()
    {
        const string xml = "<a xmlns='urn:d' xmlns:p='urn:p' xmlns:q='urn:q'><x xmlns:q='urn:q2' xmlns:r='urn:r'><b t='q:n'><c/></b>after</x></a>";
        const string inScope = "string-join(sort(in-scope-prefixes(.) ! (. || '=' || namespace-uri-for-prefix(., $e))), ' ')";
        const string scopes = "for $e in descendant-or-self::*:b return $e ! " + inScope;
        const string wanted = "=urn:d p=urn:p q=urn:q2 r=urn:r xml=http://www.w3.org/XML/1998/namespace";

        var element = (XmlElement)Dom(xml).DocumentElement.FirstChild.FirstChild;
        XdmNode fromDom = Proc.NewDocumentBuilder().Build(element);
        Check("XmlElement gives a document node", Eval(fromDom, "(. instance of document-node()) || ' ' || count(node()) || ' ' || count(//node())"), "true 1 2");
        Check("XmlElement keeps the namespaces in scope", Eval(fromDom, scopes), wanted);

        XElement linq = Linq(xml).Root.Elements().First().Elements().First();
        XdmNode fromLinq = Proc.NewDocumentBuilder().Build(linq);
        Check("XElement gives an element", Eval(fromLinq, "(. instance of element() and local-name() = 'b') || ' ' || (root() instance of document-node()) || ' ' || count(root()//node())"), "true true 2");
        Check("XElement keeps the namespaces in scope", Eval(fromLinq, scopes), wanted);

        // xmlns='' between the ancestor and the node takes the default namespace away again.
        const string undeclared = "<a xmlns='urn:d'><m xmlns=''><b/></m></a>";
        Check("xmlns='' of an ancestor, XmlElement", Eval(Proc.NewDocumentBuilder().Build(Dom(undeclared).DocumentElement.FirstChild.FirstChild), "namespace-uri(*) || '|' || count(*/in-scope-prefixes(.))"), "|1");
        Check("xmlns='' of an ancestor, XElement", Eval(Proc.NewDocumentBuilder().Build(Linq(undeclared).Root.Elements().First().Elements().First()), "namespace-uri() || '|' || count(in-scope-prefixes(.))"), "|1");

        var owner = new XmlDocument();
        XmlDocumentFragment fragment = owner.CreateDocumentFragment();
        fragment.AppendChild(owner.CreateTextNode("t"));
        fragment.AppendChild(owner.CreateElement("b"));
        fragment.AppendChild(owner.CreateWhitespace(" "));
        fragment.AppendChild(owner.CreateElement("c"));
        XdmNode fromFragment = Proc.NewDocumentBuilder().Build(fragment);
        Check("fragment", Eval(fromFragment, "string-join(node() ! (if (. instance of text()) then '[' || . || ']' else name()), ',')"), "[t],b,[ ],c");
        Check("empty fragment", Eval(Proc.NewDocumentBuilder().Build(owner.CreateDocumentFragment()), "count(node())"), "0");
        Check("empty XmlDocument", Eval(Proc.NewDocumentBuilder().Build(new XmlDocument()), "count(node())"), "0");
        Check("empty XDocument", Eval(Proc.NewDocumentBuilder().Build(new XDocument()), "count(node())"), "0");

        // A copy: what the host does to its tree afterwards does not show.
        XmlDocument changing = Dom("<a><b/></a>");
        XdmNode copy = Proc.NewDocumentBuilder().Build(changing);
        changing.DocumentElement.RemoveAll();
        Check("the copy stays", Eval(copy, "count(//b)"), "1");
    }

    private static void NamesNothingDeclares()
    {
        var dom = new XmlDocument();
        XmlElement root = dom.CreateElement("p", "root", "urn:p");
        dom.AppendChild(root);
        root.AppendChild(dom.CreateElement("child", "urn:d")).AppendChild(dom.CreateElement("none"));
        root.SetAttribute("plain", "1");
        Add(root, "", "noprefix", "urn:x");
        Add(root, "p", "clash", "urn:y");
        Add(root, "q", "own", "urn:q");
        Add(root, "q", "second", "urn:q3");
        Add((XmlElement)root.FirstChild, "q", "rebound", "urn:q2");
        XdmNode built = Proc.NewDocumentBuilder().Build(dom);
        Check("programmatic XmlDocument, names", Eval(built, "string-join(//(*|@*) ! ('{' || namespace-uri() || '}' || local-name()) => sort(), ' ')"),
            "{urn:d}child {urn:p}root {urn:q2}rebound {urn:q3}second {urn:q}own {urn:x}noprefix {urn:y}clash {}none {}plain");
        Check("programmatic XmlDocument, prefixes that could stay", Eval(built, "string-join((name(/*), /*/@*[local-name()='own']/name(), //@*[local-name()='rebound']/name()), ' ')"), "p:root q:own q:rebound");
        RoundTrips("programmatic XmlDocument", built);

        XNamespace d = "urn:d", e = "urn:e";
        var linq = new XDocument(new XElement(d + "a", new XAttribute(e + "x", "1"), new XAttribute("y", "2"), new XElement("b", new XElement(e + "c", new XAttribute(d + "z", "3")))));
        built = Proc.NewDocumentBuilder().Build(linq);
        Check("programmatic XDocument, names", Eval(built, "string-join(//(*|@*) ! ('{' || namespace-uri() || '}' || local-name()) => sort(), ' ')"), "{urn:d}a {urn:d}z {urn:e}c {urn:e}x {}b {}y");
        RoundTrips("programmatic XDocument", built);

        var xmlPrefix = new XDocument(new XElement("a", new XAttribute(XNamespace.Xml + "lang", "de")));
        Check("xml:lang of a program", Eval(Proc.NewDocumentBuilder().Build(xmlPrefix), "/*/@xml:lang || ' ' || /*/@*/name() || ' ' || lang('de', /*)"), "de xml:lang true");
    }

    private static void Entities()
    {
        const string xml = "<!DOCTYPE a [<!ENTITY e 'v'><!ENTITY m '1<b>&e;</b>2'>]><a t='[&e;]'>x&e;y&m;</a>";
        XmlDocument dom = Dom(xml);
        Check("the tree holds references", (dom.SelectNodes("//node()").Count > 0 && dom.OuterXml.Contains("&e;")).ToString(), "True");
        const string content = "/a/@t || '|' || a/string() || '|' || count(a/text()) || '|' || a/b";
        Check("entity references, XmlDocument", Eval(Proc.NewDocumentBuilder().Build(dom), content), "[v]|xvy1v2|2|v");
        Check("entity references, XDocument", Eval(Proc.NewDocumentBuilder().Build(Linq(xml)), content), "[v]|xvy1v2|2|v");

        // The external subset names a file that says k is an ID: building from a tree reads nothing.
        string dtd = Path.Combine(Path.GetTempPath(), "daxon-tree-" + Guid.NewGuid().ToString("N") + ".dtd");
        File.WriteAllText(dtd, "<!ATTLIST b k ID #IMPLIED>");
        try
        {
            string external = "<!DOCTYPE a SYSTEM '" + new Uri(dtd).AbsoluteUri + "'><a><b k='one'/></a>";
            Check("a parse reads the external subset", Eval(Proc.NewDocumentBuilder().Build(new StringReader(external)), "count(id('one'))"), "1");
            var unresolved = new XmlDocument { XmlResolver = null };
            unresolved.LoadXml(external);
            Check("a tree does not", Eval(Proc.NewDocumentBuilder().Build(unresolved), "count(id('one'))"), "0");
        }
        finally
        {
            File.Delete(dtd);
        }
    }

    private static void Settings()
    {
        const string xml = "<a> <b> x </b> </a>";
        foreach (WhitespaceStrippingPolicy policy in new[] { WhitespaceStrippingPolicy.ALL, WhitespaceStrippingPolicy.NONE, WhitespaceStrippingPolicy.IGNORABLE })
        {
            string want = Shape(Builder(policy).Build(new StringReader(xml)));
            Check("whitespace " + policy + ", XmlDocument", Shape(Builder(policy).Build(Dom(xml))), want);
            Check("whitespace " + policy + ", XDocument", Shape(Builder(policy).Build(Linq(xml))), want);
        }

        DocumentBuilder based = Proc.NewDocumentBuilder();
        based.BaseUri = new Uri("http://host.example/doc.xml");
        const string withBase = "<a><b xml:base='sub/'/></a>";
        const string bases = "string-join((base-uri(root()), //*/base-uri()), ' ')";
        const string wanted = "http://host.example/doc.xml http://host.example/doc.xml http://host.example/sub/";
        Check("BaseUri, XmlDocument", Eval(based.Build(Dom(withBase)), bases), wanted);
        Check("BaseUri, XDocument", Eval(based.Build(Linq(withBase)), bases), wanted);

        string file = Path.Combine(Path.GetTempPath(), "daxon-tree-" + Guid.NewGuid().ToString("N") + ".xml");
        File.WriteAllText(file, "<a>\n <b/>\n</a>");
        try
        {
            string own = new Uri(file).AbsoluteUri;
            var dom = new XmlDocument();
            dom.Load(file);
            Check("the tree's own base URI, XmlDocument", Eval(based.Build(dom), "base-uri(/*)"), own);
            Check("the tree's own base URI, XDocument", Eval(based.Build(XDocument.Load(file, LoadOptions.SetBaseUri)), "base-uri(/*)"), own);
            DocumentBuilder numbered = Proc.NewDocumentBuilder();
            numbered.SetLineNumbering(true);
            XdmNode lines = numbered.Build(XDocument.Load(file, LoadOptions.SetLineInfo));
            Check("line numbers an XDocument kept", ((XdmNode)XPath(lines, "//b").ItemAt(0)).GetLineNumber().ToString(), "2");
        }
        finally
        {
            File.Delete(file);
        }

        DocumentBuilder linked = Proc.NewDocumentBuilder();
        linked.SetTreeModel(OutSmart.DAXon.Model.TreeModel.LINKED_TREE);
        const string mixed = "<a xmlns='urn:d' xmlns:p='urn:p' p:x='1'><p:b>t</p:b><!--c--></a>";
        Check("linked tree", Shape(linked.Build(Dom(mixed))), Shape(Proc.NewDocumentBuilder().Build(new StringReader(mixed))));
    }

    private static void Refusals()
    {
        XmlDocument dom = Dom("<a x='1'>t</a>");
        Refused("null XmlNode", () => Proc.NewDocumentBuilder().Build((XmlNode)null), "ArgumentNullException");
        Refused("null XContainer", () => Proc.NewDocumentBuilder().Build((XContainer)null), "ArgumentNullException");
        Refused("attribute", () => Proc.NewDocumentBuilder().Build(dom.DocumentElement.Attributes[0]), "ArgumentException");
        Refused("text node", () => Proc.NewDocumentBuilder().Build(dom.DocumentElement.FirstChild), "ArgumentException");
        DocumentBuilder validating = Proc.NewDocumentBuilder();
        validating.SetDTDValidation(true);
        Refused("DTD validation", () => validating.Build(dom), "DAXonApiException");

        Refused("U+0000", () => Build(d => d.CreateTextNode("a\0b")), "SXXP0003");
        Refused("half a surrogate pair", () => Build(d => d.CreateTextNode("a\ud800b")), "SXXP0003");
        Refused("comment with --", () => Build(d => d.CreateComment("a--><b/>")), "SXXP0003");
        Refused("comment ending in -", () => Build(d => d.CreateComment("a-")), "SXXP0003");
        Refused("?> in an instruction", () => Build(d => d.CreateProcessingInstruction("p", "a?><b/>")), "SXXP0003");
        Refused("a name that starts with a digit", () => Build(d => d.CreateElement("1a")), "SXXP0003");
        Refused("prefix xml of another namespace", () => Build(d => d.CreateElement("xml", "a", "urn:x")), "SXXP0003", "ArgumentException");
    }

    private static void Limits()
    {
        // As deep as the engine's own parse goes, on a small stack: nothing here recurses.
        const int depth = 20000;
        var deepDom = new XmlDocument();
        XmlNode at = deepDom;
        var deepLinq = new XElement("a");
        for (int i = 0; i < depth; i++)
        {
            at = at.AppendChild(deepDom.CreateElement("a"));
            if (i > 0)
            {
                deepLinq = new XElement("a", deepLinq);
            }
        }

        string got = null;
        var small = new Thread(() => got = Outcome(() => Eval(Proc.NewDocumentBuilder().Build(deepDom), "count(//a)") + " " + Eval(Proc.NewDocumentBuilder().Build(deepLinq), "count(root()//a)")), 256 * 1024);
        small.Start();
        small.Join();
        Check("deep trees", got, depth + " " + depth);

        var wide = new XElement("r", Enumerable.Range(0, 200000).Select(i => new XElement("i", i)));
        var limited = new Processor(new ProcessorOptions { MaxMemoryBytes = 4 * 1024 * 1024 });
        Refused("the memory limit holds, XElement", () => limited.NewDocumentBuilder().Build(wide), "SXLM0003");
        var wideDom = new XmlDocument();
        using (XmlReader reader = wide.CreateReader())
        {
            wideDom.Load(reader);
        }

        Refused("the memory limit holds, XmlDocument", () => limited.NewDocumentBuilder().Build(wideDom), "SXLM0003");
        Refused("the memory limit holds in one text", () => limited.NewDocumentBuilder().Build(new XElement("a", new string('x', 5000000))), "SXLM0003");
        XmlDocument repeated = Dom("<!DOCTYPE a [<!ENTITY e '" + new string('x', 100000) + "'>]><a/>");
        for (int i = 0; i < 100; i++)
        {
            repeated.DocumentElement.AppendChild(repeated.CreateEntityReference("e"));
        }

        Refused("the memory limit holds in entities", () => limited.NewDocumentBuilder().Build(repeated), "SXLM0003");

        // Each of these was quadratic in the number of names, with nothing looking at the clock.
        const int names = 20000;
        var timed = new Processor(new ProcessorOptions { TransformTimeout = TimeSpan.FromSeconds(2) });
        string declaringText = "<a " + string.Join(" ", Enumerable.Range(0, names).Select(i => "xmlns:p" + i + "='urn:" + i + "'")) + "><b/></a>";
        XmlDocument declaring = Dom(declaringText);
        Check("an element below many declarations, XmlElement", Outcome(() => Eval(timed.NewDocumentBuilder().Build(declaring.DocumentElement.FirstChild), "name(*)", timed)), "b");
        XElement declaringLinq = Linq(declaringText).Root.Elements().First();
        Check("an element below many declarations, XElement", Outcome(() => Eval(timed.NewDocumentBuilder().Build(declaringLinq), "name()", timed)), "b");

        var named = new XmlDocument();
        named.AppendChild(named.CreateElement("a"));
        for (int i = 0; i < 2000; i++)
        {
            Add(named.DocumentElement, i % 2 == 0 ? "" : "p" + i, "x", "urn:" + i);
        }

        Check("many attributes nothing declares", Outcome(() => Eval(timed.NewDocumentBuilder().Build(named), "count(distinct-values(/a/@x/namespace-uri())) || ' ' || count(distinct-values(/a/@*:x ! namespace-uri())) || ' ' || count(distinct-values(/a/@*/name()))", timed)), "0 2000 2000");

        // .NET looks for each prefix in all the element has; not asked for it, the tree is read in a moment, and the names
        // are past what one document holds.
        var slow = new XElement("a", Enumerable.Range(0, names).Select(i => new XAttribute(XName.Get("x", "urn:" + i), "v")));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Refused("many attributes of an XElement", () => timed.NewDocumentBuilder().Build(slow), "SXLM0002");
        Check("and in time", clock.ElapsedMilliseconds < 4000 ? "yes" : clock.ElapsedMilliseconds + " ms", "yes");

        XNamespace d = "urn:d";
        var tooDeep = new XElement(d + "a");
        for (int i = 0; i < 100000; i++)
        {
            tooDeep = new XElement(d + "a", tooDeep);
        }

        Refused("deeper than a document can be, XElement", () => timed.NewDocumentBuilder().Build(tooDeep), "SXLM0002");

        var endless = new XElement("a", Enumerable.Range(0, 1000000).Select(i => new XElement("b")));
        var hurried = new Processor(new ProcessorOptions { TransformTimeout = TimeSpan.FromMilliseconds(20) });
        Refused("the time limit holds, XElement", () => hurried.NewDocumentBuilder().Build(endless), "SXTO0001");

        string prefixes = "<a>" + string.Concat(Enumerable.Range(0, 3000).Select(i => "<p" + i + ":x xmlns:p" + i + "='urn:x'/>")) + "</a>";
        Refused("too many prefixes, text", () => Proc.NewDocumentBuilder().Build(new StringReader(prefixes)), "SXLM0002");
        Refused("too many prefixes, XmlDocument", () => Proc.NewDocumentBuilder().Build(Dom(prefixes)), "SXLM0002");
        Refused("too many prefixes, XDocument", () => Proc.NewDocumentBuilder().Build(Linq(prefixes)), "SXLM0002");
    }

    private static void InUse()
    {
        const string xml = "<orders xmlns='urn:o'><order n='1'><sum>10.5</sum></order><order n='2'><sum>4</sum></order></orders>";
        const string sheet = "<xsl:stylesheet version='3.0' xmlns:xsl='http://www.w3.org/1999/XSL/Transform' xmlns:xs='http://www.w3.org/2001/XMLSchema' xpath-default-namespace='urn:o' exclude-result-prefixes='#all'>"
            + "<xsl:output omit-xml-declaration='yes'/><xsl:template match='/'><r total='{sum(//sum/xs:decimal(.))}'><xsl:copy-of select='//order[2]/@n'/></r></xsl:template></xsl:stylesheet>";
        XsltExecutable exe = Proc.NewXsltCompiler().Compile(new StringReader(sheet));
        foreach (XdmNode source in new[] { Proc.NewDocumentBuilder().Build(Dom(xml)), Proc.NewDocumentBuilder().Build(Linq(xml)) })
        {
            var result = new StringWriter();
            exe.Load30().ApplyTemplates(source, Proc.NewSerializer(result));
            Check("XSLT over a tree", result.ToString(), "<r total=\"14.5\" n=\"2\"/>");
        }
    }

    private static XmlDocument Dom(string xml)
    {
        var dom = new XmlDocument { PreserveWhitespace = true };
        dom.LoadXml(xml);
        return dom;
    }

    // XDocument.Parse with a DTD: allowed for these documents, which are ours.
    private static XDocument Linq(string xml)
    {
        using (XmlReader reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse }))
        {
            return XDocument.Load(reader, LoadOptions.PreserveWhitespace);
        }
    }

    private static DocumentBuilder Builder(WhitespaceStrippingPolicy policy)
    {
        DocumentBuilder builder = Proc.NewDocumentBuilder();
        builder.SetWhitespaceStrippingPolicy(policy);
        return builder;
    }

    private static XdmNode Build(Func<XmlDocument, XmlNode> make)
    {
        var dom = new XmlDocument();
        XmlNode child = make(dom);
        dom.AppendChild(dom.CreateElement("r")).AppendChild(child);
        return Proc.NewDocumentBuilder().Build(dom);
    }

    private static void Add(XmlElement element, string prefix, string name, string ns)
    {
        XmlAttribute attribute = element.OwnerDocument.CreateAttribute(prefix, name, ns);
        attribute.Value = "v";
        element.SetAttributeNode(attribute);
    }

    // Every node of a document: kind, name, namespaces in scope and value.
    private static string Shape(XdmNode node)
    {
        return Eval(node, "string-join(root()/descendant-or-self::node() ! (typeswitch (.) "
            + "case document-node() return 'D' "
            + "case $e as element() return 'E' || name() || '{' || namespace-uri() || '}{' || string-join(sort(in-scope-prefixes($e) ! (. || '=' || namespace-uri-for-prefix(., $e))), ',') || '}' "
            + "|| string-join(sort($e/@* ! ('@' || name() || '{' || namespace-uri() || '}' || string-join(string-to-codepoints(.), ' '))), ',') "
            + "case text() return 'T' || string-join(string-to-codepoints(.), ' ') case comment() return 'C' || . "
            + "case processing-instruction() return 'P' || name() || '=' || . default return '?'), '/')");
    }

    private static void RoundTrips(string what, XdmNode built)
    {
        var text = new StringWriter();
        Proc.NewSerializer(text).SerializeNode(built);
        Check(what + ", written and read back", Shape(Proc.NewDocumentBuilder().Build(new StringReader(text.ToString()))), Shape(built));
    }

    private static XdmValue XPath(XdmNode node, string expression)
    {
        XPathSelector selector = Proc.NewXPathCompiler().Compile(expression).Load();
        selector.SetContextItem(node);
        return selector.Evaluate();
    }

    private static string Eval(XdmNode node, string expression, Processor by = null)
    {
        XQueryEvaluator evaluator = (by ?? Proc).NewXQueryCompiler().Compile(expression).Load();
        evaluator.SetContextItem(node);
        var parts = new System.Collections.Generic.List<string>();
        foreach (XdmItem item in evaluator.Evaluate())
        {
            parts.Add(item.GetStringValue());
        }

        return string.Join(" ", parts);
    }

    private static string Outcome(Func<string> call)
    {
        try
        {
            return call();
        }
        catch (DAXonApiException e)
        {
            return e.GetErrorCode()?.LocalName ?? nameof(DAXonApiException);
        }
        catch (Exception e)
        {
            return e.GetType().Name;
        }
    }

    private static void Refused(string what, Action call, params string[] wanted)
    {
        Check(what, Outcome(() =>
        {
            call();
            return "accepted";
        }), wanted);
    }

    private static void Check(string what, string got, params string[] wanted)
    {
        checks++;
        if (Array.IndexOf(wanted, got) < 0)
        {
            failures++;
            Console.WriteLine("FAILED " + what + "\n   got  " + got + "\n   want " + string.Join(" or ", wanted));
        }
    }
}
