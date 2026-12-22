////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// Copyright (c) 2018-2023 Saxonica Limited
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0.
// If a copy of the MPL was not distributed with this file, You can obtain one at http://mozilla.org/MPL/2.0/.
// This Source Code Form is "Incompatible With Secondary Licenses", as defined by the Mozilla Public License, v. 2.0.
////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
using OutSmart.DAXon.Core;
using OutSmart.DAXon.Expressions;
using OutSmart.DAXon.Lib;
using OutSmart.DAXon.Model;
using OutSmart.DAXon.XQuery;
using OutSmart.DAXon.Serialization;
using OutSmart.DAXon.Transformation;
using OutSmart.DAXon.Values;
using System;
using OutSmart.DAXon.Events;
using OutSmart.DAXon.Internal;
using OutSmart.DAXon.Internal.Streams;
namespace OutSmart.DAXon.Api
{
    public class DocumentBuilder
    {
        private readonly Configuration config;
        private SchemaValidator schemaValidator;
        private bool dtdValidation;
        private bool lineNumbering;
        private TreeModel treeModel = TreeModel.TINY_TREE;
        private WhitespaceStrippingPolicy whitespacePolicy = WhitespaceStrippingPolicy.UNSPECIFIED;
        private Uri baseUri;
        private XQueryExecutable projectionQuery;

        public virtual SchemaValidator SchemaValidator
        {
            get => schemaValidator; set
            {
                schemaValidator = value;
            }
        }

        public virtual XQueryExecutable DocumentProjectionQuery
        {
            get => this.projectionQuery; set
            {
                // Saxon-EE's: refused when set, as SetJustInTimeCompilation(true) is. Accepted, it failed every later
                // Build with a raw NotSupportedException, outside the API's errors.
                if (value != null)
                {
                    throw new NotSupportedException("Document projection requires a Saxon-EE license");
                }

                this.projectionQuery = value;
            }
        }
        public DocumentBuilder(Configuration config)
        {
            ArgumentCheck.NotNull(config, nameof(config));
            this.config = config;
        }

        public virtual void SetTreeModel(TreeModel model)
        {
            ArgumentCheck.NotNull(model, nameof(model));
            this.treeModel = model;
        }

        public virtual TreeModel GetTreeModel()
        {
            return treeModel;
        }

        public virtual void SetLineNumbering(bool option)
        {
            lineNumbering = option;
        }

        public virtual bool IsLineNumbering()
        {
            return lineNumbering;
        }

        public virtual void SetDTDValidation(bool option)
        {
            dtdValidation = option;
        }

        public virtual bool IsDTDValidation()
        {
            return dtdValidation;
        }

        public virtual void SetWhitespaceStrippingPolicy(WhitespaceStrippingPolicy policy)
        {
            ArgumentCheck.NotNull(policy, nameof(policy));
            whitespacePolicy = policy;
        }

        public virtual WhitespaceStrippingPolicy GetWhitespaceStrippingPolicy()
        {
            return whitespacePolicy;
        }

        internal virtual XdmNode Build(ResolvedResource source)
        {
            ArgumentCheck.NotNull(source, nameof(source));
            ParseOptions options = GetParseOptions(source);
            // Claims the deadline slot as BuildFromXmlReader does: a spent token from an earlier run on this thread
            // failed the parse at once.
            using OutSmart.DAXon.Core.Controller.ThreadLimits deadline = OutSmart.DAXon.Core.Controller.ArmScope(config, "Parsing");
            try
            {
                ITreeInfo doc = config.BuildDocumentTree(InputSizeLimit.Apply(source, MaxInput, "FODC0002"), options);
                return new XdmNode(doc.GetRootNode());
            }
            catch (Exception e) when (ApiErrors.IsEngineError(e))
            {
                throw ApiErrors.Wrap(e, source.SystemId);
            }
        }

