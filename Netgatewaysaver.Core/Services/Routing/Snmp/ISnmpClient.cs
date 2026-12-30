using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Lextm.SharpSnmpLib;

namespace Netgatewaysaver.Services.Routing;

public interface ISnmpClient : IDisposable
{
    Task<IReadOnlyList<Variable>> PercorrerAsync(string oid);
    Task<Variable?> ConsultarAsync(string oid);
}
