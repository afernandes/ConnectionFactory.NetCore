using TramaSql;

internal sealed class Fixed16(int value)
{
    public int id { get; } = value;
    public int valor { get; } = value;
    public int v0 { get; } = value + 1;
    public int v1 { get; } = value + 2;
    public int v2 { get; } = value + 3;
    public int v3 { get; } = value + 4;
    public int v4 { get; } = value + 5;
    public int v5 { get; } = value + 6;
    public int v6 { get; } = value + 7;
    public int v7 { get; } = value + 8;
    public int v8 { get; } = value + 9;
    public int v9 { get; } = value + 10;
    public int v10 { get; } = value + 11;
    public int v11 { get; } = value + 12;
    public int v12 { get; } = value + 13;
    public int v13 { get; } = value + 14;

    internal static BulkMap<Fixed16> Map(string table) => BulkMap.For<Fixed16>().Table(table)
        .Key(x => x.id, nameof(id))
        .Column(x => x.valor, nameof(valor))
        .Column(x => x.v0, nameof(v0))
        .Column(x => x.v1, nameof(v1))
        .Column(x => x.v2, nameof(v2))
        .Column(x => x.v3, nameof(v3))
        .Column(x => x.v4, nameof(v4))
        .Column(x => x.v5, nameof(v5))
        .Column(x => x.v6, nameof(v6))
        .Column(x => x.v7, nameof(v7))
        .Column(x => x.v8, nameof(v8))
        .Column(x => x.v9, nameof(v9))
        .Column(x => x.v10, nameof(v10))
        .Column(x => x.v11, nameof(v11))
        .Column(x => x.v12, nameof(v12))
        .Column(x => x.v13, nameof(v13));
}
