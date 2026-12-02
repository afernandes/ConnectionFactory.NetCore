namespace TramaSql;

/// <summary>Creates independent sessions in the current scope.</summary>
public interface ITramaSqlConnectionFactory
{
    /// <summary>Creates a session with its own connection. The caller disposes the session.</summary>
    ITramaSqlConnection CreateSession();
}
