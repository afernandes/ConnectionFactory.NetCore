namespace ConnectionFactory;

/// <summary>Optional provider capability for retrieving the generated identity in the insert scope.</summary>
public interface IIdentityDialect
{
    string GetLastIdentitySql();
}
