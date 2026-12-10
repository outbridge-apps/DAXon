////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// Copyright (c) 2018-2023 Saxonica Limited
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0.
// If a copy of the MPL was not distributed with this file, You can obtain one at http://mozilla.org/MPL/2.0/.
// This Source Code Form is "Incompatible With Secondary Licenses", as defined by the Mozilla Public License, v. 2.0.
////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
using System;
using OutSmart.DAXon.Api;
using OutSmart.DAXon.Model;
using OutSmart.DAXon.Tracing;
namespace OutSmart.DAXon.Expressions.Flwor
{
    /// <summary>
    /// The object passed to a TraceListener (as the <see cref="ITraceable"/>) when a clause of a FLWOR
    /// expression is traced by a <see cref="TraceClause"/>. A listener can use <see cref="Clause"/>.ClauseKey
    /// to tell a "for" from a "let", "where" and so on.
    /// </summary>
    public class ClauseInfo : ITraceable
    {
        private readonly Clause clause;
        private INamespaceResolver nsResolver;

        public ClauseInfo(Clause clause)
        {
            this.clause = clause;
        }

        /// <summary>
        /// The clause in the FLWOR expression to which this ClauseInfo relates
        /// </summary>
        public virtual Clause Clause => clause;

        public virtual ILocation GetLocation()
        {
            return clause.Location;
        }

        /// <summary>
        /// The name of the first range variable bound by the clause, or null if it binds none
        /// </summary>
        public virtual StructuredQName GetObjectName()
        {
            LocalVariableBinding[] vars = clause.RangeVariables;
            if (vars != null && vars.Length > 0)
            {
                return vars[0].GetVariableQName();
            }
            else
            {
                return null;
            }
        }

        public virtual void GatherProperties(Action<string, object> consumer)
        {
        }

        /// <summary>
        /// Get the namespace bindings from the static context of the clause
        /// </summary>
        public virtual INamespaceResolver GetNamespaceResolver()
        {
            return nsResolver;
        }

        /// <summary>
        /// Set the namespace bindings from the static context of the clause
        /// </summary>
        public virtual void SetNamespaceResolver(INamespaceResolver nsResolver)
        {
            this.nsResolver = nsResolver;
        }

        public virtual string GetSystemId()
        {
            return clause.Location.GetSystemId();
        }

        public virtual int GetLineNumber()
        {
            return clause.Location.GetLineNumber();
        }

        public virtual string GetPublicId()
        {
            return null;
        }

        public virtual int GetColumnNumber()
        {
            return -1;
        }
    }
}
