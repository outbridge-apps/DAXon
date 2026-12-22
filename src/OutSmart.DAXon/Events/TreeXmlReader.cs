////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0.
// If a copy of the MPL was not distributed with this file, You can obtain one at http://mozilla.org/MPL/2.0/.
// This Source Code Form is "Incompatible With Secondary Licenses", as defined by the Mozilla Public License, v. 2.0.
////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
using OutSmart.DAXon.Model;
using System;
using System.Collections.Generic;
using System.Xml;
using System.Xml.Linq;

namespace OutSmart.DAXon.Events
{
    // Reads a tree the host holds - an XmlNode or an XContainer - for XmlReaderToReceiver. Entity references are replaced
    // by what they stand for. Unlike a parser it may report names no declaration binds: XmlReaderToReceiver declares them.
    internal sealed class TreeXmlReader : XmlReader, IXmlLineInfo
    {
        private readonly XmlReader tree;
        private readonly object top;
        private readonly string baseUri;
        private int entityDepth;

        // The children of a fragment are content: whitespace between them is text, not a prolog's.
        internal bool IsFragment { get; }

        private TreeXmlReader(XmlReader tree, object top, string baseUri, bool isFragment)
        {
            this.tree = tree;
            this.top = top;
            this.baseUri = baseUri;
            IsFragment = isFragment;
        }

        // defaultBase: for a tree that does not know where it came from.
        internal static TreeXmlReader Of(XmlNode node, string defaultBase)
        {
            switch (node.NodeType)
            {
                case XmlNodeType.Document:
                case XmlNodeType.DocumentFragment:
                case XmlNodeType.Element:
                    return new TreeXmlReader(new XmlNodeReader(node), node, Known(node.BaseURI, defaultBase), node.NodeType == XmlNodeType.DocumentFragment);
                default:
                    throw new ArgumentException("Cannot build a document from a node of type " + node.NodeType + ": a document, a fragment or an element is wanted");
            }
        }

        internal static TreeXmlReader Of(XContainer container, string defaultBase)
        {
            return new TreeXmlReader(container.CreateReader(), container, Known(container.BaseUri, defaultBase), false);
        }

        // The namespaces the ancestors of the node declare: they are in scope in it, and the reader reports none of them.
        // Asked for once, inside the time limit of the build.
        internal NamespaceMap NamespacesInScope()
        {
            var inScope = new NamespaceMap.Builder(NamespaceMap.EmptyMap());
            if (top is XmlNode node)
            {
                var ancestors = new Stack<XmlNode>();
                for (XmlNode n = node.ParentNode; n != null; n = n.ParentNode)
                {
                    ancestors.Push(n);
                }

                foreach (XmlNode ancestor in ancestors)
                {
                    if (ancestor.NodeType == XmlNodeType.Element)
                    {
                        foreach (XmlAttribute a in ancestor.Attributes)
                        {
                            Core.Controller.CheckActiveTimeout();
                            if (a.Prefix == "xmlns" || (a.Prefix.Length == 0 && a.LocalName == "xmlns"))
                            {
                                Declare(inScope, a.Prefix.Length == 0 ? "" : a.LocalName, a.Value);
                            }
                        }
                    }
                }
            }
            else
            {
                var ancestors = new Stack<XElement>();
                for (XElement e = ((XContainer)top).Parent; e != null; e = e.Parent)
                {
                    ancestors.Push(e);
                }

                foreach (XElement ancestor in ancestors)
                {
                    foreach (XAttribute a in ancestor.Attributes())
                    {
                        Core.Controller.CheckActiveTimeout();
                        if (a.IsNamespaceDeclaration)
                        {
                            Declare(inScope, a.Name.NamespaceName.Length == 0 ? "" : a.Name.LocalName, a.Value);
                        }
                    }
                }
            }

            return inScope.ToMap();
        }

        private static void Declare(NamespaceMap.Builder inScope, string prefix, string uri)
        {
            if (prefix != "xml" && prefix != "xmlns")
            {
                inScope.Bind(prefix, NamespaceUri.Of(uri));
            }
        }

        private static string Known(string baseUri, string defaultBase)
        {
            return string.IsNullOrEmpty(baseUri) ? defaultBase : baseUri;
        }

        public override bool Read()
        {
            while (tree.Read())
            {
                Core.Controller.CheckActiveTimeoutPerStep();
                if (tree.NodeType == XmlNodeType.EntityReference && tree.CanResolveEntity)
                {
                    tree.ResolveEntity();
                    entityDepth++;
                }
                else if (tree.NodeType == XmlNodeType.EndEntity)
                {
                    entityDepth--;
                }
                else
                {
                    return true;
                }
            }

            return false;
        }

        // Asked for at every element, and the trees climb to their root for it: only an entity's content has its own.
        public override string BaseURI => entityDepth == 0 ? baseUri : Known(tree.BaseURI, baseUri);

        public bool HasLineInfo() => tree is IXmlLineInfo info && info.HasLineInfo();
        public int LineNumber => tree is IXmlLineInfo info ? info.LineNumber : 0;
        public int LinePosition => tree is IXmlLineInfo info ? info.LinePosition : 0;

        public override int AttributeCount => tree.AttributeCount;
        public override int Depth => tree.Depth;
        public override bool EOF => tree.EOF;
        public override bool IsEmptyElement => tree.IsEmptyElement;
        public override string LocalName => tree.LocalName;
        public override string NamespaceURI => tree.NamespaceURI;
        public override XmlNameTable NameTable => tree.NameTable;
        public override XmlNodeType NodeType => tree.NodeType;

        // An XElement keeps no prefixes: .NET looks for one, for every name, in all that the element and its ancestors declare.
        // None is told here, and XmlReaderToReceiver takes it from the namespaces it has in scope.
        public override string Prefix
        {
            get
            {
                if (top is XmlNode)
                {
                    return tree.Prefix;
                }

                string uri = tree.NamespaceURI;
                return uri == XNamespace.Xml.NamespaceName ? "xml" : uri == XNamespace.Xmlns.NamespaceName && tree.LocalName != "xmlns" ? "xmlns" : string.Empty;
            }
        }

        // With its prefix, whatever that costs: asked for only when a DTD declares IDs, by the names it is written with.
        public override string Name => tree.Name;

        public override ReadState ReadState => tree.ReadState;
        public override string Value => tree.Value;
        public override string GetAttribute(string name) => tree.GetAttribute(name);
        public override string GetAttribute(string name, string namespaceURI) => tree.GetAttribute(name, namespaceURI);
        public override string GetAttribute(int i) => tree.GetAttribute(i);
        public override string LookupNamespace(string prefix) => tree.LookupNamespace(prefix);
        public override bool MoveToAttribute(string name) => tree.MoveToAttribute(name);
        public override bool MoveToAttribute(string name, string ns) => tree.MoveToAttribute(name, ns);
        public override bool MoveToElement() => tree.MoveToElement();
        public override bool MoveToFirstAttribute() => tree.MoveToFirstAttribute();

        // A step costs what the tree makes of it.
        public override bool MoveToNextAttribute()
        {
            Core.Controller.CheckActiveTimeoutPerStep();
            return tree.MoveToNextAttribute();
        }

        public override bool ReadAttributeValue() => tree.ReadAttributeValue();
        public override void ResolveEntity() => tree.ResolveEntity();
    }
}
