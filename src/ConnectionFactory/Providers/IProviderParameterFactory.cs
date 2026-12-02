using System.Data.Common;

namespace ConnectionFactory;

/// <summary>Creates driver-specific parameters for selected values or parameter definitions.</summary>
public interface IProviderParameterFactory
{
    /// <param name="command">The owning command. The library adds the returned parameter to its collection.</param>
    /// <param name="name">The parameter name formatted for the driver's collection.</param>
    /// <param name="value">The original input value before conversion, or <see cref="DBNull.Value"/>.</param>
    /// <param name="definition">The explicit parameter metadata, or null for a simple input.</param>
    /// <returns>A fresh, unattached parameter with its native type and value set, or null to use default binding.</returns>
    DbParameter? CreateParameter(DbCommand command, string name, object value, CfParameter? definition);
}
