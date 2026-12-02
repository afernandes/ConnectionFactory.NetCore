using System.Runtime.Serialization;

namespace ConnectionFactory;

[Serializable]
public class CfException : ApplicationException
{
    public CfException() { }
    public CfException(string msg) : base(msg) { }
    public CfException(string msg, Exception innerExc) : base(msg, innerExc) { }

    [Obsolete("Formatter-based exception serialization is obsolete.")]
    protected CfException(SerializationInfo info, StreamingContext context) : base(info, context) { }
}
