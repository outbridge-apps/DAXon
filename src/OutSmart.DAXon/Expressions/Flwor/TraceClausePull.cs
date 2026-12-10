////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// Copyright (c) 2018-2023 Saxonica Limited
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0.
// If a copy of the MPL was not distributed with this file, You can obtain one at http://mozilla.org/MPL/2.0/.
// This Source Code Form is "Incompatible With Secondary Licenses", as defined by the Mozilla Public License, v. 2.0.
////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
using OutSmart.DAXon.Core;
using OutSmart.DAXon.Internal;
namespace OutSmart.DAXon.Expressions.Flwor
{
    /// <summary>
    /// The tuple stream delivered as the output of a trace clause in a FLWOR expression. It does not
    /// change the values of any variables in the tuple stream, but merely informs the TraceListener
    /// whenever a new tuple is requested.
    /// </summary>
    internal sealed class TraceClausePull : TuplePull
    {
        private readonly TuplePull @base;
        private readonly Clause baseClause;
        private readonly TraceClause traceClause;

        public TraceClausePull(TuplePull @base, TraceClause traceClause, Clause baseClause)
        {
            this.@base = @base;
            this.traceClause = traceClause;
            this.baseClause = baseClause;
        }

        public override bool NextTuple(IXPathContext context)
        {
            StackGuard.Probe();
            Controller controller = context.GetController();
            if (controller != null && controller.IsTracing())
            {
                ClauseInfo baseInfo = new ClauseInfo(baseClause);
                baseInfo.SetNamespaceResolver(traceClause.GetNamespaceResolver());
                controller.GetTraceListener().Enter(baseInfo, baseClause.TraceInfo, context);
                bool b = @base.NextTuple(context);
                controller.GetTraceListener().Leave(baseInfo);
                return b;
            }
            else
            {
                return @base.NextTuple(context);
            }
        }

        public override void Dispose()
        {
            StackGuard.Probe();
            @base.Dispose();
        }
    }
}
