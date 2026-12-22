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
    /// As DiagnosticClausePull, the tuples being pushed.
    /// </summary>
    internal sealed class DiagnosticClausePush : TuplePush
    {
        private readonly TuplePush destination;
        private readonly DiagnosticClause diagClause;
        private int tupleSeq = 1;

        public DiagnosticClausePush(Outputter outputter, TuplePush destination, DiagnosticClause diagClause) : base(outputter)
        {
            this.destination = destination;
            this.diagClause = diagClause;
        }

        public override void ProcessTuple(IXPathContext context)
        {
            StackGuard.Probe();
            diagClause.TraceTuple("FLWOR-> " + tupleSeq++, context);
            destination.ProcessTuple(context);
        }

        public override void Dispose()
        {
            StackGuard.Probe();
            destination.Dispose();
        }
    }
}