        // Source-independent parse options (whitespace policy, DTD/schema validation, tree model, line
        // numbering, document projection). Shared by GetParseOptions(Source) and the Source-free build path.
        private ParseOptions GetParseOptions()
        {
            if (!(whitespacePolicy == WhitespaceStrippingPolicy.UNSPECIFIED || whitespacePolicy == WhitespaceStrippingPolicy.IGNORABLE || whitespacePolicy.Ordinal() == Whitespace.XSLT))
            {
                if (dtdValidation)
                {
                    throw new DAXonApiException("When DTD validation is used, the whitespace stripping policy must be IGNORABLE");
                }

                if (schemaValidator != null)
                {
                    throw new DAXonApiException("When schema validation is used, the whitespace stripping policy must be IGNORABLE");
                }
            }

            ParseOptions options = config.GetParseOptions().WithDTDValidationMode(dtdValidation ? Validation.STRICT : Validation.STRIP);
            if (schemaValidator != null)
            {
                options = options.WithSchemaValidationMode(schemaValidator.IsLax() ? Validation.LAX : Validation.STRICT);
                if (schemaValidator.DocumentElementName != null)
                {
                    QName qn = schemaValidator.DocumentElementName;
                    options = options.WithTopLevelElement(qn.GetStructuredQName());
                }

                if (schemaValidator.DocumentElementType != null)
                {
                    options = options.WithTopLevelType(schemaValidator.DocumentElementType);
                }

                options = options.WithExpandAttributeDefaults(schemaValidator.IsExpandAttributeDefaults());
                options = options.WithUseXsiSchemaLocation(schemaValidator.IsUseXsiSchemaLocation());
                options = options.WithValidationParams(schemaValidator.ValidationParameters);
                options = options.WithInvalidityHandler(schemaValidator.InvalidityHandler);
            }

            if (treeModel != null)
            {
                options = options.WithModel(treeModel);
            }

            if (whitespacePolicy != null && whitespacePolicy != WhitespaceStrippingPolicy.UNSPECIFIED)
            {
                int option = whitespacePolicy.Ordinal();
                if (option == Whitespace.XSLT)
                {
                    options = options.WithSpaceStrippingRule(NoElementsSpaceStrippingRule.GetInstance());
                    options = options.WithFilter(whitespacePolicy.MakeStripper());
                }
                else
                {
                    options = options.WithSpaceStrippingRule(whitespacePolicy.SpaceStrippingRule);
                }
            }

            options = options.WithLineNumbering(lineNumbering);
            return options;
        }

        // Source-specific parse options: default the system id from the base URI and fold in an
        // AugmentedSource's own options. The core (above) is shared with the Source-free build path.
        private ParseOptions GetParseOptions(ResolvedResource source)
        {
            if (source.SystemId == null && BaseUri != null)
            {
                source.SystemId = BaseUri.AbsoluteUri;
            }

            ParseOptions options = GetParseOptions();
            return options;
        }

        // Drop element-content (ignorable) whitespace only when the effective policy strips it (the default).
        // The reader then has the DTD tell that whitespace apart (number-4501). A NONE/XSLT policy keeps all
        // whitespace, so it must not enable the DTD classification.
        private bool StripsIgnorableWhitespace()
            => whitespacePolicy == WhitespaceStrippingPolicy.UNSPECIFIED || whitespacePolicy == WhitespaceStrippingPolicy.IGNORABLE;

        private XmlReaderToReceiver.DtdUse DtdUse
            => dtdValidation ? XmlReaderToReceiver.DtdUse.Validate
                : StripsIgnorableWhitespace() ? XmlReaderToReceiver.DtdUse.Whitespace : XmlReaderToReceiver.DtdUse.None;

        // .NET-native input overloads (P5): build a document directly from a Stream/TextReader with an
        // explicit system identifier — the caller no longer constructs a JAXP Source.
        public virtual XdmNode Build(System.IO.Stream input, string systemId)
        {
            ArgumentCheck.NotNull(input, nameof(input));
            long length = OutSmart.DAXon.Resources.ActiveStreamSource.RemainingLength(input);
            return BuildFromXmlReader(() => XmlReaderToReceiver.CreateXmlReader(
                null, InputSizeLimit.Apply(input, MaxInput, systemId, "FODC0002"), systemId, null, DtdUse, config), systemId, length);
        }

        public virtual XdmNode Build(System.IO.TextReader input, string systemId)
        {
            ArgumentCheck.NotNull(input, nameof(input));
            long length = OutSmart.DAXon.Resources.ActiveStreamSource.RemainingLength(input);
            return BuildFromXmlReader(() => XmlReaderToReceiver.CreateXmlReader(
                InputSizeLimit.Apply(input, MaxInput, systemId, "FODC0002"), null, systemId, null, DtdUse, config), systemId, length);
        }

