using System.Runtime.Serialization;

namespace TramaSql;

[Serializable]
public class TramaSqlException : ApplicationException
{
    public TramaSqlException() { }
    public TramaSqlException(string msg) : base(msg) { }
    public TramaSqlException(string msg, Exception innerExc) : base(msg, innerExc) { }

    [Obsolete("Formatter-based exception serialization is obsolete.")]
    protected TramaSqlException(SerializationInfo info, StreamingContext context) : base(info, context) { }
}
