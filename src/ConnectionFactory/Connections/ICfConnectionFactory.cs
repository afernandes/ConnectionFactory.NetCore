namespace ConnectionFactory;

/// <summary>Creates independent sessions in the current scope.</summary>
public interface ICfConnectionFactory
{
    /// <summary>Creates a session with its own connection. The caller disposes the session.</summary>
    ICfConnection CreateSession();
}