        // Round B1: the input cap reads as Processor-wide, but only resolver-routed fetches
        // and DocumentCache honoured it - a host feeding the builder directly had no cap at all.
        private long MaxInput => InputSizeLimit.MaxFor(config);

        // Saxonica .NET-API compat: base URI set as a property, then Build with just the reader.
        // This used to have a Java-derived twin, BaseURI, with its own backing field: the two names
        // differ only by case, which makes the whole type unusable from a case-insensitive binder
        // (PowerShell refuses to bind DocumentBuilder at all), and each store was read by a
        // different Build overload, so setting one and calling the other silently did nothing.
        public virtual Uri BaseUri
        {
            get => baseUri;
            set
            {
                if (value != null && !value.IsAbsoluteUri)
                {
                    throw new ArgumentException("Supplied base URI must be absolute");
                }

                baseUri = value;
            }
        }

        public virtual XdmNode Build(System.IO.TextReader input)
            => Build(input, DefaultBase);

        // As SaxonCS: a copy of a tree the host holds, the node and all below it; the document node comes back, whatever
        // the node was. The host may go on changing its own tree. The base URI is the tree's own, else BaseUri.
        public virtual XdmNode Build(System.Xml.XmlNode node)
        {
            ArgumentCheck.NotNull(node, nameof(node));
            return BuildFromTree(TreeXmlReader.Of(node, DefaultBase));
        }

        // As SaxonCS: the document node for an XDocument; for an XElement the copy of that element, a document node above it.
        public virtual XdmNode Build(System.Xml.Linq.XContainer container)
        {
            ArgumentCheck.NotNull(container, nameof(container));
            XdmNode document = BuildFromTree(TreeXmlReader.Of(container, DefaultBase));
            return container is System.Xml.Linq.XElement ? new XdmNode(OutSmart.DAXon.Trees.Utilities.Navigator.GetOutermostElement(document.UnderlyingNode.GetTreeInfo())) : document;
        }

        private string DefaultBase => BaseUri != null ? BaseUri.AbsoluteUri : "urn:input";

        private XdmNode BuildFromTree(TreeXmlReader tree)
        {
            // A DTD validates text as it is parsed: accepted here, the option would pass every tree.
            if (dtdValidation)
            {
                throw new DAXonApiException("DTD validation needs the text of a document, not a tree");
            }

            return BuildFromXmlReader(() => tree, tree.BaseURI);
        }

        // Source-free document build: parse the reader straight into a tree (Configuration.BuildDocumentTree
        // -> Sender.Send(XmlReader) -> XmlReaderToReceiver), without constructing a JAXP StreamSource/Source.
        // The reader is built by a factory rather than passed in: creating it already reads from
        // the input (encoding sniff, prolog), so the input cap can fire there - inside the guard
        // that turns an engine XPathException into the API's own exception type.
        // inputLength: of the input, when known (sizes the tree), else -1. opener: the resolver the reader opens
        // the input through by system id; it knows the length once the reader exists.
        private XdmNode BuildFromXmlReader(Func<System.Xml.XmlReader> makeReader, string systemId, long inputLength = -1, XmlReaderToReceiver.FileOnlyXmlResolver opener = null)
        {
            ParseOptions options = GetParseOptions();
            // A standalone build runs outside any transformation, but the parse loop honours the
            // thread's active deadline and a spent token from an earlier run may still sit in the
            // slot. Claim a fresh full budget for the parse scope (same pattern as the compilers).
            using OutSmart.DAXon.Core.Controller.ThreadLimits deadline = OutSmart.DAXon.Core.Controller.ArmScope(config, "Parsing");
            try
            {
                using (System.Xml.XmlReader reader = makeReader())
                {
                    ITreeInfo doc = config.BuildDocumentTree(reader, systemId, options, opener?.PrincipalLength ?? inputLength);
                    return new XdmNode(doc.GetRootNode());
                }
            }
            catch (Exception e) when (ApiErrors.IsInputError(e))
            {
                throw ApiErrors.Wrap(e, systemId);
            }
        }

        public virtual XdmNode Build(string file)
        {
            ArgumentCheck.NotNull(file, nameof(file));
            // P5: build via the native XmlReader path (a bare systemId opens through XmlReader.Create), no JAXP Source.
            // The size comes from the handle the reader opens: asking the file system by path costs ~165 us here.
            var opener = new XmlReaderToReceiver.FileOnlyXmlResolver(config, file);
            return BuildFromXmlReader(() => XmlReaderToReceiver.CreateXmlReader(null, null, file, opener, DtdUse, config), file, -1, opener);
        }

