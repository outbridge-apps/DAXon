////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// Copyright (c) 2018-2023 Saxonica Limited
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0.
// If a copy of the MPL was not distributed with this file, You can obtain one at http://mozilla.org/MPL/2.0/.
// This Source Code Form is "Incompatible With Secondary Licenses", as defined by the Mozilla Public License, v. 2.0.
////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
using OutSmart.DAXon.Core;
using OutSmart.DAXon.Events;
using OutSmart.DAXon.Internal;
namespace OutSmart.DAXon.Expressions.Flwor
{
    /// <summary>
    /// The tuple stream delivered as the output of a trace clause in a FLWOR expression (push mode).
    /// It does not change the values of any variables in the tuple stream, but merely notifies the
    /// TraceListener whenever a new tuple is available.
    /// </summary>
    internal sealed class TraceClausePush : TuplePush
    {
        private readonly TuplePush destination;
        private readonly TraceClause traceClause;
        private readonly Clause baseClause;

        public TraceClausePush(Outputter outputter, TuplePush destination, TraceClause traceClause, Clause baseClause) : base(outputter)
        {
            this.destination = destination;
            this.traceClause = traceClause;
            this.baseClause = baseClause;
        }

        public override void ProcessTuple(IXPathContext context)
        {
            StackGuard.Probe();
            Controller controller = context.GetController();
            if (controller != null && controller.IsTracing())
            {
                ClauseInfo baseInfo = new ClauseInfo(baseClause);
                baseInfo.SetNamespaceResolver(traceClause.GetNamespaceResolver());
                controller.GetTraceListener().Enter(baseInfo, baseClause.TraceInfo, context);
                destination.ProcessTuple(context);
                controller.GetTraceListener().Leave(baseInfo);
            }
            else
            {
                destination.ProcessTuple(context);
            }
        }

        public override void Dispose()
        {
            StackGuard.Probe();
            destination.Dispose();
        }
    }
}
