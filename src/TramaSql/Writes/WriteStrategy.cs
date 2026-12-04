namespace TramaSql;

public enum WriteStrategy
{
    Auto,
    Sequential,
    DbBatch,
    BulkCopy,
    Staged
}