        private IReceiver InjectValidator(IReceiver r, Builder builder)
        {
            if (schemaValidator != null)
            {
                PipelineConfiguration pipe = builder.GetPipelineConfiguration();
                IReceiver val = schemaValidator.GetReceiver(pipe, config.ObtainDefaultSerializationProperties());
                val.SetPipelineConfiguration(pipe);
                if (val is ProxyReceiver)
                {
                    ((ProxyReceiver)val).SetUnderlyingReceiver(r);
                }

                return val;
            }

            return r;
        }


        public virtual BuildingStreamWriterImpl NewBuildingStreamWriter()
        {
            PipelineConfiguration pipe = config.MakePipelineConfiguration();
            Builder builder = treeModel.MakeBuilder(pipe);
            builder.SetLineNumbering(lineNumbering);
            IReceiver r = builder;
            r = InjectValidator(r, builder);
            return new BuildingStreamWriterImpl(r, builder);
        }

        public virtual XdmNode Wrap(object node)
        {
            ArgumentCheck.NotNull(node, nameof(node));
            if (node is NodeInfo)
            {
                NodeInfo nodeInfo = (NodeInfo)node;
                if (nodeInfo.GetConfiguration().IsCompatible(config))
                {
                    return new XdmNode(nodeInfo);
                }
                else
                {
                    throw new ArgumentException("Supplied NodeInfo was created using a different Configuration");
                }
            }
            else
            {
                try
                {
                    JPConverter converter = JPConverter.Allocate(node.GetType(), config);
                    NodeInfo nodeInfo = (NodeInfo)converter.Convert(node, new EarlyEvaluationContext(config));
                    return XdmItem.WrapItem(nodeInfo);
                }
                catch (XPathException e)
                {
                    throw new ArgumentException(e.Message);
                }
                catch (InvalidCastException)
                {
                    throw new ArgumentException("Class " + node.GetType() + " is not a recognized external node type");
                }
            }
        }

        public virtual void Parse(ResolvedResource source, IDestination destination)
        {
            ArgumentCheck.NotNull(source, nameof(source));
            ArgumentCheck.NotNull(destination, nameof(destination));
            // Claims the deadline slot as BuildFromXmlReader does.
            using OutSmart.DAXon.Core.Controller.ThreadLimits deadline = OutSmart.DAXon.Core.Controller.ArmScope(config, "Parsing");
            try
            {
                ParseOptions options = GetParseOptions(source);
                PipelineConfiguration pipe = config.MakePipelineConfiguration();
                // Closed and notified when the parse succeeds, released when it fails: a failed parse left a serializer's
                // output file open and locked.
                DestinationHelper.RunTo(destination, () => Sender.Send(InputSizeLimit.Apply(source, MaxInput, "FODC0002"), destination.GetReceiver(pipe, new SerializationProperties()), options));
            }
            catch (Exception e) when (ApiErrors.IsInputError(e))
            {
                throw ApiErrors.Wrap(e, source.SystemId);
            }
        }

        public virtual void Parse(string file, IDestination destination)
        {
            ArgumentCheck.NotNull(file, nameof(file));
            ArgumentCheck.NotNull(destination, nameof(destination));
            // P5: parse via the native XmlReader path (no JAXP StreamSource); mirrors Parse(Source).
            // Claims the deadline slot as BuildFromXmlReader does.
            using OutSmart.DAXon.Core.Controller.ThreadLimits deadline = OutSmart.DAXon.Core.Controller.ArmScope(config, "Parsing");
            try
            {
                ParseOptions options = GetParseOptions();
                PipelineConfiguration pipe = config.MakePipelineConfiguration();
                DestinationHelper.RunTo(destination, () =>
                {
                    using (System.Xml.XmlReader reader = XmlReaderToReceiver.CreateXmlReader(null, null, file, null, DtdUse, config))
                    {
                        Sender.Send(reader, file, destination.GetReceiver(pipe, new SerializationProperties()), options);
                    }
                });
            }
            catch (Exception e) when (ApiErrors.IsInputError(e))
            {
                throw ApiErrors.Wrap(e, file);
            }
        }
    }
}
