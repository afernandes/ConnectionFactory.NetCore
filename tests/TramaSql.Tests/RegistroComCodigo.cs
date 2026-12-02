using System.ComponentModel.DataAnnotations.Schema;

namespace TramaSql.Tests;

public class RegistroComCodigo
{
    [Column("codigo")]
    public long Id { get; set; }
}
