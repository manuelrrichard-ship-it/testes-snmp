using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Lextm.SharpSnmpLib;

namespace Netgatewaysaver.Services.Routing;

public interface ISnmpClient : IDisposable
{
    Task<IReadOnlyList<Variable>> WalkAsync(string oid);
    Task<Variable?> GetAsync(string oid);
}
