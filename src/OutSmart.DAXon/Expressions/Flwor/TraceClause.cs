////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// Copyright (c) 2018-2023 Saxonica Limited
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0.
// If a copy of the MPL was not distributed with this file, You can obtain one at http://mozilla.org/MPL/2.0/.
// This Source Code Form is "Incompatible With Secondary Licenses", as defined by the Mozilla Public License, v. 2.0.
////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
using OutSmart.DAXon.Events;
using OutSmart.DAXon.Expressions.Parsing;
using OutSmart.DAXon.Model;
using OutSmart.DAXon.Tracing;
namespace OutSmart.DAXon.Expressions.Flwor
{
    /// <summary>
    /// A "trace" clause in a FLWOR expression, added by a TraceCodeInjector for diagnostic
    /// tracing, debugging, profiling or similar purposes. It follows the clause it traces and
    /// notifies the TraceListener (with a <see cref="ClauseInfo"/>) for every tuple that clause delivers.
    /// </summary>
    public class TraceClause : Clause
    {
        private readonly Clause target;
        private readonly FLWORExpression flworExpression;

        /// <summary>
        /// Create a trace clause
        /// </summary>
        /// <param name="expression">the FLWOR expression</param>
        /// <param name="target">the clause whose evaluation is being traced</param>
        public TraceClause(FLWORExpression expression, Clause target)
        {
            this.target = target;
            this.flworExpression = expression;
        }

        /// <summary>
        /// The clause whose evaluation is being traced
        /// </summary>
        public virtual Clause Target => target;

        /// <summary>
        /// Get the namespace bindings from the static context of the clause
        /// </summary>
        public virtual INamespaceResolver GetNamespaceResolver()
        {
            return flworExpression.GetRetainedStaticContext();
        }

        public override ClauseName ClauseKey => ClauseName.TRACE;

        public override Clause Copy(FLWORExpression flwor, RebindingMap rebindings)
        {
            return new TraceClause(flwor, target);
        }

        public override TuplePull GetPullStream(TuplePull @base, IXPathContext context)
        {
            return new TraceClausePull(@base, this, target);
        }

        public override TuplePush GetPushStream(TuplePush destination, Outputter output, IXPathContext context)
        {
            return new TraceClausePush(output, destination, this, target);
        }

        public override void ProcessOperands(IOperandProcessor processor)
        {
        }

        public override void Explain(ExpressionPresenter @out)
        {
            @out.StartElement("trace");
            @out.EndElement();
        }

        public override string ToString()
        {
            return "trace";
        }
    }
}
