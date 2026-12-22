////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// Copyright (c) 2018-2023 Saxonica Limited
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0.
// If a copy of the MPL was not distributed with this file, You can obtain one at http://mozilla.org/MPL/2.0/.
// This Source Code Form is "Incompatible With Secondary Licenses", as defined by the Mozilla Public License, v. 2.0.
////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
using OutSmart.DAXon.Events;
using OutSmart.DAXon.Internal;
namespace OutSmart.DAXon.Expressions.Flwor
{
    /// <summary>
    /// The tuple stream of a "trace" clause (a Saxon extension), pulled: it passes the tuples on and writes the value of
    /// its expression for each to the destination of fn:trace.
    /// </summary>
    internal sealed class DiagnosticClausePull : TuplePull
    {
        private readonly TuplePull @base;
        private readonly DiagnosticClause diagClause;
        private int tupleSeq = 1;

        public DiagnosticClausePull(TuplePull @base, DiagnosticClause diagClause)
        {
            this.@base = @base;
            this.diagClause = diagClause;
        }

        public override bool NextTuple(IXPathContext context)
        {
            StackGuard.Probe();
            if (!@base.NextTuple(context))
            {
                return false;
            }

            diagClause.TraceTuple("FLWOR<- " + tupleSeq++, context);
            return true;
        }

        public override void Dispose()
        {
            StackGuard.Probe();
            @base.Dispose();
        }
    }
}
